# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$BepInEx = $env:SATM_BEPINEX,
    [string]$TestVrm,
    [switch]$Package,
    [switch]$Draft,
    [string]$Artifacts = (Join-Path $PSScriptRoot "artifacts")
)
$ErrorActionPreference = "Stop"
$props = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot "Directory.Build.props") -Raw)
$version = $props.Project.PropertyGroup.Version
if ($Draft) {
    $notes = & "$PSScriptRoot/Get-ReleaseNotes.ps1" -Version $version
    $Package = $true
    & "$PSScriptRoot/check.ps1"
    $commit = git -C $PSScriptRoot rev-parse HEAD
    if ($LASTEXITCODE) { throw 'Cannot identify HEAD.' }
    Push-Location $PSScriptRoot
    try { $repo = gh repo view --json nameWithOwner --jq .nameWithOwner }
    finally { Pop-Location }
    if ($LASTEXITCODE -or !$repo) { throw 'Run from the repository with gh authenticated.' }
    $main = gh api "repos/$repo/commits/main" --jq .sha
    if ($LASTEXITCODE -or $commit -ne $main) { throw 'Draft requires HEAD to match GitHub main.' }
    $changes = git -C $PSScriptRoot status --porcelain
    if ($LASTEXITCODE -or $changes) { throw 'Draft requires a clean checkout.' }
}

function Find-GameBindings {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (!$steam) { throw 'Steam not found. Specify -BepInEx or SATM_BEPINEX.' }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps/libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf) {
        foreach ($line in Get-Content -LiteralPath $vdf) {
            if ($line -match '^\s*"path"\s+"([^"]+)"') { $libraries += $Matches[1].Replace('\\','\') }
        }
    }
    $found = foreach ($library in $libraries) {
        $common = Join-Path $library 'steamapps/common'
        foreach ($game in Get-ChildItem -LiteralPath $common -Directory -ErrorAction SilentlyContinue) {
            $root = Join-Path $game.FullName 'BepInEx'
            if ((Test-Path -LiteralPath (Join-Path $game.FullName 'ShiftAtMidnight.exe')) -and
                (Test-Path -LiteralPath (Join-Path $root 'interop/Assembly-CSharp.dll')) -and
                (Test-Path -LiteralPath (Join-Path $root 'core/BepInEx.Unity.IL2CPP.dll'))) { $root }
        }
    }
    $unique = @($found | Sort-Object -Unique)
    if ($unique.Count -ne 1) { throw "Found $($unique.Count) installations. Specify -BepInEx or SATM_BEPINEX." }
    return $unique[0]
}
if (!$BepInEx) { $BepInEx = Find-GameBindings }
$BepInEx = (Resolve-Path -LiteralPath $BepInEx).Path
if (-not (Test-Path -LiteralPath (Join-Path $BepInEx "interop/Assembly-CSharp.dll"))) {
    throw "Use the game's BepInEx directory after interop generation."
}
$Artifacts = [IO.Path]::GetFullPath($Artifacts)
$flags = @("-c", "Release", "--artifacts-path", $Artifacts, "-p:UseSharedCompilation=false")
dotnet build (Join-Path $PSScriptRoot "src/ShiftAtMidnight.VRMAvatarMod.csproj") @flags "-p:BepRoot=$BepInEx"
if ($LASTEXITCODE) { throw "Player build failed" }
dotnet build (Join-Path $PSScriptRoot "tests/CoreTests.csproj") @flags
if ($LASTEXITCODE) { throw "Test build failed" }
$arguments = @()
if ($TestVrm) { $arguments += (Resolve-Path -LiteralPath $TestVrm).Path }
dotnet (Join-Path $Artifacts "bin/CoreTests/release/CoreTests.dll") @arguments
if ($LASTEXITCODE) { throw "Test failed" }
$dll = Join-Path $Artifacts "bin/ShiftAtMidnight.VRMAvatarMod/release/ShiftAtMidnight.VRMAvatarMod.dll"
Write-Output $dll
if (!$Package) { return }

# Only these player files go into the archive.
function Write-ModArchive([string]$Path, [System.Collections.IDictionary]$Entries) {
    $buffer = [IO.MemoryStream]::new()
    try {
        $zip = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($entry in $Entries.GetEnumerator()) {
                if ($null -eq $entry.Value) {
                    $null = $zip.CreateEntry($entry.Key)
                } else {
                    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key)
                }
            }
        } finally { $zip.Dispose() }
        [IO.File]::WriteAllBytes($Path, $buffer.ToArray())
    } finally { $buffer.Dispose() }
    Write-Output $Path
}

$name = "ShiftAtMidnight-VRMAvatarMod"
$out = Join-Path $Artifacts "packages"
$null = [IO.Directory]::CreateDirectory($out)
$plugin = "BepInEx/plugins/$name"
$player = [ordered]@{
    "$plugin/ShiftAtMidnight.VRMAvatarMod.dll" = $dll
    "$plugin/Models/" = $null
    "$plugin/LICENSE" = Join-Path $PSScriptRoot "LICENSE"
    "README.txt" = Join-Path $PSScriptRoot "docs/Play.txt"
}
$archive = Join-Path $out "$name-$version-win-x64.zip"
Write-ModArchive $archive $player
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
$checksum = "$archive.sha256"
Set-Content -LiteralPath $checksum -Encoding ascii -Value "$hash  $([IO.Path]::GetFileName($archive))"
Write-Output $checksum
if (!$Draft) { return }

$tag = "v$version"
$tags = gh api "repos/$repo/git/matching-refs/tags/$tag" --jq '.[].ref'
if ($LASTEXITCODE -or $tags -contains "refs/tags/$tag") { throw "Cannot confirm $tag is unused." }
$changes = git -C $PSScriptRoot status --porcelain
if ($LASTEXITCODE -or $changes -or (git -C $PSScriptRoot rev-parse HEAD) -ne $commit) {
    throw 'Checkout changed during the build.'
}
$notesFile = Join-Path $Artifacts "release-notes.md"
Set-Content -LiteralPath $notesFile -Value $notes -Encoding utf8NoBOM -NoNewline
$options = @('--repo', $repo, '--draft', '--target', $commit, '--title', "$name $tag", '--notes-file', $notesFile)
if ($version.Contains('-')) { $options += '--prerelease' }
gh release create $tag $archive $checksum @options
if ($LASTEXITCODE) { throw 'Check GitHub for an incomplete draft before retrying.' }
