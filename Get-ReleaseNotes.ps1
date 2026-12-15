# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Path = (Join-Path $PSScriptRoot 'CHANGELOG.md')
)
$ErrorActionPreference = 'Stop'
$count = 0
$selected = $false
$fence = $null
$body = [Collections.Generic.List[string]]::new()
foreach ($line in [IO.File]::ReadLines((Resolve-Path -LiteralPath $Path).Path)) {
    if ($fence) {
        if ($line -match $fence) { $fence = $null }
    } elseif ($line -match '^ {0,3}(`{3,}|~{3,})') {
        $marker = $Matches[1]
        $fence = '^ {0,3}' + $marker[0] + '{' + $marker.Length + ',}\s*$'
    } elseif ($line -match '^ {0,3}##(?:\s|$)') {
        $selected = $line -match '^ {0,3}##\s+\[([^\]]+)\](?:\s|$)' -and $Matches[1] -ceq $Version
        if ($selected) { $count++ }
        continue
    } elseif ($line -match '^\[(?:Unreleased|\d+\.\d+\.\d+[^\]]*)\]:\s*\S') {
        # Keep the changelog's version links out of the oldest release.
        $selected = $false
    }
    if ($selected) { $body.Add($line) }
}
if ($count -ne 1) { throw "Expected one [$Version] section in CHANGELOG.md, found $count." }
if (!($body -notmatch '^\s*(?:#{1,6}\s+.*)?$')) { throw "Empty release notes for [$Version] in CHANGELOG.md." }
($body -join "`n").Trim([char[]]"`n")
