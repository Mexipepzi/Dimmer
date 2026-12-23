# Packt die Store-Fassung als MSIX. Vorher: dotnet build src -c Release -p:Store=true -o build-store
# Name und Herausgeber kommen aus identity.json und müssen genau die aus dem Partner Center sein (Produktidentität).
# Das Paket ist nicht unterschrieben, das macht Microsoft beim Einreichen. Braucht das Windows SDK.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out, [string]$Publisher)
$ErrorActionPreference = 'Stop'
$id = Get-Content "$PSScriptRoot\identity.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if ($Publisher) { $id.publisher = $Publisher }      # für Tests: Herausgeber des Testzertifikats
$version = (Get-Item $Exe).VersionInfo.FileVersion
if ($version -notmatch '^[1-9]\d*\.\d+\.\d+\.0$') { throw "Version $version : der Store verlangt eine 0 am Ende" }

$bin = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $bin) { throw 'Windows SDK fehlt (makeappx.exe)' }
$bin = $bin.DirectoryName

$work = Join-Path ([IO.Path]::GetTempPath()) ('ScreenMoon-Store-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Force "$work\paket", $Out)
try {
    Copy-Item $Exe "$work\paket\ScreenMoon.exe"
    Copy-Item "$PSScriptRoot\Assets" "$work\paket\Assets" -Recurse
    Copy-Item "$PSScriptRoot\..\..\LICENSE" "$work\paket\LICENSE.txt"
    $xml = Get-Content "$PSScriptRoot\AppxManifest.xml" -Raw -Encoding UTF8
    $values = @{ Name = $id.name; Publisher = $id.publisher; PublisherDisplayName = $id.publisherDisplayName; Version = $version }
    foreach ($k in $values.Keys) { $xml = $xml.Replace("{$k}", [Security.SecurityElement]::Escape($values[$k])) }
    [IO.File]::WriteAllText("$work\paket\AppxManifest.xml", $xml)

    # Verzeichnis der Bilder in allen Größen
    & "$bin\makepri.exe" createconfig /cf "$work\pri.xml" /dq en-US /pv 10.0.0 /o | Out-Null
    if ($LASTEXITCODE) { throw 'makepri createconfig' }
    # sonst legt makepri die Größen in eigene Dateien für Teilpakete, die es hier nicht gibt
    $c = [xml](Get-Content "$work\pri.xml" -Raw); $p = $c.resources.packaging; if ($p) { [void]$c.resources.RemoveChild($p) }; $c.Save("$work\pri.xml")
    & "$bin\makepri.exe" new /pr "$work\paket" /cf "$work\pri.xml" /mn "$work\paket\AppxManifest.xml" /of "$work\paket\resources.pri" /o | Out-Null
    if ($LASTEXITCODE) { throw 'makepri new' }

    $msix = Join-Path (Resolve-Path $Out) "ScreenMoon-Store-$($version -replace '\.0$').msix"
    & "$bin\makeappx.exe" pack /d "$work\paket" /p $msix /o | Out-Host
    if ($LASTEXITCODE) { throw 'makeappx' }
    $msix
}
finally { Remove-Item $work -Recurse -Force }
