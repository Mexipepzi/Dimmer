# Packt aus der fertigen ScreenMoon.exe die beiden Dateien für das Release: ScreenMoon-Setup.exe und ScreenMoon-Setup.zip.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$box = Join-Path ([IO.Path]::GetTempPath()) ('ScreenMoon-Pack-' + [guid]::NewGuid().ToString('N'))
$folder = Join-Path $box 'ScreenMoon'
[void](New-Item -ItemType Directory -Force -Path $Out, (Join-Path $folder 'Dateien'))
Copy-Item -LiteralPath $Exe -Destination (Join-Path $Out 'ScreenMoon-Setup.exe') -Force
Copy-Item -LiteralPath $Exe -Destination (Join-Path $folder 'ScreenMoon-Setup.exe')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LIESMICH - README.txt') -Destination $folder
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $folder 'LICENSE.txt')
Copy-Item -Path (Join-Path $PSScriptRoot 'Umstieg\*.ps1') -Destination (Join-Path $folder 'Dateien')
Compress-Archive -Path $folder -DestinationPath (Join-Path $Out 'ScreenMoon-Setup.zip') -Force
Remove-Item -LiteralPath $box -Recurse -Force
Get-ChildItem -LiteralPath $Out | Get-FileHash -Algorithm SHA256 | ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf) }
