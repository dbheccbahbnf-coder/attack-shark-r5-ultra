# Сборка PRO 5.7.3 и мастера 1.14

Скрипт [src/build.ps1](src/build.ps1) компилирует три приложения Windows x64. Для сборки не требуется подключать мышь. Скрипт не запускает приложения, не обращается к устройству и не скачивает зависимости. Для сборки одной PRO достаточно разделов ниже о Windows и WebView2. Чтобы собрать мастер 1.14, дополнительно подготовьте [HS2 Fade](firmware/README.md) и исходное приложение 840.

## Что понадобится

- Windows x64, PowerShell 7, .NET SDK с компилятором Roslyn и .NET Framework 4.8 Developer Pack.
- Распакованный пакет NuGet `Microsoft.Web.WebView2` версии `1.0.4402.50`. Подойдёт папка этой версии в локальном кэше NuGet или отдельная папка с файлом `Microsoft.Web.WebView2.nuspec`, каталогами `lib`, `runtimes` и файлами `LICENSE.txt`, `NOTICE.txt`.
- Для запуска PRO и счётчика на целевом компьютере нужны .NET Framework 4.8 и Microsoft Edge WebView2 Runtime.

## Сборка PRO без сети

Откройте PowerShell 7 в корне проекта. Если пакет уже есть в кэше NuGet, выполните одну команду.

```powershell
pwsh -NoProfile -File .\src\build.ps1
```

Для отдельной папки с распакованным пакетом укажите её через `-Nuget`. В примере папка с зависимостью находится рядом с проектом.

```powershell
pwsh -NoProfile -File .\src\build.ps1 -Nuget ..\deps\webview -Destination .\build
```

По умолчанию результат попадает в `build` рядом с `src`. Используйте пустой каталог вывода. Переносите его целиком, вместе с тремя библиотеками WebView2 и папкой `Licenses`.

| Файл | Назначение |
|---|---|
| `R5 Ultra Pro.exe` | Настройка мыши и приёмника |
| `R5 Meter.exe` | Счётчик повторов при закрытой PRO |
| `R5 Backup.exe` | Чтение и сохранение резервной копии без записи в мышь |

### Контрольная сборка

С .NET SDK 11.0.101 при сохранении исходных окончаний строк получены следующие контрольные суммы. При смене компилятора или изменении встроенного интерфейса они могут измениться.

| Файл | SHA-256 |
|---|---|
| `R5 Ultra Pro.exe` | `5AE61E05E3A1FBFFBB42738F91BBC53AEB55F68237649735B4A2CBE107F853FE` |
| `R5 Meter.exe` | `243707A1C00C5606196B9D876AFBC1FFEF595B380687EC470BDD050AE1A06B3C` |
| `R5 Backup.exe` | `51C0AEA33F2E1098D021A4881FEC4561C1C9DA43A3E9FA3F6D44A00361400D46` |

```powershell
Get-ChildItem .\build -File -Filter *.exe | Get-FileHash -Algorithm SHA256
```

## Сборка мастера Windows 1.14

1. Соберите PRO в `build`. Оставьте библиотеки и папку `Licenses` рядом с EXE.
2. Выполните [сборку и проверку HS2 Fade](firmware/README.md). Понадобятся два файла из `firmware/dist` — `R5-840-OEM.bin` и `R5-840-HS2-Fade.bin`.
3. Вернитесь в корень проекта. В PowerShell 7 укажите путь к тому же исходному HEX, который использовали на предыдущем шаге. Для результата выберите отдельный каталог.

```powershell
$oem = 'D:\R5\original-mouse.hex'
.\setup\build.ps1 -Pro .\build -Images .\firmware\dist -Destination .\release -Original $oem
```

Параметр `-Original` включает дополнительную проверку исходного HEX. Если его пропустить, для сборки по-прежнему нужны оба BIN. При стандартных путях и без дополнительной проверки достаточно команды `.\setup\build.ps1`.

[Скрипт мастера](setup/build.ps1) сверяет SHA-256 обоих BIN, вычисляет 319 отличий и запускает локальные тесты `R5CheckTests` и `SetupTests`. Для тестов физическая мышь не нужна. В EXE входят PRO с утилитами, инструкции, демонстрация и таблица изменений `fade.delta`. Полный заводской код и готовый образ HS2 Fade в установщик не входят.

При успешной сборке в `release` появятся `R5-Ultra-PRO-5.7.3-Setup-1.14.exe` и `SHA256SUMS.txt`. Папка `release/build` содержит промежуточные файлы и тестовые программы. Сверить локальный EXE с его контрольной суммой можно так.

```powershell
$exe = '.\release\R5-Ultra-PRO-5.7.3-Setup-1.14.exe'
$expected = (Get-Content -LiteralPath .\release\SHA256SUMS.txt -TotalCount 1).Split(' ')[0]
(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -eq $expected
```

Ожидаемый результат — `True`. [Как мастер получает исходный HEX при подготовке записи](docs/SETUP.md) · [Исходники мастера](setup/README.md)

## Ресурсы и условия использования

Шрифт Unbounded © 2022 The Unbounded Project Authors распространяется по [SIL Open Font License 1.1](src/OFL.txt). Условия Microsoft WebView2 копируются из пакета в `Licenses` при сборке.

Изображение и значок мыши (`ui/mouse.png`, `mouse.ico`) взяты из предоставленного для личного использования дистрибутива DriverCore 2.0.7.9. Изображение приёмника (`ui/receiver51.png`) предоставил владелец устройства. Права на изображения и товарные знаки остаются у их правообладателей. Перед публичным распространением проверьте разрешения на эти ресурсы или замените их своими.
