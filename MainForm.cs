using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MDreader
{
    public class MainForm : Form
    {
        private const int WM_SETREDRAW = 0x000B;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private RichTextBox editor;
        private TableLayoutPanel rootLayout;
        private Panel workspacePanel;
        private Panel previewPanel;
        private WebView2 modernPreview;
        private WebBrowser preview;
        private ListBox outline;
        private TabControl navigationTabs;
        private TabPage filesPage;
        private TabPage outlinePage;
        private TabPage searchPage;
        private TreeView fileTree;
        private TextBox searchBox;
        private Button searchButton;
        private Button searchAllButton;
        private ListBox searchResults;
        private TabControl documentTabs;
        private ToolStripMenuItem recentFilesMenu;
        private Panel outlinePanel;
        private Label outlineTitle;
        private Panel editorPanel;
        private Splitter leftSplitter;
        private Splitter middleSplitter;
        private StatusStrip statusStrip;
        private ToolStripStatusLabel status;
        private Timer previewTimer;
        private Timer highlightTimer;
        private Timer autoSaveTimer;
        private Timer outlineRefreshTimer;
        private string previewFile;
        private string currentFile;
        private string previewEngine = "WebBrowser";
        private bool dirty;
        private bool previewOnly;
        private bool darkMode;
        private bool focusMode;
        private bool typewriterMode;
        private bool autoPairing = true;
        private bool livePreviewMode = true;
        private bool centeringLine;
        private bool updatingOutline;
        private bool formattingEditor;
        private bool modernPreviewReady;
        private bool modernPreviewFailed;
        private bool switchingDocument;
        private bool updatingFileList;
        private bool updatingSearchResults;
        private bool preservingSearchResults;
        private bool restoringSession;
        private bool scrollToSearchHitOnRender;
        private bool legacyPreviewScrollPending;
        private string fileWorkspaceDirectory;
        private string activeSearchQuery = string.Empty;
        private string pendingPreviewScrollCopyKey;
        private int activeSearchHitIndex = -1;
        private int pendingPreviewEditBlockId = -1;
        private int pendingPreviewEditStartLine = -1;
        private int contentZoom = 120;
        private int lastLivePreviewLine = -1;
        private int previewRenderVersion;
        private int legacyPreviewScrollX;
        private int legacyPreviewScrollY;
        private Font outlineBoldFont;
        private Font editorBodyFont;
        private Font editorHeading1Font;
        private Font editorHeading2Font;
        private Font editorHeadingFont;
        private Font editorCodeFont;
        private Font editorBoldFont;
        private Font editorItalicFont;
        private Font editorLinkFont;
        private Font editorTinyFont;
        private readonly List<int> headingLines = new List<int>();
        private readonly List<int> headingLevels = new List<int>();
        private readonly List<MarkdownEditBlock> previewBlocks = new List<MarkdownEditBlock>();
        private readonly List<DocumentState> openDocuments = new List<DocumentState>();
        private readonly List<string> recentFiles = new List<string>();
        private readonly List<SearchHit> searchHits = new List<SearchHit>();
        private DocumentState activeDocument;

        private class MarkdownEditBlock
        {
            public int Id;
            public int StartLine;
            public int EndLine;
            public string Source;
            public string Kind;
        }

        private class DocumentState
        {
            public string Path;
            public string Text;
            public bool Dirty;
            public TabPage Tab;
        }

        private class SearchHit
        {
            public string Path;
            public int Line;
            public int Column;
            public int Length;
            public int RenderIndex;
            public string Preview;

            public override string ToString()
            {
                string file = string.IsNullOrWhiteSpace(Path) ? string.Empty : System.IO.Path.GetFileName(Path) + " ";
                return file + (Line + 1).ToString(CultureInfo.InvariantCulture) + ": " + Preview;
            }
        }
        public MainForm(string fileToOpen)
        {
            EnableModernBrowserMode();
            CreateEditorFonts();

            AutoScaleMode = AutoScaleMode.Dpi;
            Font = MakeUiFont(9.5f, FontStyle.Regular);
            Text = "MDreader";
            Width = 1480;
            Height = 920;
            MinimumSize = new Size(1080, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(229, 235, 242);

            previewFile = Path.Combine(Path.GetTempPath(), "MDreader-preview-" + Guid.NewGuid().ToString("N") + ".html");
            previewTimer = new Timer();
            previewTimer.Interval = 160;
            previewTimer.Tick += delegate { previewTimer.Stop(); RenderPreview(); };

            highlightTimer = new Timer();
            highlightTimer.Interval = 260;
            highlightTimer.Tick += delegate { highlightTimer.Stop(); ApplyEditorHighlighting(); };

            autoSaveTimer = new Timer();
            autoSaveTimer.Interval = 650;
            autoSaveTimer.Tick += delegate { autoSaveTimer.Stop(); TryAutoSaveCurrentFile(); UpdateStatus(); };

            outlineRefreshTimer = new Timer();
            outlineRefreshTimer.Interval = 360;
            outlineRefreshTimer.Tick += delegate { outlineRefreshTimer.Stop(); UpdateOutline(); };

            rootLayout = new TableLayoutPanel();
            var root = rootLayout;
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.BackColor = BackColor;
            Controls.Add(root);

            var menu = BuildMenu();
            MainMenuStrip = menu;
            root.Controls.Add(menu, 0, 0);

            documentTabs = new ThemedTabControl();
            documentTabs.Dock = DockStyle.Fill;
            documentTabs.Appearance = TabAppearance.FlatButtons;
            documentTabs.SizeMode = TabSizeMode.Fixed;
            documentTabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            documentTabs.ItemSize = new Size(180, 28);
            documentTabs.Padding = new Point(18, 4);
            documentTabs.DrawItem += OnDocumentTabDrawItem;
            documentTabs.MouseDown += OnDocumentTabMouseDown;
            documentTabs.SelectedIndexChanged += OnDocumentTabSelected;
            root.Controls.Add(documentTabs, 0, 1);

            workspacePanel = new Panel();
            var workspace = workspacePanel;
            workspace.Dock = DockStyle.Fill;
            workspace.BackColor = Color.FromArgb(229, 235, 242);
            root.Controls.Add(workspace, 0, 2);

            statusStrip = new StatusStrip();
            statusStrip.SizingGrip = true;
            statusStrip.BackColor = Color.FromArgb(245, 247, 250);
            statusStrip.Font = MakeUiFont(9.0f, FontStyle.Regular);
            status = new ToolStripStatusLabel("未打开文件");
            statusStrip.Items.Add(status);
            root.Controls.Add(statusStrip, 0, 3);

            outlinePanel = new Panel();
            outlinePanel.Dock = DockStyle.Left;
            outlinePanel.Width = 320;
            outlinePanel.BackColor = Color.FromArgb(238, 242, 246);

            outlineTitle = new Label();
            outlineTitle.Text = "导航";
            outlineTitle.Dock = DockStyle.Top;
            outlineTitle.Height = 36;
            outlineTitle.TextAlign = ContentAlignment.MiddleLeft;
            outlineTitle.Padding = new Padding(14, 0, 0, 0);
            outlineTitle.Font = MakeUiFont(10.0f, FontStyle.Bold);
            outlineTitle.ForeColor = Color.FromArgb(74, 86, 101);

            navigationTabs = new ThemedTabControl();
            navigationTabs.Dock = DockStyle.Fill;
            navigationTabs.Appearance = TabAppearance.FlatButtons;
            navigationTabs.SizeMode = TabSizeMode.Fixed;
            navigationTabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            navigationTabs.ItemSize = new Size(72, 30);
            navigationTabs.Font = MakeUiFont(9.5f, FontStyle.Regular);
            navigationTabs.DrawItem += OnNavigationTabDrawItem;

            filesPage = new TabPage("文件");
            fileTree = new TreeView();
            fileTree.Dock = DockStyle.Fill;
            fileTree.BorderStyle = BorderStyle.None;
            fileTree.Font = MakeUiFont(9.6f, FontStyle.Regular);
            fileTree.ItemHeight = 26;
            fileTree.HideSelection = false;
            fileTree.ShowLines = false;
            fileTree.ShowNodeToolTips = true;
            fileTree.AfterSelect += delegate { if (!updatingFileList) OpenSelectedFileFromTree(); };
            filesPage.Controls.Add(fileTree);

            outlinePage = new TabPage("大纲");
            outline = new ListBox();
            outline.Dock = DockStyle.Fill;
            outline.BorderStyle = BorderStyle.None;
            outline.Font = MakeUiFont(10.0f, FontStyle.Regular);
            outlineBoldFont = MakeUiFont(10.0f, FontStyle.Bold);
            outline.BackColor = Color.FromArgb(238, 242, 246);
            outline.ForeColor = Color.FromArgb(31, 42, 55);
            outline.DrawMode = DrawMode.OwnerDrawFixed;
            outline.ItemHeight = 32;
            outline.IntegralHeight = false;
            outline.DrawItem += DrawOutlineItem;
            outline.SelectedIndexChanged += delegate { if (!updatingOutline) JumpToHeading(); };
            outlinePage.Controls.Add(outline);

            searchPage = new TabPage("搜索");
            var searchLayout = new TableLayoutPanel();
            searchLayout.Dock = DockStyle.Fill;
            searchLayout.ColumnCount = 3;
            searchLayout.RowCount = 2;
            searchLayout.Padding = new Padding(8);
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            searchLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            searchBox = new TextBox();
            searchBox.Dock = DockStyle.Fill;
            searchBox.Font = MakeUiFont(9.6f, FontStyle.Regular);
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { RunDocumentSearch(); e.SuppressKeyPress = true; } };
            searchButton = new Button();
            searchButton.Text = "查找";
            searchButton.AutoSize = true;
            searchButton.Click += delegate { RunDocumentSearch(); };
            searchAllButton = new Button();
            searchAllButton.Text = "全局";
            searchAllButton.AutoSize = true;
            searchAllButton.Click += delegate { RunWorkspaceSearch(); };
            searchResults = new ListBox();
            searchResults.Dock = DockStyle.Fill;
            searchResults.BorderStyle = BorderStyle.None;
            searchResults.Font = MakeUiFont(9.4f, FontStyle.Regular);
            searchResults.ItemHeight = 30;
            searchResults.IntegralHeight = false;
            searchResults.SelectedIndexChanged += delegate { if (!updatingSearchResults) JumpToSearchHit(searchResults.SelectedIndex); };
            searchLayout.Controls.Add(searchBox, 0, 0);
            searchLayout.Controls.Add(searchButton, 1, 0);
            searchLayout.Controls.Add(searchAllButton, 2, 0);
            searchLayout.Controls.Add(searchResults, 0, 1);
            searchLayout.SetColumnSpan(searchResults, 3);
            searchPage.Controls.Add(searchLayout);

            navigationTabs.TabPages.Add(filesPage);
            navigationTabs.TabPages.Add(outlinePage);
            navigationTabs.TabPages.Add(searchPage);
            navigationTabs.SelectedTab = outlinePage;
            outlinePanel.Controls.Add(navigationTabs);
            outlinePanel.Controls.Add(outlineTitle);
            leftSplitter = new Splitter();
            leftSplitter.Dock = DockStyle.Left;
            leftSplitter.Width = 5;
            leftSplitter.MinSize = 220;
            leftSplitter.MinExtra = 500;
            leftSplitter.BackColor = Color.FromArgb(208, 216, 226);

            previewPanel = new Panel();
            previewPanel.Dock = DockStyle.Fill;
            previewPanel.MinimumSize = new Size(420, 260);

            preview = new WebBrowser();
            preview.Dock = DockStyle.Fill;
            preview.AllowWebBrowserDrop = false;
            preview.ScriptErrorsSuppressed = true;
            preview.WebBrowserShortcutsEnabled = true;
            preview.IsWebBrowserContextMenuEnabled = true;
            preview.DocumentCompleted += OnLegacyPreviewDocumentCompleted;

            modernPreview = new WebView2();
            modernPreview.Dock = DockStyle.Fill;
            modernPreview.Visible = false;

            previewPanel.Controls.Add(preview);
            previewPanel.Controls.Add(modernPreview);

            middleSplitter = new Splitter();
            middleSplitter.Dock = DockStyle.Left;
            middleSplitter.Width = 5;
            middleSplitter.MinSize = 420;
            middleSplitter.MinExtra = 420;
            middleSplitter.BackColor = Color.FromArgb(208, 216, 226);

            editorPanel = new Panel();
            editorPanel.Dock = DockStyle.Left;
            editorPanel.Width = 540;
            editorPanel.Padding = new Padding(16, 14, 12, 14);
            editorPanel.BackColor = Color.FromArgb(250, 251, 252);

            editor = new RichTextBox();
            editor.Multiline = true;
            editor.AcceptsTab = true;
            editor.ScrollBars = RichTextBoxScrollBars.Vertical;
            editor.WordWrap = true;
            editor.Dock = DockStyle.Fill;
            editor.BorderStyle = BorderStyle.None;
            editor.Font = editorBodyFont;
            editor.ZoomFactor = contentZoom / 100f;
            editor.BackColor = Color.FromArgb(250, 251, 252);
            editor.ForeColor = Color.FromArgb(24, 32, 41);
            editor.HideSelection = false;
            editor.DetectUrls = true;
            editor.LanguageOption = RichTextBoxLanguageOptions.UIFonts;
            editor.TextChanged += OnEditorTextChanged;
            editor.SelectionChanged += OnEditorSelectionChanged;
            editor.KeyPress += OnEditorKeyPress;
            editorPanel.Controls.Add(editor);

            workspace.Controls.Add(previewPanel);
            workspace.Controls.Add(middleSplitter);
            workspace.Controls.Add(editorPanel);
            workspace.Controls.Add(leftSplitter);
            workspace.Controls.Add(outlinePanel);
            editorPanel.Visible = false;
            middleSplitter.Visible = false;

            FormClosing += OnFormClosing;
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            Shown += delegate { Activate(); RenderAllNow(); };
            InitializeModernPreview();
            LoadRecentFiles();
            UpdateRecentFilesMenu();

            if (!string.IsNullOrWhiteSpace(fileToOpen) && File.Exists(fileToOpen)) OpenFile(fileToOpen);
            else if (!TryRestoreSession()) SetDocument(Sample(), null, false);
        }

        private string Sample()
        {
            return "# MDreader\r\n\r\n[TOC]\r\n\r\n这是升级后的桌面 Markdown 编辑器。当前版本把可读性放在优先位置：更大的默认缩放、更清楚的右侧阅读区、编辑区语法层次，以及高 DPI manifest。\r\n\r\n## 已补齐\r\n\r\n- 更清晰的三栏布局\r\n- 分块式 HTML 预览\r\n- 源码区标题、列表、表格、代码块的基础高亮\r\n- 内容缩放：Ctrl + 加号 / 减号 / 0\r\n- 大纲导航\r\n- 深色模式\r\n- HTML 导出\r\n\r\n| 能力 | 状态 |\r\n| --- | --- |\r\n| 表格预览 | 已支持 |\r\n| 本地链接基准路径 | 已支持 |\r\n| TOC 与标题锚点 | 已支持 |\r\n\r\n```csharp\r\nConsole.WriteLine(\"hello markdown\");\r\n```\r\n";
        }

        private MenuStrip BuildMenu()
        {
            var menu = new MenuStrip();
            menu.Dock = DockStyle.Fill;
            menu.GripStyle = ToolStripGripStyle.Hidden;
            menu.Padding = new Padding(10, 2, 0, 2);
            menu.BackColor = Color.FromArgb(245, 247, 250);
            menu.Font = MakeUiFont(9.5f, FontStyle.Bold);

            var file = new ToolStripMenuItem("文件");
            file.DropDownItems.Add(MakeItem("打开", Keys.Control | Keys.O, delegate { PickOpenFile(); }));
            file.DropDownItems.Add(MakeItem("打开文件夹", Keys.Control | Keys.Shift | Keys.O, delegate { PickWorkspaceFolder(); }));
            recentFilesMenu = new ToolStripMenuItem("最近文件");
            file.DropDownItems.Add(recentFilesMenu);
            file.DropDownItems.Add(MakeItem("关闭当前标签", Keys.Control | Keys.W, delegate { CloseCurrentDocument(); }));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(MakeItem("保存", Keys.Control | Keys.S, delegate { Save(); }));
            file.DropDownItems.Add(MakeItem("另存为", Keys.Control | Keys.Shift | Keys.S, delegate { SaveAs(); }));
            file.DropDownItems.Add(MakeItem("导出 HTML", Keys.Control | Keys.E, delegate { ExportHtml(); }));
            file.DropDownItems.Add(MakeItem("导出 PDF", Keys.Control | Keys.Shift | Keys.E, delegate { ExportPdf(); }));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(MakeItem("退出", Keys.Alt | Keys.F4, delegate { Close(); }));

            var edit = new ToolStripMenuItem("编辑");
            edit.DropDownItems.Add(MakeItem("查找", Keys.Control | Keys.F, delegate { FindText(); }));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(MakeItem("撤销", Keys.Control | Keys.Z, delegate { if (editor.CanUndo) editor.Undo(); }));
            edit.DropDownItems.Add(MakeItem("剪切", Keys.Control | Keys.X, delegate { editor.Cut(); }));
            edit.DropDownItems.Add(MakeItem("复制", Keys.Control | Keys.C, delegate { editor.Copy(); }));
            edit.DropDownItems.Add(MakeItem("粘贴", Keys.Control | Keys.V, delegate { if (!TryPasteImageFromClipboard()) editor.Paste(); }));
            edit.DropDownItems.Add(MakeItem("粘贴图片", Keys.Control | Keys.Shift | Keys.I, delegate { PasteImageFromClipboardWithNotice(); }));
            edit.DropDownItems.Add(MakeItem("全选", Keys.Control | Keys.A, delegate { editor.SelectAll(); }));

            var table = new ToolStripMenuItem("表格");
            table.DropDownItems.Add(MakeItem("插入表格", Keys.Control | Keys.Shift | Keys.M, delegate { InsertTableTemplate(); }));
            table.DropDownItems.Add(MakeItem("编辑当前表格", Keys.Control | Keys.Alt | Keys.T, delegate { EditCurrentTable(); }));
            table.DropDownItems.Add(MakeItem("格式化当前表格", Keys.Control | Keys.Alt | Keys.L, delegate { FormatCurrentTableWithNotice(); }));
            table.DropDownItems.Add(new ToolStripSeparator());
            table.DropDownItems.Add(MakeItem("下方添加行", Keys.Control | Keys.Alt | Keys.R, delegate { AddTableRowBelow(); }));
            table.DropDownItems.Add(MakeItem("右侧添加列", Keys.Control | Keys.Alt | Keys.C, delegate { AddTableColumnRight(); }));

            var view = new ToolStripMenuItem("视图");
            view.DropDownItems.Add(MakeItem("阅读模式", Keys.F5, delegate { TogglePreviewMode(); }));
            view.DropDownItems.Add(MakeItem("深色模式", Keys.Control | Keys.D, delegate { ToggleTheme(); }));
            view.DropDownItems.Add(MakeItem("刷新预览", Keys.Control | Keys.R, delegate { RenderAllNow(); }));
            view.DropDownItems.Add(MakeItem("专注模式", Keys.Control | Keys.Shift | Keys.F, delegate { ToggleFocusMode(); }));
            view.DropDownItems.Add(MakeItem("打字机模式", Keys.Control | Keys.Shift | Keys.T, delegate { ToggleTypewriterMode(); }));
            view.DropDownItems.Add(MakeItem("自动补全符号", Keys.Control | Keys.Shift | Keys.A, delegate { ToggleAutoPairing(); }));
            view.DropDownItems.Add(new ToolStripSeparator());
            view.DropDownItems.Add(MakeItem("放大内容", Keys.Control | Keys.Oemplus, delegate { AdjustZoom(10); }));
            view.DropDownItems.Add(MakeItem("缩小内容", Keys.Control | Keys.OemMinus, delegate { AdjustZoom(-10); }));
            view.DropDownItems.Add(MakeItem("重置缩放", Keys.Control | Keys.D0, delegate { SetZoom(120); }));

            menu.Items.Add(file);
            menu.Items.Add(edit);
            menu.Items.Add(table);
            menu.Items.Add(view);
            return menu;
        }

        private ToolStripMenuItem MakeItem(string text, Keys shortcut, EventHandler handler)
        {
            var item = new ToolStripMenuItem(text);
            item.ShortcutKeys = shortcut;
            item.Click += handler;
            return item;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Add) || keyData == (Keys.Control | Keys.Oemplus)) { AdjustZoom(10); return true; }
            if (keyData == (Keys.Control | Keys.Subtract) || keyData == (Keys.Control | Keys.OemMinus)) { AdjustZoom(-10); return true; }
            if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0)) { SetZoom(120); return true; }
            if (keyData == (Keys.Control | Keys.V) && TryPasteImageFromClipboard()) return true;
            if (keyData == (Keys.Control | Keys.Shift | Keys.I)) { PasteImageFromClipboardWithNotice(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.M)) { InsertTableTemplate(); return true; }
            if (keyData == (Keys.Control | Keys.Alt | Keys.T)) { EditCurrentTable(); return true; }
            if (keyData == (Keys.Control | Keys.Alt | Keys.L)) { FormatCurrentTableWithNotice(); return true; }
            if (keyData == (Keys.Control | Keys.Alt | Keys.R)) { AddTableRowBelow(); return true; }
            if (keyData == (Keys.Control | Keys.Alt | Keys.C)) { AddTableColumnRight(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.E)) { ExportPdf(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.F)) { ToggleFocusMode(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.T)) { ToggleTypewriterMode(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.A)) { ToggleAutoPairing(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.O)) { PickWorkspaceFolder(); return true; }
            if (keyData == (Keys.Control | Keys.W)) { CloseCurrentDocument(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        private void PickOpenFile()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "Markdown 文件 (*.md;*.markdown)|*.md;*.markdown|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dialog.Title = "打开 Markdown";
                if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName);
            }
        }

        private void PickWorkspaceFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择 Markdown 文档文件夹";
                dialog.SelectedPath = GetCurrentWorkspaceDirectory();
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                fileWorkspaceDirectory = dialog.SelectedPath;
                RefreshFileList();
                SaveSession();
                if (navigationTabs != null && filesPage != null) navigationTabs.SelectedTab = filesPage;
            }
        }

        private void OpenFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string fullPath = Path.GetFullPath(path);
                DocumentState existing = FindOpenDocument(fullPath);
                if (existing != null)
                {
                    SelectDocument(existing);
                    AddRecentFile(fullPath);
                    SaveSession();
                    return;
                }
                SetDocument(ReadTextFile(fullPath), fullPath, false);
                AddRecentFile(fullPath);
                SaveSession();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开文件：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetDocument(string text, string path, bool markDirty)
        {
            StoreActiveDocumentState();
            var doc = new DocumentState();
            doc.Path = string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
            doc.Text = NormalizeForEditor(text);
            doc.Dirty = markDirty;
            doc.Tab = new TabPage();
            doc.Tab.Tag = doc;
            openDocuments.Add(doc);
            documentTabs.TabPages.Add(doc.Tab);
            SelectDocument(doc);
        }

        private DocumentState FindOpenDocument(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string fullPath = Path.GetFullPath(path);
            for (int i = 0; i < openDocuments.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(openDocuments[i].Path) && string.Equals(Path.GetFullPath(openDocuments[i].Path), fullPath, StringComparison.OrdinalIgnoreCase)) return openDocuments[i];
            }
            return null;
        }

        private void OnDocumentTabSelected(object sender, EventArgs e)
        {
            if (switchingDocument || documentTabs == null || documentTabs.SelectedTab == null) return;
            StoreActiveDocumentState();
            var doc = documentTabs.SelectedTab.Tag as DocumentState;
            if (doc != null) SelectDocument(doc);
        }

        private void SelectDocument(DocumentState doc)
        {
            if (doc == null) return;
            switchingDocument = true;
            try
            {
                activeDocument = doc;
                if (doc.Tab != null)
                {
                    UpdateDocumentTabTitle(doc);
                    if (documentTabs.SelectedTab != doc.Tab) documentTabs.SelectedTab = doc.Tab;
                }
                currentFile = doc.Path;
                formattingEditor = true;
                editor.Text = NormalizeForEditor(doc.Text);
                formattingEditor = false;
                dirty = doc.Dirty;
                if (!preservingSearchResults)
                {
                    activeSearchQuery = string.Empty;
                    activeSearchHitIndex = -1;
                    ClearSearchResultsOnly();
                }
                if (!string.IsNullOrWhiteSpace(currentFile)) fileWorkspaceDirectory = Path.GetDirectoryName(currentFile);
                RefreshFileList();
                RenderAllNow();
                ApplyEditorHighlighting();
                UpdateStatus();
                SaveSession();
            }
            finally
            {
                switchingDocument = false;
            }
        }

        private void StoreActiveDocumentState()
        {
            if (activeDocument == null || editor == null) return;
            activeDocument.Path = currentFile;
            activeDocument.Text = editor.Text;
            activeDocument.Dirty = dirty;
            UpdateDocumentTabTitle(activeDocument);
        }

        private void UpdateActiveDocumentState()
        {
            if (activeDocument == null) return;
            activeDocument.Path = currentFile;
            activeDocument.Text = editor.Text;
            activeDocument.Dirty = dirty;
            UpdateDocumentTabTitle(activeDocument);
        }

        private void UpdateDocumentTabTitle(DocumentState doc)
        {
            if (doc == null || doc.Tab == null) return;
            string name = string.IsNullOrWhiteSpace(doc.Path) ? "未命名" : Path.GetFileName(doc.Path);
            doc.Tab.Text = (doc.Dirty ? "*" : "") + name;
        }

        private void OnDocumentTabDrawItem(object sender, DrawItemEventArgs e)
        {
            DrawDocumentTab(e);
        }

        private void DrawDocumentTab(DrawItemEventArgs e)
        {
            if (documentTabs == null || e.Index < 0 || e.Index >= documentTabs.TabPages.Count) return;
            TabPage page = documentTabs.TabPages[e.Index];
            bool selected = e.Index == documentTabs.SelectedIndex;
            Color strip = darkMode ? Color.FromArgb(11, 15, 20) : Color.FromArgb(245, 247, 250);
            Color back = selected ? (darkMode ? Color.FromArgb(24, 31, 41) : Color.White) : (darkMode ? Color.FromArgb(13, 18, 25) : Color.FromArgb(241, 244, 248));
            Color fore = selected ? (darkMode ? Color.FromArgb(232, 238, 246) : Color.FromArgb(24, 32, 41)) : (darkMode ? Color.FromArgb(150, 162, 178) : Color.FromArgb(74, 86, 101));
            Color border = darkMode ? Color.FromArgb(44, 54, 68) : Color.FromArgb(196, 207, 220);
            using (var stripBrush = new SolidBrush(strip)) e.Graphics.FillRectangle(stripBrush, e.Bounds);
            Rectangle tabRect = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 2, e.Bounds.Width - 2, e.Bounds.Height - 3);
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, tabRect);
            using (var pen = new Pen(border)) e.Graphics.DrawRectangle(pen, tabRect.X, tabRect.Y, tabRect.Width - 1, tabRect.Height - 1);
            Rectangle textRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 5, Math.Max(10, e.Bounds.Width - 34), e.Bounds.Height - 8);
            TextRenderer.DrawText(e.Graphics, page.Text, documentTabs.Font, textRect, fore, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            Rectangle closeRect = GetTabCloseRect(e.Index);
            TextRenderer.DrawText(e.Graphics, "×", outlineBoldFont ?? documentTabs.Font, closeRect, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void OnNavigationTabDrawItem(object sender, DrawItemEventArgs e)
        {
            if (navigationTabs == null || e.Index < 0 || e.Index >= navigationTabs.TabPages.Count) return;
            bool selected = e.Index == navigationTabs.SelectedIndex;
            Color baseBack = darkMode ? Color.FromArgb(16, 23, 31) : Color.FromArgb(238, 242, 246);
            Color back = selected ? (darkMode ? Color.FromArgb(28, 37, 49) : Color.White) : baseBack;
            Color fore = selected ? (darkMode ? Color.FromArgb(236, 242, 249) : Color.FromArgb(24, 32, 41)) : (darkMode ? Color.FromArgb(155, 167, 183) : Color.FromArgb(74, 86, 101));
            Color border = darkMode ? Color.FromArgb(45, 56, 70) : Color.FromArgb(196, 207, 220);
            using (var brush = new SolidBrush(baseBack)) e.Graphics.FillRectangle(brush, e.Bounds);
            Rectangle tabRect = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 3, e.Bounds.Width - 2, e.Bounds.Height - 4);
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, tabRect);
            if (selected)
            {
                using (var pen = new Pen(border)) e.Graphics.DrawRectangle(pen, tabRect.X, tabRect.Y, tabRect.Width - 1, tabRect.Height - 1);
            }
            TextRenderer.DrawText(e.Graphics, navigationTabs.TabPages[e.Index].Text, navigationTabs.Font, tabRect, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private Rectangle GetTabCloseRect(int index)
        {
            Rectangle bounds = documentTabs.GetTabRect(index);
            return new Rectangle(bounds.Right - 24, bounds.Top + 6, 16, 16);
        }

        private void OnDocumentTabMouseDown(object sender, MouseEventArgs e)
        {
            if (documentTabs == null) return;
            for (int i = 0; i < documentTabs.TabPages.Count; i++)
            {
                bool closeClick = e.Button == MouseButtons.Left && GetTabCloseRect(i).Contains(e.Location);
                bool middleClick = e.Button == MouseButtons.Middle && documentTabs.GetTabRect(i).Contains(e.Location);
                if (!closeClick && !middleClick) continue;
                documentTabs.SelectedIndex = i;
                CloseCurrentDocument();
                return;
            }
        }
        private void CloseCurrentDocument()
        {
            if (activeDocument == null) return;
            StoreActiveDocumentState();
            if (activeDocument.Dirty)
            {
                var result = MessageBox.Show(this, "当前标签尚未保存，是否先保存？", "MDreader", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (result == DialogResult.Cancel) return;
                if (result == DialogResult.Yes)
                {
                    Save();
                    StoreActiveDocumentState();
                    if (activeDocument.Dirty) return;
                }
            }

            int index = documentTabs.SelectedIndex;
            DocumentState closing = activeDocument;
            switchingDocument = true;
            try
            {
                openDocuments.Remove(closing);
                if (closing.Tab != null) documentTabs.TabPages.Remove(closing.Tab);
            }
            finally
            {
                switchingDocument = false;
            }

            if (openDocuments.Count == 0)
            {
                activeDocument = null;
                SetDocument(Sample(), null, false);
                return;
            }

            index = Math.Max(0, Math.Min(index, openDocuments.Count - 1));
            SelectDocument(openDocuments[index]);
        }

        private bool ConfirmAllDocumentsSaved()
        {
            StoreActiveDocumentState();
            int dirtyCount = 0;
            for (int i = 0; i < openDocuments.Count; i++) if (openDocuments[i].Dirty) dirtyCount++;
            if (dirtyCount == 0) return true;

            var result = MessageBox.Show(this, "还有 " + dirtyCount.ToString(CultureInfo.InvariantCulture) + " 个标签尚未保存，是否先保存？", "MDreader", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (result == DialogResult.Cancel) return false;
            if (result == DialogResult.No)
            {
                for (int i = 0; i < openDocuments.Count; i++) openDocuments[i].Dirty = false;
                dirty = false;
                return true;
            }

            for (int i = 0; i < openDocuments.Count; i++)
            {
                DocumentState doc = openDocuments[i];
                if (!doc.Dirty) continue;
                SelectDocument(doc);
                Save();
                StoreActiveDocumentState();
                if (doc.Dirty) return false;
            }
            return true;
        }

        private void Save()
        {
            if (autoSaveTimer != null) autoSaveTimer.Stop();
            if (outlineRefreshTimer != null) outlineRefreshTimer.Stop();
            if (string.IsNullOrWhiteSpace(currentFile)) { SaveAs(); return; }
            try
            {
                File.WriteAllText(currentFile, editor.Text, new UTF8Encoding(false));
                dirty = false;
                UpdateActiveDocumentState();
                AddRecentFile(currentFile);
                RefreshFileList();
                UpdateStatus();
                SaveSession();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveAs()
        {
            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "Markdown 文件 (*.md)|*.md|Markdown 文件 (*.markdown)|*.markdown|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dialog.Title = "另存为";
                dialog.FileName = string.IsNullOrWhiteSpace(currentFile) ? "untitled.md" : Path.GetFileName(currentFile);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string previousScrollKey = GetPreviewScrollKey();
                currentFile = dialog.FileName;
                if (activeDocument != null) activeDocument.Path = currentFile;
                string nextScrollKey = GetPreviewScrollKey();
                if (!string.Equals(previousScrollKey, nextScrollKey, StringComparison.Ordinal)) pendingPreviewScrollCopyKey = nextScrollKey;
                Save();
                RenderAllNow();
            }
        }
        private string GetCurrentWorkspaceDirectory()
        {
            if (!string.IsNullOrWhiteSpace(fileWorkspaceDirectory) && Directory.Exists(fileWorkspaceDirectory)) return fileWorkspaceDirectory;
            if (!string.IsNullOrWhiteSpace(currentFile))
            {
                string dir = Path.GetDirectoryName(currentFile);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) return dir;
            }
            return Directory.GetCurrentDirectory();
        }

        private void RefreshFileList()
        {
            if (fileTree == null) return;
            updatingFileList = true;
            SetControlRedraw(fileTree, false);
            try
            {
                fileTree.BeginUpdate();
                fileTree.Nodes.Clear();
                string directory = GetCurrentWorkspaceDirectory();
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;

                TreeNode recentRoot = new TreeNode("最近文件");
                fileTree.Nodes.Add(recentRoot);
                AddRecentFilesToTree(recentRoot);

                string rootName = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(rootName)) rootName = directory;
                TreeNode workspaceRoot = new TreeNode(rootName);
                workspaceRoot.ToolTipText = directory;
                fileTree.Nodes.Add(workspaceRoot);

                bool truncated;
                List<string> files = CollectWorkspaceDocumentFiles(1000, out truncated);
                TreeNode selectedNode = null;
                for (int i = 0; i < files.Count; i++)
                {
                    TreeNode node = AddFileToWorkspaceTree(workspaceRoot, directory, files[i]);
                    if (!string.IsNullOrWhiteSpace(currentFile) && string.Equals(files[i], currentFile, StringComparison.OrdinalIgnoreCase)) selectedNode = node;
                }
                if (files.Count == 0) workspaceRoot.Nodes.Add(new TreeNode("当前工作区没有 Markdown 文档"));
                if (truncated) workspaceRoot.Nodes.Add(new TreeNode("仅显示前 1000 个文档"));

                recentRoot.Expand();
                workspaceRoot.Expand();
                if (selectedNode != null)
                {
                    selectedNode.EnsureVisible();
                    fileTree.SelectedNode = selectedNode;
                }
            }
            finally
            {
                if (fileTree != null)
                {
                    fileTree.EndUpdate();
                    SetControlRedraw(fileTree, true);
                    fileTree.Invalidate();
                }
                updatingFileList = false;
            }
        }

        private void AddRecentFilesToTree(TreeNode root)
        {
            int count = 0;
            for (int i = 0; i < recentFiles.Count; i++)
            {
                string path = recentFiles[i];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                TreeNode node = new TreeNode(Path.GetFileName(path));
                node.Tag = path;
                node.ToolTipText = path;
                root.Nodes.Add(node);
                count++;
            }
            if (count == 0) root.Nodes.Add(new TreeNode("暂无最近文件"));
        }

        private TreeNode AddFileToWorkspaceTree(TreeNode root, string directory, string path)
        {
            string display = MakeWorkspaceDisplayPath(directory, path);
            string[] parts = display.Split('/');
            TreeNode parent = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) continue;
                TreeNode child = FindChildFolderNode(parent, parts[i]);
                if (child == null)
                {
                    child = new TreeNode(parts[i]);
                    parent.Nodes.Add(child);
                }
                parent = child;
            }
            string name = parts.Length == 0 ? Path.GetFileName(path) : parts[parts.Length - 1];
            TreeNode fileNode = new TreeNode(name);
            fileNode.Tag = path;
            fileNode.ToolTipText = path;
            parent.Nodes.Add(fileNode);
            return fileNode;
        }

        private TreeNode FindChildFolderNode(TreeNode parent, string name)
        {
            for (int i = 0; i < parent.Nodes.Count; i++)
            {
                TreeNode node = parent.Nodes[i];
                if (node.Tag == null && string.Equals(node.Text, name, StringComparison.CurrentCultureIgnoreCase)) return node;
            }
            return null;
        }

        private List<string> CollectWorkspaceDocumentFiles(int limit, out bool truncated)
        {
            truncated = false;
            var result = new List<string>();
            string root = GetCurrentWorkspaceDirectory();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return result;

            var pending = new Queue<string>();
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                string directory = pending.Dequeue();
                string[] files;
                try { files = Directory.GetFiles(directory, "*.*", SearchOption.TopDirectoryOnly); }
                catch { continue; }
                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    if (!IsReadableDocumentFile(files[i])) continue;
                    result.Add(files[i]);
                    if (result.Count >= limit)
                    {
                        truncated = true;
                        result.Sort(StringComparer.CurrentCultureIgnoreCase);
                        return result;
                    }
                }

                string[] directories;
                try { directories = Directory.GetDirectories(directory); }
                catch { continue; }
                Array.Sort(directories, StringComparer.CurrentCultureIgnoreCase);
                for (int i = 0; i < directories.Length; i++)
                {
                    if (!ShouldSkipWorkspaceDirectory(directories[i])) pending.Enqueue(directories[i]);
                }
            }
            result.Sort(StringComparer.CurrentCultureIgnoreCase);
            return result;
        }

        private bool ShouldSkipWorkspaceDirectory(string path)
        {
            try
            {
                var info = new DirectoryInfo(path);
                FileAttributes attributes = info.Attributes;
                if ((attributes & FileAttributes.Hidden) == FileAttributes.Hidden) return true;
                if ((attributes & FileAttributes.System) == FileAttributes.System) return true;
                string name = info.Name.ToLowerInvariant();
                return name == ".git" || name == ".hg" || name == ".svn" || name == ".vs" || name == ".idea" || name == ".vscode" ||
                    name == "node_modules" || name == "bin" || name == "obj" || name == "dist" || name == "build" || name == "__pycache__";
            }
            catch
            {
                return true;
            }
        }

        private string MakeWorkspaceDisplayPath(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(path)) return Path.GetFileName(path);
            string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)) return path.Substring(normalizedRoot.Length).Replace(Path.DirectorySeparatorChar, '/');
            return Path.GetFileName(path);
        }

        private bool IsReadableDocumentFile(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".md" || ext == ".markdown" || ext == ".mdown" || ext == ".mkd" || ext == ".txt";
        }

        private void OpenSelectedFileFromTree()
        {
            TreeNode node = fileTree == null ? null : fileTree.SelectedNode;
            string path = node == null ? null : node.Tag as string;
            if (string.IsNullOrWhiteSpace(path)) return;
            OpenFile(path);
        }
        private string GetStateDirectory()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MDreader");
            return dir;
        }

        private string GetStateFilePath(string name)
        {
            return Path.Combine(GetStateDirectory(), name);
        }

        private void LoadRecentFiles()
        {
            recentFiles.Clear();
            string path = GetStateFilePath("recent.txt");
            if (!File.Exists(path)) return;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string file = lines[i].Trim();
                    if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !IsReadableDocumentFile(file)) continue;
                    if (!recentFiles.Contains(file)) recentFiles.Add(file);
                    if (recentFiles.Count >= 12) break;
                }
            }
            catch
            {
                recentFiles.Clear();
            }
        }

        private void SaveRecentFiles()
        {
            try
            {
                Directory.CreateDirectory(GetStateDirectory());
                File.WriteAllLines(GetStateFilePath("recent.txt"), recentFiles.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void AddRecentFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string fullPath;
            try { fullPath = Path.GetFullPath(path); }
            catch { return; }
            if (!File.Exists(fullPath) || !IsReadableDocumentFile(fullPath)) return;
            for (int i = recentFiles.Count - 1; i >= 0; i--)
            {
                if (string.Equals(recentFiles[i], fullPath, StringComparison.OrdinalIgnoreCase)) recentFiles.RemoveAt(i);
            }
            recentFiles.Insert(0, fullPath);
            while (recentFiles.Count > 12) recentFiles.RemoveAt(recentFiles.Count - 1);
            SaveRecentFiles();
            UpdateRecentFilesMenu();
            if (fileTree != null && !updatingFileList) RefreshFileList();
        }

        private void UpdateRecentFilesMenu()
        {
            if (recentFilesMenu == null) return;
            recentFilesMenu.DropDownItems.Clear();
            int added = 0;
            for (int i = 0; i < recentFiles.Count; i++)
            {
                string path = recentFiles[i];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                string text = (added + 1).ToString(CultureInfo.InvariantCulture) + "  " + Path.GetFileName(path);
                var item = new ToolStripMenuItem(text);
                item.ToolTipText = path;
                string captured = path;
                item.Click += delegate { OpenFile(captured); };
                recentFilesMenu.DropDownItems.Add(item);
                added++;
            }
            if (added == 0)
            {
                var empty = new ToolStripMenuItem("暂无最近文件");
                empty.Enabled = false;
                recentFilesMenu.DropDownItems.Add(empty);
            }
        }

        private void SaveSession()
        {
            if (restoringSession) return;
            try
            {
                StoreActiveDocumentState();
                Directory.CreateDirectory(GetStateDirectory());
                var lines = new List<string>();
                lines.Add("workspace=" + (fileWorkspaceDirectory ?? string.Empty));
                lines.Add("active=" + (currentFile ?? string.Empty));
                for (int i = 0; i < openDocuments.Count; i++)
                {
                    string docPath = openDocuments[i].Path;
                    if (!string.IsNullOrWhiteSpace(docPath) && File.Exists(docPath)) lines.Add("file=" + docPath);
                }
                File.WriteAllLines(GetStateFilePath("session.txt"), lines.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        private bool TryRestoreSession()
        {
            string sessionPath = GetStateFilePath("session.txt");
            if (!File.Exists(sessionPath)) return false;
            string activePath = null;
            var files = new List<string>();
            try
            {
                string[] lines = File.ReadAllLines(sessionPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (line.StartsWith("workspace=", StringComparison.Ordinal))
                    {
                        string workspace = line.Substring("workspace=".Length);
                        if (!string.IsNullOrWhiteSpace(workspace) && Directory.Exists(workspace)) fileWorkspaceDirectory = workspace;
                    }
                    else if (line.StartsWith("active=", StringComparison.Ordinal))
                    {
                        activePath = line.Substring("active=".Length);
                    }
                    else if (line.StartsWith("file=", StringComparison.Ordinal))
                    {
                        string file = line.Substring("file=".Length);
                        if (!string.IsNullOrWhiteSpace(file) && File.Exists(file) && IsReadableDocumentFile(file) && !files.Contains(file)) files.Add(file);
                    }
                }
            }
            catch
            {
                return false;
            }
            if (files.Count == 0) return false;

            restoringSession = true;
            try
            {
                for (int i = 0; i < files.Count; i++)
                {
                    try { SetDocument(ReadTextFile(files[i]), files[i], false); }
                    catch { }
                }
                if (openDocuments.Count == 0) return false;
                DocumentState active = FindOpenDocument(activePath);
                SelectDocument(active ?? openDocuments[0]);
            }
            finally
            {
                restoringSession = false;
            }
            SaveSession();
            return true;
        }
        private string ReadTextFile(string path)
        {
            try
            {
                using (var reader = new StreamReader(path, DetectEncoding(path), true))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (DecoderFallbackException)
            {
                return File.ReadAllText(path, Encoding.Default);
            }
        }

        private Encoding DetectEncoding(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return new UTF8Encoding(true, true);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode;
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode;
            return new UTF8Encoding(false, true);
        }

        private void ExportHtml()
        {
            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "HTML 文件 (*.html)|*.html";
                dialog.Title = "导出 HTML";
                dialog.FileName = string.IsNullOrWhiteSpace(currentFile) ? "document.html" : Path.GetFileNameWithoutExtension(currentFile) + ".html";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, BuildHtmlDocument(Markdown.ToHtml(editor.Text)), new UTF8Encoding(false));
            }
        }

        private async void ExportPdf()
        {
            if (!modernPreviewReady || modernPreview == null || modernPreview.CoreWebView2 == null)
            {
                MessageBox.Show(this, "PDF 导出需要 WebView2 预览内核。当前可以先导出 HTML。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "PDF 文件 (*.pdf)|*.pdf";
                dialog.Title = "导出 PDF";
                dialog.FileName = string.IsNullOrWhiteSpace(currentFile) ? "document.pdf" : Path.GetFileNameWithoutExtension(currentFile) + ".pdf";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    FlushDeferredDocumentWork();
                    await FlushActivePreviewEditAsync();
                    RenderAllNow();
                    await Task.Delay(900);

                    CoreWebView2PrintSettings settings = modernPreview.CoreWebView2.Environment.CreatePrintSettings();
                    settings.ShouldPrintBackgrounds = true;
                    settings.ShouldPrintHeaderAndFooter = false;
                    settings.MarginTop = 0.35;
                    settings.MarginBottom = 0.35;
                    settings.MarginLeft = 0.35;
                    settings.MarginRight = 0.35;

                    bool ok = await modernPreview.CoreWebView2.PrintToPdfAsync(dialog.FileName, settings);
                    MessageBox.Show(this, ok ? "PDF 导出完成。" : "PDF 导出失败。", "MDreader", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "PDF 导出失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async Task FlushActivePreviewEditAsync()
        {
            if (!modernPreviewReady || modernPreview == null || modernPreview.CoreWebView2 == null) return;
            try
            {
                await modernPreview.CoreWebView2.ExecuteScriptAsync("if(document.activeElement&&document.activeElement.tagName==='TEXTAREA'){document.activeElement.blur();}true;");
                await Task.Delay(180);
            }
            catch
            {
            }
            FlushDeferredDocumentWork();
        }

        private void RenderAll()
        {
            UpdateOutline();
            QueuePreviewRender();
        }

        private void RenderAllNow()
        {
            UpdateOutline();
            if (previewTimer != null) previewTimer.Stop();
            RenderPreview();
        }

        private void QueuePreviewRender()
        {
            if (previewTimer == null) { RenderPreview(); return; }
            previewTimer.Stop();
            previewTimer.Start();
        }


        private async void InitializeModernPreview()
        {
            if (modernPreview == null || modernPreviewFailed) return;
            try
            {
                string userDataFolder = Path.Combine(Path.GetTempPath(), "MDreader-WebView2");
                Directory.CreateDirectory(userDataFolder);
                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
                await modernPreview.EnsureCoreWebView2Async(environment);
                modernPreview.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                modernPreview.CoreWebView2.Settings.AreDevToolsEnabled = false;
                modernPreview.CoreWebView2.WebMessageReceived += OnPreviewWebMessageReceived;
                modernPreviewReady = true;
                previewEngine = "WebView2";
                modernPreview.Visible = true;
                preview.Visible = false;
                modernPreview.BringToFront();
                RenderPreview();
                UpdateStatus();
            }
            catch
            {
                modernPreviewFailed = true;
                modernPreviewReady = false;
                previewEngine = "WebBrowser";
                if (modernPreview != null) modernPreview.Visible = false;
                if (preview != null)
                {
                    preview.Visible = true;
                    preview.BringToFront();
                }
                UpdateStatus();
            }
        }
        private async void RenderPreview()
        {
            int renderVersion = ++previewRenderVersion;
            string copyScrollToKey = pendingPreviewScrollCopyKey;
            pendingPreviewScrollCopyKey = null;
            await SavePreviewScrollStateBeforeRender(copyScrollToKey);
            if (renderVersion != previewRenderVersion || IsDisposed || editor == null || editor.IsDisposed) return;

            string html = BuildInteractivePreviewDocument(editor.Text);
            try
            {
                File.WriteAllText(previewFile, html, new UTF8Encoding(false));
                string url = new Uri(previewFile).AbsoluteUri;
                if (modernPreviewReady && modernPreview != null && modernPreview.CoreWebView2 != null)
                {
                    modernPreview.CoreWebView2.Navigate(url);
                    return;
                }
                if (preview.Url == null || !string.Equals(preview.Url.AbsoluteUri, url, StringComparison.OrdinalIgnoreCase)) preview.Navigate(url);
                else preview.Refresh(WebBrowserRefreshOption.Completely);
            }
            catch
            {
                if (modernPreviewReady && modernPreview != null && modernPreview.CoreWebView2 != null)
                {
                    modernPreview.NavigateToString(html);
                    return;
                }
                preview.DocumentText = BuildHtmlDocument(Markdown.ToHtml(editor.Text));
            }
        }

        private async Task SavePreviewScrollStateBeforeRender(string copyScrollToKey)
        {
            if (modernPreviewReady && modernPreview != null && modernPreview.CoreWebView2 != null)
            {
                string argument = string.IsNullOrWhiteSpace(copyScrollToKey) ? "null" : JavaScriptString(copyScrollToKey);
                string script = "window.MDreaderSaveScrollState && window.MDreaderSaveScrollState(" + argument + ");";
                try
                {
                    Task<string> task = modernPreview.CoreWebView2.ExecuteScriptAsync(script);
                    Task completed = await Task.WhenAny(task, Task.Delay(250));
                    if (completed == task) await task;
                    else ObservePreviewScriptTask(task);
                }
                catch { }
                return;
            }

            CaptureLegacyPreviewScroll();
        }

        private void ObservePreviewScriptTask(Task<string> task)
        {
            if (task == null) return;
            task.ContinueWith(delegate(Task<string> faulted) { var ignored = faulted.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private void CaptureLegacyPreviewScroll()
        {
            legacyPreviewScrollPending = false;
            if (preview == null || preview.Document == null || preview.Document.Window == null) return;
            try
            {
                object x = preview.Document.InvokeScript("eval", new object[] { "window.pageXOffset || document.documentElement.scrollLeft || document.body.scrollLeft || 0" });
                object y = preview.Document.InvokeScript("eval", new object[] { "window.pageYOffset || document.documentElement.scrollTop || document.body.scrollTop || 0" });
                legacyPreviewScrollX = ScriptNumberToInt(x);
                legacyPreviewScrollY = ScriptNumberToInt(y);
                legacyPreviewScrollPending = true;
            }
            catch { }
        }

        private int ScriptNumberToInt(object value)
        {
            if (value == null) return 0;
            double number;
            if (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return 0;
            if (double.IsNaN(number) || double.IsInfinity(number)) return 0;
            return Math.Max(0, (int)Math.Round(number));
        }

        private void OnLegacyPreviewDocumentCompleted(object sender, WebBrowserDocumentCompletedEventArgs e)
        {
            if (!legacyPreviewScrollPending || preview == null || preview.Document == null || preview.Document.Window == null) return;
            int x = legacyPreviewScrollX;
            int y = legacyPreviewScrollY;
            legacyPreviewScrollPending = false;
            try { preview.Document.Window.ScrollTo(x, y); }
            catch { }
        }
        private void OnPreviewWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (string.IsNullOrEmpty(message)) return;

            int first = message.IndexOf('|');
            int second = message.IndexOf('|', first + 1);
            if (first <= 0 || second <= first) return;
            string command = message.Substring(0, first);
            bool switchEdit = command.StartsWith("switch:", StringComparison.Ordinal);
            bool rerender = string.Equals(command, "finish", StringComparison.Ordinal) || string.Equals(command, "save", StringComparison.Ordinal) || switchEdit;
            if (!rerender && !string.Equals(command, "autosync", StringComparison.Ordinal)) return;
            if (switchEdit)
            {
                pendingPreviewEditBlockId = -1;
                pendingPreviewEditStartLine = -1;
                string target = command.Substring("switch:".Length);
                string[] parts = target.Split(':');
                int targetId;
                if (parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out targetId)) pendingPreviewEditBlockId = targetId;
                int targetLine;
                if (parts.Length > 1 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out targetLine)) pendingPreviewEditStartLine = targetLine;
            }
            int id;
            if (!int.TryParse(message.Substring(first + 1, second - first - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
            string encoded = message.Substring(second + 1);
            string source;
            try { source = Uri.UnescapeDataString(encoded); }
            catch { source = encoded; }
            ReplacePreviewBlockSource(id, source, rerender);
            if (string.Equals(command, "save", StringComparison.Ordinal)) Save();
        }

        private void ReplacePreviewBlockSource(int id, string source, bool rerender)
        {
            MarkdownEditBlock block = null;
            for (int i = 0; i < previewBlocks.Count; i++)
            {
                if (previewBlocks[i].Id == id) { block = previewBlocks[i]; break; }
            }
            if (block == null) return;

            var lines = new List<string>(editor.Lines);
            if (editor.TextLength == 0 && lines.Count == 1 && lines[0].Length == 0) lines.Clear();
            if (block.StartLine < 0 || block.StartLine > lines.Count) return;
            int removeCount = Math.Max(0, Math.Min(lines.Count - block.StartLine, block.EndLine - block.StartLine + 1));
            if (removeCount > 0) lines.RemoveRange(block.StartLine, removeCount);

            string normalized = NormalizeMarkdownNewlines(source ?? string.Empty);
            string[] insertedLines = normalized.Length > 0 ? normalized.Split('\n') : new string[] { string.Empty };
            lines.InsertRange(block.StartLine, insertedLines);
            block.Source = normalized.Replace("\n", Environment.NewLine);
            block.EndLine = block.StartLine + insertedLines.Length - 1;

            formattingEditor = true;
            try
            {
                editor.Lines = lines.ToArray();
            }
            finally
            {
                formattingEditor = false;
            }

            dirty = true;
            UpdateActiveDocumentState();
            if (rerender)
            {
                TryAutoSaveCurrentFile();
                RenderAllNow();
                ApplyEditorHighlighting();
            }
            else
            {
                QueueAutoSave();
                QueueOutlineRefresh();
            }
            UpdateStatus();
        }

        private void QueueAutoSave()
        {
            if (autoSaveTimer == null) { TryAutoSaveCurrentFile(); return; }
            autoSaveTimer.Stop();
            autoSaveTimer.Start();
        }

        private void QueueOutlineRefresh()
        {
            if (outlineRefreshTimer == null) { UpdateOutline(); return; }
            outlineRefreshTimer.Stop();
            outlineRefreshTimer.Start();
        }

        private void FlushDeferredDocumentWork()
        {
            if (autoSaveTimer != null && autoSaveTimer.Enabled)
            {
                autoSaveTimer.Stop();
                TryAutoSaveCurrentFile();
            }
            if (outlineRefreshTimer != null && outlineRefreshTimer.Enabled)
            {
                outlineRefreshTimer.Stop();
                UpdateOutline();
            }
            UpdateStatus();
        }

        private bool TryAutoSaveCurrentFile()
        {
            if (string.IsNullOrWhiteSpace(currentFile)) return false;
            try
            {
                File.WriteAllText(currentFile, editor.Text, new UTF8Encoding(false));
                dirty = false;
                UpdateActiveDocumentState();
                return true;
            }
            catch
            {
                dirty = true;
                return false;
            }
        }
        private string BuildMermaidScript()
        {
            string theme = darkMode ? "dark" : "default";
            return "<script src=\"https://cdn.jsdelivr.net/npm/mermaid@10/dist/mermaid.min.js\"></script>" +
                "<script>document.addEventListener('DOMContentLoaded',function(){if(window.mermaid){mermaid.initialize({startOnLoad:true,theme:'" + theme + "',securityLevel:'loose'});}});</script>";
        }
        private string BuildCodeCopyScript()
        {
            return "<script>(function(){" +
                "function setState(btn,ok){btn.classList.remove('copied','failed');btn.classList.add(ok?'copied':'failed');btn.setAttribute('aria-label',ok?'已复制':'复制失败');btn.setAttribute('title',ok?'已复制':'复制失败');setTimeout(function(){btn.classList.remove('copied','failed');btn.setAttribute('aria-label','复制代码');btn.setAttribute('title','复制代码');},1200);}" +
                "function fallback(text){var ta=document.createElement('textarea');ta.value=text;ta.setAttribute('readonly','');ta.style.position='fixed';ta.style.left='-9999px';ta.style.top='0';document.body.appendChild(ta);ta.focus();ta.select();var ok=false;try{ok=document.execCommand('copy');}catch(e){ok=false;}document.body.removeChild(ta);return ok;}" +
                "function copyText(text,done){if(navigator.clipboard&&navigator.clipboard.writeText){navigator.clipboard.writeText(text).then(function(){done(true);},function(){done(fallback(text));});return;}done(fallback(text));}" +
                "document.addEventListener('click',function(e){var target=e.target;if(!target||!target.closest)return;var btn=target.closest('.copy-code');if(!btn)return;e.preventDefault();if(e.stopImmediatePropagation)e.stopImmediatePropagation();else e.stopPropagation();var block=btn.closest('.code-block');var code=block?block.querySelector('pre code'):null;copyText(code?code.textContent:'',function(ok){setState(btn,ok);});},true);" +
                "})();</script>";
        }
        private string BuildInteractivePreviewDocument(string markdown)
        {
            string bg = darkMode ? "#0d1117" : "#eef2f6";
            string text = darkMode ? "#d8dee9" : "#17202b";
            string muted = darkMode ? "#9aa7b8" : "#536274";
            string line = darkMode ? "#273241" : "#d7e0ea";
            string code = darkMode ? "#151b23" : "#f4f7fa";
            string codeBlock = darkMode ? "#111821" : "#f8fafc";
            string codeToolbar = darkMode ? "#151e29" : "#eef3f8";
            string codeInline = darkMode ? "#182230" : "#eef4f8";
            string codeButton = darkMode ? "#182230" : "#ffffff";
            string codeButtonHover = darkMode ? "#223045" : "#e6edf5";
            string codeShadow = darkMode ? "none" : "0 8px 18px rgba(31,42,55,.06)";
            string codeInk = darkMode ? "#d4dce8" : "#24292f";
            string inlineCodeInk = darkMode ? "#d7e2ef" : "#17202b";
            string codeChromeText = darkMode ? "#aebacd" : "#57606a";            string hlKeyword = darkMode ? "#c586c0" : "#0000ff";
            string hlString = darkMode ? "#ce9178" : "#a31515";
            string hlComment = darkMode ? "#6a9955" : "#008000";
            string hlNumber = darkMode ? "#b5cea8" : "#098658";
            string hlFunction = darkMode ? "#dcdcaa" : "#795e26";
            string hlClass = darkMode ? "#4ec9b0" : "#267f99";
            string hlDecorator = darkMode ? "#d7ba7d" : "#af00db";
            string accent = darkMode ? "#8cc7ff" : "#0f766e";
            string hover = darkMode ? "rgba(148,163,184,.055)" : "rgba(15,118,110,.07)";
            string active = darkMode ? "rgba(148,163,184,.10)" : "rgba(226,232,240,.88)";
            string editorSelection = darkMode ? "rgba(140,199,255,.24)" : "rgba(15,118,110,.18)";
            string markBg = darkMode ? "#463918" : "#fef3c7";
            string markText = darkMode ? "#f6e6a8" : "#1f2937";
            string searchHitBg = darkMode ? "#624415" : "#fde68a";
            string searchHitText = darkMode ? "#ffe7a3" : "#111827";
            string searchHitActiveBg = darkMode ? "#b36a18" : "#f97316";            string baseHref = GetBaseHref();
            string baseTag = string.IsNullOrEmpty(baseHref) ? string.Empty : "<base href=\"" + HtmlAttribute(baseHref) + "\">";
            string previewScrollKey = GetPreviewScrollKey();
            bool autoScrollSearchHit = scrollToSearchHitOnRender && activeSearchHitIndex >= 0;
            int pendingEditBlockId = pendingPreviewEditBlockId;
            int pendingEditStartLine = pendingPreviewEditStartLine;
            pendingPreviewEditBlockId = -1;
            pendingPreviewEditStartLine = -1;
            scrollToSearchHitOnRender = false;
            string mathJax =
                "<script>" +
                "window.MathJax={" +
                "tex:{inlineMath:[[\"\\\\(\",\"\\\\)\"],[\"$\",\"$\"]],displayMath:[[\"\\\\[\",\"\\\\]\"],[\"$$\",\"$$\"]],processEscapes:true}," +
                "options:{skipHtmlTags:[\"script\",\"noscript\",\"style\",\"textarea\",\"pre\",\"code\"]}," +
                "chtml:{scale:1,matchFontHeight:false}" +
                "};" +
                "</script>" +
                "<script async src=\"https://cdn.jsdelivr.net/npm/mathjax@3/es5/tex-chtml.js\"></script>";

            var blocks = BuildMarkdownEditBlocks(markdown);
            previewBlocks.Clear();
            previewBlocks.AddRange(blocks);

            var body = new StringBuilder();
            var sources = new StringBuilder();
            sources.Append("{");
            for (int i = 0; i < blocks.Count; i++)
            {
                MarkdownEditBlock block = blocks[i];
                string kind = string.IsNullOrWhiteSpace(block.Kind) ? DetectPreviewUnitKind(block.Source) : block.Kind;
                if (i > 0) sources.Append(",");
                sources.Append("\"").Append(block.Id.ToString(CultureInfo.InvariantCulture)).Append("\":").Append(JavaScriptString(block.Source));
                body.Append("<section class=\"md-edit-unit md-kind-").Append(HtmlAttribute(kind)).Append("\" data-block-id=\"").Append(block.Id.ToString(CultureInfo.InvariantCulture)).Append("\" data-start-line=\"").Append(block.StartLine.ToString(CultureInfo.InvariantCulture)).Append("\" data-end-line=\"").Append(block.EndLine.ToString(CultureInfo.InvariantCulture)).Append("\" data-kind=\"").Append(HtmlAttribute(kind)).Append("\">");
                if (string.Equals(kind, "blank", StringComparison.Ordinal)) body.Append("<div class=\"blank-line\">&nbsp;</div>");
                else body.Append(RenderMarkdownBlockHtml(block.Source));
                body.AppendLine("</section>");
            }
            sources.Append("}");
            if (blocks.Count == 0)
            {
                body.Append("<section class=\"md-edit-unit md-kind-blank empty-doc\" data-block-id=\"0\" data-start-line=\"0\" data-end-line=\"0\" data-kind=\"blank\"><div class=\"blank-line\">点击这里开始写作。</div></section>");
                sources.Clear();
                sources.Append("{\"0\":\"\"}");
                previewBlocks.Add(new MarkdownEditBlock { Id = 0, StartLine = 0, EndLine = 0, Source = string.Empty, Kind = "blank" });
            }

            var script = new StringBuilder();
            script.Append("<script>");
            script.Append("const mdSources=").Append(sources.ToString()).Append(";");
            script.Append("const searchTerm=").Append(JavaScriptString(activeSearchQuery)).Append(";");
            script.Append("const activeSearchHit=").Append(activeSearchHitIndex.ToString(CultureInfo.InvariantCulture)).Append(";");
            script.Append("const autoScrollSearchHit=").Append(autoScrollSearchHit ? "true" : "false").Append(";");
            script.Append("const previewScrollKey=").Append(JavaScriptString(previewScrollKey)).Append(";");
            script.Append("const autoPairing=").Append(autoPairing ? "true" : "false").Append(";");
            script.Append("const pendingEditBlockId=").Append(pendingEditBlockId.ToString(CultureInfo.InvariantCulture)).Append(";");
            script.Append("const pendingEditStartLine=").Append(pendingEditStartLine.ToString(CultureInfo.InvariantCulture)).Append(";");
            script.Append(@"let activeUnit=null;let autosyncTimer=null;let finishing=false;let pendingSwitchUnit=null;let restoreScrollUntil=Date.now()+2200;let suppressScrollMark=false;let userMovedScroll=false;");
            script.Append(@"function esc(s){return String(s||'').replace(/[&<>]/g,function(c){return {'&':'&amp;','<':'&lt;','>':'&gt;'}[c];});}");
            script.Append(@"function unitSource(unit){const id=unit?unit.getAttribute('data-block-id'):'';return mdSources[id]||'';}");
            script.Append(@"function sourceSignature(unit){const value=unitSource(unit).replace(/\s+/g,' ').trim();return value.length?value.slice(0,180):'';}");
            script.Append(@"function getScrollState(){const units=[...document.querySelectorAll('.md-edit-unit')];let anchor=null;for(const u of units){const r=u.getBoundingClientRect();if(r.bottom>=0&&r.top<=window.innerHeight){anchor=u;break;}}if(!anchor&&units.length)anchor=units[0];const top=anchor?anchor.getBoundingClientRect().top:0;return {x:Math.max(0,window.scrollX||0),y:Math.max(0,window.scrollY||0),id:anchor?anchor.getAttribute('data-block-id'):'',line:anchor?anchor.getAttribute('data-start-line'):'',top:top,kind:anchor?anchor.getAttribute('data-kind'):'',source:anchor?sourceSignature(anchor):''};}");
            script.Append(@"function writeScrollState(key,state){if(!key||!window.sessionStorage)return;try{sessionStorage.setItem(key,JSON.stringify(state));}catch(e){}}");
            script.Append(@"function saveScrollState(extraKey){const state=getScrollState();writeScrollState(previewScrollKey,state);if(extraKey&&extraKey!==previewScrollKey)writeScrollState(extraKey,state);return true;}window.MDreaderSaveScrollState=saveScrollState;");
            script.Append(@"function findUnitByAttr(name,value){const units=document.querySelectorAll('.md-edit-unit');const expected=String(value);for(const u of units){if(u.getAttribute(name)===expected)return u;}return null;}");
            script.Append(@"function findUnitBySource(state){if(!state||!state.source)return null;const units=document.querySelectorAll('.md-edit-unit');for(const u of units){if(state.kind&&u.getAttribute('data-kind')!==state.kind)continue;if(sourceSignature(u)===state.source)return u;}return null;}");
            script.Append(@"function findUnitNearLine(value){const line=Number(value);if(!Number.isFinite(line))return null;let best=null;let bestDistance=Number.MAX_VALUE;const units=document.querySelectorAll('.md-edit-unit');for(const u of units){const start=Number(u.getAttribute('data-start-line'));if(!Number.isFinite(start))continue;const distance=Math.abs(start-line);if(distance<bestDistance){best=u;bestDistance=distance;}}return best;}");
            script.Append(@"function unitStartLine(unit){return unit?(unit.getAttribute('data-start-line')||'-1'):'-1';}function switchCommandFor(unit){return 'switch:'+(unit?(unit.getAttribute('data-block-id')||'-1'):'-1')+':'+unitStartLine(unit);}function rememberSwitchTargetFromEvent(e){const target=e.target;if(!target||!target.closest)return;if(target.closest('textarea,.copy-code,.image-lightbox')||target.tagName==='IMG')return;const unit=target.closest('.md-edit-unit');if(unit&&activeUnit&&activeUnit!==unit)pendingSwitchUnit=unit;}");
            script.Append(@"function programmaticScrollTo(x,y){suppressScrollMark=true;window.scrollTo(Math.max(0,Number(x)||0),Math.max(0,Number(y)||0));setTimeout(function(){suppressScrollMark=false;},0);}");
            script.Append(@"function restoreScrollState(){if(autoScrollSearchHit||!previewScrollKey||!window.sessionStorage)return false;let state=null;try{state=JSON.parse(sessionStorage.getItem(previewScrollKey)||'null');}catch(e){state=null;}if(!state)return false;let target=null;if(state.line!==undefined&&state.line!==null&&state.line!=='')target=findUnitByAttr('data-start-line',state.line);if(target&&state.source&&sourceSignature(target)!==state.source)target=null;if(!target)target=findUnitBySource(state);if(!target&&state.id!==undefined&&state.id!==null&&state.id!==''){target=findUnitByAttr('data-block-id',state.id);if(target&&state.source&&sourceSignature(target)!==state.source)target=null;}if(!target)target=findUnitNearLine(state.line);if(target){const currentTop=target.getBoundingClientRect().top;const targetTop=Number(state.top)||0;programmaticScrollTo(state.x,Math.max(0,window.scrollY+currentTop-targetTop));return true;}if(Number.isFinite(Number(state.y))){programmaticScrollTo(state.x,Number(state.y));return true;}return false;}");
            script.Append(@"let scrollSaveTimer=null;function scheduleScrollStateSave(){if(scrollSaveTimer)return;scrollSaveTimer=setTimeout(function(){scrollSaveTimer=null;saveScrollState();},120);}");
            script.Append(@"function markUserScroll(){if(!suppressScrollMark)userMovedScroll=true;}");
            script.Append(@"function scheduleRestoreScroll(){if(userMovedScroll||Date.now()>restoreScrollUntil)return;requestAnimationFrame(function(){restoreScrollState();});}");
            script.Append(@"function saveAfterProgrammaticScroll(){setTimeout(saveScrollState,80);setTimeout(saveScrollState,260);setTimeout(saveScrollState,620);}");
            script.Append(@"function send(kind,id,value){saveScrollState();if(window.chrome&&chrome.webview){chrome.webview.postMessage(kind+'|'+id+'|'+encodeURIComponent(value||''));}}");
            script.Append(@"function fit(ta){ta.style.height='auto';ta.style.height=Math.max(28,ta.scrollHeight+2)+'px';}");
            script.Append(@"function queueSync(id,ta){clearTimeout(autosyncTimer);autosyncTimer=setTimeout(function(){send('autosync',id,ta.value);},240);}");
            script.Append(@"function finishUnit(id,ta,kind){if(finishing)return;finishing=true;clearTimeout(autosyncTimer);send(kind||'finish',id,ta.value);}");
            script.Append(@"function keepUnitPosition(unit,beforeTop){if(!unit)return;const afterTop=unit.getBoundingClientRect().top;programmaticScrollTo(window.scrollX,window.scrollY+afterTop-beforeTop);}");
            script.Append(@"function sourceClass(unit){const kind=unit.getAttribute('data-kind')||'paragraph';return 'md-line-editor md-source-'+kind;}");
            script.Append(@"function insertText(ta,value,caretOffset){const start=ta.selectionStart;const end=ta.selectionEnd;ta.value=ta.value.slice(0,start)+value+ta.value.slice(end);const pos=start+(caretOffset==null?value.length:caretOffset);ta.setSelectionRange(pos,pos);fit(ta);queueSync(ta.getAttribute('data-block-id'),ta);}");
            script.Append(@"function openUnit(unit){if(activeUnit&&activeUnit!==unit){const current=activeUnit.querySelector('textarea');if(current){pendingSwitchUnit=unit;finishUnit(activeUnit.getAttribute('data-block-id'),current,switchCommandFor(unit));return;}}if(unit.classList.contains('editing'))return;saveScrollState();const rect=unit.getBoundingClientRect();const beforeTop=rect.top;const beforeHeight=Math.ceil(rect.height);const id=unit.getAttribute('data-block-id');const src=mdSources[id]||'';activeUnit=unit;unit.classList.add('editing');if(beforeHeight>0){unit.style.minHeight=beforeHeight+'px';unit.setAttribute('data-edit-min-height',String(beforeHeight));}unit.textContent='';const ta=document.createElement('textarea');ta.className=sourceClass(unit);ta.setAttribute('data-block-id',id);ta.setAttribute('spellcheck','false');ta.setAttribute('autocomplete','off');ta.setAttribute('rows','1');ta.value=src;unit.appendChild(ta);fit(ta);try{ta.focus({preventScroll:true});}catch(e){ta.focus();}ta.setSelectionRange(ta.value.length,ta.value.length);keepUnitPosition(unit,beforeTop);requestAnimationFrame(function(){keepUnitPosition(unit,beforeTop);});setTimeout(function(){keepUnitPosition(unit,beforeTop);saveScrollState();},30);ta.addEventListener('input',function(){mdSources[id]=ta.value;fit(ta);if(ta.value.indexOf(String.fromCharCode(10))>=0){finishUnit(id,ta,'finish');return;}queueSync(id,ta);});ta.addEventListener('blur',function(){setTimeout(function(){if(activeUnit===unit&&!finishing){const next=pendingSwitchUnit;pendingSwitchUnit=null;finishUnit(id,ta,next?switchCommandFor(next):'finish');}},20);});ta.addEventListener('keydown',function(e){if((e.ctrlKey||e.metaKey)&&String(e.key).toLowerCase()==='s'){e.preventDefault();finishUnit(id,ta,'save');return;}if(e.key==='Escape'||(e.ctrlKey&&e.key==='Enter')){e.preventDefault();finishUnit(id,ta,'finish');return;}if(e.key==='Tab'){e.preventDefault();insertText(ta,'    ');return;}if(e.key==='Enter'){setTimeout(function(){finishUnit(id,ta,'finish');},0);return;}if(!autoPairing||e.ctrlKey||e.altKey||e.metaKey||e.key.length!==1)return;const pairs={'(':')','[':']','{':'}','`':'`','$':'$'};pairs[String.fromCharCode(34)]=String.fromCharCode(34);pairs[String.fromCharCode(39)]=String.fromCharCode(39);const close=pairs[e.key];if(close){e.preventDefault();const start=ta.selectionStart;const end=ta.selectionEnd;const selected=ta.value.slice(start,end);ta.value=ta.value.slice(0,start)+e.key+selected+close+ta.value.slice(end);const pos=start+1+selected.length;ta.setSelectionRange(pos,pos);mdSources[id]=ta.value;fit(ta);queueSync(id,ta);return;}const closers=')]}'+String.fromCharCode(34)+String.fromCharCode(39)+'`$';if(closers.indexOf(e.key)>=0&&ta.selectionStart===ta.selectionEnd&&ta.value.charAt(ta.selectionStart)===e.key){e.preventDefault();ta.setSelectionRange(ta.selectionStart+1,ta.selectionStart+1);}});}");
            script.Append(@"function closeLightbox(){const old=document.querySelector('.image-lightbox');if(old&&old.parentNode)old.parentNode.removeChild(old);}");
            script.Append(@"function openImageLightbox(img){closeLightbox();const box=document.createElement('div');box.className='image-lightbox';const clone=document.createElement('img');clone.src=img.currentSrc||img.src;clone.alt=img.alt||'';box.appendChild(clone);box.addEventListener('click',closeLightbox);document.body.appendChild(box);}");
            script.Append(@"document.addEventListener('keydown',function(e){if(e.key==='Escape')closeLightbox();});");
            script.Append(@"document.addEventListener('error',function(e){const img=e.target;if(!img||img.tagName!=='IMG'||img.classList.contains('missing-image'))return;img.classList.add('missing-image');const note=document.createElement('span');note.className='missing-image-note';note.textContent='图片无法加载：'+(img.getAttribute('src')||'');img.insertAdjacentElement('afterend',note);img.style.display='none';scheduleRestoreScroll();},true);");
            script.Append(@"document.addEventListener('pointerdown',rememberSwitchTargetFromEvent,true);document.addEventListener('mousedown',rememberSwitchTargetFromEvent,true);document.addEventListener('click',function(e){if(e.target.closest('textarea'))return;if(e.target.tagName==='IMG'){e.preventDefault();e.stopPropagation();openImageLightbox(e.target);return;}const unit=e.target.closest('.md-edit-unit');if(unit){e.preventDefault();openUnit(unit);}});");
            script.Append(@"window.scrollToMarkdownLine=function(line){const units=[...document.querySelectorAll('.md-edit-unit')];let target=null;for(const u of units){if(parseInt(u.getAttribute('data-start-line'),10)<=line)target=u;}if(target){target.scrollIntoView({behavior:'smooth',block:'center'});target.classList.add('jump-flash');setTimeout(()=>target.classList.remove('jump-flash'),900);saveAfterProgrammaticScroll();}};");
            script.Append(@"function highlightSearch(){if(!searchTerm)return;const root=document.querySelector('.page');if(!root)return;const lower=searchTerm.toLowerCase();const walker=document.createTreeWalker(root,NodeFilter.SHOW_TEXT,{acceptNode:function(n){if(!n.nodeValue||n.nodeValue.toLowerCase().indexOf(lower)<0)return NodeFilter.FILTER_REJECT;const p=n.parentElement;if(!p||p.closest('script,style,textarea,pre,code,.mermaid'))return NodeFilter.FILTER_REJECT;return NodeFilter.FILTER_ACCEPT;}});const nodes=[];let node;while(node=walker.nextNode())nodes.push(node);let hit=0;for(const n of nodes){const value=n.nodeValue;const lowerValue=value.toLowerCase();const frag=document.createDocumentFragment();let pos=0;while(true){const at=lowerValue.indexOf(lower,pos);if(at<0)break;if(at>pos)frag.appendChild(document.createTextNode(value.slice(pos,at)));const mark=document.createElement('mark');mark.className='search-hit'+(hit===activeSearchHit?' search-hit-active':'');mark.setAttribute('data-hit-index',hit);mark.textContent=value.slice(at,at+searchTerm.length);frag.appendChild(mark);pos=at+searchTerm.length;hit++;}if(pos<value.length)frag.appendChild(document.createTextNode(value.slice(pos)));n.parentNode.replaceChild(frag,n);}if(autoScrollSearchHit){const active=document.querySelector('.search-hit-active')||document.querySelector('.search-hit');if(active){active.scrollIntoView({behavior:'smooth',block:'center'});saveAfterProgrammaticScroll();}}else scheduleRestoreScroll();}");
            script.Append(@"window.scrollToSearchHit=function(i){const prev=document.querySelector('.search-hit-active');if(prev)prev.classList.remove('search-hit-active');const hit=document.querySelector('.search-hit[data-hit-index='+i+']');if(hit){hit.classList.add('search-hit-active');hit.scrollIntoView({behavior:'smooth',block:'center'});saveAfterProgrammaticScroll();}};");
            script.Append(@"function openPendingEditUnit(){if(pendingEditBlockId<0&&pendingEditStartLine<0)return;let unit=null;if(pendingEditBlockId>=0)unit=findUnitByAttr('data-block-id',pendingEditBlockId);if(unit&&pendingEditStartLine>=0&&unit.getAttribute('data-start-line')!==String(pendingEditStartLine))unit=null;if(!unit&&pendingEditStartLine>=0)unit=findUnitByAttr('data-start-line',pendingEditStartLine);if(!unit&&pendingEditStartLine>=0)unit=findUnitNearLine(pendingEditStartLine);if(unit){userMovedScroll=false;openUnit(unit);}}requestAnimationFrame(openPendingEditUnit);setTimeout(openPendingEditUnit,30);setTimeout(openPendingEditUnit,120);");
            script.Append(@"setTimeout(function(){highlightSearch();scheduleRestoreScroll();},60);window.addEventListener('scroll',function(){if(!suppressScrollMark)scheduleScrollStateSave();},{passive:true});window.addEventListener('wheel',markUserScroll,{passive:true});window.addEventListener('touchstart',markUserScroll,{passive:true});window.addEventListener('keydown',function(e){const active=document.activeElement;if(active&&active.tagName==='TEXTAREA')return;const keys='PageDown PageUp End Home ArrowDown ArrowUp Space';if(keys.indexOf(e.key)>=0)markUserScroll();},true);window.addEventListener('beforeunload',saveScrollState);window.addEventListener('load',function(){scheduleRestoreScroll();setTimeout(scheduleRestoreScroll,320);setTimeout(scheduleRestoreScroll,900);});if(window.ResizeObserver){const ro=new ResizeObserver(function(){scheduleRestoreScroll();});ro.observe(document.body);}restoreScrollState();requestAnimationFrame(restoreScrollState);setTimeout(restoreScrollState,80);setTimeout(restoreScrollState,260);setTimeout(scheduleRestoreScroll,900);");
            script.Append("</script>");

            return "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">" + baseTag + "<style>" +
                "html,body{min-height:100%;background:" + bg + ";}html{-ms-text-size-adjust:100%;scrollbar-color:" + line + " " + bg + ";}body{font-family:'Microsoft YaHei','Microsoft YaHei UI','Segoe UI',Arial,sans-serif;font-size:" + CssSize(18f) + ";line-height:1.78;margin:0;color:" + text + ";background:" + bg + ";color-scheme:" + (darkMode ? "dark" : "light") + ";}" +
                "::-webkit-scrollbar{width:12px;height:12px;}::-webkit-scrollbar-track{background:" + bg + ";}::-webkit-scrollbar-thumb{background:" + line + ";border:3px solid " + bg + ";border-radius:8px;}" +
                ".page{max-width:980px;margin:0 auto;padding:42px 48px 86px;box-sizing:border-box;}" +
                ".md-edit-unit{display:block;position:relative;box-sizing:border-box;cursor:text;border-radius:4px;padding:0 6px;margin:2px 0;min-height:24px;}" +
                ".md-edit-unit:hover{background:" + hover + ";}.md-edit-unit.editing{background:transparent;}.md-edit-unit.jump-flash{background:" + hover + ";}" +
                ".md-kind-heading1{margin:24px 0 14px;}.md-kind-heading2{margin:18px 0 10px;}.md-kind-heading3,.md-kind-heading4,.md-kind-heading5,.md-kind-heading6{margin:12px 0 6px;}.md-kind-list{margin:4px 0;}.md-kind-quote{margin:4px 0;}.md-kind-table,.md-kind-codeblock,.md-kind-mathblock{margin:12px 0;}.md-kind-rule{margin:24px 0;padding:8px 6px;}.md-kind-blank{height:16px;min-height:16px;}.blank-line{height:16px;color:" + muted + ";}" +
                ".md-line-editor{display:block;width:100%;border:0;outline:0;resize:none;overflow:hidden;box-sizing:border-box;padding:0;background:transparent;color:" + text + ";caret-color:" + accent + ";font:" + CssSize(18f) + "/1.78 'Microsoft YaHei UI','Microsoft YaHei',Arial,sans-serif;tab-size:4;white-space:pre-wrap;}" +
                ".md-line-editor::selection{background:" + editorSelection + ";}.md-source-heading1{font:700 " + CssSize(31f) + "/1.36 'Microsoft YaHei UI','Microsoft YaHei',Arial,sans-serif;color:" + accent + ";}.md-source-heading2{font:700 " + CssSize(24f) + "/1.36 'Microsoft YaHei UI','Microsoft YaHei',Arial,sans-serif;color:" + accent + ";}.md-source-heading3,.md-source-heading4,.md-source-heading5,.md-source-heading6{font:700 " + CssSize(20f) + "/1.36 'Microsoft YaHei UI','Microsoft YaHei',Arial,sans-serif;color:" + accent + ";}.md-source-codeblock,.md-source-table,.md-source-mathblock,.md-source-metadata{font:" + CssSize(16f) + "/1.65 Consolas,'Cascadia Mono','Microsoft YaHei UI',monospace;color:" + text + ";}.md-kind-quote.editing{border-left:4px solid " + accent + ";background:" + code + ";padding:10px 15px;border-radius:0 4px 4px 0;}.md-kind-quote.editing .md-line-editor{color:" + muted + ";}.md-kind-codeblock.editing,.md-kind-table.editing,.md-kind-mathblock.editing,.md-kind-metadata.editing{background:" + code + ";border:1px solid " + line + ";border-radius:6px;padding:12px 14px;}" +
                "h1,h2,h3,h4,h5,h6{font-weight:700;line-height:1.36;margin:0;color:" + text + ";word-break:break-word;}" +
                "h1{font-size:" + CssSize(31f) + ";padding-bottom:12px;border-bottom:1px solid " + line + ";}h2{font-size:" + CssSize(24f) + ";}h3{font-size:" + CssSize(20f) + ";}h4,h5,h6{font-size:" + CssSize(18f) + ";}" +
                "p{margin:0;}a{color:" + accent + ";text-decoration:none;}a:hover{text-decoration:underline;}" +
                "blockquote{border-left:4px solid " + accent + ";color:" + muted + ";background:" + code + ";margin:0;padding:10px 15px;}blockquote p{margin:0;}" +
                "ul,ol{margin:0 0 0 1.45em;padding:0;}li{margin:0;}" +
                ".code-block{position:relative;background:" + codeBlock + ";border:1px solid " + line + ";border-radius:8px;margin:0;overflow:hidden;box-shadow:" + codeShadow + ";}" +
                ".code-block-toolbar{display:flex;align-items:center;justify-content:space-between;gap:12px;background:" + codeToolbar + ";border-bottom:1px solid " + line + ";padding:7px 10px 7px 13px;}" +
                ".code-block-title{font:600 12px/1.2 'Segoe UI','Microsoft YaHei UI',Arial,sans-serif;color:" + muted + ";}.code-block-actions{display:flex;align-items:center;gap:8px;margin-left:auto;}" +
                ".code-block-language{font:600 12px/1.2 'Segoe UI','Microsoft YaHei UI',Arial,sans-serif;color:" + codeChromeText + ";background:" + codeButton + ";border:1px solid " + line + ";border-radius:999px;padding:4px 8px;letter-spacing:.02em;text-transform:uppercase;}" +
                ".copy-code{position:relative;display:inline-flex;align-items:center;justify-content:center;width:28px;height:28px;min-width:28px;padding:0;border:1px solid " + line + ";border-radius:6px;background:" + codeButton + ";color:" + muted + ";cursor:pointer;}" +
                ".copy-code:hover{background:" + codeButtonHover + ";color:" + text + ";}.copy-code.copied{border-color:" + accent + ";color:" + accent + ";}.copy-code.failed{border-color:#dc2626;color:#dc2626;}" +
                ".copy-icon{position:relative;display:block;width:18px;height:18px;}.copy-icon:before,.copy-icon:after{content:'';position:absolute;box-sizing:border-box;width:12px;height:14px;border:2px solid currentColor;border-radius:4px;background:" + codeButton + ";}.copy-icon:before{left:2px;top:4px;opacity:.82;}.copy-icon:after{left:5px;top:1px;}.copy-code:hover .copy-icon:before,.copy-code:hover .copy-icon:after{background:" + codeButtonHover + ";}.copy-code.copied .copy-icon:before{display:none;}.copy-code.copied .copy-icon:after{width:14px;height:8px;border:0;border-left:2px solid currentColor;border-bottom:2px solid currentColor;border-radius:0;background:transparent;transform:rotate(-45deg);left:3px;top:4px;}" +
                ".code-block pre{background:transparent;border:0;border-radius:0;margin:0;padding:18px 20px;overflow:auto;line-height:1.65;tab-size:4;color:" + codeInk + ";font-family:'Cascadia Mono',Consolas,'Courier New',monospace;font-size:" + CssSize(15f) + ";}" +
                "pre{background:" + codeBlock + ";border:1px solid rgba(148,163,184,.28);border-radius:8px;margin:0;padding:18px 20px;overflow:auto;line-height:1.65;tab-size:4;color:" + codeInk + ";}" +
                "code{background:" + codeInline + ";border:1px solid " + line + ";border-radius:4px;padding:2px 5px;font-family:'Cascadia Mono',Consolas,monospace;font-size:" + CssSize(15f) + ";color:" + inlineCodeInk + ";}.code-block code,pre code{border:0;padding:0;background:transparent;color:inherit;}" +
                ".hl-keyword{color:" + hlKeyword + ";font-weight:600;}.hl-string{color:" + hlString + ";}.hl-comment{color:" + hlComment + ";font-style:italic;}.hl-number{color:" + hlNumber + ";}.hl-function,.hl-builtin{color:" + hlFunction + ";}.hl-class{color:" + hlClass + ";font-weight:600;}.hl-constant{color:" + hlKeyword + ";}.hl-decorator{color:" + hlDecorator + ";}" +
                ".mermaid{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:0;padding:16px;overflow:auto;text-align:center;}" +
                ".table-wrap{overflow-x:auto;margin:0;}table{border-collapse:collapse;min-width:100%;font-size:" + CssSize(16f) + ";}th,td{border:1px solid " + line + ";padding:10px 12px;text-align:left;vertical-align:top;}th{background:" + code + ";font-weight:700;}" +
                ".toc{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:0;padding:14px 16px;}.toc strong{display:block;margin-bottom:8px;}.toc ul{list-style:none;margin:0;padding:0;}.toc li{margin:4px 0;}" +
                ".front-matter{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:0;padding:10px 12px;}.front-matter summary{cursor:pointer;color:" + muted + ";font-weight:700;}.front-matter pre{border:0;margin:8px 0 0;padding:0;}" +
                ".alert{border:1px solid " + line + ";border-left:5px solid " + accent + ";border-radius:6px;background:" + code + ";margin:0;padding:12px 14px;}.alert strong{display:block;margin-bottom:4px;}.alert-warning,.alert-caution{border-left-color:#d97706;}" +
                ".math-block,.math-inline{font-family:Cambria Math,'Times New Roman',serif;}.math-block{margin:0;padding:6px 0;white-space:pre-wrap;text-align:center;overflow-x:auto;}.math-inline{padding:0 2px;}.mjx-container{font-size:112%;line-height:1.35;}" +
                ".footnotes{border-top:1px solid " + line + ";margin-top:18px;padding-top:12px;color:" + muted + ";}.footnotes h2{font-size:" + CssSize(18f) + ";}.footnote-back{font-size:0.9em;}mark{background:" + markBg + ";color:" + markText + ";padding:1px 3px;border-radius:3px;}" +
                "img{max-width:100%;height:auto;border-radius:6px;cursor:zoom-in;}hr{border:0;height:1px;background:linear-gradient(90deg,transparent 0," + line + " 14%," + line + " 86%,transparent 100%);margin:0;border-radius:999px;}input[type=checkbox]{vertical-align:middle;margin-right:7px;}" +
                ".image-lightbox{position:fixed;z-index:9999;left:0;top:0;right:0;bottom:0;background:rgba(10,14,20,.82);display:flex;align-items:center;justify-content:center;padding:32px;box-sizing:border-box;}.image-lightbox img{max-width:96vw;max-height:92vh;border-radius:8px;box-shadow:0 18px 60px rgba(0,0,0,.42);cursor:zoom-out;background:#fff;}" +
                ".missing-image-note{display:inline-block;border:1px dashed #ef4444;color:#fecaca;background:rgba(127,29,29,.24);border-radius:6px;padding:8px 10px;font-size:" + CssSize(14f) + ";line-height:1.5;}" +
                ".search-hit{background:" + searchHitBg + ";color:" + searchHitText + ";border-radius:3px;padding:1px 2px;}.search-hit-active{background:" + searchHitActiveBg + ";color:#fff;}" +
                "</style>" + mathJax + BuildMermaidScript() + BuildCodeCopyScript() + "</head><body><div class=\"page\">" + body.ToString() + "</div>" + script.ToString() + "</body></html>";
        }
        private List<MarkdownEditBlock> BuildMarkdownEditBlocks(string markdown)
        {
            var result = new List<MarkdownEditBlock>();
            string text = NormalizeMarkdownNewlines(markdown);
            if (text.Length == 0) return result;
            string[] lines = text.Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                int start = i;
                int end = i;
                string trimmed = lines[i].Trim();

                if (i == 0 && trimmed == "---" && HasClosingMetadataBlock(lines))
                {
                    while (end + 1 < lines.Length)
                    {
                        end++;
                        if (lines[end].Trim() == "---") break;
                    }
                }
                else if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    while (end + 1 < lines.Length)
                    {
                        end++;
                        if (lines[end].TrimStart().StartsWith("```", StringComparison.Ordinal)) break;
                    }
                }
                else if (trimmed == "$$")
                {
                    while (end + 1 < lines.Length)
                    {
                        end++;
                        if (lines[end].Trim() == "$$") break;
                    }
                }
                else if (IsTableAt(lines, i))
                {
                    end = i + 1;
                    while (end + 1 < lines.Length && IsPotentialTableRow(lines[end + 1])) end++;
                }

                string source = JoinLines(lines, start, end);
                result.Add(new MarkdownEditBlock { Id = result.Count, StartLine = start, EndLine = end, Source = source, Kind = DetectPreviewUnitKind(source) });
                i = end + 1;
            }
            return result;
        }

        private static bool HasClosingMetadataBlock(string[] lines)
        {
            if (lines == null || lines.Length < 2) return false;
            if (!string.Equals(lines[0].Trim(), "---", StringComparison.Ordinal)) return false;
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.Equals(lines[i].Trim(), "---", StringComparison.Ordinal)) return true;
            }
            return false;
        }
        private string DetectPreviewUnitKind(string source)
        {
            string normalized = NormalizeMarkdownNewlines(source ?? string.Empty);
            if (normalized.Trim().Length == 0) return "blank";
            string[] lines = normalized.Split('\n');
            string first = lines.Length == 0 ? string.Empty : lines[0];
            string trimmed = first.Trim();
            if (trimmed == "---" && lines.Length > 1) return "metadata";
            if (trimmed.StartsWith("```", StringComparison.Ordinal)) return "codeblock";
            if (trimmed == "$$") return "mathblock";
            if (lines.Length > 1 && IsPotentialTableRow(lines[0]) && IsTableSeparatorLine(lines[1])) return "table";
            Match heading = Regex.Match(first, @"^(#{1,6})\s+.+$");
            if (heading.Success) return "heading" + heading.Groups[1].Value.Length.ToString(CultureInfo.InvariantCulture);
            if (Regex.IsMatch(first, @"^\s*([-*+]\s+|\d+\.\s+)")) return "list";
            if (Regex.IsMatch(first, @"^>\s?")) return "quote";
            if (trimmed.Equals("[TOC]", StringComparison.OrdinalIgnoreCase)) return "toc";
            if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,})$")) return "rule";
            return "paragraph";
        }
        private bool IsMarkdownBlockBoundary(string[] lines, int index)
        {
            if (index < 0 || index >= lines.Length) return false;
            string trimmed = lines[index].Trim();
            if (trimmed.Length == 0) return true;
            if (Regex.IsMatch(lines[index], @"^(#{1,6})\s+.+$")) return true;
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed == "$$") return true;
            if (Regex.IsMatch(lines[index], @"^\s*([-*+]\s+|\d+\.\s+)") || Regex.IsMatch(lines[index], @"^>\s?")) return true;
            return IsTableAt(lines, index);
        }

        private bool IsTableAt(string[] lines, int index)
        {
            if (index + 1 >= lines.Length) return false;
            return IsPotentialTableRow(lines[index]) && IsTableSeparatorLine(lines[index + 1]);
        }

        private string JoinLines(string[] lines, int start, int end)
        {
            var builder = new StringBuilder();
            for (int i = start; i <= end && i < lines.Length; i++)
            {
                if (i > start) builder.Append(Environment.NewLine);
                builder.Append(lines[i]);
            }
            return builder.ToString();
        }

        private string RenderMarkdownBlockHtml(string source)
        {
            string html = Markdown.ToHtml(source).Trim();
            var match = Regex.Match(html, "^<div class=\"md-section[^\"]*\">\\s*(.*?)\\s*</div>$", RegexOptions.Singleline);
            return match.Success ? match.Groups[1].Value : html;
        }

        private string NormalizeMarkdownNewlines(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\r\n", "\n").Replace("\r", "\n");
        }

        private string JavaScriptString(string value)
        {
            if (value == null) return "\"\"";
            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\r': break;
                    case '\n': builder.Append("\\n"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 32) builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
            return builder.ToString();
        }
        private string BuildHtmlDocument(string body)
        {
            string bg = darkMode ? "#0d1117" : "#eef2f6";
            string panel = darkMode ? "#141b24" : "#ffffff";
            string text = darkMode ? "#d8dee9" : "#17202b";
            string muted = darkMode ? "#9aa7b8" : "#536274";
            string line = darkMode ? "#273241" : "#d7e0ea";
            string code = darkMode ? "#151b23" : "#f4f7fa";
            string codeBlock = darkMode ? "#111821" : "#f8fafc";
            string codeToolbar = darkMode ? "#151e29" : "#eef3f8";
            string codeInline = darkMode ? "#182230" : "#eef4f8";
            string codeButton = darkMode ? "#182230" : "#ffffff";
            string codeButtonHover = darkMode ? "#223045" : "#e6edf5";
            string codeShadow = darkMode ? "none" : "0 8px 18px rgba(31,42,55,.06)";
            string codeInk = darkMode ? "#d4dce8" : "#24292f";
            string inlineCodeInk = darkMode ? "#d7e2ef" : "#17202b";
            string codeChromeText = darkMode ? "#aebacd" : "#57606a";            string hlKeyword = darkMode ? "#c586c0" : "#0000ff";
            string hlString = darkMode ? "#ce9178" : "#a31515";
            string hlComment = darkMode ? "#6a9955" : "#008000";
            string hlNumber = darkMode ? "#b5cea8" : "#098658";
            string hlFunction = darkMode ? "#dcdcaa" : "#795e26";
            string hlClass = darkMode ? "#4ec9b0" : "#267f99";
            string hlDecorator = darkMode ? "#d7ba7d" : "#af00db";
            string accent = darkMode ? "#8cc7ff" : "#0f766e";
            string shadow = darkMode ? "none" : "0 8px 22px rgba(31,42,55,.07)";
            string markBg = darkMode ? "#463918" : "#fef3c7";
            string markText = darkMode ? "#f6e6a8" : "#1f2937";            string baseHref = GetBaseHref();
            string baseTag = string.IsNullOrEmpty(baseHref) ? string.Empty : "<base href=\"" + HtmlAttribute(baseHref) + "\">";
            string mathJax =
                "<script>" +
                "window.MathJax={" +
                "tex:{inlineMath:[[\"\\\\(\",\"\\\\)\"],[\"$\",\"$\"]],displayMath:[[\"\\\\[\",\"\\\\]\"],[\"$$\",\"$$\"]],processEscapes:true}," +
                "options:{skipHtmlTags:[\"script\",\"noscript\",\"style\",\"textarea\",\"pre\",\"code\"]}," +
                "chtml:{scale:1,matchFontHeight:false}" +
                "};" +
                "</script>" +
                "<script async src=\"https://cdn.jsdelivr.net/npm/mathjax@3/es5/tex-chtml.js\"></script>";

            return "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">" + baseTag + "<style>" +
                "html,body{min-height:100%;}html{-ms-text-size-adjust:100%;}body{font-family:'Microsoft YaHei','Microsoft YaHei UI','Segoe UI',Arial,sans-serif;font-size:" + CssSize(18f) + ";line-height:1.86;margin:0;color:" + text + ";background:" + bg + ";}" +
                ".page{max-width:1040px;margin:0 auto;padding:30px 42px 76px;box-sizing:border-box;}" +
                ".md-section{display:block;background:" + panel + ";border:1px solid " + line + ";border-radius:6px;margin:0 0 18px;padding:24px 28px;box-shadow:" + shadow + ";box-sizing:border-box;}" +
                ".md-section-level-1{border-top:4px solid " + accent + ";}" +
                "h1,h2,h3,h4,h5,h6{font-weight:700;line-height:1.36;margin:0 0 13px;color:" + text + ";word-break:break-word;}" +
                "h1{font-size:" + CssSize(31f) + ";padding-bottom:12px;border-bottom:1px solid " + line + ";}h2{font-size:" + CssSize(24f) + ";}h3{font-size:" + CssSize(20f) + ";}h4,h5,h6{font-size:" + CssSize(18f) + ";}" +
                "p{margin:11px 0 0;}a{color:" + accent + ";text-decoration:none;}a:hover{text-decoration:underline;}" +
                "blockquote{border-left:4px solid " + accent + ";color:" + muted + ";background:" + code + ";margin:15px 0 0;padding:11px 15px;}blockquote p{margin:0;}" +
                "ul,ol{margin:11px 0 0 1.45em;padding:0;}li{margin:6px 0;}" +
                ".code-block{position:relative;background:" + codeBlock + ";border:1px solid " + line + ";border-radius:8px;margin:15px 0 0;overflow:hidden;box-shadow:" + codeShadow + ";}" +
                ".code-block-toolbar{display:flex;align-items:center;justify-content:space-between;gap:12px;background:" + codeToolbar + ";border-bottom:1px solid " + line + ";padding:7px 10px 7px 13px;}" +
                ".code-block-title{font:600 12px/1.2 'Segoe UI','Microsoft YaHei UI',Arial,sans-serif;color:" + muted + ";}.code-block-actions{display:flex;align-items:center;gap:8px;margin-left:auto;}" +
                ".code-block-language{font:600 12px/1.2 'Segoe UI','Microsoft YaHei UI',Arial,sans-serif;color:" + codeChromeText + ";background:" + codeButton + ";border:1px solid " + line + ";border-radius:999px;padding:4px 8px;letter-spacing:.02em;text-transform:uppercase;}" +
                ".copy-code{position:relative;display:inline-flex;align-items:center;justify-content:center;width:28px;height:28px;min-width:28px;padding:0;border:1px solid " + line + ";border-radius:6px;background:" + codeButton + ";color:" + muted + ";cursor:pointer;}" +
                ".copy-code:hover{background:" + codeButtonHover + ";color:" + text + ";}.copy-code.copied{border-color:" + accent + ";color:" + accent + ";}.copy-code.failed{border-color:#dc2626;color:#dc2626;}" +
                ".copy-icon{position:relative;display:block;width:18px;height:18px;}.copy-icon:before,.copy-icon:after{content:'';position:absolute;box-sizing:border-box;width:12px;height:14px;border:2px solid currentColor;border-radius:4px;background:" + codeButton + ";}.copy-icon:before{left:2px;top:4px;opacity:.82;}.copy-icon:after{left:5px;top:1px;}.copy-code:hover .copy-icon:before,.copy-code:hover .copy-icon:after{background:" + codeButtonHover + ";}.copy-code.copied .copy-icon:before{display:none;}.copy-code.copied .copy-icon:after{width:14px;height:8px;border:0;border-left:2px solid currentColor;border-bottom:2px solid currentColor;border-radius:0;background:transparent;transform:rotate(-45deg);left:3px;top:4px;}" +
                ".code-block pre{background:transparent;border:0;border-radius:0;margin:0;padding:18px 20px;overflow:auto;line-height:1.65;tab-size:4;color:" + codeInk + ";font-family:'Cascadia Mono',Consolas,'Courier New',monospace;font-size:" + CssSize(15f) + ";}" +
                "pre{background:" + codeBlock + ";border:1px solid rgba(148,163,184,.28);border-radius:8px;margin:15px 0 0;padding:18px 20px;overflow:auto;line-height:1.65;tab-size:4;color:" + codeInk + ";}" +
                "code{background:" + codeInline + ";border:1px solid " + line + ";border-radius:4px;padding:2px 5px;font-family:'Cascadia Mono',Consolas,monospace;font-size:" + CssSize(15f) + ";color:" + inlineCodeInk + ";}.code-block code,pre code{border:0;padding:0;background:transparent;color:inherit;}" +
                ".hl-keyword{color:" + hlKeyword + ";font-weight:600;}.hl-string{color:" + hlString + ";}.hl-comment{color:" + hlComment + ";font-style:italic;}.hl-number{color:" + hlNumber + ";}.hl-function,.hl-builtin{color:" + hlFunction + ";}.hl-class{color:" + hlClass + ";font-weight:600;}.hl-constant{color:" + hlKeyword + ";}.hl-decorator{color:" + hlDecorator + ";}" +
                ".mermaid{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:15px 0 0;padding:16px;overflow:auto;text-align:center;}" +
                ".table-wrap{overflow-x:auto;margin:15px 0 0;}table{border-collapse:collapse;min-width:100%;font-size:" + CssSize(16f) + ";}th,td{border:1px solid " + line + ";padding:10px 12px;text-align:left;vertical-align:top;}th{background:" + code + ";font-weight:700;}" +
                ".toc{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:12px 0 4px;padding:14px 16px;}.toc strong{display:block;margin-bottom:8px;}.toc ul{list-style:none;margin:0;padding:0;}.toc li{margin:4px 0;}.toc-level-2{padding-left:14px;}.toc-level-3,.toc-level-4,.toc-level-5,.toc-level-6{padding-left:28px;color:" + muted + ";}" +
                ".front-matter{background:" + code + ";border:1px solid " + line + ";border-radius:6px;margin:10px 0 0;padding:10px 12px;}.front-matter summary{cursor:pointer;color:" + muted + ";font-weight:700;}.front-matter pre{border:0;margin:8px 0 0;padding:0;}" +
                ".alert{border:1px solid " + line + ";border-left:5px solid " + accent + ";border-radius:6px;background:" + code + ";margin:15px 0 0;padding:12px 14px;}.alert strong{display:block;margin-bottom:4px;}.alert-warning,.alert-caution{border-left-color:#d97706;}" +
                ".math-block,.math-inline{font-family:Cambria Math,'Times New Roman',serif;}.math-block{margin:18px 0 0;padding:6px 0;white-space:pre-wrap;text-align:center;overflow-x:auto;}.math-inline{padding:0 2px;}.mjx-container{font-size:112%;line-height:1.35;}.math-inline .mjx-container{display:inline-block;vertical-align:-.12em;}.math-block .mjx-container{margin:0 auto;}" +
                ".footnotes{border-top:1px solid " + line + ";margin-top:18px;padding-top:12px;color:" + muted + ";}.footnotes h2{font-size:" + CssSize(18f) + ";}.footnote-back{font-size:0.9em;}mark{background:" + markBg + ";color:" + markText + ";padding:1px 3px;border-radius:3px;}" +
                "img{max-width:100%;height:auto;border-radius:6px;}hr{border:0;height:1px;background:linear-gradient(90deg,transparent 0," + line + " 14%," + line + " 86%,transparent 100%);margin:24px 0;border-radius:999px;}input[type=checkbox]{vertical-align:middle;margin-right:7px;}" +
                "</style>" + mathJax + BuildMermaidScript() + BuildCodeCopyScript() + "</head><body><div class=\"page\">" + body + "</div></body></html>";
        }

        private void UpdateOutline()
        {
            int selected = outline.SelectedIndex;
            updatingOutline = true;
            outline.BeginUpdate();
            try
            {
                outline.Items.Clear();
                headingLines.Clear();
                headingLevels.Clear();
                var lines = editor.Lines;
                for (int i = 0; i < lines.Length; i++)
                {
                    var m = Regex.Match(lines[i], @"^(#{1,6})\s+(.+)$");
                    if (!m.Success) continue;
                    int level = m.Groups[1].Value.Length;
                    string title = m.Groups[2].Value.Trim().TrimEnd('#').Trim();
                    outline.Items.Add(title);
                    headingLines.Add(i);
                    headingLevels.Add(level);
                }
                if (outline.Items.Count == 0)
                {
                    outline.Items.Add("暂无标题");
                    headingLevels.Add(1);
                }
                if (selected >= 0 && selected < outline.Items.Count && headingLines.Count > selected) outline.SelectedIndex = selected;
            }
            finally
            {
                outline.EndUpdate();
                updatingOutline = false;
                outline.Invalidate();
            }
        }

        private void DrawOutlineItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color back = selected ? Color.FromArgb(218, 236, 233) : outline.BackColor;
            Color textColor = selected ? Color.FromArgb(13, 91, 82) : outline.ForeColor;
            if (darkMode)
            {
                back = selected ? Color.FromArgb(36, 67, 70) : outline.BackColor;
                textColor = selected ? Color.FromArgb(154, 245, 233) : outline.ForeColor;
            }

            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);

            int level = e.Index < headingLevels.Count ? headingLevels[e.Index] : 1;
            int indent = 14 + Math.Max(0, level - 1) * 15;
            if (level <= 2 && e.Index < headingLines.Count)
            {
                using (var accent = new SolidBrush(darkMode ? Color.FromArgb(110, 231, 216) : Color.FromArgb(15, 118, 110)))
                {
                    e.Graphics.FillRectangle(accent, new Rectangle(e.Bounds.Left + 7, e.Bounds.Top + 8, 3, e.Bounds.Height - 16));
                }
            }

            string text = outline.Items[e.Index].ToString();
            Font font = level <= 2 ? outlineBoldFont : outline.Font;
            var rect = new Rectangle(e.Bounds.Left + indent, e.Bounds.Top, Math.Max(20, e.Bounds.Width - indent - 8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, font, rect, textColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        }

        private void JumpToHeading()
        {
            int index = outline.SelectedIndex;
            if (index < 0 || index >= headingLines.Count) return;
            int line = headingLines[index];
            if (modernPreviewReady && modernPreview != null && modernPreview.CoreWebView2 != null)
            {
                modernPreview.CoreWebView2.ExecuteScriptAsync("window.scrollToMarkdownLine && window.scrollToMarkdownLine(" + line.ToString(CultureInfo.InvariantCulture) + ");");
                modernPreview.Focus();
                return;
            }

            int pos = editor.GetFirstCharIndexFromLine(line);
            if (pos < 0) return;
            editor.SelectionStart = Math.Min(pos, editor.TextLength);
            editor.SelectionLength = 0;
            editor.ScrollToCaret();
        }
        private void OnEditorTextChanged(object sender, EventArgs e)
        {
            if (formattingEditor) return;
            dirty = true;
            UpdateActiveDocumentState();
            if (!string.IsNullOrEmpty(activeSearchQuery)) BuildSearchResults(activeSearchQuery, false);
            RenderAll();
            QueueEditorHighlighting();
            UpdateStatus();
        }

        private void OnEditorSelectionChanged(object sender, EventArgs e)
        {
            if (formattingEditor || editor == null || editor.IsDisposed) return;
            if (typewriterMode) CenterCurrentLine();
            if (!livePreviewMode) return;

            int line = editor.TextLength == 0 ? 0 : editor.GetLineFromCharIndex(Math.Min(editor.SelectionStart, editor.TextLength));
            if (line != lastLivePreviewLine)
            {
                lastLivePreviewLine = line;
                QueueEditorHighlighting();
            }
        }

        private void QueueEditorHighlighting()
        {
            if (highlightTimer == null) return;
            highlightTimer.Stop();
            highlightTimer.Start();
        }
        private void ApplyEditorHighlighting()
        {
            if (editor == null || editor.IsDisposed || formattingEditor) return;
            int selectionStart = Math.Min(editor.SelectionStart, editor.TextLength);
            int selectionLength = Math.Min(editor.SelectionLength, Math.Max(0, editor.TextLength - selectionStart));
            int activeLine = livePreviewMode && editor.TextLength > 0 ? editor.GetLineFromCharIndex(selectionStart) : -1;
            Color normal = editor.ForeColor;
            Color muted = darkMode ? Color.FromArgb(150, 160, 174) : Color.FromArgb(91, 103, 118);
            Color accent = darkMode ? Color.FromArgb(110, 231, 216) : Color.FromArgb(15, 118, 110);
            Color codeText = darkMode ? Color.FromArgb(214, 222, 235) : Color.FromArgb(32, 45, 60);
            Color codeBack = darkMode ? Color.FromArgb(26, 31, 40) : Color.FromArgb(242, 246, 250);
            Color tableBack = darkMode ? Color.FromArgb(29, 36, 45) : Color.FromArgb(247, 250, 252);

            formattingEditor = true;
            SetEditorRedraw(false);
            try
            {
                editor.SelectAll();
                editor.SelectionFont = editorBodyFont;
                editor.SelectionColor = normal;
                editor.SelectionBackColor = editor.BackColor;

                bool inCode = false;
                bool inMath = false;
                string[] lines = editor.Lines;
                for (int i = 0; i < lines.Length; i++)
                {
                    int start = editor.GetFirstCharIndexFromLine(i);
                    if (start < 0) continue;
                    string line = lines[i];
                    int length = line.Length;
                    if (length == 0) continue;
                    string trimmed = line.TrimStart();
                    bool active = livePreviewMode && i == activeLine;

                    if (trimmed == "$$")
                    {
                        if (livePreviewMode && !active) HidePreviewRange(start, length, editor.BackColor);
                        else StyleRange(start, length, editorCodeFont, accent, codeBack);
                        inMath = !inMath;
                        continue;
                    }
                    if (inMath)
                    {
                        StyleRange(start, length, editorCodeFont, codeText, codeBack);
                        continue;
                    }

                    if (trimmed.StartsWith("```"))
                    {
                        if (livePreviewMode && !active) HidePreviewRange(start, length, editor.BackColor);
                        else StyleRange(start, length, editorCodeFont, accent, codeBack);
                        inCode = !inCode;
                        continue;
                    }
                    if (inCode)
                    {
                        StyleRange(start, length, editorCodeFont, codeText, codeBack);
                        continue;
                    }

                    if (livePreviewMode && !active)
                    {
                        StyleLivePreviewLine(start, length, line, normal, muted, accent, codeText, codeBack, tableBack);
                        continue;
                    }

                    var heading = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
                    if (heading.Success)
                    {
                        int level = heading.Groups[1].Value.Length;
                        Font font = level == 1 ? editorHeading1Font : (level == 2 ? editorHeading2Font : editorHeadingFont);
                        StyleRange(start, length, font, accent, editor.BackColor);
                        continue;
                    }

                    if (Regex.IsMatch(line, @"^\[\^([^\]]+)\]:\s+(.+)$"))
                    {
                        StyleRange(start, length, editorCodeFont, muted, tableBack);
                        continue;
                    }

                    if (Regex.IsMatch(line, @"^>\s*\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.IgnoreCase))
                    {
                        StyleRange(start, length, editorHeadingFont, accent, tableBack);
                        continue;
                    }

                    if (line.Trim().Equals("[TOC]", StringComparison.OrdinalIgnoreCase))
                    {
                        StyleRange(start, length, editorHeadingFont, accent, tableBack);
                        continue;
                    }

                    if (line.Contains("|"))
                    {
                        StyleRange(start, length, editorCodeFont, codeText, tableBack);
                        continue;
                    }

                    if (Regex.IsMatch(line, @"^\s*[-*+]\s+|^\s*\d+\.\s+"))
                    {
                        StyleRange(start, length, editorBodyFont, normal, editor.BackColor);
                        int markerLength = Math.Min(length, Math.Max(1, line.IndexOf(' ') + 1));
                        StyleRange(start, markerLength, editorBodyFont, accent, editor.BackColor);
                        continue;
                    }

                    if (Regex.IsMatch(line, @"^>\s?"))
                    {
                        StyleRange(start, length, editorBodyFont, muted, tableBack);
                        continue;
                    }

                    if (Regex.IsMatch(line.Trim(), @"^(-{3,}|\*{3,})$"))
                    {
                        StyleRange(start, length, editorCodeFont, muted, editor.BackColor);
                    }
                }

                editor.Select(selectionStart, selectionLength);
                lastLivePreviewLine = activeLine;
            }
            finally
            {
                SetEditorRedraw(true);
                editor.Invalidate();
                formattingEditor = false;
            }
        }

        private void StyleLivePreviewLine(int start, int length, string line, Color normal, Color muted, Color accent, Color codeText, Color codeBack, Color tableBack)
        {
            Match heading = Regex.Match(line, @"^(\s*)(#{1,6})(\s+)(.+)$");
            if (heading.Success)
            {
                int level = heading.Groups[2].Value.Length;
                Font font = level == 1 ? editorHeading1Font : (level == 2 ? editorHeading2Font : editorHeadingFont);
                StyleRange(start, length, font, accent, editor.BackColor);
                HidePreviewRange(start + heading.Groups[1].Index, heading.Groups[1].Length + heading.Groups[2].Length + heading.Groups[3].Length, editor.BackColor);
                StyleInlineLivePreview(start, line, font, accent, editor.BackColor, codeText, codeBack);
                return;
            }

            if (Regex.IsMatch(line, @"^\[\^([^\]]+)\]:\s+(.+)$"))
            {
                StyleRange(start, length, editorBodyFont, muted, tableBack);
                StyleInlineLivePreview(start, line, editorBodyFont, muted, tableBack, codeText, codeBack);
                return;
            }

            if (Regex.IsMatch(line, @"^>\s*\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.IgnoreCase))
            {
                StyleRange(start, length, editorBoldFont, accent, tableBack);
                Match alert = Regex.Match(line, @"^(>\s*\[!(?:NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*)", RegexOptions.IgnoreCase);
                if (alert.Success) HidePreviewRange(start + alert.Groups[1].Index, alert.Groups[1].Length, tableBack);
                StyleInlineLivePreview(start, line, editorBoldFont, accent, tableBack, codeText, codeBack);
                return;
            }

            if (line.Trim().Equals("[TOC]", StringComparison.OrdinalIgnoreCase))
            {
                StyleRange(start, length, editorBoldFont, accent, tableBack);
                return;
            }

            if (line.Contains("|"))
            {
                StyleRange(start, length, editorCodeFont, codeText, tableBack);
                return;
            }

            Match list = Regex.Match(line, @"^(\s*)([-*+]\s+|\d+\.\s+)(\[[ xX]\]\s+)?(.+)$");
            if (list.Success)
            {
                StyleRange(start, length, editorBodyFont, normal, editor.BackColor);
                StyleRange(start + list.Groups[1].Length, list.Groups[2].Length, editorBodyFont, accent, editor.BackColor);
                if (list.Groups[3].Success) StyleRange(start + list.Groups[3].Index, list.Groups[3].Length, editorBodyFont, muted, editor.BackColor);
                StyleInlineLivePreview(start, line, editorBodyFont, normal, editor.BackColor, codeText, codeBack);
                return;
            }

            Match quote = Regex.Match(line, @"^(>\s?)(.*)$");
            if (quote.Success)
            {
                StyleRange(start, length, editorBodyFont, muted, tableBack);
                HidePreviewRange(start + quote.Groups[1].Index, quote.Groups[1].Length, tableBack);
                StyleInlineLivePreview(start, line, editorBodyFont, muted, tableBack, codeText, codeBack);
                return;
            }

            if (Regex.IsMatch(line.Trim(), @"^(-{3,}|\*{3,})$"))
            {
                StyleRange(start, length, editorCodeFont, muted, editor.BackColor);
                return;
            }

            StyleRange(start, length, editorBodyFont, normal, editor.BackColor);
            StyleInlineLivePreview(start, line, editorBodyFont, normal, editor.BackColor, codeText, codeBack);
        }

        private void StyleInlineLivePreview(int lineStart, string line, Font baseFont, Color baseColor, Color backColor, Color codeText, Color codeBack)
        {
            foreach (Match match in Regex.Matches(line, @"!?\[([^\]]*)\]\(([^)]+)\)"))
            {
                int textStart = lineStart + match.Groups[1].Index;
                int textLength = match.Groups[1].Length;
                HidePreviewRange(lineStart + match.Index, match.Groups[1].Index - match.Index, backColor);
                StyleRange(textStart, textLength, editorLinkFont, darkMode ? Color.FromArgb(110, 231, 216) : Color.FromArgb(15, 118, 110), backColor);
                int tailStart = match.Groups[1].Index + match.Groups[1].Length;
                int tailLength = match.Index + match.Length - tailStart;
                HidePreviewRange(lineStart + tailStart, tailLength, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"(`)([^`]+)(`)"))
            {
                HidePreviewRange(lineStart + match.Groups[1].Index, match.Groups[1].Length, backColor);
                StyleRange(lineStart + match.Groups[2].Index, match.Groups[2].Length, editorCodeFont, codeText, codeBack);
                HidePreviewRange(lineStart + match.Groups[3].Index, match.Groups[3].Length, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"(\*\*|__)(.+?)(\1)"))
            {
                HidePreviewRange(lineStart + match.Groups[1].Index, match.Groups[1].Length, backColor);
                StyleRange(lineStart + match.Groups[2].Index, match.Groups[2].Length, editorBoldFont, baseColor, backColor);
                HidePreviewRange(lineStart + match.Groups[3].Index, match.Groups[3].Length, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"(?<!\*)\*([^*]+)\*(?!\*)|(?<!_)_([^_]+)_(?!_)"))
            {
                Group content = match.Groups[1].Success ? match.Groups[1] : match.Groups[2];
                HidePreviewRange(lineStart + match.Index, content.Index - match.Index, backColor);
                StyleRange(lineStart + content.Index, content.Length, editorItalicFont, baseColor, backColor);
                int endMarkerStart = content.Index + content.Length;
                HidePreviewRange(lineStart + endMarkerStart, match.Index + match.Length - endMarkerStart, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"==([^=]+)=="))
            {
                HidePreviewRange(lineStart + match.Index, 2, backColor);
                StyleRange(lineStart + match.Groups[1].Index, match.Groups[1].Length, baseFont, Color.FromArgb(31, 41, 55), Color.FromArgb(254, 243, 199));
                HidePreviewRange(lineStart + match.Index + match.Length - 2, 2, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"~~([^~]+)~~"))
            {
                HidePreviewRange(lineStart + match.Index, 2, backColor);
                StyleRange(lineStart + match.Groups[1].Index, match.Groups[1].Length, baseFont, baseColor, backColor);
                HidePreviewRange(lineStart + match.Index + match.Length - 2, 2, backColor);
            }

            foreach (Match match in Regex.Matches(line, @"\$([^$]+)\$"))
            {
                HidePreviewRange(lineStart + match.Index, 1, backColor);
                StyleRange(lineStart + match.Groups[1].Index, match.Groups[1].Length, editorCodeFont, codeText, backColor);
                HidePreviewRange(lineStart + match.Index + match.Length - 1, 1, backColor);
            }
        }

        private void HidePreviewRange(int start, int length, Color backColor)
        {
            if (length <= 0) return;
            StyleRange(start, length, editorTinyFont, backColor, backColor);
        }

        private void StyleRange(int start, int length, Font font, Color color, Color backColor)
        {
            if (length <= 0 || start < 0 || start >= editor.TextLength) return;
            length = Math.Min(length, editor.TextLength - start);
            editor.Select(start, length);
            editor.SelectionFont = font;
            editor.SelectionColor = color;
            editor.SelectionBackColor = backColor;
        }

        private void SetEditorRedraw(bool enabled)
        {
            SetControlRedraw(editor, enabled);
        }

        private void SetControlRedraw(Control control, bool enabled)
        {
            if (control == null || !control.IsHandleCreated) return;
            SendMessage(control.Handle, WM_SETREDRAW, enabled ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
        }


        private class MarkdownTableRange
        {
            public int StartLine;
            public int EndLine;
            public int ColumnCount;
            public List<string[]> Rows;
            public string[] Alignments;
        }

        private void InsertTableTemplate()
        {
            var rows = new List<string[]>();
            rows.Add(new string[] { "列 1", "列 2", "列 3" });
            rows.Add(new string[] { "内容", "内容", "内容" });
            rows.Add(new string[] { "内容", "内容", "内容" });
            string table = FormatMarkdownTable(rows, new string[] { string.Empty, string.Empty, string.Empty });
            int insertAt = editor.SelectionStart;
            string prefix = insertAt > 0 && editor.Text[insertAt - 1] != '\n' ? Environment.NewLine + Environment.NewLine : string.Empty;
            string suffix = insertAt < editor.TextLength && editor.Text[insertAt] != '\r' && editor.Text[insertAt] != '\n' ? Environment.NewLine + Environment.NewLine : string.Empty;
            int firstCell = table.IndexOf("内容", StringComparison.Ordinal);
            ReplaceEditorRange(insertAt, editor.SelectionLength, prefix + table + suffix, prefix.Length + Math.Max(0, firstCell));
        }

        private void EditCurrentTable()
        {
            MarkdownTableRange table;
            if (!TryGetCurrentTable(out table))
            {
                MessageBox.Show(this, "光标不在 Markdown 表格中。可以先用 Ctrl+Shift+M 插入表格。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var form = new TableEditorForm(table.Rows, table.Alignments))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                string formatted = FormatMarkdownTable(form.Rows, form.Alignments);
                ReplaceCurrentTable(table, formatted, 0, 0);
            }
        }

        private void FormatCurrentTableWithNotice()
        {
            MarkdownTableRange table;
            if (!TryGetCurrentTable(out table))
            {
                MessageBox.Show(this, "光标不在 Markdown 表格中。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, Math.Max(0, editor.GetLineFromCharIndex(editor.SelectionStart) - table.StartLine), GetCurrentTableColumn(table));
        }

        private void AddTableRowBelow()
        {
            MarkdownTableRange table;
            if (!TryGetCurrentTable(out table))
            {
                InsertTableTemplate();
                return;
            }

            int line = editor.GetLineFromCharIndex(editor.SelectionStart);
            int insertAt = line <= table.StartLine + 1 ? 1 : Math.Min(table.Rows.Count, line - table.StartLine);
            table.Rows.Insert(insertAt, EmptyTableRow(table.ColumnCount));
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, insertAt + 1, 0);
        }

        private void AddTableColumnRight()
        {
            MarkdownTableRange table;
            if (!TryGetCurrentTable(out table))
            {
                InsertTableTemplate();
                return;
            }

            int insertAt = Math.Min(table.ColumnCount, GetCurrentTableColumn(table) + 1);
            for (int r = 0; r < table.Rows.Count; r++)
            {
                var cells = new List<string>(table.Rows[r]);
                while (cells.Count < table.ColumnCount) cells.Add(string.Empty);
                cells.Insert(insertAt, string.Empty);
                table.Rows[r] = cells.ToArray();
            }
            var aligns = new List<string>(NormalizeTableAlignments(table.Alignments, table.ColumnCount));
            aligns.Insert(insertAt, string.Empty);
            table.Alignments = aligns.ToArray();
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, Math.Max(0, editor.GetLineFromCharIndex(editor.SelectionStart) - table.StartLine), insertAt);
        }

        private bool TryGetCurrentTable(out MarkdownTableRange table)
        {
            table = null;
            if (editor == null || editor.Lines.Length < 2) return false;
            string[] lines = editor.Lines;
            int currentLine = Math.Max(0, Math.Min(lines.Length - 1, editor.GetLineFromCharIndex(editor.SelectionStart)));
            int searchStart = Math.Min(currentLine, lines.Length - 2);
            for (int i = searchStart; i >= 0; i--)
            {
                if (!IsPotentialTableRow(lines[i]) || !IsTableSeparatorLine(lines[i + 1])) continue;
                int end = i + 1;
                while (end + 1 < lines.Length && IsPotentialTableRow(lines[end + 1])) end++;
                if (currentLine >= i && currentLine <= end)
                {
                    table = BuildTableRange(lines, i, end);
                    return table != null;
                }
            }
            return false;
        }

        private MarkdownTableRange BuildTableRange(string[] lines, int start, int end)
        {
            var rows = new List<string[]>();
            rows.Add(SplitTableCells(lines[start]));
            for (int i = start + 2; i <= end; i++) rows.Add(SplitTableCells(lines[i]));
            string[] alignments = ParseTableAlignments(lines[start + 1], CountTableColumns(rows, null));
            int columns = CountTableColumns(rows, alignments);
            NormalizeTableRows(rows, columns);
            alignments = NormalizeTableAlignments(alignments, columns);
            return new MarkdownTableRange { StartLine = start, EndLine = end, Rows = rows, Alignments = alignments, ColumnCount = columns };
        }

        private bool IsPotentialTableRow(string line)
        {
            return !string.IsNullOrWhiteSpace(line) && line.Contains("|");
        }

        private bool IsTableSeparatorLine(string line)
        {
            if (!IsPotentialTableRow(line)) return false;
            string[] cells = SplitTableCells(line);
            if (cells.Length == 0) return false;
            for (int i = 0; i < cells.Length; i++)
            {
                if (!IsTableSeparatorCell(cells[i])) return false;
            }
            return true;
        }

        private bool IsTableSeparatorCell(string value)
        {
            string compact = Regex.Replace((value ?? string.Empty).Trim(), @"\s+", string.Empty);
            return Regex.IsMatch(compact, @"^:?-{3,}:?$");
        }

        private string[] SplitTableCells(string line)
        {
            string text = (line ?? string.Empty).Trim();
            if (text.StartsWith("|", StringComparison.Ordinal)) text = text.Substring(1);
            if (text.EndsWith("|", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 1);
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool escaped = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '|' && !escaped)
                {
                    cells.Add(UnescapeTableCell(cell.ToString().Trim()));
                    cell.Length = 0;
                    continue;
                }
                if (c == '\\' && !escaped)
                {
                    escaped = true;
                    cell.Append(c);
                    continue;
                }
                escaped = false;
                cell.Append(c);
            }
            cells.Add(UnescapeTableCell(cell.ToString().Trim()));
            return cells.ToArray();
        }

        private string[] ParseTableAlignments(string separator, int count)
        {
            string[] cells = SplitTableCells(separator);
            var result = new string[Math.Max(count, cells.Length)];
            for (int i = 0; i < cells.Length; i++)
            {
                string cell = Regex.Replace((cells[i] ?? string.Empty).Trim(), @"\s+", string.Empty);
                bool left = cell.StartsWith(":", StringComparison.Ordinal);
                bool right = cell.EndsWith(":", StringComparison.Ordinal);
                if (left && right) result[i] = "center";
                else if (right) result[i] = "right";
                else if (left) result[i] = "left";
                else result[i] = string.Empty;
            }
            return result;
        }

        private string FormatMarkdownTable(List<string[]> sourceRows, string[] sourceAlignments)
        {
            var rows = CloneTableRows(sourceRows);
            if (rows.Count == 0) rows.Add(new string[] { "列 1" });
            int columns = CountTableColumns(rows, sourceAlignments);
            NormalizeTableRows(rows, columns);
            string[] alignments = NormalizeTableAlignments(sourceAlignments, columns);
            var widths = new int[columns];
            for (int c = 0; c < columns; c++) widths[c] = 3;
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < columns; c++) widths[c] = Math.Max(widths[c], MeasureTableTextWidth(NormalizeTableCell(rows[r][c])));
            }

            var output = new List<string>();
            output.Add(BuildTableRow(rows[0], widths, alignments));
            output.Add(BuildTableSeparator(widths, alignments));
            for (int r = 1; r < rows.Count; r++) output.Add(BuildTableRow(rows[r], widths, alignments));
            return string.Join(Environment.NewLine, output.ToArray());
        }

        private string BuildTableRow(string[] row, int[] widths, string[] alignments)
        {
            var builder = new StringBuilder();
            builder.Append("|");
            for (int c = 0; c < widths.Length; c++)
            {
                string cell = EscapeTableCell(NormalizeTableCell(c < row.Length ? row[c] : string.Empty));
                builder.Append(" ").Append(PadTableCell(cell, widths[c], c < alignments.Length ? alignments[c] : string.Empty)).Append(" |");
            }
            return builder.ToString();
        }

        private string BuildTableSeparator(int[] widths, string[] alignments)
        {
            var builder = new StringBuilder();
            builder.Append("|");
            for (int c = 0; c < widths.Length; c++)
            {
                int width = Math.Max(3, widths[c]);
                string alignment = c < alignments.Length ? alignments[c] : string.Empty;
                string marker;
                if (alignment == "left") marker = ":" + new string('-', width - 1);
                else if (alignment == "right") marker = new string('-', width - 1) + ":";
                else if (alignment == "center") marker = ":" + new string('-', Math.Max(1, width - 2)) + ":";
                else marker = new string('-', width);
                builder.Append(" ").Append(marker.PadRight(width)).Append(" |");
            }
            return builder.ToString();
        }

        private string PadTableCell(string value, int width, string alignment)
        {
            int textWidth = MeasureTableTextWidth(value);
            int padding = Math.Max(0, width - textWidth);
            if (alignment == "right") return new string(' ', padding) + value;
            if (alignment == "center")
            {
                int left = padding / 2;
                int right = padding - left;
                return new string(' ', left) + value + new string(' ', right);
            }
            return value + new string(' ', padding);
        }

        private int CountTableColumns(List<string[]> rows, string[] alignments)
        {
            int count = 0;
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++) if (rows[i] != null && rows[i].Length > count) count = rows[i].Length;
            }
            if (alignments != null && alignments.Length > count) count = alignments.Length;
            return Math.Max(1, count);
        }

        private void NormalizeTableRows(List<string[]> rows, int columns)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var normalized = new string[columns];
                for (int c = 0; c < columns; c++) normalized[c] = rows[i] != null && c < rows[i].Length ? NormalizeTableCell(rows[i][c]) : string.Empty;
                rows[i] = normalized;
            }
        }

        private string[] NormalizeTableAlignments(string[] alignments, int columns)
        {
            var result = new string[Math.Max(1, columns)];
            for (int i = 0; i < result.Length; i++)
            {
                string value = alignments != null && i < alignments.Length ? alignments[i] : string.Empty;
                value = (value ?? string.Empty).Trim().ToLowerInvariant();
                result[i] = value == "left" || value == "center" || value == "right" ? value : string.Empty;
            }
            return result;
        }

        private List<string[]> CloneTableRows(List<string[]> rows)
        {
            var clone = new List<string[]>();
            if (rows == null) return clone;
            for (int i = 0; i < rows.Count; i++)
            {
                string[] source = rows[i] ?? new string[0];
                var copy = new string[source.Length];
                Array.Copy(source, copy, source.Length);
                clone.Add(copy);
            }
            return clone;
        }

        private string[] EmptyTableRow(int columns)
        {
            var row = new string[Math.Max(1, columns)];
            for (int i = 0; i < row.Length; i++) row[i] = string.Empty;
            return row;
        }

        private string NormalizeTableCell(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private string EscapeTableCell(string value)
        {
            return (value ?? string.Empty).Replace("|", "\\|");
        }

        private string UnescapeTableCell(string value)
        {
            return (value ?? string.Empty).Replace("\\|", "|");
        }

        private int MeasureTableTextWidth(string value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            int width = 0;
            for (int i = 0; i < value.Length; i++) width += IsWideTableChar(value[i]) ? 2 : 1;
            return width;
        }

        private bool IsWideTableChar(char c)
        {
            return (c >= 0x2E80 && c <= 0xA4CF) || (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFE10 && c <= 0xFE6F) || (c >= 0xFF00 && c <= 0xFF60) || (c >= 0xFFE0 && c <= 0xFFE6);
        }

        private int GetCurrentTableColumn(MarkdownTableRange table)
        {
            int lineIndex = Math.Max(0, Math.Min(editor.Lines.Length - 1, editor.GetLineFromCharIndex(editor.SelectionStart)));
            int lineStart = editor.GetFirstCharIndexFromLine(lineIndex);
            int offset = Math.Max(0, editor.SelectionStart - lineStart);
            string line = editor.Lines[lineIndex];
            if (offset > line.Length) offset = line.Length;
            int pipes = 0;
            bool escaped = false;
            for (int i = 0; i < offset; i++)
            {
                char c = line[i];
                if (c == '|' && !escaped) pipes++;
                if (c == '\\' && !escaped) escaped = true;
                else escaped = false;
            }
            bool leadingPipe = line.TrimStart().StartsWith("|", StringComparison.Ordinal);
            int column = leadingPipe ? pipes - 1 : pipes;
            return Math.Max(0, Math.Min(table.ColumnCount - 1, column));
        }

        private void ReplaceCurrentTable(MarkdownTableRange table, string formatted, int caretLineOffset, int caretColumn)
        {
            int start = editor.GetFirstCharIndexFromLine(table.StartLine);
            if (start < 0) return;
            int end = table.EndLine + 1 < editor.Lines.Length ? editor.GetFirstCharIndexFromLine(table.EndLine + 1) : editor.TextLength;
            if (end < start) end = editor.TextLength;
            bool hasFollowingLine = table.EndLine + 1 < editor.Lines.Length;
            string replacement = formatted + (hasFollowingLine ? Environment.NewLine : string.Empty);
            int caretOffset = GetTableCaretOffset(formatted, caretLineOffset, caretColumn);
            ReplaceEditorRange(start, end - start, replacement, caretOffset);
        }

        private int GetTableCaretOffset(string formatted, int lineOffset, int column)
        {
            string[] lines = formatted.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            if (lines.Length == 0) return 0;
            lineOffset = Math.Max(0, Math.Min(lineOffset, lines.Length - 1));
            int offset = 0;
            for (int i = 0; i < lineOffset; i++) offset += lines[i].Length + Environment.NewLine.Length;
            string line = lines[lineOffset];
            int targetPipe = Math.Max(0, column) + 1;
            int seen = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '|')
                {
                    seen++;
                    if (seen == targetPipe) return offset + Math.Min(line.Length, i + 2);
                }
            }
            return offset;
        }

        private void ReplaceEditorRange(int start, int length, string text, int caretOffset)
        {
            formattingEditor = true;
            try
            {
                editor.Select(start, length);
                editor.SelectedText = text;
                editor.SelectionStart = Math.Max(0, Math.Min(editor.TextLength, start + caretOffset));
                editor.SelectionLength = 0;
            }
            finally
            {
                formattingEditor = false;
            }
            dirty = true;
            RenderAll();
            QueueEditorHighlighting();
            UpdateStatus();
            editor.Focus();
        }

        private void PasteImageFromClipboardWithNotice()
        {
            if (!TryPasteImageFromClipboard())
            {
                MessageBox.Show(this, "剪贴板里没有可粘贴的图片。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private bool TryPasteImageFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    Image image = Clipboard.GetImage();
                    if (image == null) return false;
                    var paths = new List<string>();
                    paths.Add(SaveClipboardImage(image));
                    InsertImageMarkdownLinks(paths);
                    return true;
                }

                if (Clipboard.ContainsFileDropList())
                {
                    return InsertImageFiles(Clipboard.GetFileDropList());
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "粘贴图片失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return false;
        }

        private bool InsertImageFiles(StringCollection files)
        {
            if (files == null || files.Count == 0) return false;
            var imageFiles = new List<string>();
            foreach (string file in files)
            {
                if (IsImageFile(file)) imageFiles.Add(file);
            }
            return InsertImageFiles(imageFiles);
        }

        private bool InsertImageFiles(string[] files)
        {
            if (files == null || files.Length == 0) return false;
            var imageFiles = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                if (IsImageFile(files[i])) imageFiles.Add(files[i]);
            }
            return InsertImageFiles(imageFiles);
        }

        private bool InsertImageFiles(List<string> imageFiles)
        {
            if (imageFiles == null || imageFiles.Count == 0) return false;
            try
            {
                var saved = new List<string>();
                for (int i = 0; i < imageFiles.Count; i++) saved.Add(CopyImageFileToAssets(imageFiles[i]));
                InsertImageMarkdownLinks(saved);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "插入图片失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private string SaveClipboardImage(Image image)
        {
            string folder = GetAssetDirectory();
            string fileName = "image-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".png";
            string target = GetUniquePath(folder, fileName);
            using (var bitmap = new Bitmap(image))
            {
                bitmap.Save(target, ImageFormat.Png);
            }
            return target;
        }

        private string CopyImageFileToAssets(string source)
        {
            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source)) throw new FileNotFoundException("图片文件不存在。", source);
            string folder = GetAssetDirectory();
            string sourceFull = Path.GetFullPath(source);
            string folderFull = EnsureTrailingSlash(Path.GetFullPath(folder));
            if (sourceFull.StartsWith(folderFull, StringComparison.OrdinalIgnoreCase)) return sourceFull;

            string safeName = MakeSafeFileName(Path.GetFileName(sourceFull));
            string target = GetUniquePath(folder, safeName);
            File.Copy(sourceFull, target, false);
            return target;
        }

        private string GetAssetDirectory()
        {
            string baseDir = GetDocumentDirectory();
            string folderName = string.IsNullOrWhiteSpace(currentFile) ? "assets" : MakeSafeFileName(Path.GetFileNameWithoutExtension(currentFile)) + ".assets";
            string folder = Path.Combine(baseDir, folderName);
            Directory.CreateDirectory(folder);
            return folder;
        }

        private string GetDocumentDirectory()
        {
            if (!string.IsNullOrWhiteSpace(currentFile))
            {
                string dir = Path.GetDirectoryName(currentFile);
                if (!string.IsNullOrWhiteSpace(dir)) return dir;
            }
            return Directory.GetCurrentDirectory();
        }

        private void InsertImageMarkdownLinks(List<string> imagePaths)
        {
            if (imagePaths == null || imagePaths.Count == 0) return;
            var builder = new StringBuilder();
            int insertAt = editor.SelectionStart;
            if (insertAt > 0 && editor.Text[insertAt - 1] != '\n') builder.AppendLine();
            for (int i = 0; i < imagePaths.Count; i++)
            {
                string relative = ToMarkdownPath(imagePaths[i]);
                string alt = Path.GetFileNameWithoutExtension(imagePaths[i]).Replace("[", " ").Replace("]", " ").Trim();
                builder.Append("![").Append(alt).Append("](").Append(relative).AppendLine(")");
            }
            if (insertAt < editor.TextLength && editor.Text[insertAt] != '\r' && editor.Text[insertAt] != '\n') builder.AppendLine();
            editor.SelectedText = builder.ToString();
        }

        private string ToMarkdownPath(string targetPath)
        {
            string baseDir = EnsureTrailingSlash(GetDocumentDirectory());
            var baseUri = new Uri(baseDir);
            var targetUri = new Uri(Path.GetFullPath(targetPath));
            return Uri.UnescapeDataString(baseUri.MakeRelativeUri(targetUri).ToString()).Replace("\\", "/");
        }

        private string EnsureTrailingSlash(string path)
        {
            if (string.IsNullOrEmpty(path)) return Path.DirectorySeparatorChar.ToString();
            return path.EndsWith(Path.DirectorySeparatorChar.ToString()) ? path : path + Path.DirectorySeparatorChar;
        }

        private string GetUniquePath(string folder, string fileName)
        {
            string safeName = MakeSafeFileName(fileName);
            string name = Path.GetFileNameWithoutExtension(safeName);
            string extension = Path.GetExtension(safeName);
            if (string.IsNullOrWhiteSpace(extension)) extension = ".png";
            string candidate = Path.Combine(folder, name + extension);
            int index = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(folder, name + "-" + index.ToString(CultureInfo.InvariantCulture) + extension);
                index++;
            }
            return candidate;
        }

        private string MakeSafeFileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "image.png";
            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j]) { bad = true; break; }
                }
                builder.Append(bad ? '_' : c);
            }
            string result = builder.ToString().Trim();
            return result.Length == 0 ? "image.png" : result;
        }

        private bool IsImageFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".bmp" || ext == ".webp" || ext == ".tif" || ext == ".tiff";
        }
        private void OnEditorKeyPress(object sender, KeyPressEventArgs e)
        {
            if (!autoPairing || formattingEditor || char.IsControl(e.KeyChar)) return;

            char close;
            if (TryGetPair(e.KeyChar, out close))
            {
                int start = editor.SelectionStart;
                string selected = editor.SelectedText;
                formattingEditor = true;
                editor.SelectedText = e.KeyChar + selected + close;
                editor.SelectionStart = start + 1 + selected.Length;
                editor.SelectionLength = 0;
                formattingEditor = false;
                e.Handled = true;
                dirty = true;
                RenderAll();
                QueueEditorHighlighting();
                UpdateStatus();
                return;
            }

            if (IsClosingPair(e.KeyChar) && editor.SelectionLength == 0 && editor.SelectionStart < editor.TextLength && editor.Text[editor.SelectionStart] == e.KeyChar)
            {
                editor.SelectionStart += 1;
                e.Handled = true;
            }
        }

        private bool TryGetPair(char open, out char close)
        {
            switch (open)
            {
                case '(': close = ')'; return true;
                case '[': close = ']'; return true;
                case '{': close = '}'; return true;
                case '"': close = '"'; return true;
                case '\'': close = '\''; return true;
                case '`': close = '`'; return true;
                case '$': close = '$'; return true;
                default: close = '\0'; return false;
            }
        }

        private bool IsClosingPair(char value)
        {
            return value == ')' || value == ']' || value == '}' || value == '"' || value == '\'' || value == '`' || value == '$';
        }

        private void ToggleFocusMode()
        {
            focusMode = !focusMode;
            outlinePanel.Visible = !focusMode;
            if (leftSplitter != null) leftSplitter.Visible = !focusMode;
            if (statusStrip != null) statusStrip.Visible = !focusMode;
            if (MainMenuStrip != null) MainMenuStrip.Visible = !focusMode;
            editorPanel.Width = focusMode ? Math.Max(680, Width / 2) : 540;
            UpdateStatus();
        }

        private void ToggleTypewriterMode()
        {
            typewriterMode = !typewriterMode;
            if (typewriterMode) CenterCurrentLine();
            UpdateStatus();
        }

        private void ToggleAutoPairing()
        {
            autoPairing = !autoPairing;
            UpdateStatus();
        }

        private void ToggleLivePreviewMode()
        {
            livePreviewMode = !livePreviewMode;
            lastLivePreviewLine = -1;
            ApplyEditorHighlighting();
            UpdateStatus();
        }

        private void CenterCurrentLine()
        {
            if (centeringLine || editor == null || editor.TextLength == 0) return;
            int originalStart = Math.Min(editor.SelectionStart, editor.TextLength);
            int originalLength = Math.Min(editor.SelectionLength, Math.Max(0, editor.TextLength - originalStart));
            int currentLine = editor.GetLineFromCharIndex(originalStart);
            int lineHeight = Math.Max(1, TextRenderer.MeasureText("M", editor.Font).Height);
            int visibleLines = Math.Max(1, editor.ClientSize.Height / lineHeight);
            int targetLine = Math.Max(0, currentLine - visibleLines / 2);
            int targetIndex = editor.GetFirstCharIndexFromLine(targetLine);
            if (targetIndex < 0) return;

            centeringLine = true;
            try
            {
                editor.SelectionStart = targetIndex;
                editor.SelectionLength = 0;
                editor.ScrollToCaret();
                editor.SelectionStart = originalStart;
                editor.SelectionLength = originalLength;
            }
            finally
            {
                centeringLine = false;
            }
        }
        private void FindText()
        {
            if (navigationTabs != null && searchPage != null) navigationTabs.SelectedTab = searchPage;
            if (searchBox == null) return;
            searchBox.Focus();
            searchBox.SelectAll();
        }

        private void RunDocumentSearch()
        {
            string query = searchBox == null ? string.Empty : searchBox.Text;
            activeSearchQuery = string.IsNullOrWhiteSpace(query) ? string.Empty : query;
            activeSearchHitIndex = -1;
            BuildSearchResults(activeSearchQuery, true);
            scrollToSearchHitOnRender = activeSearchHitIndex >= 0;
            RenderAllNow();
        }

        private void RunWorkspaceSearch()
        {
            string query = searchBox == null ? string.Empty : searchBox.Text;
            activeSearchQuery = string.IsNullOrWhiteSpace(query) ? string.Empty : query;
            activeSearchHitIndex = -1;
            BuildWorkspaceSearchResults(activeSearchQuery, true);
            if (searchHits.Count > 0) JumpToSearchHit(0);
            else
            {
                scrollToSearchHitOnRender = false;
                RenderAllNow();
            }
        }

        private void ClearSearchResultsOnly()
        {
            searchHits.Clear();
            if (searchResults == null) return;
            updatingSearchResults = true;
            try { searchResults.Items.Clear(); }
            finally { updatingSearchResults = false; }
        }

        private void BuildSearchResults(string query, bool selectFirst)
        {
            searchHits.Clear();
            if (searchResults == null) return;
            updatingSearchResults = true;
            try
            {
                searchResults.Items.Clear();
                if (string.IsNullOrWhiteSpace(query)) return;
                AddSearchHitsForText(currentFile, editor.Text, query);
                if (searchHits.Count == 0)
                {
                    searchResults.Items.Add("没有找到匹配内容");
                }
                else if (selectFirst)
                {
                    activeSearchHitIndex = searchHits[0].RenderIndex;
                    searchResults.SelectedIndex = 0;
                }
            }
            finally
            {
                updatingSearchResults = false;
            }
        }

        private void BuildWorkspaceSearchResults(string query, bool selectFirst)
        {
            searchHits.Clear();
            if (searchResults == null) return;
            updatingSearchResults = true;
            try
            {
                searchResults.Items.Clear();
                if (string.IsNullOrWhiteSpace(query)) return;
                bool truncated;
                List<string> files = CollectWorkspaceDocumentFiles(800, out truncated);
                for (int i = 0; i < files.Count; i++)
                {
                    string text;
                    try
                    {
                        text = string.Equals(files[i], currentFile, StringComparison.OrdinalIgnoreCase) ? editor.Text : ReadTextFile(files[i]);
                    }
                    catch
                    {
                        continue;
                    }
                    AddSearchHitsForText(files[i], text, query);
                }
                if (searchHits.Count == 0)
                {
                    searchResults.Items.Add(files.Count == 0 ? "当前工作区没有 Markdown 文档" : "没有找到匹配内容");
                }
                else if (selectFirst)
                {
                    activeSearchHitIndex = searchHits[0].RenderIndex;
                    searchResults.SelectedIndex = 0;
                }
                if (truncated) searchResults.Items.Add("已搜索前 800 个文档");
            }
            finally
            {
                updatingSearchResults = false;
            }
        }

        private void AddSearchHitsForText(string path, string text, string query)
        {
            if (string.IsNullOrEmpty(query) || text == null) return;
            string[] lines = NormalizeMarkdownNewlines(text).Split('\n');
            int renderIndex = 0;
            for (int line = 0; line < lines.Length; line++)
            {
                int start = 0;
                while (start <= lines[line].Length)
                {
                    int index = lines[line].IndexOf(query, start, StringComparison.CurrentCultureIgnoreCase);
                    if (index < 0) break;
                    var hit = new SearchHit();
                    hit.Path = path;
                    hit.Line = line;
                    hit.Column = index;
                    hit.Length = query.Length;
                    hit.RenderIndex = renderIndex;
                    hit.Preview = MakeSearchPreview(lines[line], index, query.Length);
                    searchHits.Add(hit);
                    if (searchResults != null) searchResults.Items.Add(hit);
                    renderIndex++;
                    start = index + Math.Max(1, query.Length);
                }
            }
        }

        private string MakeSearchPreview(string line, int index, int length)
        {
            string compact = Regex.Replace(line.Trim(), @"\s+", " ");
            if (compact.Length <= 90) return compact;
            int start = Math.Max(0, Math.Min(index, compact.Length) - 32);
            int take = Math.Min(90, compact.Length - start);
            string preview = compact.Substring(start, take);
            if (start > 0) preview = "…" + preview;
            if (start + take < compact.Length) preview += "…";
            return preview;
        }

        private void JumpToSearchHit(int index)
        {
            if (index < 0 || index >= searchHits.Count) return;
            SearchHit hit = searchHits[index];
            activeSearchHitIndex = hit.RenderIndex;
            scrollToSearchHitOnRender = true;
            bool targetDifferentFile = !string.IsNullOrWhiteSpace(hit.Path) && !string.Equals(hit.Path, currentFile, StringComparison.OrdinalIgnoreCase);
            if (targetDifferentFile)
            {
                preservingSearchResults = true;
                try { OpenFile(hit.Path); }
                finally { preservingSearchResults = false; }
            }
            else
            {
                RenderAllNow();
            }
            int lineStart = editor.GetFirstCharIndexFromLine(hit.Line);
            if (lineStart >= 0)
            {
                int pos = Math.Min(editor.TextLength, lineStart + hit.Column);
                editor.SelectionStart = pos;
                editor.SelectionLength = Math.Min(hit.Length, Math.Max(0, editor.TextLength - pos));
                editor.ScrollToCaret();
            }
            if (modernPreviewReady && modernPreview != null && modernPreview.CoreWebView2 != null)
            {
                modernPreview.CoreWebView2.ExecuteScriptAsync("window.scrollToSearchHit && window.scrollToSearchHit(" + hit.RenderIndex.ToString(CultureInfo.InvariantCulture) + ");");
            }
        }
        private void TogglePreviewMode()
        {
            previewOnly = !previewOnly;
            outlinePanel.Visible = !previewOnly;
            if (leftSplitter != null) leftSplitter.Visible = !previewOnly;
            editorPanel.Visible = false;
            middleSplitter.Visible = false;
            RenderAllNow();
        }
        private void ToggleTheme()
        {
            darkMode = !darkMode;
            ApplyTheme();
            RenderAllNow();
            ApplyEditorHighlighting();
        }

        private void AdjustZoom(int delta)
        {
            SetZoom(contentZoom + delta);
        }

        private void SetZoom(int value)
        {
            contentZoom = Math.Max(90, Math.Min(170, value));
            if (editor != null) editor.ZoomFactor = contentZoom / 100f;
            RenderAllNow();
            ApplyEditorHighlighting();
            UpdateStatus();
        }

        private string CssSize(float px)
        {
            return (px * contentZoom / 100f).ToString("0.#", CultureInfo.InvariantCulture) + "px";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowChromeTheme();
        }

        private void ApplyWindowChromeTheme()
        {
            if (!IsHandleCreated) return;
            try
            {
                int enabled = darkMode ? 1 : 0;
                TrySetDwmAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE, enabled);
                TrySetDwmAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, enabled);
                int caption = ColorTranslator.ToWin32(darkMode ? Color.FromArgb(11, 15, 20) : Color.FromArgb(245, 247, 250));
                int captionText = ColorTranslator.ToWin32(darkMode ? Color.FromArgb(238, 242, 249) : Color.FromArgb(24, 32, 41));
                TrySetDwmAttribute(DWMWA_CAPTION_COLOR, caption);
                TrySetDwmAttribute(DWMWA_TEXT_COLOR, captionText);
            }
            catch
            {
            }
        }

        private void TrySetDwmAttribute(int attribute, int value)
        {
            try
            {
                DwmSetWindowAttribute(Handle, attribute, ref value, sizeof(int));
            }
            catch
            {
            }
        }
        private void ApplyTheme()
        {
            ApplyWindowChromeTheme();
            Color editorBg = darkMode ? Color.FromArgb(13, 17, 23) : Color.FromArgb(250, 251, 252);
            Color editorText = darkMode ? Color.FromArgb(216, 222, 233) : Color.FromArgb(24, 32, 41);
            Color outlineBg = darkMode ? Color.FromArgb(16, 23, 31) : Color.FromArgb(238, 242, 246);
            Color outlineText = darkMode ? Color.FromArgb(216, 222, 233) : Color.FromArgb(31, 42, 55);
            Color chrome = darkMode ? Color.FromArgb(11, 15, 20) : Color.FromArgb(245, 247, 250);
            Color workspaceBg = darkMode ? Color.FromArgb(13, 17, 23) : Color.FromArgb(229, 235, 242);
            Color previewBg = darkMode ? Color.FromArgb(13, 17, 23) : Color.FromArgb(238, 242, 246);
            Color splitter = darkMode ? Color.FromArgb(37, 47, 60) : Color.FromArgb(208, 216, 226);
            Color border = darkMode ? Color.FromArgb(43, 54, 68) : Color.FromArgb(196, 207, 220);
            BackColor = workspaceBg;
            if (rootLayout != null) rootLayout.BackColor = workspaceBg;
            if (workspacePanel != null) workspacePanel.BackColor = workspaceBg;
            if (previewPanel != null) previewPanel.BackColor = previewBg;
            if (preview != null) preview.BackColor = previewBg;
            if (leftSplitter != null) leftSplitter.BackColor = splitter;
            if (middleSplitter != null) middleSplitter.BackColor = splitter;

            editorPanel.BackColor = editorBg;
            editor.BackColor = editorBg;
            editor.ForeColor = editorText;
            outlinePanel.BackColor = outlineBg;
            outlineTitle.BackColor = outlineBg;
            outlineTitle.ForeColor = darkMode ? Color.FromArgb(156, 168, 184) : Color.FromArgb(74, 86, 101);
            outline.BackColor = outlineBg;
            outline.ForeColor = outlineText;

            if (MainMenuStrip != null) ApplyToolStripTheme(MainMenuStrip, chrome, outlineText, darkMode ? Color.FromArgb(22, 27, 34) : Color.White, border);
            if (statusStrip != null)
            {
                statusStrip.BackColor = chrome;
                statusStrip.ForeColor = outlineText;
            }
            if (status != null) status.ForeColor = outlineText;
            if (navigationTabs != null)
            {
                navigationTabs.BackColor = outlineBg;
                navigationTabs.ForeColor = outlineText;
                ThemedTabControl themedNavigation = navigationTabs as ThemedTabControl;
                if (themedNavigation != null) themedNavigation.HeaderBackColor = outlineBg;
            }
            ApplyTabPageTheme(filesPage, outlineBg, outlineText);
            ApplyTabPageTheme(outlinePage, outlineBg, outlineText);
            ApplyTabPageTheme(searchPage, outlineBg, outlineText);
            if (documentTabs != null)
            {
                documentTabs.BackColor = chrome;
                documentTabs.ForeColor = outlineText;
                ThemedTabControl themedDocuments = documentTabs as ThemedTabControl;
                if (themedDocuments != null) themedDocuments.HeaderBackColor = chrome;
                for (int i = 0; i < documentTabs.TabPages.Count; i++) ApplyTabPageTheme(documentTabs.TabPages[i], chrome, outlineText);
            }
            if (fileTree != null)
            {
                fileTree.BackColor = outlineBg;
                fileTree.ForeColor = outlineText;
                fileTree.LineColor = border;
            }
            if (searchResults != null)
            {
                searchResults.BackColor = outlineBg;
                searchResults.ForeColor = outlineText;
            }
            if (searchBox != null)
            {
                searchBox.BackColor = editorBg;
                searchBox.ForeColor = editorText;
                searchBox.BorderStyle = BorderStyle.FixedSingle;
            }
            ApplyButtonTheme(searchButton, chrome, outlineText, border);
            ApplyButtonTheme(searchAllButton, chrome, outlineText, border);

            outline.Invalidate();
            if (fileTree != null) fileTree.Invalidate();
            if (searchResults != null) searchResults.Invalidate();
            if (documentTabs != null) documentTabs.Invalidate();
            if (navigationTabs != null) navigationTabs.Invalidate();
        }

        private void ApplyTabPageTheme(TabPage page, Color back, Color fore)
        {
            if (page == null) return;
            page.BackColor = back;
            page.ForeColor = fore;
            ApplyContainerTheme(page, back, fore);
        }

        private void ApplyContainerTheme(Control parent, Color back, Color fore)
        {
            if (parent == null) return;
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control child = parent.Controls[i];
                if (!(child is TextBox) && !(child is Button) && !(child is ListBox) && !(child is TreeView) && !(child is TabControl))
                {
                    child.BackColor = back;
                    child.ForeColor = fore;
                }
                ApplyContainerTheme(child, back, fore);
            }
        }

        private void ApplyButtonTheme(Button button, Color back, Color fore, Color border)
        {
            if (button == null) return;
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = back;
            button.ForeColor = fore;
            button.FlatAppearance.BorderColor = border;
        }

        private void ApplyToolStripTheme(ToolStrip strip, Color back, Color fore, Color dropdownBack, Color border)
        {
            if (strip == null) return;
            strip.BackColor = back;
            strip.ForeColor = fore;
            for (int i = 0; i < strip.Items.Count; i++)
            {
                ToolStripItem item = strip.Items[i];
                item.BackColor = back;
                item.ForeColor = fore;
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem == null) continue;
                menuItem.DropDown.BackColor = dropdownBack;
                menuItem.DropDown.ForeColor = fore;
                ApplyToolStripDropDownTheme(menuItem.DropDown, dropdownBack, fore, border);
            }
        }

        private void ApplyToolStripDropDownTheme(ToolStripDropDown dropDown, Color back, Color fore, Color border)
        {
            if (dropDown == null) return;
            dropDown.BackColor = back;
            dropDown.ForeColor = fore;
            for (int i = 0; i < dropDown.Items.Count; i++)
            {
                ToolStripItem item = dropDown.Items[i];
                item.BackColor = back;
                item.ForeColor = fore;
                ToolStripSeparator separator = item as ToolStripSeparator;
                if (separator != null) separator.BackColor = border;
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null)
                {
                    menuItem.DropDown.BackColor = back;
                    menuItem.DropDown.ForeColor = fore;
                    ApplyToolStripDropDownTheme(menuItem.DropDown, back, fore, border);
                }
            }
        }
        private void UpdateStatus()
        {
            var name = string.IsNullOrWhiteSpace(currentFile) ? "未命名文档" : currentFile;
            Text = (dirty ? "*" : "") + Path.GetFileName(name) + " - MDreader";
            int chars = editor.TextLength;
            int lines = editor.Lines.Length == 0 ? 1 : editor.Lines.Length;
            string modes = (focusMode ? "  |  专注" : "") + (typewriterMode ? "  |  打字机" : "") + (autoPairing ? "  |  自动补全" : "") + "  |  渲染编辑";
            status.Text = name + (dirty ? "  |  未保存" : "  |  已保存") + "  |  " + chars + " 字符  |  " + lines + " 行  |  " + contentZoom + "%  |  " + previewEngine + modes;
        }

        private bool ConfirmDiscard()
        {
            if (!dirty) return true;
            var result = MessageBox.Show(this, "当前文件尚未保存，是否先保存？", "MDreader", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (result == DialogResult.Cancel) return false;
            if (result == DialogResult.Yes) { Save(); return !dirty; }
            dirty = false;
            return true;
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            FlushDeferredDocumentWork();
            if (!ConfirmAllDocumentsSaved())
            {
                e.Cancel = true;
                return;
            }
            SaveSession();
            TryDeletePreviewFile();
        }

        private void OnDragEnter(object sender, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0) return;
            if (AllFilesAreImages(files))
            {
                InsertImageFiles(files);
                return;
            }
            OpenFile(files[0]);
        }

        private bool AllFilesAreImages(string[] files)
        {
            if (files == null || files.Length == 0) return false;
            for (int i = 0; i < files.Length; i++)
            {
                if (!IsImageFile(files[i])) return false;
            }
            return true;
        }

        private string NormalizeForEditor(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", Environment.NewLine);
        }

        private string GetPreviewScrollKey()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(currentFile)) return "MDreader.scroll.file:" + Path.GetFullPath(currentFile).ToLowerInvariant();
                int index = activeDocument == null ? 0 : Math.Max(0, openDocuments.IndexOf(activeDocument));
                return "MDreader.scroll.untitled:" + index.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return "MDreader.scroll.current";
            }
        }

        private string GetBaseHref()
        {
            try
            {
                string directory = string.IsNullOrWhiteSpace(currentFile) ? Directory.GetCurrentDirectory() : Path.GetDirectoryName(currentFile);
                if (string.IsNullOrWhiteSpace(directory)) return string.Empty;
                if (!directory.EndsWith(Path.DirectorySeparatorChar.ToString())) directory += Path.DirectorySeparatorChar;
                return new Uri(directory).AbsoluteUri;
            }
            catch
            {
                return string.Empty;
            }
        }

        private string HtmlAttribute(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private void EnableModernBrowserMode()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                {
                    if (key != null) key.SetValue(Path.GetFileName(Application.ExecutablePath), 11001, RegistryValueKind.DWord);
                }
            }
            catch
            {
            }
        }

        private void CreateEditorFonts()
        {
            editorBodyFont = MakeUiFont(12.5f, FontStyle.Regular);
            editorHeading1Font = MakeUiFont(18.0f, FontStyle.Bold);
            editorHeading2Font = MakeUiFont(15.5f, FontStyle.Bold);
            editorHeadingFont = MakeUiFont(13.5f, FontStyle.Bold);
            editorCodeFont = MakeCodeFont(11.5f);
            editorBoldFont = MakeUiFont(12.5f, FontStyle.Bold);
            editorItalicFont = MakeUiFont(12.5f, FontStyle.Italic);
            editorLinkFont = MakeUiFont(12.5f, FontStyle.Underline);
            editorTinyFont = MakeUiFont(1.0f, FontStyle.Regular);
        }

        private Font MakeUiFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        private Font MakeCodeFont(float size)
        {
            string[] names = new string[] { "Cascadia Mono", "Consolas", "Microsoft YaHei UI" };
            for (int i = 0; i < names.Length; i++)
            {
                var font = new Font(names[i], size, FontStyle.Regular, GraphicsUnit.Point);
                if (string.Equals(font.Name, names[i], StringComparison.OrdinalIgnoreCase)) return font;
                font.Dispose();
            }
            return new Font(FontFamily.GenericMonospace, size, FontStyle.Regular, GraphicsUnit.Point);
        }

        private void TryDeletePreviewFile()
        {
            try
            {
                if (!string.IsNullOrEmpty(previewFile) && File.Exists(previewFile)) File.Delete(previewFile);
            }
            catch
            {
            }
        }
    }

    public class ThemedTabControl : TabControl
    {
        public Color HeaderBackColor { get; set; }

        public ThemedTabControl()
        {
            HeaderBackColor = Color.FromArgb(245, 247, 250);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            const int WM_PAINT = 0x000F;
            if (m.Msg != WM_PAINT || !IsHandleCreated) return;
            try
            {
                using (Graphics g = Graphics.FromHwnd(Handle))
                using (var brush = new SolidBrush(HeaderBackColor))
                {
                    if (TabCount == 0)
                    {
                        g.FillRectangle(brush, ClientRectangle);
                        return;
                    }
                    Rectangle first = GetTabRect(0);
                    Rectangle last = GetTabRect(TabCount - 1);
                    int headerBottom = Math.Min(Height, Math.Max(first.Bottom, last.Bottom) + 3);
                    if (first.Top > 0) g.FillRectangle(brush, new Rectangle(0, 0, Width, first.Top));
                    if (last.Right < Width) g.FillRectangle(brush, new Rectangle(last.Right, 0, Width - last.Right, headerBottom));
                }
            }
            catch
            {
            }
        }
    }
    public static class Prompt
    {
        public static string Show(string title, string label)
        {
            using (var form = new Form())
            using (var text = new TextBox())
            using (var ok = new Button())
            using (var cancel = new Button())
            using (var caption = new Label())
            {
                form.Text = title;
                form.Width = 420;
                form.Height = 150;
                form.StartPosition = FormStartPosition.CenterParent;
                caption.Text = label;
                caption.Left = 12;
                caption.Top = 12;
                caption.Width = 370;
                text.Left = 12;
                text.Top = 38;
                text.Width = 380;
                ok.Text = "确定";
                ok.Left = 236;
                ok.Top = 72;
                ok.DialogResult = DialogResult.OK;
                cancel.Text = "取消";
                cancel.Left = 317;
                cancel.Top = 72;
                cancel.DialogResult = DialogResult.Cancel;
                form.Controls.AddRange(new Control[] { caption, text, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog() == DialogResult.OK ? text.Text : null;
            }
        }
    }
}
