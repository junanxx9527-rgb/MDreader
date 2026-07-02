param(
    [string]$Output,
    [switch]$SmokeTest
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Get-CscPath {
    $candidates = @(
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
        (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    throw 'Could not find .NET Framework csc.exe.'
}

$csc = Get-CscPath
if ([string]::IsNullOrWhiteSpace($Output)) {
    $running = Get-Process MDreader -ErrorAction SilentlyContinue
    $Output = if ($running) { Join-Path $Root 'MDreader.updated.exe' } else { Join-Path $Root 'MDreader.exe' }
}

$references = @(
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    (Join-Path $Root 'Microsoft.Web.WebView2.Core.dll'),
    (Join-Path $Root 'Microsoft.Web.WebView2.WinForms.dll')
)

$sources = @(
    (Join-Path $Root 'Program.cs'),
    (Join-Path $Root 'MainForm.cs'),
    (Join-Path $Root 'Markdown.cs'),
    (Join-Path $Root 'TableEditorForm.cs')
)

$args = @('/nologo', '/target:winexe', ('/out:' + $Output), ('/win32manifest:' + (Join-Path $Root 'MDreader.manifest')))
foreach ($ref in $references) { $args += ('/reference:' + $ref) }
$args += $sources

& $csc @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host ('Built ' + $Output)

if ($SmokeTest) {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) 'MDreader-MarkdownSmokeTest.exe'
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'Markdown.cs'), (Join-Path $Root 'tests\MarkdownSmokeTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}