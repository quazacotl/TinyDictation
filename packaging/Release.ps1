# PowerShell 7. Запуск из корня проекта.
param([string]$Compiler = 'makensis.exe')
$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content TinyDictation.csproj -Raw)).Project.PropertyGroup.Version
$output = Join-Path $PWD "stage/package-$version"
$payload = Join-Path $output 'payload'
if (Test-Path $output) { throw "Для чистой сборки нужен новый каталог $output" }
foreach ($name in 'tiny-rust.exe','en-ru-uk.tzf','silero_vad.onnx') {
    if (!(Test-Path "engine/$name")) { throw "Нет файла engine/$name" }
}
dotnet publish TinyDictation.csproj -c Release -r win-x64 --self-contained true -o $payload -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE) { throw 'Ошибка сборки TinyDictation' }
$files = Get-ChildItem $payload -Recurse -File
$size = [math]::Ceiling(($files | Measure-Object Length -Sum).Sum / 1KB)
# Удалять только файлы из пакета. Оставить пользовательские данные на месте.
$remove = foreach ($file in $files) {
    'Delete "$INSTDIR\' + [IO.Path]::GetRelativePath($payload, $file.FullName) + '"'
}
$remove += foreach ($folder in Get-ChildItem $payload -Directory -Recurse | Sort-Object FullName -Descending) {
    'RMDir "$INSTDIR\' + [IO.Path]::GetRelativePath($payload, $folder.FullName) + '"'
}
Set-Content "$output/remove.nsh" $remove -Encoding utf8BOM
& $Compiler /V2 /INPUTCHARSET UTF8 "/DVERSION=$version" "/DOUTPUT=$output" "/DSIZE=$size" packaging/setup.nsi
if ($LASTEXITCODE) { throw 'Ошибка сборки установщика' }
Get-FileHash "$output/TinyDictation-$version-win-x64.exe"
