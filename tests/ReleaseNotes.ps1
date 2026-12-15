# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
$extract = Join-Path $PSScriptRoot '../Get-ReleaseNotes.ps1'
$path = [IO.Path]::GetTempFileName()
function Assert-Rejected([string]$Text, [string]$Reason) {
    [IO.File]::WriteAllText($path, $Text)
    try { & $extract -Version '1.2.3' -Path $path }
    catch {
        if ($_.Exception.Message.Contains($Reason)) { return }
        throw
    }
    throw "Expected failure: $Reason"
}
try {
    $expected = @'
### Added

- **VRM** support
  - [Details](https://example.org/)

~~~md
## [1.2.3]
~~~

### Fixed

- Preserve `inline code` and 中文.
'@
    $expected = $expected.Replace("`r`n", "`n")
    $sample = @"
## [Unreleased]
- Future
## [1.2.3-preview.1] - 2026-01-02
- Preview
## [1.2.3] - 2026-01-01

$expected

## [1.2.2] - 2025-12-31
- Earlier

[Unreleased]: https://example.org/compare
[1.2.2]: https://example.org/first
"@
    foreach ($eol in @("`n", "`r`n")) {
        [IO.File]::WriteAllText($path, ($sample -replace '\r?\n', $eol))
        foreach ($case in @{ '1.2.3' = $expected; '1.2.3-preview.1' = '- Preview'; '1.2.2' = '- Earlier' }.GetEnumerator()) {
            if ((& $extract -Version $case.Key -Path $path) -cne $case.Value) {
                throw "Incorrect notes for $($case.Key)"
            }
        }
    }
    Assert-Rejected "## [Unreleased]`n- Future`n## [1.2.30]`n- Other" 'found 0'
    Assert-Rejected "$sample`n## [1.2.3] - 2026-01-02`n- Duplicate" 'found 2'
    Assert-Rejected "## [1.2.3]`n  `n## [1.2.2]`n- Earlier" 'Empty release notes'
    Assert-Rejected "## [1.2.3]`n### Fixed`n[1.2.3]: https://example.org/" 'Empty release notes'
    Write-Output 'Release note tests passed.'
} finally { Remove-Item -LiteralPath $path }
