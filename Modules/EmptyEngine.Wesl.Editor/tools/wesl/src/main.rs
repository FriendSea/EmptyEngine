//! EmptyEngine's WESL linker.
//!
//! Links one WESL module into plain WGSL with wesl-rs. Unlike the stock `wesl` CLI, the main
//! module may sit anywhere under the package root, and other directories can be mounted as
//! external packages (`import <name>::module::item;`).
//!
//! Usage: ee-wesl <FILE> --root <DIR> [--mount <NAME>=<DIR>]...
//!
//! On success the WGSL goes to stdout, preceded by one `//!dep <path>` line per module that
//! was loaded besides the main one. On failure the reason goes to stderr and the exit code is 1.

use std::{
    env,
    path::{Path, PathBuf},
    process::ExitCode,
};

use wgsl_parse::SyntaxNode;
use wesl::{
    CompileOptions, Compiler,
    resolver::{Resolver, Router, StandardResolver},
    syntax::{ModulePath, PathOrigin},
};

struct Args {
    file: PathBuf,
    root: PathBuf,
    mounts: Vec<(String, PathBuf)>,
}

fn parse_args() -> Result<Args, String> {
    const USAGE: &str = "usage: ee-wesl <FILE> --root <DIR> [--mount <NAME>=<DIR>]...";
    let mut file = None;
    let mut root = None;
    let mut mounts = Vec::new();

    let mut args = env::args().skip(1);
    while let Some(arg) = args.next() {
        match arg.as_str() {
            "--root" => root = Some(PathBuf::from(args.next().ok_or(USAGE)?)),
            "--mount" => {
                let mount = args.next().ok_or(USAGE)?;
                let (name, dir) = mount.split_once('=').ok_or(USAGE)?;
                mounts.push((name.to_string(), PathBuf::from(dir)));
            }
            _ if file.is_none() => file = Some(PathBuf::from(arg)),
            _ => return Err(USAGE.to_string()),
        }
    }

    Ok(Args {
        file: file.ok_or(USAGE)?,
        root: root.ok_or(USAGE)?,
        mounts,
    })
}

/// The module path of a file under the package root: `root/a/b.wesl` is `package::a::b`.
fn module_path(file: &Path, root: &Path) -> Result<ModulePath, String> {
    let relative = file.with_extension("");
    let relative = relative
        .strip_prefix(root)
        .map_err(|_| format!("`{}` is not under the package root `{}`", file.display(), root.display()))?;
    let components = relative
        .components()
        .map(|component| component.as_os_str().to_string_lossy().to_string())
        .collect();
    Ok(ModulePath::new(PathOrigin::Absolute, components))
}

fn router(args: &Args) -> Router {
    let mut router = Router::new();
    for (name, dir) in &args.mounts {
        router.mount_resolver(
            ModulePath::new(PathOrigin::Package(name.clone()), Vec::new()),
            StandardResolver::new(dir),
        );
    }
    router.mount_fallback_resolver(StandardResolver::new(&args.root));
    router
}

fn naga_validate(source: &str) -> Result<(), String> {
    let module = naga::front::wgsl::parse_str(source)
        .map_err(|e| format!("naga parse error: {}", e.emit_to_string(source)))?;
    naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::all(),
    )
    .validate(&module)
    .map_err(|e| format!("naga validation error: {}", e.emit_to_string(source)))?;
    Ok(())
}

fn run() -> Result<String, String> {
    let mut args = parse_args()?;
    // Relative paths are taken from the working directory, like any other tool.
    args.file = std::path::absolute(&args.file).map_err(|e| e.to_string())?;
    args.root = std::path::absolute(&args.root).map_err(|e| e.to_string())?;
    let main = module_path(&args.file, &args.root)?;

    // Declarations of the main module are kept even when unused, so the interface a shader
    // declares does not depend on what its code happens to touch.
    //
    // Visibility is not enforced: a module of a mounted directory has a package-origin path, so
    // wesl-rs would take the imports between that directory's own modules for imports from
    // outside and demand `public` on every one of them.
    let options = CompileOptions {
        keep_main: true,
        visibility: false,
        ..Default::default()
    };
    let mut result = Compiler::new(options)
        .with_resolver(router(&args))
        .compile_module(&main)
        .map_err(|e| e.to_string())?;

    // wesl-rs emits the imported declarations in an order that changes from run to run. WGSL does
    // not care about the order of module-scope declarations, so fix it: the same sources always
    // link to the same bytes.
    result
        .syntax
        .global_declarations
        .sort_by_cached_key(|declaration| declaration.ident().map(|ident| ident.name().to_string()));

    let wgsl = result.to_string();
    naga_validate(&wgsl)?;

    let resolver = router(&args);
    let mut dependencies: Vec<String> = result
        .modules
        .iter()
        .filter(|module| module.path != main)
        .filter_map(|module| resolver.fs_path(&module.path).ok())
        .map(|path| path.display().to_string())
        .collect();
    dependencies.sort();

    let mut output = String::new();
    for dependency in &dependencies {
        output.push_str(&format!("//!dep {dependency}\n"));
    }
    output.push_str(&wgsl);
    Ok(output)
}

fn main() -> ExitCode {
    match run() {
        Ok(output) => {
            print!("{output}");
            ExitCode::SUCCESS
        }
        Err(error) => {
            eprintln!("{error}");
            ExitCode::FAILURE
        }
    }
}
