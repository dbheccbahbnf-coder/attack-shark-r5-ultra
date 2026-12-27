#requires -Version 7.0
param(
    [string]$Original = '',
    [string]$Pro = (Join-Path $PSScriptRoot '..\build'),
    [string]$Images = (Join-Path $PSScriptRoot '..\firmware\dist'),
    [string]$Destination = (Join-Path $PSScriptRoot '..\release')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitOperatingSystem) { throw 'Windows x64 required' }
$project = (Resolve-Path "$PSScriptRoot\..").Path
$Pro = (Resolve-Path -LiteralPath $Pro).Path
$Images = (Resolve-Path -LiteralPath $Images).Path
$target = (New-Item -ItemType Directory -Force -Path $Destination).FullName
$work = (New-Item -ItemType Directory -Force -Path "$target\build").FullName
$ref = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$sdk = (& dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { throw '.NET SDK required' }
$compiler = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
$refs = @('mscorlib','System','System.Drawing','System.Windows.Forms','System.Core','System.Xml','System.Security','System.Web.Extensions',
          'System.Runtime.Serialization','System.IO.Compression','System.Net.Http') | ForEach-Object { "/r:$ref\$_.dll" }
function Get-R5Hash([string]$File) { (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash.ToLowerInvariant() }
if ((Get-R5Hash "$Images\R5-840-HS2-Fade.bin") -ne '51f346d3581a0b7f719388e148c2a327f3d5f11068dd8071fcd594eec211f381' -or
    (Get-R5Hash "$Images\R5-840-OEM.bin") -ne '26f4499f5bb7b3de77539be59f5a5cc900bc5f93df7ada1894066de1ea617540') {
    throw 'Only the reference HS2 Fade and OEM 840 binaries are supported.'
}
# Only the sorted differences are distributed in the wizard. Tests use the
# full base from the local build and also verify the original HEX when supplied.
$stock=[IO.File]::ReadAllBytes("$Images\R5-840-OEM.bin")
$fade=[IO.File]::ReadAllBytes("$Images\R5-840-HS2-Fade.bin")
$bytes=[Collections.Generic.List[byte]]::new()
for ($i=0; $i -lt $stock.Length; ++$i) {
    if($stock[$i] -ne $fade[$i]){
        $bytes.AddRange([BitConverter]::GetBytes([int]$i))
        $bytes.Add($fade[$i])
    }
}
if ($bytes.Count -ne 1595) {throw 'Expected 319 changed bytes'}
[IO.File]::WriteAllBytes("$work\fade.delta",$bytes.ToArray())
$deltaHash=Get-R5Hash "$work\fade.delta"
$files = @('R5 Ultra Pro.exe','R5 Meter.exe','R5 Backup.exe','Microsoft.Web.WebView2.Core.dll',
           'Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','Licenses/LICENSE.txt','Licenses/NOTICE.txt',
           'Licenses/OFL.txt','docs/PRO.md','docs/SETUP.md','demo/hs2.html')
$zipPath = "$work\pro.zip"
$output = [IO.File]::Open($zipPath,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None)
try {
    $z = [IO.Compression.ZipArchive]::new($output,[IO.Compression.ZipArchiveMode]::Create,$true)
    try {
        foreach ($name in $files) {
            $source = if ($name -match '^(docs|demo)/') { "$project\$name" } else { "$Pro\$name" }
            $data = [IO.File]::ReadAllBytes($source)
            $e = $z.CreateEntry($name,[IO.Compression.CompressionLevel]::Optimal)
            $e.LastWriteTime = [DateTimeOffset]::new(2026,1,1,0,0,0,[TimeSpan]::Zero)
            $stream = $e.Open()
            try { $stream.Write($data,0,$data.Length) } finally { $stream.Dispose() }
        }
    } finally { $z.Dispose() }
} finally { $output.Dispose() }
$hash=Get-R5Hash $zipPath
[IO.File]::WriteAllText("$work\Payload.cs",('internal static class Payload {internal const string ZipHash="'+$hash+'"; internal const string DeltaHash="'+$deltaHash+'";}'))
$options = @('/noconfig','/nostdlib+','/optimize+','/nologo','/deterministic+','/warnaserror+','/platform:x64','/codepage:65001',
    "/win32icon:$project\src\mouse.ico", "/resource:$zipPath,pro.zip","/resource:$work\fade.delta,fade.delta",
    "/resource:$PSScriptRoot\Dorsal-LICENSE.txt,dorsal-license.txt",
    "$work\Payload.cs","$PSScriptRoot\Wizard.cs","$PSScriptRoot\FirmwareSource.cs","$PSScriptRoot\MouseUpdate.cs","$PSScriptRoot\R5Check.cs","$PSScriptRoot\Install.cs",
    "$project\src\MouseHardware.cs","$project\src\FullArchive.cs","$project\src\MacroMemory.cs","$project\src\MacroCodec.cs") + $refs
function Invoke-R5Build([string[]]$More) {
    & dotnet $compiler @options @More
    if ($LASTEXITCODE) {throw 'Compilation failed'}
}
foreach ($suite in 'R5CheckTests','TrackModeTests','SharedSpeedTests','SetupTests') {
    Invoke-R5Build (@('/target:exe',"/out:$work\$suite.exe","/main:$suite","$project\src\SideSpeed.cs") + @(Get-ChildItem "$PSScriptRoot\tests\*.cs" -File | ForEach-Object FullName))
    & "$work\$suite.exe" "$Images\R5-840-OEM.bin" "$Images\R5-840-HS2-Fade.bin" $Original
    if ($LASTEXITCODE) {throw "Offline test failed: $suite"}
}
$file = 'R5-Ultra-PRO-5.7.3-Setup-1.14.exe'
Invoke-R5Build @('/target:winexe',"/out:$work\$file",'/main:Wizard')
Copy-Item -LiteralPath "$work\$file" -Destination "$target\$file" -Force
$line=(Get-R5Hash "$target\$file")+'  '+$file
[IO.File]::WriteAllLines("$target\SHA256SUMS.txt", [string[]]@($line), [Text.Encoding]::ASCII)
Write-Output $line
