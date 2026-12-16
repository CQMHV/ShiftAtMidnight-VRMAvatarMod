# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Dll,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw 'Invalid package version.' }
$null = [IO.Directory]::CreateDirectory($OutputDirectory)
function Write-ModArchive([string]$Path, [System.Collections.IDictionary]$Entries) {
    $buffer = [IO.MemoryStream]::new()
    try {
        $zip = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($entry in $Entries.GetEnumerator()) {
                if ($null -eq $entry.Value) {
                    $null = $zip.CreateEntry($entry.Key)
                } elseif ($entry.Value -is [byte[]]) {
                    $stream = $zip.CreateEntry($entry.Key).Open()
                    try { $stream.Write($entry.Value, 0, $entry.Value.Length) }
                    finally { $stream.Dispose() }
                } else {
                    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key)
                }
            }
        } finally { $zip.Dispose() }
        [IO.File]::WriteAllBytes($Path, $buffer.ToArray())
    } finally { $buffer.Dispose() }
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$Path.sha256" -Encoding ascii -Value "$hash  $([IO.Path]::GetFileName($Path))"
    return $Path
}

$name = 'ShiftAtMidnight-VRMAvatarMod'
$plugin = "BepInEx/plugins/$name"
$license = Join-Path $PSScriptRoot 'LICENSE'
$packages = [ordered]@{}
$install = [ordered]@{
    "$plugin/ShiftAtMidnight.VRMAvatarMod.dll" = $Dll
    "$plugin/VRMAvatarMod.Localization.json" = Join-Path $PSScriptRoot 'src/VRMAvatarMod.Localization.json'
    "$plugin/LICENSE" = $license
    "$name/Models/" = $null
}
$packages.GitHub = Write-ModArchive (Join-Path $OutputDirectory "$name-$Version-win-x64.zip") ($install + [ordered]@{
    'README.txt' = Join-Path $PSScriptRoot 'docs/Play.txt'
})

# Thunderstore accepts only three-part release versions.
if (!$Version.Contains('-')) {
    $manifest = [ordered]@{
        name = 'VRMAvatarMod'
        version_number = $Version
        website_url = 'https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod'
        description = 'Use VRM 1.0 models for players, pets, rats and cockroaches. Includes multiplayer ID sharing, third-person views, blinking, voice lip sync and SpringBone motion.'
        dependencies = @('BepInEx-BepInExPack_IL2CPP-6.0.788', 'Ice_Box_Studio_SAM-ShiftAtMidnightLocalizationAPI-1.0.0')
    } | ConvertTo-Json
    $packages.Thunderstore = Write-ModArchive (Join-Path $OutputDirectory "CQMHV-VRMAvatarMod-$Version.zip") ($install + [ordered]@{
        'manifest.json' = [Text.Encoding]::UTF8.GetBytes($manifest)
        'icon.png' = Join-Path $PSScriptRoot 'thunderstore/icon.png'
        'README.md' = Join-Path $PSScriptRoot 'thunderstore/README.md'
        'CHANGELOG.md' = Join-Path $PSScriptRoot 'CHANGELOG.md'
    })
}
return $packages
