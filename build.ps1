# SPDX-License-Identifier: AGPL-3.0-only
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BepInEx,
    [string]$TestVrm,
    [switch]$Package,
    [string]$Artifacts = (Join-Path $PSScriptRoot "artifacts")
)
$ErrorActionPreference = "Stop"
$BepInEx = (Resolve-Path -LiteralPath $BepInEx).Path
if (-not (Test-Path -LiteralPath (Join-Path $BepInEx "interop/Assembly-CSharp.dll"))) {
    throw "Use the game's BepInEx directory after interop generation."
}
$Artifacts = [IO.Path]::GetFullPath($Artifacts)
$flags = @("-c", "Release", "--artifacts-path", $Artifacts, "-p:UseSharedCompilation=false")
dotnet build (Join-Path $PSScriptRoot "src/ShiftAtMidnight.AvatarMod.csproj") @flags "-p:BepRoot=$BepInEx"
if ($LASTEXITCODE) { throw "Player build failed" }
dotnet build (Join-Path $PSScriptRoot "tests/CoreTests.csproj") @flags
if ($LASTEXITCODE) { throw "Test build failed" }
$arguments = @()
if ($TestVrm) { $arguments += (Resolve-Path -LiteralPath $TestVrm).Path }
dotnet (Join-Path $Artifacts "bin/CoreTests/release/CoreTests.dll") @arguments
if ($LASTEXITCODE) { throw "Test failed" }
$dll = Join-Path $Artifacts "bin/ShiftAtMidnight.AvatarMod/release/ShiftAtMidnight.AvatarMod.dll"
Write-Output $dll
if (!$Package) { return }

# Build each zip from an allowlist. No game libraries, local models or preferences.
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

$props = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot "Directory.Build.props") -Raw)
$version = $props.Project.PropertyGroup.Version
$name = "ShiftAtMidnight-AvatarMod"
$out = Join-Path $Artifacts "packages"
$null = [IO.Directory]::CreateDirectory($out)
$plugin = "BepInEx/plugins/$name"
$player = [ordered]@{
    "$plugin/ShiftAtMidnight.AvatarMod.dll" = $dll
    "$plugin/Models/" = $null
    "$plugin/LICENSE" = Join-Path $PSScriptRoot "LICENSE"
    "README.txt" = Join-Path $PSScriptRoot "docs/Play.txt"
}
$source = [ordered]@{}
foreach ($file in @(".editorconfig", ".gitattributes", ".gitignore", "build.ps1", "Directory.Build.props",
                    "LICENSE", "README.md", "README.zh-CN.md", "docs/Play.txt", "docs/Models.md",
                    "src/ShiftAtMidnight.AvatarMod.csproj", "tests/CoreTests.csproj")) {
    $source[$file] = Join-Path $PSScriptRoot $file
}
foreach ($dir in @("src", "src/Models", "src/Networking", "src/Rendering", "src/UI", "src/Vrm", "tests")) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $dir) -File -Filter "*.cs" | Sort-Object Name) {
        $source["$dir/$($file.Name)"] = $file.FullName
    }
}
Write-ModArchive (Join-Path $out "$name-$version-win-x64.zip") $player
Write-ModArchive (Join-Path $out "$name-$version-source.zip") $source
