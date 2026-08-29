const fs = require("fs");
const path = require("path");

const root = path.resolve(__dirname, "..");
const script = fs.readFileSync(path.join(root, "Resources", "preview.js"), "utf8");
const css = fs.readFileSync(path.join(root, "Resources", "preview.css"), "utf8");
const mainForm = fs.readFileSync(path.join(root, "MainForm.cs"), "utf8");
let failures = 0;

function expect(condition, name) {
    if (condition) return;
    failures++;
    console.error("FAIL: " + name);
}

for (const language of ["c", "cpp", "java", "csharp", "javascript", "typescript", "python", "go", "rust", "ruby", "bash", "powershell", "sql", "json", "css", "yaml"]) {
    expect(script.includes(language + ": {") || script.includes('"' + language + '":'), "language rule exists: " + language);
}

expect(script.includes("function highlightCodeEditorSource"), "live code highlighting entry exists");
expect(script.includes('codeHighlight.className = "md-code-editor-highlight"'), "code highlight overlay is created");
expect(script.includes("refreshCodeHighlight(textarea);"), "highlight refreshes during editing");
expect(script.includes("function deletePairedSymbols"), "paired Backspace is supported");
expect(script.includes("function indentTextareaSelection"), "Tab and Shift+Tab indentation is supported");
expect(script.includes("function insertCodeNewline"), "code Enter indentation is supported");
expect(script.includes("function isCodeEditingUnit"), "code helpers have an explicit code-unit boundary");
expect(script.includes("function isCodeBodySelection"), "code helpers exclude opening and closing fence lines");
expect(script.includes("function isEscapedCodePosition"), "quote pairing distinguishes escaped code characters");
expect(script.includes("if (codeEditing && deletePairedSymbols"), "paired deletion only runs in a code editor");
expect(script.includes('if (codeBodyEditing && event.key === "Tab")'), "Tab indentation only runs in code body lines");
expect(script.includes("if (codeBodyEditing) handleAutoPairing"), "automatic pairs only run in code body lines");
expect(script.includes("!isCodeEditingUnit(unit) || !isCodeBodySelection(textarea) || !autoPairing"), "auto-pair helper rejects non-code and fence-line input itself");
expect(!script.includes('"$": "$"'), "Markdown math dollar pairing is not enabled in code editors");
expect(script.includes('const extra = /(?:\\{|\\[|\\(|:)\\s*$/'), "Enter indentation excludes comparison angle brackets");
expect(script.includes("rules.preprocessor"), "C-family preprocessors have a dedicated token color");
expect(script.indexOf("closers.indexOf(event.key)") < script.indexOf("if (close) {", script.indexOf("function handleAutoPairing")), "existing closing quote is skipped before opening a new pair");
expect(mainForm.includes("!IsEditorSelectionInsideCodeFence()"), "fallback editor also limits pairing to fenced code");
expect(mainForm.includes("if (target >= lineStart && target <= lineEnd) return 0;"), "fallback editor excludes fence marker lines");
expect(mainForm.includes('MakeItem("代码符号自动补全"'), "UI describes code-only pairing scope");
expect(css.includes(".md-code-editor-shell"), "code editor shell style exists");
expect(css.includes("-webkit-text-fill-color: transparent"), "textarea text reveals syntax overlay");
expect(css.includes(".hl-operator"), "operators have a token color");
expect(script.includes('a.wiki-link'), "wiki links have a preview click handler");
expect(script.includes('chrome.webview.postMessage("wikilink|0|"'), "wiki links post their target to the host");
expect(css.includes(".wiki-link"), "wiki links have a rendered style");
expect(mainForm.includes('string.Equals(command, "wikilink"'), "host accepts wiki-link commands");
expect(mainForm.includes("ResolveWikiLinkPath"), "host resolves wiki links in the workspace");
expect(script.includes('case "redo"'), "active preview editor supports redo");
expect(script.includes('send("redo", "-1", "")'), "rendered preview forwards redo");
expect(script.includes("function selectRenderedDocument"), "rendered preview exposes document-wide selection");
expect(script.includes("function requestSelectWholeDocument"), "Select All has a document-wide command path");
expect(script.includes('command === "selectAll") return requestSelectWholeDocument()'), "menu Select All always targets the whole document");
expect(script.includes('!event.altKey && !event.shiftKey && lower === "a"'), "rendered preview handles Ctrl+A directly");
expect(script.includes('finishUnit(textarea.getAttribute("data-block-id") || "-1", textarea, "finish")'), "Ctrl+A commits an active line before selecting the document");
expect(script.includes("restorePendingDocumentSelectAll();"), "document selection resumes after the editing view rerenders");
expect(!script.includes('case "selectAll":\n                textarea.select();'), "Ctrl+A no longer selects only the active line");
expect(script.includes("range.selectNodeContents(root)"), "rendered Select All covers the complete reading page");
expect(script.includes("function beginEditorSelectionIntent"), "editing blocks can begin a cross-block text selection");
expect(script.includes("function restoreEditingUnitForSelection"), "an active line returns to the shared reading surface during a drag");
expect(script.includes("function setSelectionFromPoints"), "cross-block drag selection keeps both pointer endpoints");
expect(script.includes('send("autosync", id, value)'), "leaving an active editor for selection preserves its current source");
expect(script.includes('document.addEventListener("pointermove", updateEditorSelectionIntent, true)'), "cross-block selection follows pointer movement");
expect(css.includes(".md-mode-interactive .page") && css.includes("user-select: text"), "the reading page is one shared text-selection surface");
expect(css.includes(".md-selection-source"), "edited source remains selectable while crossing block boundaries");
expect(mainForm.includes('keyData == (Keys.Control | Keys.A) && IsPreviewFocused()'), "host routes Ctrl+A when the preview owns focus");
expect(mainForm.includes('preview.Document.ExecCommand("SelectAll"'), "legacy preview has a Select All fallback");
expect(mainForm.includes("undoToolbarButton = MakeHistoryToolbarButton"), "menu bar exposes undo button");
expect(mainForm.includes("redoToolbarButton = MakeHistoryToolbarButton"), "menu bar exposes redo button");
expect(mainForm.includes("RedoSnapshots"), "document history keeps a redo stack");
expect(mainForm.includes("UpdateHistoryButtons"), "history buttons track availability");

if (failures > 0) process.exit(1);
console.log("Preview code editor contract test passed.");
