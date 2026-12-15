# SPDX-License-Identifier: AGPL-3.0-only
#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $files = git ls-files
    if ($LASTEXITCODE -or !$files) { throw 'Cannot enumerate tracked files.' }
    $allowed = '^(LICENSE|\.editorconfig|\.gitattributes|\.gitignore|Directory\.Build\.props|(?:src|tests)/packages\.lock\.json|.+\.(?:cs|csproj|md|txt|ps1|yml))$'
    $private = '(?i)(?:[a-z]:[\\/]+Users[\\/]|/(?:home|Users)/[^/\s]+/|gh[pousr]_[a-z0-9]{30,}|github_pat_[a-z0-9_]{40,}|-----BEGIN (?:OPENSSH |RSA |EC )?PRIVATE KEY-----)'
    foreach ($file in $files) {
        if ($file -ceq 'thunderstore/icon.png') {
            $icon = Get-Item -LiteralPath $file -Force
            if ($icon.LinkType -or (Get-FileHash -LiteralPath $file).Hash -ne '28D2BA54240BD6F73AF384B1C417D079FE1C0C8B35C996070D20987177BE4987') {
                throw 'Review the Thunderstore icon before updating its SHA-256.'
            }
            continue
        }
        if ($file -notmatch $allowed -or $file -match '(^|/)(BepInEx|ShiftAtMidnight_Data|interop|artifacts|bin|obj)/' -or
            (Get-Item -Force -LiteralPath $file).LinkType) {
            throw "Unexpected tracked file: $file"
        }
        $content = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
        if ($content.Contains([char]0) -or $content -match $private) {
            throw "Possible binary, private path or credential in $file"
        }
        if ($file -like '*.ps1') {
            $errors = $null
            $null = [System.Management.Automation.Language.Parser]::ParseInput($content, [ref]$null, [ref]$errors)
            if ($errors.Count) { throw "PowerShell syntax error in $file at line $($errors[0].Extent.StartLineNumber)" }
        }
    }
    Write-Output "Checked $($files.Count) tracked files."
} finally { Pop-Location }
