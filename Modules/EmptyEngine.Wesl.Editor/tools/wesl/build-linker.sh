#!/bin/sh
set -eu

# このディレクトリのクレート（ee-wesl。wesl-rs を包んだ WESL リンカー）を実行ホスト向けにビルドし、
# <rid>/ へ置く。Windows では Git Bash から実行する。
# 使い方: build-linker.sh [ARCH]。省略時は実行ホストのアーキテクチャ。
#
# cargo build だけで済ませないのは、ビルドした人のホームディレクトリをバイナリから消すため。
# 依存クレートの panic 位置が $CARGO_HOME 以下の絶対パスで埋め込まれるので --remap-path-prefix で
# 置き換えるが、その置き換え元は環境ごとに違い、Cargo.toml や .cargo/config.toml には書けない
# （profile の trim-paths が安定化されれば、このスクリプトは要らなくなる）。

host=$(uname -s)
case "$host" in
  # 32 ビット版の Git Bash は uname -m が i686 を返すので、Windows では x86_64 を既定にする。
  MINGW* | MSYS*) host=Windows; arch=${1:-x86_64} ;;
  *) arch=${1:-$(uname -m)} ;;
esac
tool_directory=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
work="$tool_directory/../../../.artifacts/wesl-linker"
cargo_home=${CARGO_HOME:-$HOME/.cargo}
rustup_home=${RUSTUP_HOME:-$HOME/.rustup}
crate_directory=$tool_directory
flags=

case "$host-$arch" in
  Darwin-arm64) rid=osx-arm64; target=aarch64-apple-darwin; binary=ee-wesl ;;
  Darwin-x86_64) rid=osx-x64; target=x86_64-apple-darwin; binary=ee-wesl ;;
  Windows-x86_64)
    rid=win-x64; target=x86_64-pc-windows-msvc; binary=ee-wesl.exe
    # C ランタイムを静的に結合する（VC++ 再頒布パッケージの無い環境でも動かす）。
    flags="-C target-feature=+crt-static"
    # rustc が見るのは Windows 形式のパス。
    cargo_home=$(cygpath -w "$cargo_home")
    rustup_home=$(cygpath -w "$rustup_home")
    crate_directory=$(cygpath -w "$crate_directory")
    ;;
  *) echo "Unsupported host: $host $arch" >&2; exit 2 ;;
esac
output="$tool_directory/$rid/$binary"

if ! command -v cargo >/dev/null 2>&1; then
  echo "cargo is required (install Rust from https://rustup.rs)." >&2
  exit 1
fi

echo "Building the WESL linker for $rid ..."
MACOSX_DEPLOYMENT_TARGET=11.0 \
RUSTFLAGS="$flags --remap-path-prefix=$cargo_home=cargo --remap-path-prefix=$rustup_home=rustup --remap-path-prefix=$crate_directory=ee-wesl" \
  cargo build --release --locked \
  --manifest-path "$tool_directory/Cargo.toml" --target "$target" --target-dir "$work/target"

mkdir -p "$tool_directory/$rid"
cp "$work/target/$target/release/$binary" "$output"

# 置き換えから漏れたパスが残っていたら、置いたバイナリを捨てて失敗にする。
# ユーザー名の直後に区切り文字が続くものだけを見る（WGSL の予約語 friend のような偶然の一致を除く）。
user=$(basename "$HOME")
if tr -d '\000' < "$output" | grep -a -q -F -e "$user/" -e "$user\\"; then
  rm -f "$output"
  echo "The binary still contains a path under \"$user\"; it was not remapped." >&2
  exit 1
fi
echo "Wrote $output"
