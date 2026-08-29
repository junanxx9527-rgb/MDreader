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
    (Join-Path $Root 'BackupHistoryForm.cs'),
    (Join-Path $Root 'BackupDiffBuilder.cs'),
    (Join-Path $Root 'SavedFileBackupStore.cs'),
    (Join-Path $Root 'MarkdownStyle.cs'),
    (Join-Path $Root 'MarkdownTableMutation.cs'),
    (Join-Path $Root 'WikiLinkResolver.cs'),
    (Join-Path $Root 'FluentControls.cs'),
    (Join-Path $Root 'HtmlSanitizer.cs'),
    (Join-Path $Root 'Markdown.cs'),
    (Join-Path $Root 'TableEditorForm.cs')
)

$scriptResources = @(
    (Join-Path $Root 'Resources\preview.js'),
    (Join-Path $Root 'Resources\copy-code.js')
)

$embeddedResources = @(
    @{ Path = (Join-Path $Root 'Resources\preview.css'); Name = 'MDreader.Resources.preview.css' },
    @{ Path = (Join-Path $Root 'Resources\preview.js'); Name = 'MDreader.Resources.preview.js' },
    @{ Path = (Join-Path $Root 'Resources\copy-code.js'); Name = 'MDreader.Resources.copy-code.js' }
)

$applicationIcon = Join-Path $Root 'Assets\Branding\Final\MDreader.ico'
if (-not (Test-Path -LiteralPath $applicationIcon)) {
    throw ('Missing application icon: ' + $applicationIcon)
}

function Test-JavaScriptSyntax {
    param([string[]]$Scripts)

    $node = Get-Command node -ErrorAction SilentlyContinue
    if (-not $node) {
        Write-Warning 'Node.js not found; skipped preview JavaScript syntax check.'
        return
    }

    foreach ($script in $Scripts) {
        if (-not (Test-Path -LiteralPath $script)) { throw ('Missing JavaScript resource: ' + $script) }
        & $node.Source --check $script
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}

Test-JavaScriptSyntax -Scripts $scriptResources

$args = @(
    '/nologo',
    '/target:winexe',
    ('/out:' + $Output),
    ('/win32manifest:' + (Join-Path $Root 'MDreader.manifest')),
    ('/win32icon:' + $applicationIcon)
)
foreach ($ref in $references) { $args += ('/reference:' + $ref) }
foreach ($resource in $embeddedResources) {
    if (-not (Test-Path -LiteralPath $resource['Path'])) { throw ('Missing embedded resource: ' + $resource['Path']) }
    $args += ('/resource:' + $resource['Path'] + ',' + $resource['Name'])
}
$args += $sources

& $csc @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host ('Built ' + $Output)

function Invoke-MarkdownTest {
    param(
        [string]$Name,
        [string]$Source
    )

    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ($Name + '-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'HtmlSanitizer.cs'), (Join-Path $Root 'Markdown.cs'), (Join-Path $Root $Source))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-BackupStoreTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-SavedFileBackupStoreTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'SavedFileBackupStore.cs'), (Join-Path $Root 'tests\SavedFileBackupStoreTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-MarkdownStyleTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-MarkdownStyleApplierTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'MarkdownStyle.cs'), (Join-Path $Root 'tests\MarkdownStyleApplierTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-BackupDiffBuilderTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-BackupDiffBuilderTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'BackupDiffBuilder.cs'), (Join-Path $Root 'tests\BackupDiffBuilderTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-MarkdownTableMutationTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-MarkdownTableMutationTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'MarkdownTableMutation.cs'), (Join-Path $Root 'tests\MarkdownTableMutationTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-WikiLinkResolverTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-WikiLinkResolverTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @('/nologo', '/target:exe', ('/out:' + $testOutput), (Join-Path $Root 'WikiLinkResolver.cs'), (Join-Path $Root 'tests\WikiLinkResolverTest.cs'))
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-FluentControlsContractTest {
    $testOutput = Join-Path ([System.IO.Path]::GetTempPath()) ('MDreader-FluentControlsContractTest-' + $PID.ToString() + '-' + [Guid]::NewGuid().ToString('N') + '.exe')
    $testArgs = @(
        '/nologo',
        '/target:exe',
        ('/out:' + $testOutput),
        '/reference:System.dll',
        '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll',
        (Join-Path $Root 'FluentControls.cs'),
        (Join-Path $Root 'tests\FluentControlsContractTest.cs')
    )
    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testOutput
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-PreviewTableContractTest {
    $node = Get-Command node -ErrorAction SilentlyContinue
    if (-not $node) {
        Write-Warning 'Node.js not found; skipped preview table interaction contract test.'
        return
    }
    & $node.Source (Join-Path $Root 'tests\PreviewTableContractTest.js')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-PreviewCodeEditorContractTest {
    $node = Get-Command node -ErrorAction SilentlyContinue
    if (-not $node) {
        Write-Warning 'Node.js not found; skipped preview code editor contract test.'
        return
    }
    & $node.Source (Join-Path $Root 'tests\PreviewCodeEditorContractTest.js')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-PersistencePolicyContractTest {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root 'tests\PersistencePolicyContractTest.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Invoke-ResponsivePreviewContractTest {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root 'tests\ResponsivePreviewContractTest.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if ($SmokeTest) {
    Invoke-MarkdownTest -Name 'MDreader-MarkdownSmokeTest' -Source 'tests\MarkdownSmokeTest.cs'
    Invoke-MarkdownTest -Name 'MDreader-MarkdownGoldenTest' -Source 'tests\MarkdownGoldenTest.cs'
    Invoke-MarkdownTest -Name 'MDreader-HtmlMathEmbedTest' -Source 'tests\HtmlMathEmbedTest.cs'
    Invoke-BackupStoreTest
    Invoke-MarkdownStyleTest
    Invoke-BackupDiffBuilderTest
    Invoke-MarkdownTableMutationTest
    Invoke-WikiLinkResolverTest
    Invoke-FluentControlsContractTest
    Invoke-PreviewTableContractTest
    Invoke-PreviewCodeEditorContractTest
    Invoke-PersistencePolicyContractTest
    Invoke-ResponsivePreviewContractTest
}
