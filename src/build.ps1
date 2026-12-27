#requires -Version 7.0
param(
    [string]$Destination = (Join-Path $PSScriptRoot '..\build'),
    [string]$Nuget = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows) { throw 'Для сборки нужна Windows x64.' }

# Компиляция работает без сети. Пакет должен быть уже распакован.
$version = '1.0.4402.50'
if (-not $Nuget) {
    $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
    $Nuget = Join-Path $cache "microsoft.web.webview2\$version"
}
if (-not (Test-Path -LiteralPath $Nuget -PathType Container)) {
    throw "Не найден Microsoft.Web.WebView2 $version. Укажите -Nuget с путём к распакованному пакету."
}
$Nuget = (Resolve-Path -LiteralPath $Nuget).Path
$lib = Join-Path $Nuget 'lib\net462'
$dlls = @(
    "$lib\Microsoft.Web.WebView2.Core.dll"
    "$lib\Microsoft.Web.WebView2.WinForms.dll"
    "$Nuget\runtimes\win-x64\native\WebView2Loader.dll"
)
$licenses = @("$Nuget\LICENSE.txt", "$Nuget\NOTICE.txt", "$PSScriptRoot\OFL.txt")
foreach ($file in ($dlls + $licenses)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Нет файла $file" }
}
$nuspec = [xml](Get-Content -LiteralPath "$Nuget\Microsoft.Web.WebView2.nuspec" -Raw)
if ($nuspec.package.metadata.id -ne 'Microsoft.Web.WebView2' -or $nuspec.package.metadata.version -ne $version) {
    throw "Нужен пакет Microsoft.Web.WebView2 $version."
}

$referenceDir = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (-not (Test-Path -LiteralPath "$referenceDir\mscorlib.dll")) {
    throw 'Установите .NET Framework 4.8 Developer Pack.'
}
$dotnet = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$sdk = (& $dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { throw 'Установите .NET SDK с компилятором Roslyn.' }
$compiler = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Не найден $compiler" }

function Read-R5UiFile([string]$Name) {
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot "ui\$Name"), [Text.Encoding]::UTF8)
}
function Get-R5InlineData([string]$Name, [string]$Type) {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "ui\$Name"))
    'data:' + $Type + ';base64,' + [Convert]::ToBase64String($bytes)
}
function Invoke-R5Compiler([string[]]$Options) {
    & $dotnet $compiler @Options
    if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции ($LASTEXITCODE)." }
}

$target = (New-Item -ItemType Directory -Force -Path $Destination).FullName
$temp = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
$mainHtml = Join-Path $temp 'compiled.html'
$meterHtml = Join-Path $temp 'compiled-meter.html'
Push-Location -LiteralPath $PSScriptRoot
try {
    $styles = 'style','presets','v2','side','calibrate','lab','pulse','macro40','storage40','pro40','receiver','premium','glow','latch','light57'
    $css = ($styles | ForEach-Object { Read-R5UiFile "$_.css" }) -join ''
    $font = Get-R5InlineData 'Unbounded.ttf' 'font/ttf'
    $doc = (Read-R5UiFile 'index.html').Replace('<link rel="stylesheet" href="style.css">', "<style>$css</style>")
    $doc = $doc.Replace('Unbounded.ttf', $font)
    foreach ($js in 'app','controls','macros','storage','side','calibrate','lab','pulse','receiver','glow','latch','motion','monitor') {
        $doc = $doc.Replace(('<script src="' + $js + '.js"></script>'), ('<script>' + (Read-R5UiFile "$js.js") + '</script>'))
    }
    foreach ($png in 'mouse.png','receiver51.png') {
        $doc = $doc.Replace($png, (Get-R5InlineData $png 'image/png'))
    }
    $meter = (Read-R5UiFile 'meter.html').Replace('/* pulse */', (Read-R5UiFile 'pulse.css')).Replace('Unbounded.ttf', $font)
    $meter = $meter.Replace('<script src="pulse.js"></script>', ('<script>' + (Read-R5UiFile 'pulse.js') + '</script>'))
    if (($doc + $meter) -match '<script src=|<link rel="stylesheet"|Unbounded\.ttf|mouse\.png|receiver51\.png') {
        throw 'Остались ссылки на внешние ресурсы интерфейса.'
    }
    [IO.File]::WriteAllText($mainHtml, $doc, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($meterHtml, $meter, [Text.UTF8Encoding]::new($false))

    $refs = @('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions',
        'System.Xml','System.Runtime.Serialization','System.Net.Http','System.Security') | ForEach-Object { "/r:$referenceDir\$_.dll" }
    $common = @('/noconfig','/nostdlib+','/optimize+','/nologo','/deterministic+','/target:winexe','/platform:x64','/codepage:65001','/win32icon:mouse.ico')
    $web = @("/r:$($dlls[0])","/r:$($dlls[1])")
    $main = @('App.cs','Companion.cs','Lamp.cs','LampBridge.cs','HsPreview.cs','HsPreviewBridge.cs','ChargePalette.cs','Receiver.cs','ReceiverBridge.cs',
        'FirmwareCatalog.cs','Diagnostics.cs','PulseInput.cs','Rules.cs','MouseHardware.cs','MacroMemory.cs',
        'MacroCodec.cs','SideSpeed.cs','MacroBridge.cs','FullArchive.cs','ArchiveBridge.cs')
    Invoke-R5Compiler ($common + @("/out:$target\R5 Ultra Pro.exe", "/resource:$mainHtml,r5.html") + $web + $refs + $main)
    Invoke-R5Compiler ($common + $web + $refs + @("/out:$target\R5 Meter.exe", "/resource:$meterHtml,meter.html", 'Meter.cs', 'PulseInput.cs'))
    Invoke-R5Compiler ($common + @("/out:$target\R5 Backup.exe") + $refs + @('QuickBackup.cs','FullArchive.cs','MouseHardware.cs','MacroMemory.cs','MacroCodec.cs'))
    Copy-Item -LiteralPath $dlls -Destination $target -Force
    $licenseDir = (New-Item -ItemType Directory -Force -Path "$target\Licenses").FullName
    Copy-Item -LiteralPath $licenses -Destination $licenseDir -Force
    Write-Output "Сборка готова в $target"
}
finally {
    Pop-Location
    foreach ($html in $mainHtml, $meterHtml) {
        if (Test-Path -LiteralPath $html -PathType Leaf) { Remove-Item -LiteralPath $html -Force }
    }
    [IO.Directory]::Delete($temp, $false)
}
