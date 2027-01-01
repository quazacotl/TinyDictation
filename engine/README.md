# Движок TinyASR

Сборка для Windows x64 использует Rust 1.101.0 с целью x86_64-pc-windows-gnu и MinGW-w64. Компиляторы Rust и GCC должны быть доступны через PATH.

1. Распакуйте [исходники tinyasr-server](https://github.com/alesha-pro/tinyasr-server/archive/e6d20a9211f5d2f5fc8ae3e844d19c11f3d1cce3.zip). Нужна только библиотека из папки crates/tinyasr.
2. Запустите [Build.ps1](Build.ps1) в PowerShell 7.4 или новее из корня TinyDictation. Единственный параметр Source — путь к распакованному каталогу tinyasr-server, в котором находится папка crates. Результат появится в engine/tiny-rust.exe. Сценарий собирает библиотеку и оболочку без привязки к процессору сборочной машины.
3. Скачайте и распакуйте в engine оба файла gzip. Сверьте SHA-256 распакованных файлов.

| Файл | SHA-256 |
| --- | --- |
| [en-ru-uk.tzf](https://huggingface.co/alesha-pro/TinyASR-RU-IT/resolve/f485418f3326d2b9c07fa233f4f529b9678b3b40/en-ru-uk.tzf.gz) | `4EDFACBFDCDC84450510B517172EF2244B6E1562EB85AFBCB9E7C2BA3F05C8A8` |
| [silero_vad.onnx](https://huggingface.co/TelegramMessenger/TinyASR/resolve/688bb321efd4609a4ff1378647faba0a6ce4e48e/models/silero_vad.onnx.gz) | `F6F4407B41E05E277E7F5CFD9B9AE957B1DFE763C6076A934734C0B448E09B31` |
