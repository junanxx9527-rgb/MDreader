# MDreader

**English** · [简体中文](README.zh-CN.md)

**Windows · WinForms · WebView2 · Chinese interface**

Edit a table in place without counting pipes. Drag a column, edit a cell and inspect the Markdown saved to disk. MDreader also lets you work across a folder of linked notes.

## Open your first note

Review the repository's usage terms below. Keep the executable, DLLs and resources together. Use Windows with the WebView2 Runtime available.

```powershell
git clone https://github.com/junanxx9527-rgb/MDreader.git
cd MDreader
.\MDreader.exe
```

To build from source on a machine with the .NET Framework C# compiler, run `.\build.ps1 -SmokeTest` after reviewing [the build script](build.ps1).

## Try a table edit

Save this as `notes.md` in a scratch folder.

```markdown
| Sample | Status |
| --- | --- |
| Draft | Review |
| Copy | Ready |
```

Press **Ctrl+O** to open it. Click “Review”, change the text and use the six-dot handle to move the row. Press **Ctrl+S** and reopen the file to check the result.

| Shortcut | Action |
| --- | --- |
| Ctrl+Shift+O | Open a workspace folder |
| Ctrl+F | Search |
| Ctrl+H | Replace |
| Ctrl+Shift+S | Save a copy |

Existing files may have local backup copies. Treat those as sensitive along with your notes. See [tests](tests) and the [feature roadmap](TYPORA_PARITY.md). Contact the owner before downloading, redistributing or using commercially.

---

No standard license is declared here. Please contact the maintainer before redistribution or commercial use.
