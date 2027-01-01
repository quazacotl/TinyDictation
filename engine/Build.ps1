# PowerShell 7, Rust GNU x64 и MinGW-w64. Запуск из корня проекта.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path "$Source/crates/tinyasr").Path
$work = New-Item -ItemType Directory -Force stage/rust
rustc --edition=2024 --crate-name tinyasr --crate-type rlib --cfg 'feature="std"' -C opt-level=3 --remap-path-prefix "$sourceRoot=tinyasr" "$sourceRoot/src/lib.rs" -o "$work/libtinyasr.rlib"
if ($LASTEXITCODE) { throw 'Ошибка сборки библиотеки TinyASR' }
rustc --edition=2024 --extern "tinyasr=$work/libtinyasr.rlib" -C opt-level=3 -C strip=symbols engine/dictate.rs -o engine/tiny-rust.exe
if ($LASTEXITCODE) { throw 'Ошибка сборки движка' }
