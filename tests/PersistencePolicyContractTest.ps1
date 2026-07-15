$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Get-Content -Raw (Join-Path $root 'MainForm.cs')
$failures = 0

function Section([string]$start, [string]$end) {
    $from = $source.IndexOf($start, [System.StringComparison]::Ordinal)
    $to = $source.IndexOf($end, $from + $start.Length, [System.StringComparison]::Ordinal)
    if ($from -lt 0 -or $to -lt 0) {
        Write-Error ('FAIL: missing source section ' + $start) -ErrorAction Continue
        $script:failures++
        return ''
    }
    return $source.Substring($from, $to - $from)
}

function Expect([bool]$condition, [string]$name) {
    if ($condition) { return }
    $script:failures++
    Write-Error ('FAIL: ' + $name) -ErrorAction Continue
}

Expect ($source.Contains('if (!string.IsNullOrWhiteSpace(currentFile)) return false;')) 'named files are never auto-saved'
Expect ($source.Contains('if (!string.IsNullOrWhiteSpace(path)) return null;')) 'background snapshots are drafts only'
Expect ($source.Contains('if (snapshot == null || !snapshot.IsDraft')) 'background writer rejects named-file snapshots'
Expect (-not $source.Contains('WriteSavedFileWithBackup(path, text, false);')) 'automatic disk overwrite path removed'

$closeFlow = Section 'private bool ConfirmAllDocumentsSaved()' 'private void Save()'
$formClosing = Section 'private void OnFormClosing(object sender, FormClosingEventArgs e)' 'private void OnDragEnter'
$flush = Section 'private void FlushDeferredDocumentWork()' 'private bool TryAutoSaveCurrentFile()'
Expect ($closeFlow.Contains('MessageBoxButtons.YesNoCancel')) 'closing dirty documents asks Save / Do not save / Cancel'
Expect ($closeFlow.Contains('if (result == DialogResult.Cancel) return false;')) 'Cancel keeps the editor open'
Expect ($closeFlow.Contains('if (result == DialogResult.No)')) 'Do not save has an explicit branch'
Expect ($closeFlow.Contains('openDocuments[i].Dirty = false;')) 'Do not save clears dirty state without invoking Save'
Expect ($closeFlow.IndexOf('if (result == DialogResult.No)', [System.StringComparison]::Ordinal) -lt $closeFlow.IndexOf('SelectDocument(doc);', [System.StringComparison]::Ordinal)) 'Do not save returns before the save loop'
Expect ($formClosing.IndexOf('ConfirmAllDocumentsSaved()', [System.StringComparison]::Ordinal) -lt $formClosing.IndexOf('FlushDeferredDocumentWork()', [System.StringComparison]::Ordinal)) 'close confirmation runs before deferred work is flushed'
Expect (-not $flush.Contains('WriteSavedFileWithBackup')) 'close-time flush cannot overwrite a named file'
Expect ($flush.Contains('string.IsNullOrWhiteSpace(currentFile)')) 'close-time flush only snapshots unnamed drafts'

if ($failures -gt 0) { exit 1 }
Write-Host 'Persistence policy contract test passed.'
