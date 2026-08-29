$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$css = Get-Content -LiteralPath (Join-Path $root 'Resources\preview.css') -Raw
$main = Get-Content -LiteralPath (Join-Path $root 'MainForm.cs') -Raw

function Require-Text {
    param([string]$Text, [string]$Pattern, [string]$Message)
    if ($Text -notmatch $Pattern) { throw $Message }
}

Require-Text $css 'html\s*\{[^}]*overflow-x:\s*hidden' 'The preview viewport must not expose a page-wide horizontal scrollbar.'
Require-Text $css '\.page\s*\{[^}]*width:\s*100%' 'The reading page must follow the available viewport width.'
Require-Text $css '\.md-edit-unit\s*\{[^}]*overflow-wrap:\s*anywhere' 'Long Markdown lines must wrap inside the reading area.'
Require-Text $css '\.table-wrap\s*\{[^}]*overflow-x:\s*hidden' 'Tables must reflow instead of requiring horizontal panning.'
Require-Text $css 'table\s*\{[^}]*table-layout:\s*fixed' 'Tables must fit the reading width.'
Require-Text $css '\.md-mode-interactive\s+table\s*\{[^}]*min-width:\s*0' 'Interactive tables must not force intrinsic content width.'
Require-Text $main 'ConfigureInitialWindowBounds\(\)' 'The main window must size itself from the current screen work area.'
Require-Text $main 'Screen\.FromPoint\(Cursor\.Position\)\.WorkingArea' 'Initial sizing must use the active screen work area.'

Write-Host 'Responsive preview contract passed.'
