# Copies the built icon font and its stylesheet from the TrakHound.Icons repository (https://icons.trakhound.com)
# into wwwroot/css/trakhound-icons. The icons are drawn and built there; run this after a release to use it here.
# -IconsRepository defaults to TrakHound.Icons next to this repository's folder (ex. C:\Git\TrakHound\TrakHound.Icons)

param(
    [string]$IconsRepository
)

$ErrorActionPreference = 'Stop'

if (-not $IconsRepository) {
    $repositoryRoot = (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir) | Split-Path -Parent
    $IconsRepository = Join-Path (Split-Path $repositoryRoot -Parent) 'TrakHound.Icons'
}

$source = Join-Path $IconsRepository 'dist\font'
$output = Join-Path $PSScriptRoot '..\wwwroot\css\trakhound-icons'

foreach ($file in 'trakhound-icons.css', 'TrakHoundIcons.woff2') {
    if (-not (Test-Path (Join-Path $source $file))) { throw "$file isn't in $source. Build TrakHound.Icons first (python build/font.py)" }
}

New-Item -ItemType Directory -Force $output | Out-Null
Copy-Item (Join-Path $source 'trakhound-icons.css'), (Join-Path $source 'TrakHoundIcons.woff2') $output -Force

$version = (Get-Content (Join-Path $IconsRepository 'version.txt') -TotalCount 1).Trim()
Write-Host "TrakHound Icons $version copied from $IconsRepository"
