# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Artifacts)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$dll = 'ShiftAtMidnight.VRMAvatarMod.dll'
$binary = "$Artifacts/bin/ShiftAtMidnight.VRMAvatarMod/release/$dll"
if ((Get-Item -LiteralPath $binary).VersionInfo.ProductVersion -cne $version) { throw 'Unexpected DLL version.' }
$folder = "$Artifacts/packages"
function Test-ModZip([string]$Name, [hashtable]$Files) {
    $path = Join-Path $folder $Name
    $hash = (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()
    if ((Get-Content -LiteralPath "$path.sha256" -Raw).TrimEnd() -cne "$hash  $Name") { throw "Checksum mismatch for $Name" }
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        if ($zip.Entries.Count -ne $Files.Count) { throw "Unexpected file count in $Name" }
        foreach ($key in $Files.Keys) {
            $entry = $zip.GetEntry($key)
            if (!$entry) { throw "Missing $key in $Name" }
            if ($key.EndsWith('/')) {
                if ($entry.Length) { throw 'Expected an empty directory.' }
                continue
            }
            $stream = $entry.Open()
            try {
                if ($key -ceq 'manifest.json') {
                    $reader = [IO.StreamReader]::new($stream)
                    try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json }
                    finally { $reader.Dispose() }
                    if ($manifest.name -cne 'VRMAvatarMod' -or $manifest.version_number -cne $version -or
                        $manifest.version_number -notmatch '^\d+\.\d+\.\d+$' -or
                        $manifest.website_url -cne 'https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod' -or
                        !$manifest.description -or $manifest.description.Length -gt 250 -or
                        $manifest.dependencies -isnot [array] -or $manifest.dependencies.Count -ne 2 -or
                        $manifest.dependencies[0] -cne 'BepInEx-BepInExPack_IL2CPP-6.0.788' -or
                        $manifest.dependencies[1] -cne 'Ice_Box_Studio_SAM-ShiftAtMidnightLocalizationAPI-1.0.0') { throw 'Invalid manifest.' }
                } elseif ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $Files[$key]).Hash) {
                    throw "Mismatched $key in $Name"
                }
            } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    Write-Output "PASS $Name $hash"
}

$plugin = 'BepInEx/plugins/ShiftAtMidnight-VRMAvatarMod'
Test-ModZip "ShiftAtMidnight-VRMAvatarMod-$version-win-x64.zip" @{
    "$plugin/VRMAvatarMod.Localization.json" = "$root/src/VRMAvatarMod.Localization.json"
    "$plugin/$dll" = $binary
    "$plugin/LICENSE" = "$root/LICENSE"
    'ShiftAtMidnight-VRMAvatarMod/Models/' = $null
    'README.txt' = "$root/docs/Play.txt"
}
if (!$version.Contains('-')) {
    $png = [IO.File]::ReadAllBytes("$root/thunderstore/icon.png")
    if ([Convert]::ToHexString($png[0..23]) -cne '89504E470D0A1A0A0000000D494844520000010000000100') {
        throw 'Expected a 256x256 PNG icon.'
    }
    Test-ModZip "CQMHV-VRMAvatarMod-$version.zip" @{
        'manifest.json' = $null
        'icon.png' = "$root/thunderstore/icon.png"
        'README.md' = "$root/thunderstore/README.md"
        'CHANGELOG.md' = "$root/CHANGELOG.md"
        "$plugin/LICENSE" = "$root/LICENSE"
        "$plugin/VRMAvatarMod.Localization.json" = "$root/src/VRMAvatarMod.Localization.json"
        "$plugin/$dll" = $binary
        'ShiftAtMidnight-VRMAvatarMod/Models/' = $null
    }
}
