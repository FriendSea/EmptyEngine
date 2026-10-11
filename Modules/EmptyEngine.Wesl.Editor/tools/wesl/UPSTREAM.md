# WESL linker

`ee-wesl` is the small crate in this directory (`Cargo.toml`, `src/main.rs`). It
wraps the [wesl-rs](https://github.com/webgpu-tools/wesl-rs) compiler so that the
editor can link a shader that sits anywhere under its asset source and can mount
the asset sources of packages as external WESL packages, neither of which the
stock `wesl` CLI does. It validates the linked WGSL with naga.

- wesl 0.6.0: https://crates.io/crates/wesl/0.6.0
- wgsl-parse 0.6.0 (the syntax tree of wesl-rs): https://crates.io/crates/wgsl-parse/0.6.0
- naga 28.0.0: https://crates.io/crates/naga/28.0.0
- Every other dependency is pinned in `Cargo.lock`.

`build-linker.sh` builds the binary for the host it runs on (macOS, or Windows
from Git Bash) and puts it in `<rid>/`. Use it instead of a bare `cargo build`:
the panic locations of the dependencies are compiled in as absolute paths under
the builder's home directory, and the script remaps them (`cargo\...`,
`rustup\...`) and fails if one is left. On Windows it also links the C runtime
statically.

`win-x64/ee-wesl.exe` was built this way with rustc 1.97.1.

The adjacent `LICENSE-MIT` and `LICENSE-APACHE` files are unmodified copies from
the wesl-rs repository. wesl-rs and naga are both dual-licensed under either of
them.
