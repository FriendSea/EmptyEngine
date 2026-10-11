# EmptyEngine.Wesl.Editor

EmptyEngine is an editor-only game engine with no runtime implementation of its own. This package is part of an example .NET implementation of a runtime for use with EmptyEngine.

An importer for [WESL](https://wesl-lang.dev/) shaders, for use with EmptyEngine.WebGpu. WESL is a superset of WGSL with `import`. The importer links a `.wesl` file into plain WGSL and imports it as the same shader asset a `.wgsl` file becomes, so the runtime only ever sees WGSL. This package has no runtime side; reference it from the editor project.

```wgsl
import package::Shaders::fog::apply_fog;
import super::noise::hash;
import EmptyEngine_WebGpu::varyings::Varyings;
```

- `package::` is the root of the asset source the file is in (the project's `Assets`, or a package's own asset root).
- `super::` is the directory of the importing file.
- Any other first name is a package: the asset root a referenced package declares with `EmptyEngineAssetRoot`, under its `Name` with every character that is not a letter, digit or underscore replaced by `_`. A package cannot import from the project.
- A module is a `.wesl` or `.wgsl` file. Directory and file names on an import path must be WGSL identifiers.
- Names declared in the shader itself, `vs_main` and `fs_main` included, are kept as written and kept even when unused, so the interface the shader declares is the same as in a `.wgsl` file. Imported names are mangled, and imported declarations that are not used are dropped.
- Changing a module reimports the shaders that import it.
- The linker removes comments. A `// default` comment still works on a `Params` struct declared in the shader itself; an imported `Params` struct gets no defaults.
- `public` and `private` are accepted but not enforced.

## Modules of EmptyEngine.WebGpu

EmptyEngine.WebGpu.Editor's asset root is `EmptyEngine_WebGpu`.

| Module | Declares |
|---|---|
| `EmptyEngine_WebGpu::varyings` | `Varyings`, the struct of the varyings every bundled vertex shader writes |
| `EmptyEngine_WebGpu::Sprite`, `::Mesh`, `::Line` | `Uniforms` and `u`, the component uniform of that kind at group 0 binding 0 |
| `EmptyEngine_WebGpu::Effect` | `Fx` and `fx`, the Effect's component uniform at group 0 binding 0 |
| `EmptyEngine_WebGpu::emitter_history` | `emitter_sample_at(age)` and the Effect's emitter history at group 0 binding 31 |

`Sprite`, `Mesh`, `Line` and `Effect` are the bundled vertex shaders themselves; importing from one takes only the names asked for, not its `vs_main`. `varyings` and `emitter_history` are `.wesl` files that EmptyEngine.WebGpu.Editor ships for this package; without it they are not imported as assets.

## The linker

The linker is the small crate in `tools/wesl`, a wrapper around [wesl-rs](https://github.com/webgpu-tools/wesl-rs). It is bundled for Windows x64. For another host, build it with `tools/wesl/build-linker.sh` and rebuild this project.

## Attribution

The bundled linker contains wesl-rs and naga (both MIT or Apache-2.0). Their license texts are in the package under `licenses/wesl/`.
