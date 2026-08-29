using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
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
        private SmoothOutlineList outline;
        private TabControl navigationTabs;
        private TabPage filesPage;
        private TabPage outlinePage;
        private TabPage searchPage;
        private TreeView fileTree;
        private Panel workspaceHeader;
        private Label workspaceCaptionLabel;
        private Label workspaceNameLabel;
        private Label workspacePathLabel;
        private Button workspaceBrowseButton;
        private ToolTip workspaceToolTip;
        private TableLayoutPanel searchPageLayout;
        private TableLayoutPanel searchControlsLayout;
        private TableLayoutPanel searchOptionsPanel;
        private FluentCardPanel searchCard;
        private FluentTextBoxHost searchBoxHost;
        private FluentTextBoxHost replaceBoxHost;
        private TextBox searchBox;
        private TextBox replaceBox;
        private Button searchButton;
        private Button searchAllButton;
        private Button replaceButton;
        private Button replaceAllButton;
        private CheckBox searchCaseCheck;
        private CheckBox searchWholeWordCheck;
        private CheckBox searchRegexCheck;
        private ListBox searchResults;
        private TabControl documentTabs;
        private ToolStripMenuItem recentFilesMenu;
        private ToolStripMenuItem darkModeMenuItem;
        private ToolStripButton undoToolbarButton;
        private ToolStripButton redoToolbarButton;
        private Panel outlinePanel;
        private Label outlineTitle;
        private NavigationToggleButton navigationToggleButton;
        private NavigationToggleButton collapsedNavigationToggleButton;
        private ToolTip navigationToolTip;
        private Panel editorPanel;
        private Splitter leftSplitter;
        private Splitter middleSplitter;
        private StatusStrip statusStrip;
        private ToolStripStatusLabel status;
        private Timer previewTimer;
        private Timer highlightTimer;
        private Timer autoSaveTimer;
        private Timer outlineRefreshTimer;
        private Timer fileTreeRefreshTimer;
        private FileSystemWatcher workspaceWatcher;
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
        private bool suppressFileTreeOpen;
        private bool updatingSearchResults;
        private bool preservingSearchResults;
        private bool restoringSession;
        private bool scrollToSearchHitOnRender;
        private bool legacyPreviewScrollPending;
        private System.Threading.CancellationTokenSource workspaceSearchCancellation;
        private System.Threading.CancellationTokenSource fileTreeRefreshCancellation;
        private System.Threading.CancellationTokenSource autoSaveCancellation;
        private int workspaceSearchVersion;
        private int fileTreeRefreshVersion;
        private int autoSaveVersion;
        private string fileWorkspaceDirectory;
        private string watchedWorkspaceDirectory;
        private string activeSearchQuery = string.Empty;
        private SearchOptions activeSearchOptions = new SearchOptions();
        private SavedFileBackupStore savedFileBackups;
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
        private readonly object filePersistenceLock = new object();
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
            public string DraftId;
            public TabPage Tab;
            public readonly Stack<EditorUndoSnapshot> UndoSnapshots = new Stack<EditorUndoSnapshot>();
            public readonly Stack<EditorUndoSnapshot> RedoSnapshots = new Stack<EditorUndoSnapshot>();
        }

        private class AutoSaveSnapshot
        {
            public DocumentState Document;
            public string DocumentPath;
            public string TargetPath;
            public string Text;
            public bool IsDraft;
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

        private class WorkspaceFileListSnapshot
        {
            public string Directory;
            public List<string> Files;
            public bool Truncated;
        }

        private class EditorUndoSnapshot
        {
            public string Text;
            public int SelectionStart;
        }

        private class WorkspaceSearchResult        {
            public readonly List<SearchHit> Hits = new List<SearchHit>();
            public int FileCount;
            public bool Truncated;
        }

        private class SearchOptions
        {
            public bool MatchCase;
            public bool WholeWord;
            public bool UseRegex;

            public SearchOptions Clone()
            {
                return new SearchOptions { MatchCase = MatchCase, WholeWord = WholeWord, UseRegex = UseRegex };
            }
        }
        public MainForm(string fileToOpen)
        {
            EnableModernBrowserMode();
            CreateEditorFonts();
            savedFileBackups = new SavedFileBackupStore(GetStateDirectory());
            LoadUserSettings();

            AutoScaleMode = AutoScaleMode.Dpi;
            Font = MakeUiFont(9.5f, FontStyle.Regular);
            Text = "MDreader";
            using (Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                if (appIcon != null) Icon = (Icon)appIcon.Clone();
            }
            ConfigureInitialWindowBounds();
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
            autoSaveTimer.Tick += delegate { autoSaveTimer.Stop(); StartBackgroundAutoSaveCurrentFile(); UpdateStatus(); };

            outlineRefreshTimer = new Timer();
            outlineRefreshTimer.Interval = 360;
            outlineRefreshTimer.Tick += delegate { outlineRefreshTimer.Stop(); UpdateOutline(); };

            fileTreeRefreshTimer = new Timer();
            fileTreeRefreshTimer.Interval = 450;
            fileTreeRefreshTimer.Tick += delegate { fileTreeRefreshTimer.Stop(); RefreshFileList(); };

            rootLayout = new TableLayoutPanel();
            var root = rootLayout;
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.BackColor = BackColor;
            Controls.Add(root);

            var menu = BuildMenu();
            MainMenuStrip = menu;
            root.Controls.Add(menu, 0, 0);

            documentTabs = new ThemedTabControl();
            ((ThemedTabControl)documentTabs).ShowCloseButton = true;
            ((ThemedTabControl)documentTabs).CenterTabText = false;
            ((ThemedTabControl)documentTabs).AccentOnTop = true;
            documentTabs.Dock = DockStyle.Fill;
            documentTabs.Appearance = TabAppearance.FlatButtons;
            documentTabs.SizeMode = TabSizeMode.Fixed;
            documentTabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            documentTabs.TabStop = false;
            documentTabs.ItemSize = new Size(190, 34);
            documentTabs.Padding = new Point(10, 4);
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
            outlineTitle.Height = 42;
            outlineTitle.TextAlign = ContentAlignment.MiddleLeft;
            outlineTitle.Padding = new Padding(16, 2, 0, 0);
            outlineTitle.Font = MakeUiFont(10.0f, FontStyle.Bold);
            outlineTitle.ForeColor = Color.FromArgb(74, 86, 101);

            navigationToggleButton = new NavigationToggleButton();
            navigationToggleButton.NavigationVisible = true;
            navigationToggleButton.Dock = DockStyle.Right;
            navigationToggleButton.Width = 44;
            navigationToggleButton.Click += delegate { TogglePreviewMode(); };
            outlineTitle.Padding = new Padding(16, 2, 48, 0);
            outlineTitle.Controls.Add(navigationToggleButton);
            navigationToolTip = new ToolTip();
            navigationToolTip.SetToolTip(navigationToggleButton, "隐藏导航栏  F5");

            navigationTabs = new ThemedTabControl();
            ((ThemedTabControl)navigationTabs).ShowCloseButton = false;
            ((ThemedTabControl)navigationTabs).CenterTabText = true;
            ((ThemedTabControl)navigationTabs).AccentOnTop = false;
            ((ThemedTabControl)navigationTabs).PillTabs = true;
            navigationTabs.Dock = DockStyle.Fill;
            navigationTabs.Appearance = TabAppearance.FlatButtons;
            navigationTabs.SizeMode = TabSizeMode.Fixed;
            navigationTabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            navigationTabs.TabStop = false;
            navigationTabs.ItemSize = new Size(78, 32);
            navigationTabs.Padding = new Point(0, 0);
            navigationTabs.Font = MakeUiFont(9.5f, FontStyle.Regular);
            navigationTabs.DrawItem += OnNavigationTabDrawItem;

            filesPage = new TabPage("文件");
            filesPage.Padding = new Padding(0);

            workspaceHeader = new Panel();
            workspaceHeader.Dock = DockStyle.Top;
            workspaceHeader.Height = 88;
            workspaceHeader.Padding = new Padding(16, 10, 12, 8);

            workspaceCaptionLabel = new Label();
            workspaceCaptionLabel.Text = "当前工作区";
            workspaceCaptionLabel.AutoSize = false;
            workspaceCaptionLabel.Location = new Point(16, 9);
            workspaceCaptionLabel.Size = new Size(220, 18);
            workspaceCaptionLabel.Font = MakeUiFont(8.2f, FontStyle.Bold);

            workspaceNameLabel = new Label();
            workspaceNameLabel.AutoSize = false;
            workspaceNameLabel.Location = new Point(16, 28);
            workspaceNameLabel.Size = new Size(244, 24);
            workspaceNameLabel.Font = MakeUiFont(10.2f, FontStyle.Bold);
            workspaceNameLabel.AutoEllipsis = true;

            workspacePathLabel = new Label();
            workspacePathLabel.AutoSize = false;
            workspacePathLabel.Location = new Point(16, 54);
            workspacePathLabel.Size = new Size(270, 22);
            workspacePathLabel.Font = MakeUiFont(8.4f, FontStyle.Regular);
            workspacePathLabel.AutoEllipsis = true;

            workspaceBrowseButton = new Button();
            workspaceBrowseButton.Text = "…";
            workspaceBrowseButton.Location = new Point(270, 22);
            workspaceBrowseButton.Size = new Size(34, 30);
            workspaceBrowseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            workspaceBrowseButton.FlatStyle = FlatStyle.Flat;
            workspaceBrowseButton.FlatAppearance.BorderSize = 0;
            workspaceBrowseButton.Font = MakeUiFont(11.0f, FontStyle.Bold);
            workspaceBrowseButton.Cursor = Cursors.Hand;
            workspaceBrowseButton.TabStop = false;
            workspaceBrowseButton.Click += delegate { PickWorkspaceFolder(); };
            workspaceToolTip = new ToolTip();
            workspaceToolTip.SetToolTip(workspaceBrowseButton, "切换工作区文件夹  Ctrl+Shift+O");

            workspaceHeader.Controls.Add(workspaceCaptionLabel);
            workspaceHeader.Controls.Add(workspaceNameLabel);
            workspaceHeader.Controls.Add(workspacePathLabel);
            workspaceHeader.Controls.Add(workspaceBrowseButton);

            Panel fileTreeHost = new Panel();
            fileTreeHost.Dock = DockStyle.Fill;
            fileTreeHost.Padding = new Padding(8, 6, 5, 8);
            fileTree = new FluentWorkspaceTree();
            fileTree.Dock = DockStyle.Fill;
            fileTree.BorderStyle = BorderStyle.None;
            fileTree.Font = MakeUiFont(9.6f, FontStyle.Regular);
            fileTree.ItemHeight = 28;
            fileTree.Indent = 20;
            fileTree.HideSelection = false;
            fileTree.ShowLines = false;
            fileTree.ShowRootLines = false;
            fileTree.ShowPlusMinus = true;
            fileTree.FullRowSelect = true;
            fileTree.ShowNodeToolTips = true;
            fileTree.AllowDrop = true;
            fileTree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            fileTree.ImageList = CreateFileTreeImageList();
            fileTree.DrawNode += DrawFileTreeNode;
            fileTree.AfterSelect += delegate { if (!updatingFileList && !suppressFileTreeOpen) OpenSelectedFileFromTree(); };
            fileTree.NodeMouseClick += OnFileTreeNodeMouseClick;
            fileTree.ItemDrag += OnFileTreeItemDrag;
            fileTree.DragEnter += OnFileTreeDragEnter;
            fileTree.DragOver += OnFileTreeDragOver;
            fileTree.DragDrop += OnFileTreeDragDrop;
            fileTreeHost.Controls.Add(fileTree);
            filesPage.Controls.Add(fileTreeHost);
            filesPage.Controls.Add(workspaceHeader);

            outlinePage = new TabPage("大纲");
            outline = new SmoothOutlineList();
            outline.Dock = DockStyle.Fill;
            outline.Font = MakeUiFont(10.0f, FontStyle.Regular);
            outlineBoldFont = MakeUiFont(10.0f, FontStyle.Bold);
            outline.BackColor = Color.FromArgb(238, 242, 246);
            outline.ForeColor = Color.FromArgb(31, 42, 55);
            outline.ItemHeight = 32;
            outline.DrawItem += DrawOutlineItem;
            outline.SelectedIndexChanged += delegate { if (!updatingOutline) JumpToHeading(); };
            outlinePage.Controls.Add(outline);

            searchPage = new TabPage("搜索");
            searchPage.Padding = new Padding(10, 10, 10, 10);
            searchPageLayout = new TableLayoutPanel();
            searchPageLayout.Dock = DockStyle.Fill;
            searchPageLayout.ColumnCount = 1;
            searchPageLayout.RowCount = 2;
            searchPageLayout.Padding = new Padding(0);
            searchPageLayout.Margin = new Padding(0);
            searchPageLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            searchPageLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            searchPageLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            searchCard = new FluentCardPanel();
            searchCard.Dock = DockStyle.Top;
            searchCard.AutoSize = true;
            searchCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            searchCard.Padding = new Padding(12);
            searchCard.Margin = new Padding(0, 0, 0, 10);
            searchCard.CornerRadius = 10;

            searchControlsLayout = new TableLayoutPanel();
            searchControlsLayout.Dock = DockStyle.Top;
            searchControlsLayout.AutoSize = true;
            searchControlsLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            searchControlsLayout.ColumnCount = 2;
            searchControlsLayout.RowCount = 5;
            searchControlsLayout.Padding = new Padding(0);
            searchControlsLayout.Margin = new Padding(0);
            searchControlsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            searchControlsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            searchControlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
            searchControlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
            searchControlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
            searchControlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
            searchControlsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

            searchBoxHost = new FluentTextBoxHost();
            searchBoxHost.Dock = DockStyle.Fill;
            searchBoxHost.Margin = new Padding(0, 0, 0, 8);
            searchBoxHost.PlaceholderText = "搜索当前文档…";
            searchBox = searchBoxHost.InnerTextBox;
            searchBox.Dock = DockStyle.Fill;
            searchBox.Font = MakeUiFont(9.8f, FontStyle.Regular);
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { RunDocumentSearch(); e.SuppressKeyPress = true; } };

            replaceBoxHost = new FluentTextBoxHost();
            replaceBoxHost.Dock = DockStyle.Fill;
            replaceBoxHost.Margin = new Padding(0, 0, 0, 8);
            replaceBoxHost.PlaceholderText = "替换为…";
            replaceBox = replaceBoxHost.InnerTextBox;
            replaceBox.Dock = DockStyle.Fill;
            replaceBox.Font = MakeUiFont(9.8f, FontStyle.Regular);
            replaceBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { ReplaceSelectedSearchHit(); e.SuppressKeyPress = true; } };

            searchButton = new FluentButton();
            ((FluentButton)searchButton).IsPrimary = true;
            searchButton.Text = "查找";
            searchButton.Dock = DockStyle.Fill;
            searchButton.Margin = new Padding(0, 0, 4, 8);
            searchButton.Click += delegate { RunDocumentSearch(); };
            searchAllButton = new FluentButton();
            searchAllButton.Text = "全局搜索";
            searchAllButton.Dock = DockStyle.Fill;
            searchAllButton.Margin = new Padding(4, 0, 0, 8);
            searchAllButton.Click += delegate { RunWorkspaceSearch(); };
            replaceButton = new FluentButton();
            replaceButton.Text = "替换";
            replaceButton.Dock = DockStyle.Fill;
            replaceButton.Margin = new Padding(0, 0, 4, 8);
            replaceButton.Click += delegate { ReplaceSelectedSearchHit(); };
            replaceAllButton = new FluentButton();
            replaceAllButton.Text = "全部替换";
            replaceAllButton.Dock = DockStyle.Fill;
            replaceAllButton.Margin = new Padding(4, 0, 0, 8);
            replaceAllButton.Click += delegate { ReplaceAllInCurrentDocument(); };

            searchOptionsPanel = new TableLayoutPanel();
            searchOptionsPanel.Dock = DockStyle.Fill;
            searchOptionsPanel.ColumnCount = 3;
            searchOptionsPanel.RowCount = 1;
            searchOptionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34f));
            searchOptionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33f));
            searchOptionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33f));
            searchOptionsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            searchOptionsPanel.Margin = new Padding(0, 4, 0, 0);
            searchOptionsPanel.Padding = new Padding(0);
            searchCaseCheck = new FluentFilterCheckBox();
            searchCaseCheck.Text = "大小写";
            searchCaseCheck.AutoSize = false;
            searchCaseCheck.Dock = DockStyle.Fill;
            searchCaseCheck.Margin = new Padding(0, 0, 6, 4);
            searchCaseCheck.CheckedChanged += delegate { RefreshSearchWithCurrentOptions(); };
            searchWholeWordCheck = new FluentFilterCheckBox();
            searchWholeWordCheck.Text = "整词";
            searchWholeWordCheck.AutoSize = false;
            searchWholeWordCheck.Dock = DockStyle.Fill;
            searchWholeWordCheck.Margin = new Padding(0, 0, 6, 4);
            searchWholeWordCheck.CheckedChanged += delegate { RefreshSearchWithCurrentOptions(); };
            searchRegexCheck = new FluentFilterCheckBox();
            searchRegexCheck.Text = "正则";
            searchRegexCheck.AutoSize = false;
            searchRegexCheck.Dock = DockStyle.Fill;
            searchRegexCheck.Margin = new Padding(0, 0, 0, 4);
            searchRegexCheck.CheckedChanged += delegate { RefreshSearchWithCurrentOptions(); };
            searchOptionsPanel.Controls.Add(searchCaseCheck, 0, 0);
            searchOptionsPanel.Controls.Add(searchWholeWordCheck, 1, 0);
            searchOptionsPanel.Controls.Add(searchRegexCheck, 2, 0);
            searchResults = new ListBox();
            searchResults.Dock = DockStyle.Fill;
            searchResults.BorderStyle = BorderStyle.None;
            searchResults.Font = MakeUiFont(9.4f, FontStyle.Regular);
            searchResults.ItemHeight = 30;
            searchResults.IntegralHeight = false;
            searchResults.Margin = new Padding(2, 0, 2, 0);
            searchResults.SelectedIndexChanged += delegate { if (!updatingSearchResults) JumpToSearchHit(searchResults.SelectedIndex); };

            searchControlsLayout.Controls.Add(searchBoxHost, 0, 0);
            searchControlsLayout.SetColumnSpan(searchBoxHost, 2);
            searchControlsLayout.Controls.Add(searchButton, 0, 1);
            searchControlsLayout.Controls.Add(searchAllButton, 1, 1);
            searchControlsLayout.Controls.Add(replaceBoxHost, 0, 2);
            searchControlsLayout.SetColumnSpan(replaceBoxHost, 2);
            searchControlsLayout.Controls.Add(replaceButton, 0, 3);
            searchControlsLayout.Controls.Add(replaceAllButton, 1, 3);
            searchControlsLayout.Controls.Add(searchOptionsPanel, 0, 4);
            searchControlsLayout.SetColumnSpan(searchOptionsPanel, 2);
            searchCard.Controls.Add(searchControlsLayout);

            searchPageLayout.Controls.Add(searchCard, 0, 0);
            searchPageLayout.Controls.Add(searchResults, 0, 1);
            searchPage.Controls.Add(searchPageLayout);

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

            collapsedNavigationToggleButton = new NavigationToggleButton();
            collapsedNavigationToggleButton.NavigationVisible = false;
            collapsedNavigationToggleButton.Location = new Point(12, 12);
            collapsedNavigationToggleButton.Size = new Size(40, 32);
            collapsedNavigationToggleButton.Visible = false;
            collapsedNavigationToggleButton.Click += delegate { TogglePreviewMode(); };
            navigationToolTip.SetToolTip(collapsedNavigationToggleButton, "显示导航栏  F5");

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
            editor.WordWrap = false;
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
            workspace.Controls.Add(collapsedNavigationToggleButton);
            collapsedNavigationToggleButton.BringToFront();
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
            ApplyTheme();

            if (!string.IsNullOrWhiteSpace(fileToOpen) && File.Exists(fileToOpen)) OpenFile(fileToOpen);
            else
            {
                bool restoredSession = TryRestoreSession();
                bool restoredDrafts = TryRestoreDrafts();
                if (!restoredSession && !restoredDrafts) SetDocument(Sample(), null, false);
            }
        }

        private string Sample()
        {
            return "# MDreader\r\n\r\n[TOC]\r\n\r\n欢迎使用 MDreader。当前界面是左侧导航器 + 右侧连续渲染编辑视图；点击右侧正文里的某一行即可就地编辑 Markdown 源码，其它内容保持渲染。\r\n\r\n## 常用能力\r\n\r\n- 在文件页管理工作区文档：新建、重命名、删除、拖拽移动和自动刷新\r\n- 在大纲页点击标题跳转\r\n- 在搜索页查找、替换、正则、整词和大小写匹配\r\n- 粘贴或拖入图片，资源会自动放进文档资源目录\r\n- 导出 HTML 或 PDF\r\n\r\n| 能力 | 状态 |\r\n| --- | --- |\r\n| 连续渲染编辑 | 已支持 |\r\n| 表格与任务列表 | 已支持 |\r\n| MathJax / Mermaid | 在线渲染 |\r\n\r\n- [x] 点击这一行试试当前行编辑\r\n- [ ] 继续补齐 Typora 式结构化所见即所得\r\n\r\n```mermaid\r\ngraph TD\r\nA[打开文档] --> B[连续渲染]\r\nB --> C[当前行编辑]\r\n```\r\n";
        }

        private void ConfigureInitialWindowBounds()
        {
            Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            int horizontalMargin = Math.Min(48, Math.Max(16, workingArea.Width / 20));
            int verticalMargin = Math.Min(48, Math.Max(16, workingArea.Height / 20));
            int initialWidth = Math.Min(1480, Math.Max(1, workingArea.Width - horizontalMargin));
            int initialHeight = Math.Min(920, Math.Max(1, workingArea.Height - verticalMargin));

            MinimumSize = new Size(Math.Min(760, initialWidth), Math.Min(520, initialHeight));
            StartPosition = FormStartPosition.Manual;
            Size = new Size(initialWidth, initialHeight);
            Location = new Point(
                workingArea.Left + Math.Max(0, (workingArea.Width - initialWidth) / 2),
                workingArea.Top + Math.Max(0, (workingArea.Height - initialHeight) / 2));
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
            file.DropDownItems.Add(MakeItem("历史备份", Keys.Control | Keys.Shift | Keys.B, delegate { ShowBackupHistory(); }));
            file.DropDownItems.Add(MakeItem("导出 HTML", Keys.Control | Keys.E, delegate { ExportHtml(); }));
            file.DropDownItems.Add(MakeItem("导出 PDF", Keys.Control | Keys.Shift | Keys.E, delegate { ExportPdf(); }));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(MakeItem("退出", Keys.Alt | Keys.F4, delegate { Close(); }));

            var edit = new ToolStripMenuItem("编辑");
            edit.DropDownItems.Add(MakeItem("查找", Keys.Control | Keys.F, delegate { FindText(); }));
            edit.DropDownItems.Add(MakeItem("替换", Keys.Control | Keys.H, delegate { ReplaceText(); }));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(MakeItem("撤销", Keys.Control | Keys.Z, delegate { UndoText(); }));
            edit.DropDownItems.Add(MakeItem("重做", Keys.Control | Keys.Y, delegate { RedoText(); }));
            edit.DropDownItems.Add(MakeItem("剪切", Keys.Control | Keys.X, delegate { CutText(); }));
            edit.DropDownItems.Add(MakeItem("复制", Keys.Control | Keys.C, delegate { CopyText(); }));
            edit.DropDownItems.Add(MakeItem("粘贴", Keys.Control | Keys.V, delegate { PasteText(); }));
            edit.DropDownItems.Add(MakeItem("粘贴图片", Keys.Control | Keys.Shift | Keys.I, delegate { PasteImageFromClipboardWithNotice(); }));
            edit.DropDownItems.Add(MakeItem("全选", Keys.Control | Keys.A, delegate { SelectAllText(); }));

            var table = new ToolStripMenuItem("表格");
            table.DropDownItems.Add(MakeItem("插入表格", Keys.Control | Keys.Shift | Keys.M, delegate { InsertTableTemplate(); }));
            table.DropDownItems.Add(MakeItem("编辑当前表格", Keys.Control | Keys.Alt | Keys.T, delegate { EditCurrentTable(); }));
            table.DropDownItems.Add(MakeItem("格式化当前表格", Keys.Control | Keys.Alt | Keys.L, delegate { FormatCurrentTableWithNotice(); }));
            table.DropDownItems.Add(new ToolStripSeparator());
            table.DropDownItems.Add(MakeItem("下方添加行", Keys.Control | Keys.Alt | Keys.R, delegate { AddTableRowBelow(); }));
            table.DropDownItems.Add(MakeItem("右侧添加列", Keys.Control | Keys.Alt | Keys.C, delegate { AddTableColumnRight(); }));

            var view = new ToolStripMenuItem("视图");
            view.DropDownItems.Add(MakeItem("阅读模式", Keys.F5, delegate { TogglePreviewMode(); }));
            darkModeMenuItem = MakeItem("深色模式", Keys.Control | Keys.D, delegate { ToggleTheme(); });
            darkModeMenuItem.Checked = darkMode;
            view.DropDownItems.Add(darkModeMenuItem);
            view.DropDownItems.Add(MakeItem("刷新预览", Keys.Control | Keys.R, delegate { RenderAllNow(); }));
            view.DropDownItems.Add(MakeItem("专注模式", Keys.Control | Keys.Shift | Keys.F, delegate { ToggleFocusMode(); }));
            view.DropDownItems.Add(MakeItem("打字机模式", Keys.Control | Keys.Shift | Keys.T, delegate { ToggleTypewriterMode(); }));
            view.DropDownItems.Add(MakeItem("代码符号自动补全", Keys.Control | Keys.Shift | Keys.A, delegate { ToggleAutoPairing(); }));
            view.DropDownItems.Add(new ToolStripSeparator());
            view.DropDownItems.Add(MakeItem("放大内容", Keys.Control | Keys.Oemplus, delegate { AdjustZoom(10); }));
            view.DropDownItems.Add(MakeItem("缩小内容", Keys.Control | Keys.OemMinus, delegate { AdjustZoom(-10); }));
            view.DropDownItems.Add(MakeItem("重置缩放", Keys.Control | Keys.D0, delegate { SetZoom(120); }));

            var styles = BuildMarkdownStyleMenu();

            menu.Items.Add(file);
            menu.Items.Add(edit);
            menu.Items.Add(table);
            menu.Items.Add(view);
            menu.Items.Add(styles);
            menu.Items.Add(new ToolStripSeparator());
            undoToolbarButton = MakeHistoryToolbarButton(false, "撤销上一步  Ctrl+Z", delegate { UndoText(); });
            redoToolbarButton = MakeHistoryToolbarButton(true, "重做上一步  Ctrl+Y", delegate { RedoText(); });
            menu.Items.Add(undoToolbarButton);
            menu.Items.Add(redoToolbarButton);
            UpdateHistoryButtons();
            return menu;
        }

        private ToolStripButton MakeHistoryToolbarButton(bool redo, string toolTip, EventHandler click)
        {
            var button = new ToolStripButton();
            button.AutoSize = false;
            button.Size = new Size(34, 30);
            button.DisplayStyle = ToolStripItemDisplayStyle.Image;
            button.ImageScaling = ToolStripItemImageScaling.None;
            button.Margin = new Padding(1, 0, 1, 0);
            button.ToolTipText = toolTip;
            button.AccessibleName = redo ? "重做" : "撤销";
            button.Tag = redo;
            button.Click += click;
            return button;
        }

        private Bitmap CreateHistoryArrowImage(bool redo, Color color)
        {
            Bitmap bitmap = new Bitmap(20, 20);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen pen = new Pen(color, 1.7f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (!redo)
                {
                    graphics.DrawArc(pen, new Rectangle(4, 5, 12, 11), 205, 245);
                    graphics.DrawLine(pen, 4, 8, 4, 3);
                    graphics.DrawLine(pen, 4, 8, 9, 8);
                }
                else
                {
                    graphics.DrawArc(pen, new Rectangle(4, 5, 12, 11), 90, 245);
                    graphics.DrawLine(pen, 16, 8, 16, 3);
                    graphics.DrawLine(pen, 16, 8, 11, 8);
                }
            }
            return bitmap;
        }

        private ToolStripMenuItem BuildMarkdownStyleMenu()
        {
            var styles = new ToolStripMenuItem("样式");
            var header = new ToolStripMenuItem("分类");
            header.Enabled = false;
            header.ShortcutKeyDisplayString = "Markdown 写法";
            header.ShowShortcutKeys = true;
            styles.DropDownItems.Add(header);
            styles.DropDownItems.Add(new ToolStripSeparator());

            IList<MarkdownStyleDefinition> definitions = MarkdownStyleCatalog.Styles;
            for (int i = 0; i < definitions.Count; i++) styles.DropDownItems.Add(MakeMarkdownStyleItem(definitions[i]));
            return styles;
        }

        private ToolStripMenuItem MakeMarkdownStyleItem(MarkdownStyleDefinition style)
        {
            var item = new ToolStripMenuItem(style.Label);
            item.ShortcutKeyDisplayString = style.Example ?? string.Empty;
            item.ShowShortcutKeys = true;
            item.ToolTipText = style.Label + "：" + (style.Example ?? string.Empty);
            string styleId = style.Id;
            item.Click += delegate { ApplyMarkdownStyle(styleId); };
            return item;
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
            if (keyData == (Keys.Control | Keys.A) && IsPreviewFocused()) { SelectAllText(); return true; }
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
            if (keyData == (Keys.Control | Keys.Shift | Keys.B)) { ShowBackupHistory(); return true; }
            if (keyData == (Keys.Control | Keys.W)) { CloseCurrentDocument(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool IsPreviewFocused()
        {
            return (modernPreview != null && modernPreview.ContainsFocus) ||
                (preview != null && preview.ContainsFocus);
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
            if (markDirty && string.IsNullOrWhiteSpace(doc.Path)) EnsureDraftId(doc);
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
                UpdateHistoryButtons();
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
            if (activeDocument.Dirty && string.IsNullOrWhiteSpace(activeDocument.Path)) EnsureDraftId(activeDocument);
            UpdateDocumentTabTitle(activeDocument);
            if (activeDocument.Dirty && string.IsNullOrWhiteSpace(activeDocument.Path)) SaveDraftForDocument(activeDocument);
        }

        private void UpdateActiveDocumentState()
        {
            if (activeDocument == null) return;
            activeDocument.Path = currentFile;
            activeDocument.Text = editor.Text;
            activeDocument.Dirty = dirty;
            if (activeDocument.Dirty && string.IsNullOrWhiteSpace(activeDocument.Path)) EnsureDraftId(activeDocument);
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
            Color strip = darkMode ? Color.FromArgb(8, 12, 17) : Color.FromArgb(245, 247, 250);
            Color back = selected ? (darkMode ? Color.FromArgb(15, 22, 30) : Color.White) : (darkMode ? Color.FromArgb(10, 15, 21) : Color.FromArgb(241, 244, 248));
            Color fore = selected ? (darkMode ? Color.FromArgb(232, 238, 246) : Color.FromArgb(24, 32, 41)) : (darkMode ? Color.FromArgb(142, 154, 170) : Color.FromArgb(74, 86, 101));
            Color border = darkMode ? Color.FromArgb(24, 34, 46) : Color.FromArgb(196, 207, 220);
            Color accent = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
            using (var stripBrush = new SolidBrush(strip)) e.Graphics.FillRectangle(stripBrush, e.Bounds);
            Rectangle tabRect = Rectangle.Inflate(e.Bounds, -3, -4);
            if (tabRect.Height < 24) tabRect.Height = Math.Max(24, e.Bounds.Height - 2);
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, tabRect);
            using (var pen = new Pen(border)) e.Graphics.DrawLine(pen, tabRect.Left, tabRect.Bottom - 1, tabRect.Right - 1, tabRect.Bottom - 1);
            if (selected)
            {
                using (var pen = new Pen(accent, 2f)) e.Graphics.DrawLine(pen, tabRect.Left + 8, tabRect.Top, tabRect.Right - 8, tabRect.Top);
            }
            Rectangle textRect = new Rectangle(tabRect.Left + 10, tabRect.Top + 1, Math.Max(10, tabRect.Width - 34), Math.Max(18, tabRect.Height - 2));
            TextRenderer.DrawText(e.Graphics, page.Text, documentTabs.Font, textRect, fore, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            Rectangle closeRect = GetTabCloseRect(e.Index);
            TextRenderer.DrawText(e.Graphics, "×", outlineBoldFont ?? documentTabs.Font, closeRect, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void OnNavigationTabDrawItem(object sender, DrawItemEventArgs e)
        {
            if (navigationTabs == null || e.Index < 0 || e.Index >= navigationTabs.TabPages.Count) return;
            bool selected = e.Index == navigationTabs.SelectedIndex;
            Color baseBack = darkMode ? Color.FromArgb(13, 19, 27) : Color.FromArgb(238, 242, 246);
            Color back = selected ? (darkMode ? Color.FromArgb(24, 45, 48) : Color.FromArgb(226, 242, 239)) : baseBack;
            Color fore = selected ? (darkMode ? Color.FromArgb(235, 241, 248) : Color.FromArgb(24, 32, 41)) : (darkMode ? Color.FromArgb(142, 154, 170) : Color.FromArgb(74, 86, 101));
            Color accent = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
            using (var brush = new SolidBrush(baseBack)) e.Graphics.FillRectangle(brush, e.Bounds);
            Rectangle tabRect = Rectangle.Inflate(e.Bounds, -4, -4);
            using (GraphicsPath path = FluentGeometry.RoundedRectangle(tabRect, 8))
            using (var brush = new SolidBrush(back))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(brush, path);
                if (selected)
                {
                    using (var pen = new Pen(FluentGeometry.Blend(accent, back, 0.48f))) e.Graphics.DrawPath(pen, path);
                }
            }
            TextRenderer.DrawText(e.Graphics, navigationTabs.TabPages[e.Index].Text, navigationTabs.Font, tabRect, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private ImageList CreateFileTreeImageList()
        {
            ImageList images = new ImageList();
            images.ColorDepth = ColorDepth.Depth32Bit;
            images.ImageSize = new Size(16, 16);
            images.TransparentColor = Color.Transparent;
            images.Images.Add("workspace", DrawTreeIcon("workspace"));
            images.Images.Add("recent", DrawTreeIcon("recent"));
            images.Images.Add("folder", DrawTreeIcon("folder"));
            images.Images.Add("file", DrawTreeIcon("file"));
            images.Images.Add("info", DrawTreeIcon("info"));
            return images;
        }

        private Bitmap DrawTreeIcon(string kind)
        {
            Bitmap bitmap = new Bitmap(16, 16);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color accent = Color.FromArgb(58, 174, 162);
                Color muted = Color.FromArgb(120, 137, 156);
                if (kind == "folder")
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddPolygon(new[] { new Point(1, 5), new Point(6, 5), new Point(7, 7), new Point(15, 7), new Point(14, 14), new Point(1, 14) });
                        using (SolidBrush brush = new SolidBrush(Color.FromArgb(210, 167, 91))) graphics.FillPath(brush, path);
                    }
                }
                else if (kind == "file")
                {
                    using (Pen pen = new Pen(muted, 1.25f))
                    {
                        graphics.DrawRectangle(pen, 3, 1, 9, 13);
                        graphics.DrawLine(pen, 5, 6, 10, 6);
                        graphics.DrawLine(pen, 5, 9, 10, 9);
                    }
                }
                else if (kind == "recent")
                {
                    using (Pen pen = new Pen(muted, 1.5f))
                    {
                        graphics.DrawEllipse(pen, 2, 2, 12, 12);
                        graphics.DrawLine(pen, 8, 4, 8, 8);
                        graphics.DrawLine(pen, 8, 8, 11, 10);
                    }
                }
                else if (kind == "workspace")
                {
                    using (Pen pen = new Pen(accent, 1.5f))
                    {
                        graphics.DrawRectangle(pen, 2, 3, 12, 10);
                        graphics.DrawLine(pen, 5, 1, 11, 1);
                    }
                }
                else
                {
                    using (SolidBrush brush = new SolidBrush(muted)) graphics.FillEllipse(brush, 6, 6, 4, 4);
                }
            }
            return bitmap;
        }

        private void DrawFileTreeNode(object sender, DrawTreeNodeEventArgs e)
        {
            if (fileTree == null || e.Node == null) return;
            bool selected = (e.State & TreeNodeStates.Selected) != 0;
            bool section = e.Node.Parent == null && (e.Node.Name == "recent" || e.Node.Name == "workspace");
            Color background = darkMode ? Color.FromArgb(13, 19, 27) : Color.FromArgb(238, 242, 246);
            Color selectedBack = darkMode ? Color.FromArgb(25, 54, 57) : Color.FromArgb(216, 238, 235);
            Color text = darkMode ? Color.FromArgb(214, 223, 234) : Color.FromArgb(37, 48, 61);
            Color muted = darkMode ? Color.FromArgb(144, 158, 176) : Color.FromArgb(91, 106, 124);
            Rectangle row = new Rectangle(Math.Max(2, e.Bounds.Left - 23), e.Bounds.Top + 1, Math.Max(10, fileTree.ClientSize.Width - Math.Max(2, e.Bounds.Left - 23) - 5), Math.Max(20, e.Bounds.Height - 2));
            using (SolidBrush clear = new SolidBrush(background)) e.Graphics.FillRectangle(clear, new Rectangle(e.Bounds.Left, e.Bounds.Top, Math.Max(1, fileTree.ClientSize.Width - e.Bounds.Left), e.Bounds.Height));
            if (selected)
            {
                using (GraphicsPath path = FluentGeometry.RoundedRectangle(row, 6))
                using (SolidBrush brush = new SolidBrush(selectedBack))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(brush, path);
                }
            }
            Font font = section && outlineBoldFont != null ? outlineBoldFont : fileTree.Font;
            Color fore = section ? (selected ? text : muted) : text;
            Rectangle textBounds = new Rectangle(e.Bounds.Left + 2, e.Bounds.Top, Math.Max(10, fileTree.ClientSize.Width - e.Bounds.Left - 8), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Node.Text, font, textBounds, fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (section)
            {
                Color divider = darkMode ? Color.FromArgb(31, 43, 57) : Color.FromArgb(207, 216, 226);
                using (Pen pen = new Pen(divider)) e.Graphics.DrawLine(pen, row.Left + 2, row.Bottom, row.Right - 2, row.Bottom);
            }
        }

        private Rectangle GetTabCloseRect(int index)
        {
            Rectangle bounds = documentTabs.GetTabRect(index);
            int size = 16;
            int y = bounds.Top + Math.Max(2, (bounds.Height - size) / 2);
            return new Rectangle(bounds.Right - 26, y, size, size);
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
                if (result == DialogResult.No) DeleteDraftForDocument(activeDocument);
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
                for (int i = 0; i < openDocuments.Count; i++)
                {
                    DeleteDraftForDocument(openDocuments[i]);
                    openDocuments[i].Dirty = false;
                    UpdateDocumentTabTitle(openDocuments[i]);
                }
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
            CancelBackgroundAutoSave();
            if (string.IsNullOrWhiteSpace(currentFile)) { SaveAs(); return; }
            try
            {
                string path = currentFile;
                string text = editor.Text;
                WriteSavedFileWithBackup(path, text, true);
                DeleteDraftForDocument(activeDocument);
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
        private async void ShowBackupHistory()
        {
            if (string.IsNullOrWhiteSpace(currentFile))
            {
                MessageBox.Show(this, "未命名文档还没有可恢复的已保存文件历史。请先保存为文件。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!File.Exists(currentFile))
            {
                MessageBox.Show(this, "当前文件不存在，无法读取历史备份。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            await FlushActivePreviewEditAsync();

            using (var dialog = new BackupHistoryForm(GetSavedFileBackups(), currentFile, editor.Text, darkMode, Font))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                RestoreBackupVersion(dialog.SelectedBackup);
            }
        }

        private void RestoreBackupVersion(SavedFileBackupEntry entry)
        {
            if (entry == null) return;
            string restoredText;
            try
            {
                restoredText = GetSavedFileBackups().ReadBackupText(entry);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法读取选中的备份：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var result = MessageBox.Show(this,
                "将用选中的历史版本替换当前文档内容。\r\n\r\n当前编辑内容会先额外保存为一份历史备份，方便撤回。是否继续？",
                "恢复历史备份",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            try
            {
                if (autoSaveTimer != null) autoSaveTimer.Stop();
                CancelBackgroundAutoSave();
                GetSavedFileBackups().SaveSnapshot(currentFile, editor.Text);

                formattingEditor = true;
                try { editor.Text = NormalizeForEditor(restoredText); }
                finally { formattingEditor = false; }

                dirty = true;
                UpdateActiveDocumentState();
                if (!string.IsNullOrEmpty(activeSearchQuery)) BuildSearchResults(activeSearchQuery, false);
                RenderAllNow();
                ApplyEditorHighlighting();
                QueueAutoSave();
                UpdateStatus();
                MessageBox.Show(this, "已恢复选中的历史版本。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "恢复历史备份失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

        private async void RefreshFileList()
        {
            if (fileTree == null) return;
            CancelFileTreeRefresh();
            int refreshVersion = ++fileTreeRefreshVersion;
            var cancellation = new System.Threading.CancellationTokenSource();
            fileTreeRefreshCancellation = cancellation;
            string directory = GetCurrentWorkspaceDirectory();
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                DisposeWorkspaceWatcher();
                ShowFileTreeMessage("当前工作区不可用");
                if (fileTreeRefreshCancellation == cancellation) fileTreeRefreshCancellation = null;
                return;
            }

            UpdateWorkspaceWatcher(directory);
            ShowFileTreeLoading(directory);

            WorkspaceFileListSnapshot snapshot = null;
            try
            {
                snapshot = await Task.Factory.StartNew(delegate
                {
                    bool truncated;
                    List<string> files = CollectWorkspaceDocumentFiles(directory, 1000, out truncated, cancellation.Token);
                    return new WorkspaceFileListSnapshot { Directory = directory, Files = files, Truncated = truncated };
                }, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                if (refreshVersion == fileTreeRefreshVersion) ShowFileTreeMessage("文件树加载失败");
                return;
            }
            finally
            {
                if (fileTreeRefreshCancellation == cancellation) fileTreeRefreshCancellation = null;
            }

            if (IsDisposed || cancellation.IsCancellationRequested || refreshVersion != fileTreeRefreshVersion || snapshot == null) return;
            ApplyFileTreeSnapshot(snapshot);
        }

        private void CancelFileTreeRefresh()
        {
            fileTreeRefreshVersion++;
            if (fileTreeRefreshCancellation == null) return;
            try { fileTreeRefreshCancellation.Cancel(); }
            catch { }
            fileTreeRefreshCancellation = null;
        }

        private TreeNode CreateWorkspaceRootNode(string directory)
        {
            TreeNode workspaceRoot = new TreeNode("工作区文件");
            workspaceRoot.Name = "workspace";
            workspaceRoot.ImageKey = "workspace";
            workspaceRoot.SelectedImageKey = "workspace";
            workspaceRoot.ToolTipText = directory;
            return workspaceRoot;
        }

        private void UpdateWorkspaceHeader(string directory)
        {
            if (workspaceNameLabel == null || workspacePathLabel == null) return;
            string clean = string.IsNullOrWhiteSpace(directory) ? string.Empty : directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string name = string.IsNullOrWhiteSpace(clean) ? "未选择文件夹" : Path.GetFileName(clean);
            if (string.IsNullOrWhiteSpace(name)) name = clean;
            workspaceNameLabel.Text = name;
            workspaceNameLabel.Tag = directory;
            workspacePathLabel.Text = string.IsNullOrWhiteSpace(directory) ? "请选择 Markdown 工作区" : CompactWorkspacePath(directory);
            workspacePathLabel.Tag = directory;
            if (workspaceToolTip != null)
            {
                workspaceToolTip.SetToolTip(workspaceNameLabel, directory ?? string.Empty);
                workspaceToolTip.SetToolTip(workspacePathLabel, directory ?? string.Empty);
            }
        }

        private string CompactWorkspacePath(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) return string.Empty;
            string clean = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetPathRoot(clean) ?? string.Empty;
            string leaf = Path.GetFileName(clean);
            string parent = Path.GetFileName(Path.GetDirectoryName(clean) ?? string.Empty);
            if (clean.Length <= 38 || string.IsNullOrWhiteSpace(leaf)) return clean;
            if (string.IsNullOrWhiteSpace(parent)) return root + "…\\" + leaf;
            return root + "…\\" + parent + "\\" + leaf;
        }

        private void ShowFileTreeMessage(string message)
        {
            if (fileTree == null) return;
            UpdateWorkspaceHeader(GetCurrentWorkspaceDirectory());
            updatingFileList = true;
            SetControlRedraw(fileTree, false);
            try
            {
                fileTree.BeginUpdate();
                fileTree.Nodes.Clear();
                TreeNode messageNode = new TreeNode(message);
                messageNode.ImageKey = "info";
                messageNode.SelectedImageKey = "info";
                fileTree.Nodes.Add(messageNode);
            }
            finally
            {
                fileTree.EndUpdate();
                SetControlRedraw(fileTree, true);
                fileTree.Invalidate();
                updatingFileList = false;
            }
        }

        private void ShowFileTreeLoading(string directory)
        {
            if (fileTree == null) return;
            UpdateWorkspaceHeader(directory);
            updatingFileList = true;
            SetControlRedraw(fileTree, false);
            try
            {
                fileTree.BeginUpdate();
                fileTree.Nodes.Clear();
                TreeNode recentRoot = CreateRecentRootNode();
                fileTree.Nodes.Add(recentRoot);
                AddRecentFilesToTree(recentRoot);
                TreeNode workspaceRoot = CreateWorkspaceRootNode(directory);
                workspaceRoot.Nodes.Add(CreateInfoTreeNode("正在加载..."));
                fileTree.Nodes.Add(workspaceRoot);
                recentRoot.Collapse();
                workspaceRoot.Expand();
            }
            finally
            {
                fileTree.EndUpdate();
                SetControlRedraw(fileTree, true);
                fileTree.Invalidate();
                updatingFileList = false;
            }
        }

        private void ApplyFileTreeSnapshot(WorkspaceFileListSnapshot snapshot)
        {
            if (fileTree == null || snapshot == null) return;
            UpdateWorkspaceHeader(snapshot.Directory);
            updatingFileList = true;
            SetControlRedraw(fileTree, false);
            try
            {
                fileTree.BeginUpdate();
                fileTree.Nodes.Clear();
                TreeNode recentRoot = CreateRecentRootNode();
                fileTree.Nodes.Add(recentRoot);
                AddRecentFilesToTree(recentRoot);
                TreeNode workspaceRoot = CreateWorkspaceRootNode(snapshot.Directory);
                fileTree.Nodes.Add(workspaceRoot);

                TreeNode selectedNode = null;
                List<string> files = snapshot.Files ?? new List<string>();
                for (int i = 0; i < files.Count; i++)
                {
                    TreeNode node = AddFileToWorkspaceTree(workspaceRoot, snapshot.Directory, files[i]);
                    if (!string.IsNullOrWhiteSpace(currentFile) && string.Equals(files[i], currentFile, StringComparison.OrdinalIgnoreCase)) selectedNode = node;
                }
                workspaceRoot.Text = "工作区文件  ·  " + files.Count.ToString();
                if (files.Count == 0) workspaceRoot.Nodes.Add(CreateInfoTreeNode("当前工作区没有 Markdown 文档"));
                if (snapshot.Truncated) workspaceRoot.Nodes.Add(CreateInfoTreeNode("仅显示前 1000 个文档"));

                recentRoot.Collapse();
                workspaceRoot.Expand();
                if (selectedNode != null)
                {
                    selectedNode.EnsureVisible();
                    fileTree.SelectedNode = selectedNode;
                }
            }
            finally
            {
                fileTree.EndUpdate();
                SetControlRedraw(fileTree, true);
                fileTree.Invalidate();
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
                node.ImageKey = "file";
                node.SelectedImageKey = "file";
                root.Nodes.Add(node);
                count++;
            }
            if (count == 0) root.Nodes.Add(CreateInfoTreeNode("暂无最近文件"));
            root.Text = "最近文件  ·  " + count.ToString();
        }

        private TreeNode CreateRecentRootNode()
        {
            TreeNode node = new TreeNode("最近文件");
            node.Name = "recent";
            node.ImageKey = "recent";
            node.SelectedImageKey = "recent";
            return node;
        }

        private TreeNode CreateInfoTreeNode(string text)
        {
            TreeNode node = new TreeNode(text);
            node.ImageKey = "info";
            node.SelectedImageKey = "info";
            return node;
        }

        private TreeNode AddFileToWorkspaceTree(TreeNode root, string directory, string path)
        {
            string display = MakeWorkspaceDisplayPath(directory, path);
            string[] parts = display.Split('/');
            TreeNode parent = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) continue;
                string folderPath = directory;
                for (int p = 0; p <= i; p++) folderPath = Path.Combine(folderPath, parts[p]);
                TreeNode child = FindChildFolderNode(parent, parts[i]);
                if (child == null)
                {
                    child = new TreeNode(parts[i]);
                    child.ToolTipText = folderPath;
                    child.ImageKey = "folder";
                    child.SelectedImageKey = "folder";
                    parent.Nodes.Add(child);
                }
                parent = child;
            }
            string name = parts.Length == 0 ? Path.GetFileName(path) : parts[parts.Length - 1];
            TreeNode fileNode = new TreeNode(name);
            fileNode.Tag = path;
            fileNode.ToolTipText = path;
            fileNode.ImageKey = "file";
            fileNode.SelectedImageKey = "file";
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
            return CollectWorkspaceDocumentFiles(GetCurrentWorkspaceDirectory(), limit, out truncated, System.Threading.CancellationToken.None);
        }

        private List<string> CollectWorkspaceDocumentFiles(string root, int limit, out bool truncated, System.Threading.CancellationToken cancellationToken)
        {
            truncated = false;
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return result;

            var pending = new Queue<string>();
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string directory = pending.Dequeue();
                string[] files;
                try { files = Directory.GetFiles(directory, "*.*", SearchOption.TopDirectoryOnly); }
                catch { continue; }
                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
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
                    cancellationToken.ThrowIfCancellationRequested();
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

        private async void OpenWikiLink(string rawTarget)
        {
            string target = (rawTarget ?? string.Empty).Trim();
            if (target.Length == 0) return;
            int headingIndex = target.IndexOf('#');
            if (headingIndex >= 0) target = target.Substring(0, headingIndex).Trim();
            if (target.Length == 0)
            {
                MessageBox.Show(this, "当前版本需要在 # 标题前写明文档名。", "内部链接", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string workspace = GetCurrentWorkspaceDirectory();
            string sourceFile = currentFile;
            string resolved = null;
            try
            {
                resolved = await Task.Factory.StartNew(delegate { return ResolveWikiLinkPath(target, sourceFile, workspace); });
            }
            catch
            {
                resolved = null;
            }
            if (IsDisposed) return;
            if (string.IsNullOrWhiteSpace(resolved))
            {
                MessageBox.Show(this, "找不到内部链接对应的文档：\r\n" + rawTarget + "\r\n\r\n请确认文件位于当前工作区，且名称与链接一致。", "内部链接", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            OpenFile(resolved);
        }

        private string ResolveWikiLinkPath(string target, string sourceFile, string workspace)
        {
            bool truncated;
            List<string> files = CollectWorkspaceDocumentFiles(workspace, 5000, out truncated, System.Threading.CancellationToken.None);
            return WikiLinkResolver.Resolve(target, sourceFile, workspace, files);
        }

        private void OnFileTreeItemDrag(object sender, ItemDragEventArgs e)
        {
            TreeNode node = e.Item as TreeNode;
            string path = GetTreeNodeFilePath(node);
            if (string.IsNullOrWhiteSpace(path)) return;
            fileTree.DoDragDrop(node, DragDropEffects.Move);
        }

        private void OnFileTreeDragEnter(object sender, DragEventArgs e)
        {
            UpdateFileTreeDragEffect(e);
        }

        private void OnFileTreeDragOver(object sender, DragEventArgs e)
        {
            UpdateFileTreeDragEffect(e);
        }

        private void OnFileTreeDragDrop(object sender, DragEventArgs e)
        {
            if (fileTree == null || e == null) return;
            TreeNode sourceNode = GetDraggedTreeNode(e);
            string sourcePath = GetTreeNodeFilePath(sourceNode);
            TreeNode targetNode = fileTree.GetNodeAt(fileTree.PointToClient(new Point(e.X, e.Y)));
            string targetDirectory = GetTreeDropDirectory(targetNode);
            if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory)) return;

            string targetPath = Path.Combine(targetDirectory, Path.GetFileName(sourcePath));
            MoveTreeFile(sourcePath, targetPath);
        }

        private void UpdateFileTreeDragEffect(DragEventArgs e)
        {
            if (fileTree == null || e == null)
            {
                if (e != null) e.Effect = DragDropEffects.None;
                return;
            }

            TreeNode sourceNode = GetDraggedTreeNode(e);
            string sourcePath = GetTreeNodeFilePath(sourceNode);
            TreeNode targetNode = fileTree.GetNodeAt(fileTree.PointToClient(new Point(e.X, e.Y)));
            string targetDirectory = GetTreeDropDirectory(targetNode);
            bool canMove = CanMoveTreeFileToDirectory(sourcePath, targetDirectory);
            e.Effect = canMove ? DragDropEffects.Move : DragDropEffects.None;
            if (canMove && targetNode != null && fileTree.SelectedNode != targetNode)
            {
                suppressFileTreeOpen = true;
                try { fileTree.SelectedNode = targetNode; }
                finally { suppressFileTreeOpen = false; }
            }
        }

        private TreeNode GetDraggedTreeNode(DragEventArgs e)
        {
            if (e == null || e.Data == null) return null;
            return e.Data.GetData(typeof(TreeNode)) as TreeNode;
        }

        private string GetTreeDropDirectory(TreeNode node)
        {
            if (node == null || !IsWorkspaceTreeNode(node)) return null;
            string filePath = GetTreeNodeFilePath(node);
            if (!string.IsNullOrWhiteSpace(filePath)) return Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(node.ToolTipText) && Directory.Exists(node.ToolTipText)) return node.ToolTipText;
            return null;
        }

        private bool IsWorkspaceTreeNode(TreeNode node)
        {
            if (fileTree == null || node == null || fileTree.Nodes.Count < 2) return false;
            TreeNode workspaceRoot = fileTree.Nodes[1];
            while (node != null)
            {
                if (node == workspaceRoot) return true;
                node = node.Parent;
            }
            return false;
        }

        private bool CanMoveTreeFileToDirectory(string sourcePath, string targetDirectory)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(targetDirectory)) return false;
            if (!File.Exists(sourcePath) || !Directory.Exists(targetDirectory)) return false;
            if (!IsReadableDocumentFile(sourcePath)) return false;
            string sourceDirectory = Path.GetDirectoryName(sourcePath);
            if (string.Equals(Path.GetFullPath(sourceDirectory), Path.GetFullPath(targetDirectory), StringComparison.OrdinalIgnoreCase)) return false;
            string targetPath = Path.Combine(targetDirectory, Path.GetFileName(sourcePath));
            return !string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase);
        }

        private void MoveTreeFile(string sourcePath, string targetPath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(targetPath)) return;
            if (!File.Exists(sourcePath)) return;
            string targetDirectory = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrWhiteSpace(targetDirectory) || !Directory.Exists(targetDirectory)) return;
            if (File.Exists(targetPath))
            {
                MessageBox.Show(this, "目标文件夹已有同名文件。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                FlushDeferredDocumentWork();
                File.Move(sourcePath, targetPath);
                ReplaceOpenDocumentPath(sourcePath, targetPath);
                ReplaceRecentFilePath(sourcePath, targetPath);
                RefreshFileList();
                SaveSession();
                UpdateStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "移动失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void OnFileTreeNodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Button != MouseButtons.Right || fileTree == null || e.Node == null) return;
            suppressFileTreeOpen = true;
            try { fileTree.SelectedNode = e.Node; }
            finally { suppressFileTreeOpen = false; }
            ShowFileTreeContextMenu(e.Node, e.Location);
        }

        private void ShowFileTreeContextMenu(TreeNode node, Point location)
        {
            if (fileTree == null || node == null) return;
            string filePath = GetTreeNodeFilePath(node);
            string directory = GetTreeNodeDirectory(node);
            var menu = new ContextMenuStrip();
            menu.Closed += delegate { menu.Dispose(); };

            if (!string.IsNullOrWhiteSpace(filePath))
            {
                menu.Items.Add(MakeContextItem("打开", delegate { OpenFile(filePath); }, true));
                menu.Items.Add(MakeContextItem("重命名", delegate { RenameTreeFile(filePath); }, true));
                menu.Items.Add(MakeContextItem("删除", delegate { DeleteTreeFile(filePath); }, true));
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add(MakeContextItem("新建 Markdown", delegate { CreateMarkdownFileInDirectory(directory); }, !string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory)));
            menu.Items.Add(MakeContextItem("在资源管理器中显示", delegate { RevealTreePath(string.IsNullOrWhiteSpace(filePath) ? directory : filePath); }, (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath)) || (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))));
            menu.Items.Add(MakeContextItem("刷新文件树", delegate { RefreshFileList(); }, true));

            ApplyToolStripTheme(menu, darkMode ? Color.FromArgb(8, 12, 17) : Color.FromArgb(245, 247, 250), darkMode ? Color.FromArgb(222, 230, 240) : Color.FromArgb(31, 42, 55), darkMode ? Color.FromArgb(14, 20, 28) : Color.White, darkMode ? Color.FromArgb(25, 36, 48) : Color.FromArgb(196, 207, 220));
            menu.Show(fileTree, location);
        }

        private ToolStripMenuItem MakeContextItem(string text, EventHandler handler, bool enabled)
        {
            var item = new ToolStripMenuItem(text);
            item.Enabled = enabled;
            item.Click += handler;
            return item;
        }

        private string GetTreeNodeFilePath(TreeNode node)
        {
            string path = node == null ? null : node.Tag as string;
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }

        private string GetTreeNodeDirectory(TreeNode node)
        {
            string filePath = GetTreeNodeFilePath(node);
            if (!string.IsNullOrWhiteSpace(filePath)) return Path.GetDirectoryName(filePath);
            if (node != null && !string.IsNullOrWhiteSpace(node.ToolTipText) && Directory.Exists(node.ToolTipText)) return node.ToolTipText;
            return GetCurrentWorkspaceDirectory();
        }

        private void CreateMarkdownFileInDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
            string name = Prompt.Show("新建 Markdown", "文件名");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = MakeSafeFileName(name.Trim());
            if (string.IsNullOrWhiteSpace(Path.GetExtension(name))) name += ".md";
            string path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                MessageBox.Show(this, "同名文件已存在。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                File.WriteAllText(path, "# " + Path.GetFileNameWithoutExtension(name) + Environment.NewLine + Environment.NewLine, new UTF8Encoding(false));
                RefreshFileList();
                OpenFile(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "新建文件失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RenameTreeFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            string name = Prompt.Show("重命名", "新文件名");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = MakeSafeFileName(name.Trim());
            if (string.IsNullOrWhiteSpace(Path.GetExtension(name))) name += Path.GetExtension(path);
            string target = Path.Combine(Path.GetDirectoryName(path), name);
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(target))
            {
                MessageBox.Show(this, "同名文件已存在。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                FlushDeferredDocumentWork();
                File.Move(path, target);
                ReplaceOpenDocumentPath(path, target);
                ReplaceRecentFilePath(path, target);
                RefreshFileList();
                SaveSession();
                UpdateStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "重命名失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void DeleteTreeFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            var result = MessageBox.Show(this, "确定要永久删除这个文件吗？\r\n" + path, "MDreader", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes) return;
            try
            {
                File.Delete(path);
                CloseDeletedOpenDocument(path);
                RemoveRecentFile(path);
                RefreshFileList();
                SaveSession();
                UpdateStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "删除失败：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RevealTreePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开资源管理器：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ReplaceOpenDocumentPath(string oldPath, string newPath)
        {
            for (int i = 0; i < openDocuments.Count; i++)
            {
                DocumentState doc = openDocuments[i];
                if (doc == null || string.IsNullOrWhiteSpace(doc.Path)) continue;
                if (!string.Equals(Path.GetFullPath(doc.Path), Path.GetFullPath(oldPath), StringComparison.OrdinalIgnoreCase)) continue;
                doc.Path = newPath;
                if (doc == activeDocument) currentFile = newPath;
                UpdateDocumentTabTitle(doc);
            }
        }

        private void ReplaceRecentFilePath(string oldPath, string newPath)
        {
            for (int i = 0; i < recentFiles.Count; i++)
            {
                if (string.Equals(recentFiles[i], oldPath, StringComparison.OrdinalIgnoreCase)) recentFiles[i] = newPath;
            }
            SaveRecentFiles();
            UpdateRecentFilesMenu();
        }

        private void RemoveRecentFile(string path)
        {
            for (int i = recentFiles.Count - 1; i >= 0; i--)
            {
                if (string.Equals(recentFiles[i], path, StringComparison.OrdinalIgnoreCase)) recentFiles.RemoveAt(i);
            }
            SaveRecentFiles();
            UpdateRecentFilesMenu();
        }

        private void CloseDeletedOpenDocument(string path)
        {
            for (int i = openDocuments.Count - 1; i >= 0; i--)
            {
                DocumentState doc = openDocuments[i];
                if (doc == null || string.IsNullOrWhiteSpace(doc.Path)) continue;
                if (!string.Equals(Path.GetFullPath(doc.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) continue;
                if (doc.Tab != null) documentTabs.TabPages.Remove(doc.Tab);
                openDocuments.RemoveAt(i);
                if (doc == activeDocument) activeDocument = null;
            }
            if (activeDocument == null)
            {
                if (openDocuments.Count > 0) SelectDocument(openDocuments[0]);
                else SetDocument(Sample(), null, false);
            }
        }

        private void UpdateWorkspaceWatcher(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                DisposeWorkspaceWatcher();
                return;
            }

            string fullPath;
            try { fullPath = Path.GetFullPath(directory); }
            catch { return; }
            if (string.Equals(watchedWorkspaceDirectory, fullPath, StringComparison.OrdinalIgnoreCase)) return;

            DisposeWorkspaceWatcher();
            watchedWorkspaceDirectory = fullPath;
            try
            {
                workspaceWatcher = new FileSystemWatcher(fullPath);
                workspaceWatcher.IncludeSubdirectories = true;
                workspaceWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                workspaceWatcher.Created += OnWorkspaceFileChanged;
                workspaceWatcher.Deleted += OnWorkspaceFileChanged;
                workspaceWatcher.Renamed += OnWorkspaceFileRenamed;
                workspaceWatcher.EnableRaisingEvents = true;
            }
            catch
            {
                DisposeWorkspaceWatcher();
            }
        }

        private void DisposeWorkspaceWatcher()
        {
            if (workspaceWatcher != null)
            {
                try { workspaceWatcher.EnableRaisingEvents = false; }
                catch { }
                workspaceWatcher.Created -= OnWorkspaceFileChanged;
                workspaceWatcher.Deleted -= OnWorkspaceFileChanged;
                workspaceWatcher.Renamed -= OnWorkspaceFileRenamed;
                workspaceWatcher.Dispose();
                workspaceWatcher = null;
            }
            watchedWorkspaceDirectory = null;
        }

        private void OnWorkspaceFileChanged(object sender, FileSystemEventArgs e)
        {
            if (e == null || e.ChangeType == WatcherChangeTypes.Changed || !ShouldRefreshForWatcherPath(e.FullPath)) return;
            QueueFileTreeRefreshFromWatcher();
        }

        private void OnWorkspaceFileRenamed(object sender, RenamedEventArgs e)
        {
            if (e == null) return;
            if (!ShouldRefreshForWatcherPath(e.FullPath) && !ShouldRefreshForWatcherPath(e.OldFullPath)) return;
            QueueFileTreeRefreshFromWatcher();
        }

        private bool ShouldRefreshForWatcherPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                if (Directory.Exists(path)) return true;
                string ext = Path.GetExtension(path);
                if (string.IsNullOrWhiteSpace(ext)) return true;
                return IsReadableDocumentFile(path);
            }
            catch
            {
                return false;
            }
        }

        private void QueueFileTreeRefreshFromWatcher()
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new MethodInvoker(QueueFileTreeRefreshFromWatcher)); }
                catch { }
                return;
            }
            if (fileTreeRefreshTimer == null)
            {
                RefreshFileList();
                return;
            }
            fileTreeRefreshTimer.Stop();
            fileTreeRefreshTimer.Start();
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

        private void LoadUserSettings()
        {
            try
            {
                string path = GetStateFilePath("settings.txt");
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.StartsWith("darkMode=", StringComparison.Ordinal))
                    {
                        darkMode = ParseStoredBoolean(line.Substring("darkMode=".Length), darkMode);
                    }
                }
            }
            catch { }
        }

        private void SaveUserSettings()
        {
            try
            {
                Directory.CreateDirectory(GetStateDirectory());
                string[] lines = new string[]
                {
                    "darkMode=" + (darkMode ? "true" : "false")
                };
                File.WriteAllLines(GetStateFilePath("settings.txt"), lines, new UTF8Encoding(false));
            }
            catch { }
        }

        private bool ParseStoredBoolean(string value, bool fallback)
        {
            value = (value ?? string.Empty).Trim();
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1" || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) || value == "0" || string.Equals(value, "no", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        private string GetDraftDirectory()
        {
            return Path.Combine(GetStateDirectory(), "drafts");
        }

        private string GetDraftFilePath(string draftId)
        {
            return Path.Combine(GetDraftDirectory(), draftId + ".md");
        }

        private SavedFileBackupStore GetSavedFileBackups()
        {
            if (savedFileBackups == null) savedFileBackups = new SavedFileBackupStore(GetStateDirectory());
            return savedFileBackups;
        }

        private void WriteSavedFileWithBackup(string path, string text, bool forceBackup)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            lock (filePersistenceLock)
            {
                GetSavedFileBackups().BackupBeforeOverwrite(path, text ?? string.Empty, forceBackup);
                File.WriteAllText(path, text ?? string.Empty, new UTF8Encoding(false));
            }
        }

        private void BackupCurrentFileBeforeSave(bool force)
        {
            if (string.IsNullOrWhiteSpace(currentFile) || editor == null) return;
            lock (filePersistenceLock)
            {
                GetSavedFileBackups().BackupBeforeOverwrite(currentFile, editor.Text, force);
            }
        }
        private void EnsureDraftId(DocumentState doc)
        {
            if (doc == null) return;
            if (string.IsNullOrWhiteSpace(doc.DraftId)) doc.DraftId = Guid.NewGuid().ToString("N");
        }

        private bool SaveDraftForActiveDocument()
        {
            if (activeDocument == null || editor == null) return false;
            activeDocument.Path = currentFile;
            activeDocument.Text = editor.Text;
            activeDocument.Dirty = dirty;
            if (activeDocument.Dirty && string.IsNullOrWhiteSpace(activeDocument.Path)) EnsureDraftId(activeDocument);
            UpdateDocumentTabTitle(activeDocument);
            return SaveDraftForDocument(activeDocument);
        }

        private bool SaveDraftForDocument(DocumentState doc)
        {
            if (doc == null) return false;
            if (!string.IsNullOrWhiteSpace(doc.Path) || !doc.Dirty) return false;
            string text = doc.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                DeleteDraftForDocument(doc);
                return false;
            }

            try
            {
                EnsureDraftId(doc);
                WriteDraftFile(GetDraftFilePath(doc.DraftId), text);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void WriteDraftFile(string draftPath, string text)
        {
            if (string.IsNullOrWhiteSpace(draftPath)) return;
            lock (filePersistenceLock)
            {
                string dir = Path.GetDirectoryName(draftPath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(draftPath, text ?? string.Empty, new UTF8Encoding(false));
            }
        }

        private void DeleteDraftForDocument(DocumentState doc)
        {
            if (doc == null || string.IsNullOrWhiteSpace(doc.DraftId)) return;
            try
            {
                string draftPath = GetDraftFilePath(doc.DraftId);
                lock (filePersistenceLock)
                {
                    if (File.Exists(draftPath)) File.Delete(draftPath);
                }
            }
            catch { }
            doc.DraftId = null;
        }

        private bool TryRestoreDrafts()
        {
            string dir = GetDraftDirectory();
            if (!Directory.Exists(dir)) return false;
            string[] draftFiles;
            try { draftFiles = Directory.GetFiles(dir, "*.md"); }
            catch { return false; }
            if (draftFiles.Length == 0) return false;

            Array.Sort(draftFiles, delegate(string left, string right)
            {
                return DateTime.Compare(File.GetLastWriteTimeUtc(left), File.GetLastWriteTimeUtc(right));
            });

            var usableDrafts = new List<string>();
            for (int i = 0; i < draftFiles.Length; i++)
            {
                try
                {
                    var info = new FileInfo(draftFiles[i]);
                    if (info.Exists && info.Length > 0) usableDrafts.Add(draftFiles[i]);
                }
                catch { }
            }
            if (usableDrafts.Count == 0) return false;

            var result = MessageBox.Show(this, "发现 " + usableDrafts.Count.ToString(CultureInfo.InvariantCulture) + " 个未命名草稿，是否恢复？\r\n\r\n选择“否”会保留草稿，下次空启动时仍会提示。", "MDreader", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (result != DialogResult.Yes) return false;

            int restored = 0;
            bool previousRestoring = restoringSession;
            restoringSession = true;
            try
            {
                for (int i = 0; i < usableDrafts.Count; i++)
                {
                    string draftPath = usableDrafts[i];
                    string text;
                    try { text = File.ReadAllText(draftPath, Encoding.UTF8); }
                    catch { continue; }
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    SetDocument(text, null, true);
                    if (activeDocument != null)
                    {
                        activeDocument.DraftId = Path.GetFileNameWithoutExtension(draftPath);
                        activeDocument.Text = NormalizeForEditor(text);
                        activeDocument.Dirty = true;
                        dirty = true;
                        UpdateDocumentTabTitle(activeDocument);
                    }
                    restored++;
                }
            }
            finally
            {
                restoringSession = previousRestoring;
            }

            if (restored == 0) return false;
            UpdateStatus();
            SaveSession();
            return true;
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

        private async Task<bool> TryRunPreviewEditorCommandAsync(string command, string value)
        {
            if (!modernPreviewReady || modernPreview == null || modernPreview.CoreWebView2 == null) return false;
            string script = "window.MDreaderRunEditorCommand ? window.MDreaderRunEditorCommand(" + JavaScriptString(command) + "," + JavaScriptString(value ?? string.Empty) + ") : false;";
            try
            {
                Task<string> task = modernPreview.CoreWebView2.ExecuteScriptAsync(script);
                Task completed = await Task.WhenAny(task, Task.Delay(350));
                if (completed != task)
                {
                    ObservePreviewScriptTask(task);
                    return false;
                }
                string result = await task;
                return string.Equals(result, "true", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private async void UndoText()
        {
            if (await TryRunPreviewEditorCommandAsync("undo", string.Empty))
            {
                BeginInvoke(new MethodInvoker(UpdateHistoryButtons));
                return;
            }
            if (!RestoreEditorUndoSnapshot() && editor.CanUndo) editor.Undo();
            UpdateHistoryButtons();
        }

        private async void RedoText()
        {
            if (await TryRunPreviewEditorCommandAsync("redo", string.Empty))
            {
                BeginInvoke(new MethodInvoker(UpdateHistoryButtons));
                return;
            }
            if (!RestoreEditorRedoSnapshot() && editor.CanRedo) editor.Redo();
            UpdateHistoryButtons();
        }

        private async void CutText()
        {
            if (await TryRunPreviewEditorCommandAsync("cut", string.Empty)) return;
            editor.Cut();
        }

        private async void CopyText()
        {
            if (await TryRunPreviewEditorCommandAsync("copy", string.Empty)) return;
            editor.Copy();
        }

        private async void PasteText()
        {
            if (TryPasteImageFromClipboard()) return;
            string text = null;
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) text = Clipboard.GetText(TextDataFormat.UnicodeText);
                else if (Clipboard.ContainsText()) text = Clipboard.GetText();
            }
            catch
            {
                text = null;
            }

            if (text != null && await TryRunPreviewEditorCommandAsync("pasteText", text)) return;
            editor.Paste();
        }

        private async void SelectAllText()
        {
            if (await TryRunPreviewEditorCommandAsync("selectAll", string.Empty)) return;
            if (preview != null && preview.Visible && preview.Document != null)
            {
                try
                {
                    preview.Document.ExecCommand("SelectAll", false, null);
                    return;
                }
                catch { }
            }
            editor.SelectAll();
        }

        private async void ApplyMarkdownStyle(string styleId)
        {
            MarkdownStyleDefinition style = MarkdownStyleCatalog.Find(styleId);
            if (style == null) return;
            if (await TryRunPreviewEditorCommandAsync("applyMarkdownStyle", BuildMarkdownStylePayload(style))) return;
            ApplyMarkdownStyleToEditor(style);
        }

        private void ApplyMarkdownStyleToEditor(MarkdownStyleDefinition style)
        {
            if (editor == null || style == null) return;
            MarkdownStyleResult result = MarkdownStyleApplier.Apply(editor.Text, editor.SelectionStart, editor.SelectionLength, style);
            formattingEditor = true;
            try
            {
                editor.Text = NormalizeForEditor(result.Text);
                editor.SelectionStart = Math.Max(0, Math.Min(editor.TextLength, result.SelectionStart));
                editor.SelectionLength = Math.Min(result.SelectionLength, Math.Max(0, editor.TextLength - editor.SelectionStart));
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

        private string BuildMarkdownStylePayload(MarkdownStyleDefinition style)
        {
            var builder = new StringBuilder();
            builder.Append("{");
            bool first = true;
            AppendJsonProperty(builder, "mode", style.Mode, ref first);
            AppendJsonProperty(builder, "prefix", style.Prefix, ref first);
            AppendJsonProperty(builder, "suffix", style.Suffix, ref first);
            AppendJsonProperty(builder, "placeholder", style.Placeholder, ref first);
            AppendJsonProperty(builder, "block", style.Block, ref first);
            builder.Append("}");
            return builder.ToString();
        }

        private void AppendJsonProperty(StringBuilder builder, string name, string value, ref bool first)
        {
            if (!first) builder.Append(",");
            first = false;
            builder.Append(JavaScriptString(name)).Append(":").Append(JavaScriptString(value ?? string.Empty));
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
            WriteInteractionTestTrace("preview-message " + command);
            if (string.Equals(command, "wikilink", StringComparison.Ordinal))
            {
                string wikiEncoded = message.Substring(second + 1);
                string wikiTarget;
                try { wikiTarget = Uri.UnescapeDataString(wikiEncoded); }
                catch { wikiTarget = wikiEncoded; }
                OpenWikiLink(wikiTarget);
                return;
            }
            bool switchEdit = command.StartsWith("switch:", StringComparison.Ordinal);
            bool insertLineEdit = command.StartsWith("insertline:", StringComparison.Ordinal);
            bool deleteBlankEdit = command.StartsWith("deleteblank:", StringComparison.Ordinal);
            bool tableAppendRowEdit = string.Equals(command, "tableappendrow", StringComparison.Ordinal);
            bool tableAppendColumnEdit = string.Equals(command, "tableappendcolumn", StringComparison.Ordinal);
            bool tableMoveRowEdit = command.StartsWith("tablemoverow:", StringComparison.Ordinal);
            bool tableMoveColumnEdit = command.StartsWith("tablemovecolumn:", StringComparison.Ordinal);
            bool tableCellEdit = command.StartsWith("tablecell:", StringComparison.Ordinal);
            bool tableDeleteRowsEdit = command.StartsWith("tabledeleterows:", StringComparison.Ordinal);
            bool tableDeleteColumnsEdit = command.StartsWith("tabledeletecolumns:", StringComparison.Ordinal);
            bool undoEdit = string.Equals(command, "undo", StringComparison.Ordinal);
            bool redoEdit = string.Equals(command, "redo", StringComparison.Ordinal);
            bool rerender = string.Equals(command, "finish", StringComparison.Ordinal) || string.Equals(command, "save", StringComparison.Ordinal) || switchEdit || insertLineEdit || deleteBlankEdit || tableAppendRowEdit || tableAppendColumnEdit || tableMoveRowEdit || tableMoveColumnEdit || tableCellEdit || tableDeleteRowsEdit || tableDeleteColumnsEdit || undoEdit || redoEdit;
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
            else if (insertLineEdit)
            {
                pendingPreviewEditBlockId = -1;
                pendingPreviewEditStartLine = -1;
                int targetLine;
                if (int.TryParse(command.Substring("insertline:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out targetLine)) pendingPreviewEditStartLine = Math.Max(0, targetLine);
            }
            else if (deleteBlankEdit)
            {
                pendingPreviewEditBlockId = -1;
                pendingPreviewEditStartLine = -1;
                int targetLine;
                if (int.TryParse(command.Substring("deleteblank:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out targetLine)) pendingPreviewEditStartLine = Math.Max(0, targetLine);
            }
            int id;
            if (!int.TryParse(message.Substring(first + 1, second - first - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
            string encoded = message.Substring(second + 1);
            string source;
            try { source = Uri.UnescapeDataString(encoded); }
            catch { source = encoded; }
            if (undoEdit)
            {
                RestoreEditorUndoSnapshot();
                return;
            }
            if (redoEdit)
            {
                RestoreEditorRedoSnapshot();
                return;
            }
            if (tableAppendRowEdit)
            {
                AppendPreviewTableRow(id, source);
                return;
            }
            if (tableAppendColumnEdit)
            {
                AppendPreviewTableColumn(id, source);
                return;
            }
            if (tableMoveRowEdit)
            {
                int fromRow, toRow;
                if (TryParseTableMoveCommand(command.Substring("tablemoverow:".Length), out fromRow, out toRow)) MovePreviewTableRow(id, fromRow, toRow, source);
                return;
            }
            if (tableMoveColumnEdit)
            {
                int fromColumn, toColumn;
                if (TryParseTableMoveCommand(command.Substring("tablemovecolumn:".Length), out fromColumn, out toColumn)) MovePreviewTableColumn(id, fromColumn, toColumn, source);
                return;
            }
            if (tableCellEdit)
            {
                int row, column;
                if (TryParseTableMoveCommand(command.Substring("tablecell:".Length), out row, out column)) UpdatePreviewTableCell(id, row, column, source);
                return;
            }
            if (tableDeleteRowsEdit)
            {
                DeletePreviewTableRows(id, command.Substring("tabledeleterows:".Length), source);
                return;
            }
            if (tableDeleteColumnsEdit)
            {
                DeletePreviewTableColumns(id, command.Substring("tabledeletecolumns:".Length), source);
                return;
            }
            if (deleteBlankEdit) DeletePreviewBlankBlock(id, source, rerender);
            else ReplacePreviewBlockSource(id, source, rerender);
            if (string.Equals(command, "save", StringComparison.Ordinal)) Save();
        }

        private void WriteInteractionTestTrace(string value)
        {
            string path = Environment.GetEnvironmentVariable("MDREADER_TEST_TRACE");
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                File.AppendAllText(path, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + " " + (value ?? string.Empty) + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        private void RecordEditorUndoSnapshot(bool clearRedo = true)
        {
            if (editor == null || activeDocument == null) return;
            string text = editor.Text ?? string.Empty;
            Stack<EditorUndoSnapshot> undo = activeDocument.UndoSnapshots;
            if (undo.Count > 0 && string.Equals(undo.Peek().Text ?? string.Empty, text, StringComparison.Ordinal)) return;
            undo.Push(new EditorUndoSnapshot { Text = text, SelectionStart = editor.SelectionStart });
            if (clearRedo) activeDocument.RedoSnapshots.Clear();
            while (undo.Count > 80)
            {
                var snapshots = undo.ToArray();
                undo.Clear();
                for (int i = snapshots.Length - 2; i >= 0; i--) undo.Push(snapshots[i]);
            }
            UpdateHistoryButtons();
        }

        private bool RestoreEditorUndoSnapshot()
        {
            if (editor == null || activeDocument == null || activeDocument.UndoSnapshots.Count == 0) return false;
            activeDocument.RedoSnapshots.Push(new EditorUndoSnapshot { Text = editor.Text ?? string.Empty, SelectionStart = editor.SelectionStart });
            return ApplyEditorHistorySnapshot(activeDocument.UndoSnapshots.Pop());
        }

        private bool RestoreEditorRedoSnapshot()
        {
            if (editor == null || activeDocument == null || activeDocument.RedoSnapshots.Count == 0) return false;
            RecordEditorUndoSnapshot(false);
            return ApplyEditorHistorySnapshot(activeDocument.RedoSnapshots.Pop());
        }

        private bool ApplyEditorHistorySnapshot(EditorUndoSnapshot snapshot)
        {
            if (editor == null || snapshot == null) return false;
            formattingEditor = true;
            try
            {
                editor.Text = NormalizeForEditor(snapshot.Text ?? string.Empty);
                editor.SelectionStart = Math.Max(0, Math.Min(editor.TextLength, snapshot.SelectionStart));
                editor.SelectionLength = 0;
            }
            finally
            {
                formattingEditor = false;
            }
            dirty = true;
            UpdateActiveDocumentState();
            QueueAutoSave();
            RenderAllNow();
            ApplyEditorHighlighting();
            UpdateStatus();
            UpdateHistoryButtons();
            return true;
        }

        private void UpdateHistoryButtons()
        {
            bool hasDocument = activeDocument != null;
            bool canUndo = hasDocument && (activeDocument.UndoSnapshots.Count > 0 || (editor != null && editor.CanUndo));
            bool canRedo = hasDocument && (activeDocument.RedoSnapshots.Count > 0 || (editor != null && editor.CanRedo));
            if (undoToolbarButton != null) undoToolbarButton.Enabled = canUndo;
            if (redoToolbarButton != null) redoToolbarButton.Enabled = canRedo;
        }
        private void AppendPreviewTableRow(int id, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            RecordEditorUndoSnapshot();
            int rowIndex = MarkdownTableMutation.AppendRow(table.Rows, table.ColumnCount);
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, rowIndex + 1, 0);
        }

        private void AppendPreviewTableColumn(int id, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            RecordEditorUndoSnapshot();
            int columnIndex = MarkdownTableMutation.AppendColumn(table.Rows, ref table.Alignments, table.ColumnCount);
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, 0, columnIndex);
        }

        private bool TryParseTableMoveCommand(string value, out int from, out int to)
        {
            from = -1;
            to = -1;
            string[] parts = (value ?? string.Empty).Split(':');
            return parts.Length >= 2
                && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out from)
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out to);
        }

        private void MovePreviewTableRow(int id, int fromRow, int toRow, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            if (table.Rows.Count <= 2) return;
            if (fromRow < 1 || fromRow >= table.Rows.Count) return;
            if (toRow < 1 || toRow > table.Rows.Count) return;
            if (toRow == fromRow || toRow == fromRow + 1) return;
            RecordEditorUndoSnapshot();
            int insertAt = MarkdownTableMutation.MoveRow(table.Rows, fromRow, toRow);
            if (insertAt < 0) return;
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, insertAt + 1, 0);
        }

        private void MovePreviewTableColumn(int id, int fromColumn, int toColumn, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            if (table.ColumnCount <= 1) return;
            if (fromColumn < 0 || fromColumn >= table.ColumnCount) return;
            if (toColumn < 0 || toColumn > table.ColumnCount) return;
            if (toColumn == fromColumn || toColumn == fromColumn + 1) return;
            RecordEditorUndoSnapshot();
            int alignInsertAt = MarkdownTableMutation.MoveColumn(table.Rows, ref table.Alignments, table.ColumnCount, fromColumn, toColumn);
            if (alignInsertAt < 0) return;
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            ReplaceCurrentTable(table, formatted, 0, alignInsertAt);
        }

        private void UpdatePreviewTableCell(int id, int row, int column, string value)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, out table)) return;
            RecordEditorUndoSnapshot();
            row = Math.Max(0, Math.Min(table.Rows.Count - 1, row));
            column = Math.Max(0, Math.Min(table.ColumnCount - 1, column));
            var cells = new List<string>(table.Rows[row]);
            while (cells.Count < table.ColumnCount) cells.Add(string.Empty);
            cells[column] = NormalizeMarkdownNewlines(value ?? string.Empty).Replace("\n", " ").Trim();
            table.Rows[row] = cells.ToArray();
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            int caretLineOffset = row == 0 ? 0 : row + 1;
            ReplaceCurrentTable(table, formatted, caretLineOffset, column);
        }

        private List<int> ParseTableIndexList(string value, int minInclusive, int maxExclusive)
        {
            var indexes = new List<int>();
            string[] parts = (value ?? string.Empty).Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                int index;
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) continue;
                if (index < minInclusive || index >= maxExclusive) continue;
                if (!indexes.Contains(index)) indexes.Add(index);
            }
            indexes.Sort();
            return indexes;
        }

        private void DeletePreviewTableRows(int id, string value, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            var indexes = ParseTableIndexList(value, 1, table.Rows.Count);
            if (indexes.Count == 0) return;
            RecordEditorUndoSnapshot();
            for (int i = indexes.Count - 1; i >= 0; i--) table.Rows.RemoveAt(indexes[i]);
            if (table.Rows.Count == 1) table.Rows.Add(EmptyTableRow(table.ColumnCount));
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            int caretLineOffset = Math.Min(table.Rows.Count, indexes[0] + 1);
            ReplaceCurrentTable(table, formatted, caretLineOffset, 0);
        }

        private void DeletePreviewTableColumns(int id, string value, string source)
        {
            MarkdownTableRange table;
            if (!TryGetPreviewTable(id, source, out table)) return;
            var indexes = ParseTableIndexList(value, 0, table.ColumnCount);
            if (indexes.Count == 0) return;
            RecordEditorUndoSnapshot();
            for (int r = 0; r < table.Rows.Count; r++)
            {
                var cells = new List<string>(table.Rows[r]);
                while (cells.Count < table.ColumnCount) cells.Add(string.Empty);
                for (int i = indexes.Count - 1; i >= 0; i--) cells.RemoveAt(indexes[i]);
                if (cells.Count == 0) cells.Add(r == 0 ? "列 1" : string.Empty);
                table.Rows[r] = cells.ToArray();
            }
            var aligns = new List<string>(NormalizeTableAlignments(table.Alignments, table.ColumnCount));
            for (int i = indexes.Count - 1; i >= 0; i--) aligns.RemoveAt(indexes[i]);
            if (aligns.Count == 0) aligns.Add(string.Empty);
            table.Alignments = aligns.ToArray();
            table.ColumnCount = Math.Max(1, table.ColumnCount - indexes.Count);
            string formatted = FormatMarkdownTable(table.Rows, table.Alignments);
            int caretColumn = Math.Min(Math.Max(0, table.ColumnCount - 1), indexes[0]);
            ReplaceCurrentTable(table, formatted, 0, caretColumn);
        }

        private bool TryGetPreviewTable(int id, out MarkdownTableRange table)
        {
            return TryGetPreviewTable(id, null, out table);
        }

        private bool TryGetPreviewTable(int id, string expectedSource, out MarkdownTableRange table)
        {
            table = null;
            if (editor == null) return false;
            string normalizedExpected = NormalizeMarkdownNewlines(expectedSource ?? string.Empty).Trim();
            MarkdownEditBlock block = FindPreviewBlockById(id);
            if (IsPreviewTableBlock(block) && (normalizedExpected.Length == 0 || PreviewBlockSourceMatches(block, normalizedExpected)))
            {
                return TryBuildPreviewTable(block, out table);
            }

            if (normalizedExpected.Length > 0)
            {
                for (int i = 0; i < previewBlocks.Count; i++)
                {
                    MarkdownEditBlock candidate = previewBlocks[i];
                    if (!IsPreviewTableBlock(candidate) || !PreviewBlockSourceMatches(candidate, normalizedExpected)) continue;
                    return TryBuildPreviewTable(candidate, out table);
                }
            }
            return false;
        }

        private MarkdownEditBlock FindPreviewBlockById(int id)
        {
            for (int i = 0; i < previewBlocks.Count; i++)
            {
                if (previewBlocks[i].Id == id) return previewBlocks[i];
            }
            return null;
        }

        private bool PreviewBlockSourceMatches(MarkdownEditBlock block, string normalizedExpected)
        {
            if (block == null) return false;
            string blockSource = NormalizeMarkdownNewlines(block.Source ?? string.Empty).Trim();
            return string.Equals(blockSource, normalizedExpected, StringComparison.Ordinal);
        }

        private bool IsPreviewTableBlock(MarkdownEditBlock block)
        {
            return block != null && string.Equals(block.Kind, "table", StringComparison.Ordinal);
        }

        private bool TryBuildPreviewTable(MarkdownEditBlock block, out MarkdownTableRange table)
        {
            table = null;
            if (block == null || editor == null) return false;
            string[] lines = editor.Lines;
            if (block.StartLine < 0 || block.StartLine + 1 >= lines.Length) return false;
            if (!IsPotentialTableRow(lines[block.StartLine]) || !IsTableSeparatorLine(lines[block.StartLine + 1])) return false;
            int endLine = block.StartLine + 1;
            while (endLine + 1 < lines.Length && IsPotentialTableRow(lines[endLine + 1])) endLine++;
            table = BuildTableRange(lines, block.StartLine, endLine);
            return table != null;
        }

        private void DeletePreviewBlankBlock(int id, string source, bool rerender)
        {
            if (NormalizeMarkdownNewlines(source ?? string.Empty).Length > 0) return;
            MarkdownEditBlock block = null;
            for (int i = 0; i < previewBlocks.Count; i++)
            {
                if (previewBlocks[i].Id == id) { block = previewBlocks[i]; break; }
            }
            if (block == null) return;

            RecordEditorUndoSnapshot();

            var lines = new List<string>(editor.Lines);
            if (editor.TextLength == 0 && lines.Count == 1 && lines[0].Length == 0) lines.Clear();
            if (block.StartLine < 0 || block.StartLine >= lines.Count) return;
            int removeCount = Math.Max(0, Math.Min(lines.Count - block.StartLine, block.EndLine - block.StartLine + 1));
            if (removeCount <= 0) return;
            lines.RemoveRange(block.StartLine, removeCount);

            formattingEditor = true;
            try
            {
                if (lines.Count == 0) editor.Clear();
                else editor.Lines = lines.ToArray();
            }
            finally
            {
                formattingEditor = false;
            }

            dirty = true;
            UpdateActiveDocumentState();
            if (rerender)
            {
                StartBackgroundAutoSaveCurrentFile();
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

        private void ReplacePreviewBlockSource(int id, string source, bool rerender)
        {
            MarkdownEditBlock block = null;
            for (int i = 0; i < previewBlocks.Count; i++)
            {
                if (previewBlocks[i].Id == id) { block = previewBlocks[i]; break; }
            }
            if (block == null) return;

            string normalized = NormalizeMarkdownNewlines(source ?? string.Empty);
            string previousSource = NormalizeMarkdownNewlines(block.Source ?? string.Empty);
            if (!string.Equals(previousSource, normalized, StringComparison.Ordinal)) RecordEditorUndoSnapshot();

            var lines = new List<string>(editor.Lines);
            if (editor.TextLength == 0 && lines.Count == 1 && lines[0].Length == 0) lines.Clear();
            if (block.StartLine < 0 || block.StartLine > lines.Count) return;
            int removeCount = Math.Max(0, Math.Min(lines.Count - block.StartLine, block.EndLine - block.StartLine + 1));
            if (removeCount > 0) lines.RemoveRange(block.StartLine, removeCount);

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
                StartBackgroundAutoSaveCurrentFile();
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
            if (autoSaveTimer == null) { StartBackgroundAutoSaveCurrentFile(); return; }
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
            }
            CancelBackgroundAutoSave();
            if (dirty && editor != null && string.IsNullOrWhiteSpace(currentFile)) SaveDraftForActiveDocument();
            if (outlineRefreshTimer != null && outlineRefreshTimer.Enabled)
            {
                outlineRefreshTimer.Stop();
                UpdateOutline();
            }
            UpdateStatus();
        }

        private bool TryAutoSaveCurrentFile()
        {
            if (editor == null) return false;
            if (!string.IsNullOrWhiteSpace(currentFile)) return false;
            return SaveDraftForActiveDocument();
        }

        private async void StartBackgroundAutoSaveCurrentFile()
        {
            CancelBackgroundAutoSave();
            AutoSaveSnapshot snapshot = CreateAutoSaveSnapshot();
            if (snapshot == null) return;

            int saveVersion = ++autoSaveVersion;
            var cancellation = new System.Threading.CancellationTokenSource();
            autoSaveCancellation = cancellation;
            bool saved = false;
            try
            {
                saved = await Task.Factory.StartNew(delegate
                {
                    return WriteAutoSaveSnapshot(snapshot, saveVersion, cancellation.Token);
                }, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                saved = false;
            }

            if (saveVersion != autoSaveVersion || cancellation.IsCancellationRequested) return;
            if (autoSaveCancellation == cancellation) autoSaveCancellation = null;
            if (!saved)
            {
                MarkAutoSaveFailed(snapshot);
                return;
            }
            ApplyAutoSaveSnapshotSuccess(snapshot);
        }

        private AutoSaveSnapshot CreateAutoSaveSnapshot()
        {
            if (activeDocument == null || editor == null) return null;
            UpdateActiveDocumentState();
            DocumentState doc = activeDocument;
            if (doc == null || (!dirty && !doc.Dirty)) return null;

            string text = editor.Text ?? string.Empty;
            string path = currentFile;
            if (!string.IsNullOrWhiteSpace(path)) return null;
            if (string.IsNullOrWhiteSpace(text))
            {
                DeleteDraftForDocument(doc);
                return null;
            }
            EnsureDraftId(doc);
            return new AutoSaveSnapshot
            {
                Document = doc,
                DocumentPath = null,
                TargetPath = GetDraftFilePath(doc.DraftId),
                Text = text,
                IsDraft = true
            };
        }

        private bool WriteAutoSaveSnapshot(AutoSaveSnapshot snapshot, int saveVersion, System.Threading.CancellationToken cancellationToken)
        {
            if (snapshot == null || !snapshot.IsDraft || string.IsNullOrWhiteSpace(snapshot.TargetPath)) return false;
            cancellationToken.ThrowIfCancellationRequested();
            if (saveVersion != autoSaveVersion) return false;

            lock (filePersistenceLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (saveVersion != autoSaveVersion) return false;
                string dir = Path.GetDirectoryName(snapshot.TargetPath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(snapshot.TargetPath, snapshot.Text ?? string.Empty, new UTF8Encoding(false));
            }
            return true;
        }

        private void ApplyAutoSaveSnapshotSuccess(AutoSaveSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (snapshot.IsDraft)
            {
                UpdateStatus();
                return;
            }

            DocumentState doc = snapshot.Document;
            if (doc == null) return;
            if (!SameFilePath(doc.Path, snapshot.DocumentPath)) return;
            if (!string.Equals(doc.Text ?? string.Empty, snapshot.Text ?? string.Empty, StringComparison.Ordinal)) return;
            if (doc == activeDocument)
            {
                if (!SameFilePath(currentFile, snapshot.DocumentPath)) return;
                if (editor == null || !string.Equals(editor.Text ?? string.Empty, snapshot.Text ?? string.Empty, StringComparison.Ordinal)) return;
                dirty = false;
                UpdateActiveDocumentState();
            }
            else
            {
                doc.Dirty = false;
                UpdateDocumentTabTitle(doc);
            }
            UpdateStatus();
        }

        private void MarkAutoSaveFailed(AutoSaveSnapshot snapshot)
        {
            if (snapshot == null || snapshot.IsDraft) return;
            DocumentState doc = snapshot.Document;
            if (doc == null) return;
            if (!SameFilePath(doc.Path, snapshot.DocumentPath)) return;
            if (doc == activeDocument)
            {
                if (!SameFilePath(currentFile, snapshot.DocumentPath)) return;
                dirty = true;
                UpdateActiveDocumentState();
            }
            else if (string.Equals(doc.Text ?? string.Empty, snapshot.Text ?? string.Empty, StringComparison.Ordinal))
            {
                doc.Dirty = true;
                UpdateDocumentTabTitle(doc);
            }
            UpdateStatus();
        }

        private void CancelBackgroundAutoSave()
        {
            autoSaveVersion++;
            if (autoSaveCancellation == null) return;
            try { autoSaveCancellation.Cancel(); }
            catch { }
            autoSaveCancellation = null;
        }

        private static bool SameFilePath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return string.IsNullOrWhiteSpace(left) && string.IsNullOrWhiteSpace(right);
            try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(left, right, StringComparison.OrdinalIgnoreCase); }
        }
        private string BuildMathJaxScript()
        {
            return "<script>" +
                "window.MathJax={" +
                "loader:{load:[\"[tex]/mathtools\",\"[tex]/mhchem\",\"[tex]/physics\",\"[tex]/color\",\"[tex]/html\"]}," +
                "tex:{packages:{\"[+]\":[\"mathtools\",\"mhchem\",\"physics\",\"color\",\"html\"]}," +
                "inlineMath:[[\"\\\\(\",\"\\\\)\"],[\"$\",\"$\"]],displayMath:[[\"\\\\[\",\"\\\\]\"],[\"$$\",\"$$\"]]," +
                "processEscapes:true,processEnvironments:true,processRefs:true,tags:\"ams\"}," +
                "options:{skipHtmlTags:[\"script\",\"noscript\",\"style\",\"textarea\",\"pre\",\"code\"]}," +
                "chtml:{scale:1,matchFontHeight:false}" +
                "};" +
                "</script>" +
                "<script async src=\"https://cdn.jsdelivr.net/npm/mathjax@3/es5/tex-mml-chtml.js\"></script>";
        }

        private string BuildMermaidScript()
        {
            string theme = darkMode ? "dark" : "default";
            return "<script src=\"https://cdn.jsdelivr.net/npm/mermaid@10/dist/mermaid.min.js\"></script>" +
                "<script>document.addEventListener('DOMContentLoaded',function(){if(window.mermaid){mermaid.initialize({startOnLoad:true,theme:'" + theme + "',securityLevel:'loose'});}});</script>";
        }

        private string BuildCodeCopyScript()
        {
            return "<script>" + LoadPreviewResource("copy-code.js") + "</script>";
        }

        private string BuildPreviewScript()
        {
            return "<script>" + LoadPreviewResource("preview.js") + "</script>";
        }

        private string BuildPreviewStyleBlock()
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
            string codeChromeText = darkMode ? "#aebacd" : "#57606a";
            string hlKeyword = darkMode ? "#c586c0" : "#0000ff";
            string hlString = darkMode ? "#ce9178" : "#a31515";
            string hlComment = darkMode ? "#6a9955" : "#008000";
            string hlNumber = darkMode ? "#b5cea8" : "#098658";
            string hlFunction = darkMode ? "#dcdcaa" : "#795e26";
            string hlClass = darkMode ? "#4ec9b0" : "#267f99";
            string hlDecorator = darkMode ? "#d7ba7d" : "#af00db";
            string accent = darkMode ? "#8cc7ff" : "#0f766e";
            string hover = darkMode ? "rgba(148,163,184,.055)" : "rgba(15,118,110,.07)";
            string editorSelection = darkMode ? "rgba(140,199,255,.24)" : "rgba(15,118,110,.18)";
            string markBg = darkMode ? "#463918" : "#fef3c7";
            string markText = darkMode ? "#f6e6a8" : "#1f2937";
            string searchHitBg = darkMode ? "#624415" : "#fde68a";
            string searchHitText = darkMode ? "#ffe7a3" : "#111827";
            string searchHitActiveBg = darkMode ? "#b36a18" : "#f97316";
            string shadow = darkMode ? "none" : "0 8px 22px rgba(31,42,55,.07)";

            var css = new StringBuilder();
            css.Append("<style>:root{");
            AppendCssVariable(css, "bg", bg);
            AppendCssVariable(css, "panel", panel);
            AppendCssVariable(css, "text", text);
            AppendCssVariable(css, "muted", muted);
            AppendCssVariable(css, "line", line);
            AppendCssVariable(css, "code", code);
            AppendCssVariable(css, "code-block", codeBlock);
            AppendCssVariable(css, "code-toolbar", codeToolbar);
            AppendCssVariable(css, "code-inline", codeInline);
            AppendCssVariable(css, "code-button", codeButton);
            AppendCssVariable(css, "code-button-hover", codeButtonHover);
            AppendCssVariable(css, "code-shadow", codeShadow);
            AppendCssVariable(css, "code-ink", codeInk);
            AppendCssVariable(css, "inline-code-ink", inlineCodeInk);
            AppendCssVariable(css, "code-chrome-text", codeChromeText);
            AppendCssVariable(css, "hl-keyword", hlKeyword);
            AppendCssVariable(css, "hl-string", hlString);
            AppendCssVariable(css, "hl-comment", hlComment);
            AppendCssVariable(css, "hl-number", hlNumber);
            AppendCssVariable(css, "hl-function", hlFunction);
            AppendCssVariable(css, "hl-class", hlClass);
            AppendCssVariable(css, "hl-decorator", hlDecorator);
            AppendCssVariable(css, "accent", accent);
            AppendCssVariable(css, "hover", hover);
            AppendCssVariable(css, "editor-selection", editorSelection);
            AppendCssVariable(css, "mark-bg", markBg);
            AppendCssVariable(css, "mark-text", markText);
            AppendCssVariable(css, "search-hit-bg", searchHitBg);
            AppendCssVariable(css, "search-hit-text", searchHitText);
            AppendCssVariable(css, "search-hit-active-bg", searchHitActiveBg);
            AppendCssVariable(css, "shadow", shadow);
            AppendCssVariable(css, "color-scheme", darkMode ? "dark" : "light");
            AppendCssVariable(css, "font-body", CssSize(18f));
            AppendCssVariable(css, "line-body", CssSize(32f));
            AppendCssVariable(css, "font-h1", CssSize(31f));
            AppendCssVariable(css, "font-h2", CssSize(24f));
            AppendCssVariable(css, "font-h3", CssSize(20f));
            AppendCssVariable(css, "font-h4", CssSize(18f));
            AppendCssVariable(css, "font-code", CssSize(15f));
            AppendCssVariable(css, "font-table", CssSize(16f));
            AppendCssVariable(css, "font-small", CssSize(14f));
            AppendCssVariable(css, "font-block-editor", CssSize(16f));
            css.Append("}");
            css.Append(LoadPreviewResource("preview.css"));
            css.Append("</style>");
            return css.ToString();
        }

        private void AppendCssVariable(StringBuilder css, string name, string value)
        {
            css.Append("--").Append(name).Append(":").Append(value).Append(";");
        }

        private string BuildPreviewConfigScript(string sources, bool autoScrollSearchHit, string previewScrollKey, int pendingEditBlockId, int pendingEditStartLine)
        {
            var config = new StringBuilder();
            config.Append("<script>window.MDreaderPreviewConfig={");
            config.Append("mdSources:").Append(sources).Append(",");
            config.Append("searchTerm:").Append(JavaScriptString(activeSearchQuery)).Append(",");
            config.Append("searchMatchCase:").Append(activeSearchOptions.MatchCase ? "true" : "false").Append(",");
            config.Append("searchWholeWord:").Append(activeSearchOptions.WholeWord ? "true" : "false").Append(",");
            config.Append("searchUseRegex:").Append(activeSearchOptions.UseRegex ? "true" : "false").Append(",");
            config.Append("activeSearchHit:").Append(activeSearchHitIndex.ToString(CultureInfo.InvariantCulture)).Append(",");
            config.Append("autoScrollSearchHit:").Append(autoScrollSearchHit ? "true" : "false").Append(",");
            config.Append("previewScrollKey:").Append(JavaScriptString(previewScrollKey)).Append(",");
            config.Append("autoPairing:").Append(autoPairing ? "true" : "false").Append(",");
            config.Append("pendingEditBlockId:").Append(pendingEditBlockId.ToString(CultureInfo.InvariantCulture)).Append(",");
            config.Append("pendingEditStartLine:").Append(pendingEditStartLine.ToString(CultureInfo.InvariantCulture));
            config.Append("};</script>");
            return config.ToString();
        }

        private string LoadPreviewResource(string fileName)
        {
            string resourceName = "MDreader.Resources." + fileName;
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream != null)
                {
                    using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
                }
            }

            string filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", fileName);
            if (File.Exists(filePath)) return File.ReadAllText(filePath, Encoding.UTF8);
            return string.Empty;
        }
        private string BuildInteractivePreviewDocument(string markdown)
        {
            string baseHref = GetBaseHref();
            string baseTag = string.IsNullOrEmpty(baseHref) ? string.Empty : "<base href=\"" + HtmlAttribute(baseHref) + "\">";
            string previewScrollKey = GetPreviewScrollKey();
            bool autoScrollSearchHit = scrollToSearchHitOnRender && activeSearchHitIndex >= 0;
            int pendingEditBlockId = pendingPreviewEditBlockId;
            int pendingEditStartLine = pendingPreviewEditStartLine;
            pendingPreviewEditBlockId = -1;
            pendingPreviewEditStartLine = -1;
            scrollToSearchHitOnRender = false;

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

            return "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">" +
                baseTag + BuildPreviewStyleBlock() + BuildMathJaxScript() + BuildMermaidScript() + BuildCodeCopyScript() +
                "</head><body class=\"md-mode-interactive\"><div class=\"page\">" + body.ToString() + "</div>" +
                BuildPreviewConfigScript(sources.ToString(), autoScrollSearchHit, previewScrollKey, pendingEditBlockId, pendingEditStartLine) +
                BuildPreviewScript() + "</body></html>";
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
                else if (Markdown.IsHtmlBlockStart(lines[i]))
                {
                    bool comment = trimmed.StartsWith("<!--", StringComparison.Ordinal);
                    while (end + 1 < lines.Length)
                    {
                        if (comment)
                        {
                            end++;
                            if (lines[end].IndexOf("-->", StringComparison.Ordinal) >= 0) break;
                        }
                        else
                        {
                            if (string.IsNullOrWhiteSpace(lines[end + 1])) break;
                            end++;
                        }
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
            if (trimmed == "$$" || (trimmed.Length >= 4 && trimmed.StartsWith("$$", StringComparison.Ordinal) && trimmed.EndsWith("$$", StringComparison.Ordinal))) return "mathblock";
            if (Markdown.IsHtmlBlockStart(first)) return "htmlblock";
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
            if (Markdown.IsHtmlBlockStart(lines[index])) return true;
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
            string baseHref = GetBaseHref();
            string baseTag = string.IsNullOrEmpty(baseHref) ? string.Empty : "<base href=\"" + HtmlAttribute(baseHref) + "\">";
            return "<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">" +
                baseTag + BuildPreviewStyleBlock() + BuildMathJaxScript() + BuildMermaidScript() + BuildCodeCopyScript() +
                "</head><body class=\"md-mode-export\"><div class=\"page\">" + body + "</div></body></html>";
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

        private async void InsertTableTemplate()
        {
            var rows = new List<string[]>();
            rows.Add(new string[] { "列 1", "列 2", "列 3" });
            rows.Add(new string[] { "内容", "内容", "内容" });
            rows.Add(new string[] { "内容", "内容", "内容" });
            string table = FormatMarkdownTable(rows, new string[] { string.Empty, string.Empty, string.Empty });
            if (await TryRunPreviewEditorCommandAsync("insertBlock", table)) return;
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
            if (editor == null || table == null) return;
            string original = editor.Text ?? string.Empty;
            string updated = MarkdownTableMutation.ReplacePhysicalLineRange(original, table.StartLine, table.EndLine, formatted);
            int tableStart = MarkdownTableMutation.GetPhysicalLineStart(updated, table.StartLine);
            if (tableStart < 0) return;
            int caretOffset = tableStart + GetTableCaretOffset(formatted, caretLineOffset, caretColumn);
            ReplaceEditorRange(0, editor.TextLength, NormalizeForEditor(updated), caretOffset);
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
            UpdateActiveDocumentState();
            QueueAutoSave();
            QueueOutlineRefresh();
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

        private async void InsertImageMarkdownLinks(List<string> imagePaths)
        {
            if (imagePaths == null || imagePaths.Count == 0) return;
            var builder = new StringBuilder();
            for (int i = 0; i < imagePaths.Count; i++)
            {
                string relative = ToMarkdownPath(imagePaths[i]);
                string alt = Path.GetFileNameWithoutExtension(imagePaths[i]).Replace("[", " ").Replace("]", " ").Trim();
                builder.Append("![").Append(alt).Append("](").Append(relative).AppendLine(")");
            }
            string markdown = builder.ToString();
            if (await TryRunPreviewEditorCommandAsync("insertBlock", markdown)) return;

            int insertAt = editor.SelectionStart;
            var fallback = new StringBuilder();
            if (insertAt > 0 && editor.Text[insertAt - 1] != '\n') fallback.AppendLine();
            fallback.Append(markdown);
            if (insertAt < editor.TextLength && editor.Text[insertAt] != '\r' && editor.Text[insertAt] != '\n') fallback.AppendLine();
            editor.SelectedText = fallback.ToString();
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
            if (!autoPairing || formattingEditor || char.IsControl(e.KeyChar) || !IsEditorSelectionInsideCodeFence()) return;

            if (IsClosingPair(e.KeyChar) && editor.SelectionLength == 0 && editor.SelectionStart < editor.TextLength && editor.Text[editor.SelectionStart] == e.KeyChar)
            {
                editor.SelectionStart += 1;
                e.Handled = true;
                return;
            }

            char close;
            if (TryGetPair(e.KeyChar, out close))
            {
                int start = editor.SelectionStart;
                if ((e.KeyChar == '"' || e.KeyChar == '\'') && IsEscapedEditorPosition(start)) return;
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
                default: close = '\0'; return false;
            }
        }

        private bool IsClosingPair(char value)
        {
            return value == ')' || value == ']' || value == '}' || value == '"' || value == '\'' || value == '`';
        }

        private bool IsEscapedEditorPosition(int position)
        {
            if (editor == null) return false;
            int slashes = 0;
            for (int i = Math.Min(position, editor.TextLength) - 1; i >= 0 && editor.Text[i] == '\\'; i--) slashes++;
            return slashes % 2 == 1;
        }

        private bool IsEditorSelectionInsideCodeFence()
        {
            if (editor == null) return false;
            int startRegion = GetCodeFenceRegionAtPosition(editor.Text, editor.SelectionStart);
            if (startRegion <= 0) return false;
            int end = Math.Min(editor.TextLength, editor.SelectionStart + editor.SelectionLength);
            return GetCodeFenceRegionAtPosition(editor.Text, end) == startRegion;
        }

        private static int GetCodeFenceRegionAtPosition(string text, int position)
        {
            string value = text ?? string.Empty;
            int target = Math.Max(0, Math.Min(position, value.Length));
            int activeRegion = 0;
            int nextRegion = 0;
            int lineStart = 0;
            while (lineStart <= value.Length)
            {
                int newline = value.IndexOf('\n', lineStart);
                int lineEnd = newline >= 0 ? newline : value.Length;
                int contentEnd = lineEnd > lineStart && value[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
                string line = value.Substring(lineStart, contentEnd - lineStart);
                bool fence = line.TrimStart().StartsWith("```", StringComparison.Ordinal);
                if (fence)
                {
                    bool openingFence = activeRegion == 0;
                    if (openingFence) activeRegion = ++nextRegion;
                    if (target >= lineStart && target <= lineEnd) return 0;
                    if (!openingFence && target > lineEnd) activeRegion = 0;
                }
                else if (target >= lineStart && target <= lineEnd)
                {
                    return activeRegion;
                }
                if (newline < 0) break;
                lineStart = newline + 1;
            }
            return activeRegion;
        }

        private void ToggleFocusMode()
        {
            focusMode = !focusMode;
            UpdateNavigationVisibility();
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

        private void ReplaceText()
        {
            if (navigationTabs != null && searchPage != null) navigationTabs.SelectedTab = searchPage;
            if (searchBox != null && string.IsNullOrEmpty(searchBox.Text))
            {
                searchBox.Focus();
                searchBox.SelectAll();
                return;
            }
            if (replaceBox == null) return;
            replaceBox.Focus();
            replaceBox.SelectAll();
        }

        private string GetSearchQueryFromUi()
        {
            return searchBox == null || searchBox.Text == null ? string.Empty : searchBox.Text;
        }

        private string GetReplacementTextFromUi()
        {
            return replaceBox == null || replaceBox.Text == null ? string.Empty : replaceBox.Text;
        }

        private SearchOptions GetSearchOptionsFromUi()
        {
            return new SearchOptions
            {
                MatchCase = searchCaseCheck != null && searchCaseCheck.Checked,
                WholeWord = searchWholeWordCheck != null && searchWholeWordCheck.Checked,
                UseRegex = searchRegexCheck != null && searchRegexCheck.Checked
            };
        }

        private void CaptureActiveSearchFromUi()
        {
            string query = GetSearchQueryFromUi();
            activeSearchQuery = string.IsNullOrEmpty(query) ? string.Empty : query;
            activeSearchOptions = GetSearchOptionsFromUi();
        }

        private void RefreshSearchWithCurrentOptions()
        {
            if (searchBox == null) return;
            CancelWorkspaceSearch();
            CaptureActiveSearchFromUi();
            activeSearchHitIndex = -1;
            scrollToSearchHitOnRender = false;
            BuildSearchResults(activeSearchQuery, false);
            RenderAllNow();
        }

        private void RunDocumentSearch()
        {
            CancelWorkspaceSearch();
            CaptureActiveSearchFromUi();
            activeSearchHitIndex = -1;
            BuildSearchResults(activeSearchQuery, true);
            scrollToSearchHitOnRender = activeSearchHitIndex >= 0;
            RenderAllNow();
        }

        private async void RunWorkspaceSearch()
        {
            CaptureActiveSearchFromUi();
            activeSearchHitIndex = -1;
            scrollToSearchHitOnRender = false;
            string query = activeSearchQuery;
            SearchOptions options = activeSearchOptions.Clone();
            if (string.IsNullOrEmpty(query))
            {
                CancelWorkspaceSearch();
                ClearSearchResultsOnly();
                RenderAllNow();
                return;
            }

            string error;
            Regex regex = CreateSearchRegex(query, options, out error);
            if (regex == null)
            {
                CancelWorkspaceSearch();
                ShowSearchError(error);
                return;
            }

            CancelWorkspaceSearch();
            int searchVersion = ++workspaceSearchVersion;
            var cancellation = new System.Threading.CancellationTokenSource();
            workspaceSearchCancellation = cancellation;
            string workspaceRoot = GetCurrentWorkspaceDirectory();
            string pathSnapshot = currentFile;
            string textSnapshot = editor.Text;
            ShowSearchMessage("正在全局搜索...");
            UpdateStatus();

            WorkspaceSearchResult result = null;
            try
            {
                result = await Task.Factory.StartNew(delegate
                {
                    return BuildWorkspaceSearchResult(workspaceRoot, pathSnapshot, textSnapshot, regex, cancellation.Token);
                }, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (searchVersion == workspaceSearchVersion) ShowSearchMessage("全局搜索失败：" + ex.Message);
                return;
            }
            finally
            {
                if (workspaceSearchCancellation == cancellation) workspaceSearchCancellation = null;
            }

            if (IsDisposed || cancellation.IsCancellationRequested || searchVersion != workspaceSearchVersion || result == null) return;
            ApplyWorkspaceSearchResult(result, true);
            if (searchHits.Count > 0) JumpToSearchHit(0);
            else RenderAllNow();
            UpdateStatus();
        }

        private void ReplaceSelectedSearchHit()
        {
            CaptureActiveSearchFromUi();
            if (string.IsNullOrEmpty(activeSearchQuery)) return;

            string error;
            Regex regex = CreateSearchRegex(activeSearchQuery, activeSearchOptions, out error);
            if (regex == null)
            {
                ShowSearchError(error);
                return;
            }

            int selectedIndex = searchResults == null ? -1 : searchResults.SelectedIndex;
            if (searchHits.Count == 0 || selectedIndex < 0 || selectedIndex >= searchHits.Count || !IsHitInCurrentDocument(searchHits[selectedIndex]))
            {
                BuildSearchResults(activeSearchQuery, true);
                selectedIndex = searchResults == null ? -1 : searchResults.SelectedIndex;
            }
            if (searchHits.Count == 0) return;
            if (selectedIndex < 0 || selectedIndex >= searchHits.Count) selectedIndex = 0;

            SearchHit hit = searchHits[selectedIndex];
            if (!IsHitInCurrentDocument(hit))
            {
                BuildSearchResults(activeSearchQuery, true);
                if (searchHits.Count == 0) return;
                selectedIndex = 0;
                hit = searchHits[0];
            }

            if (!TryReplaceHit(hit, regex, GetReplacementTextFromUi(), activeSearchOptions, out error))
            {
                if (!string.IsNullOrWhiteSpace(error)) MessageBox.Show(this, error, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                BuildSearchResults(activeSearchQuery, true);
                return;
            }

            QueueAutoSave();
            BuildSearchResults(activeSearchQuery, false);
            if (searchHits.Count > 0)
            {
                int nextIndex = Math.Min(selectedIndex, searchHits.Count - 1);
                if (searchResults != null) searchResults.SelectedIndex = nextIndex;
                JumpToSearchHit(nextIndex);
            }
            else
            {
                activeSearchHitIndex = -1;
                scrollToSearchHitOnRender = false;
                RenderAllNow();
            }
            UpdateStatus();
        }

        private void ReplaceAllInCurrentDocument()
        {
            CaptureActiveSearchFromUi();
            if (string.IsNullOrEmpty(activeSearchQuery)) return;

            string error;
            Regex regex = CreateSearchRegex(activeSearchQuery, activeSearchOptions, out error);
            if (regex == null)
            {
                ShowSearchError(error);
                return;
            }

            string replacement = GetReplacementTextFromUi();
            int count = 0;
            string replaced;
            try
            {
                replaced = regex.Replace(editor.Text, delegate(Match match)
                {
                    if (!match.Success || match.Length == 0) return match.Value;
                    count++;
                    return BuildReplacementText(match, replacement, activeSearchOptions);
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "替换文本无效：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (count == 0)
            {
                BuildSearchResults(activeSearchQuery, true);
                MessageBox.Show(this, "没有找到可替换的匹配内容。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            editor.Text = NormalizeForEditor(replaced);
            editor.SelectionStart = 0;
            editor.SelectionLength = 0;
            dirty = true;
            UpdateActiveDocumentState();
            QueueAutoSave();
            BuildSearchResults(activeSearchQuery, false);
            activeSearchHitIndex = -1;
            scrollToSearchHitOnRender = false;
            RenderAllNow();
            UpdateStatus();
            MessageBox.Show(this, "已替换 " + count.ToString(CultureInfo.InvariantCulture) + " 处。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private bool IsHitInCurrentDocument(SearchHit hit)
        {
            if (hit == null) return false;
            if (string.IsNullOrWhiteSpace(hit.Path) && string.IsNullOrWhiteSpace(currentFile)) return true;
            if (string.IsNullOrWhiteSpace(hit.Path) || string.IsNullOrWhiteSpace(currentFile)) return false;
            try { return string.Equals(Path.GetFullPath(hit.Path), Path.GetFullPath(currentFile), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(hit.Path, currentFile, StringComparison.OrdinalIgnoreCase); }
        }

        private bool TryReplaceHit(SearchHit hit, Regex regex, string replacement, SearchOptions options, out string error)
        {
            error = null;
            if (hit == null || regex == null) return false;
            string[] lines = NormalizeMarkdownNewlines(editor.Text).Split('\n');
            if (hit.Line < 0 || hit.Line >= lines.Length) return false;
            Match match = FindSearchMatchAt(regex, lines[hit.Line], hit.Column);
            if (match == null) return false;

            string replacementText;
            try { replacementText = BuildReplacementText(match, replacement, options); }
            catch (Exception ex)
            {
                error = "替换文本无效：\r\n" + ex.Message;
                return false;
            }

            int lineStart = editor.GetFirstCharIndexFromLine(hit.Line);
            if (lineStart < 0) return false;
            int start = Math.Min(editor.TextLength, lineStart + match.Index);
            int length = Math.Min(match.Length, Math.Max(0, editor.TextLength - start));
            editor.Select(start, length);
            editor.SelectedText = replacementText;
            dirty = true;
            UpdateActiveDocumentState();
            return true;
        }

        private string BuildReplacementText(Match match, string replacement, SearchOptions options)
        {
            if (match == null) return replacement ?? string.Empty;
            if (options != null && options.UseRegex) return match.Result(replacement ?? string.Empty);
            return replacement ?? string.Empty;
        }

        private Match FindSearchMatchAt(Regex regex, string line, int column)
        {
            if (regex == null || line == null) return null;
            MatchCollection matches = regex.Matches(line);
            for (int i = 0; i < matches.Count; i++)
            {
                Match match = matches[i];
                if (!match.Success || match.Length == 0) continue;
                if (match.Index == column) return match;
            }
            return null;
        }

        private void CancelWorkspaceSearch()
        {
            workspaceSearchVersion++;
            if (workspaceSearchCancellation == null) return;
            try { workspaceSearchCancellation.Cancel(); }
            catch { }
            workspaceSearchCancellation = null;
        }

        private void ShowSearchMessage(string message)
        {
            searchHits.Clear();
            activeSearchHitIndex = -1;
            if (searchResults == null) return;
            updatingSearchResults = true;
            try
            {
                searchResults.Items.Clear();
                if (!string.IsNullOrWhiteSpace(message)) searchResults.Items.Add(message);
            }
            finally { updatingSearchResults = false; }
        }

        private void ClearSearchResultsOnly()
        {
            CancelWorkspaceSearch();
            searchHits.Clear();
            if (searchResults == null) return;
            updatingSearchResults = true;
            try { searchResults.Items.Clear(); }
            finally { updatingSearchResults = false; }
        }

        private void BuildSearchResults(string query, bool selectFirst)
        {
            searchHits.Clear();
            activeSearchHitIndex = -1;
            if (searchResults == null) return;
            updatingSearchResults = true;
            try
            {
                searchResults.Items.Clear();
                if (string.IsNullOrEmpty(query)) return;
                string error;
                Regex regex = CreateSearchRegex(query, activeSearchOptions, out error);
                if (regex == null)
                {
                    if (!string.IsNullOrWhiteSpace(error)) searchResults.Items.Add(error);
                    return;
                }
                AddSearchHitsForText(currentFile, editor.Text, regex);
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

        private WorkspaceSearchResult BuildWorkspaceSearchResult(string workspaceRoot, string currentPathSnapshot, string currentTextSnapshot, Regex regex, System.Threading.CancellationToken cancellationToken)
        {
            var result = new WorkspaceSearchResult();
            if (regex == null) return result;
            bool truncated;
            List<string> files = CollectWorkspaceDocumentFiles(workspaceRoot, 800, out truncated, cancellationToken);
            result.FileCount = files.Count;
            result.Truncated = truncated;
            for (int i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string text;
                try
                {
                    text = string.Equals(files[i], currentPathSnapshot, StringComparison.OrdinalIgnoreCase) ? currentTextSnapshot : ReadTextFile(files[i]);
                }
                catch
                {
                    continue;
                }
                AddSearchHitsForText(result.Hits, files[i], text, regex);
            }
            return result;
        }

        private void ApplyWorkspaceSearchResult(WorkspaceSearchResult result, bool selectFirst)
        {
            searchHits.Clear();
            activeSearchHitIndex = -1;
            if (searchResults == null || result == null) return;
            updatingSearchResults = true;
            try
            {
                searchResults.Items.Clear();
                for (int i = 0; i < result.Hits.Count; i++)
                {
                    searchHits.Add(result.Hits[i]);
                    searchResults.Items.Add(result.Hits[i]);
                }
                if (searchHits.Count == 0)
                {
                    searchResults.Items.Add(result.FileCount == 0 ? "当前工作区没有 Markdown 文档" : "没有找到匹配内容");
                }
                else if (selectFirst)
                {
                    activeSearchHitIndex = searchHits[0].RenderIndex;
                    searchResults.SelectedIndex = 0;
                }
                if (result.Truncated) searchResults.Items.Add("已搜索前 800 个文档");
            }
            finally
            {
                updatingSearchResults = false;
            }
        }

        private Regex CreateSearchRegex(string query, SearchOptions options, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(query)) return null;
            if (options == null) options = new SearchOptions();
            string pattern = options.UseRegex ? query : Regex.Escape(query);
            if (options.WholeWord) pattern = @"(?<![\p{L}\p{Nd}_])(?:" + pattern + @")(?![\p{L}\p{Nd}_])";
            RegexOptions regexOptions = RegexOptions.Multiline;
            if (!options.MatchCase) regexOptions |= RegexOptions.IgnoreCase;
            try { return new Regex(pattern, regexOptions); }
            catch (ArgumentException ex)
            {
                error = "正则表达式无效：" + ex.Message;
                return null;
            }
        }

        private void ShowSearchError(string error)
        {
            if (string.IsNullOrWhiteSpace(error)) return;
            MessageBox.Show(this, error, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void AddSearchHitsForText(string path, string text, Regex regex)
        {
            int start = searchHits.Count;
            AddSearchHitsForText(searchHits, path, text, regex);
            if (searchResults == null) return;
            for (int i = start; i < searchHits.Count; i++) searchResults.Items.Add(searchHits[i]);
        }

        private void AddSearchHitsForText(List<SearchHit> target, string path, string text, Regex regex)
        {
            if (target == null || regex == null || text == null) return;
            string[] lines = NormalizeMarkdownNewlines(text).Split('\n');
            int renderIndex = 0;
            for (int line = 0; line < lines.Length; line++)
            {
                MatchCollection matches = regex.Matches(lines[line]);
                for (int i = 0; i < matches.Count; i++)
                {
                    Match match = matches[i];
                    if (!match.Success || match.Length == 0) continue;
                    var hit = new SearchHit();
                    hit.Path = path;
                    hit.Line = line;
                    hit.Column = match.Index;
                    hit.Length = match.Length;
                    hit.RenderIndex = renderIndex;
                    hit.Preview = MakeSearchPreview(lines[line], match.Index, match.Length);
                    target.Add(hit);
                    renderIndex++;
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
            UpdateNavigationVisibility();
            editorPanel.Visible = false;
            middleSplitter.Visible = false;
            RenderAllNow();
        }

        private void UpdateNavigationVisibility()
        {
            bool showNavigation = !previewOnly && !focusMode;
            if (outlinePanel != null) outlinePanel.Visible = showNavigation;
            if (leftSplitter != null) leftSplitter.Visible = showNavigation;
            if (navigationToggleButton != null)
            {
                navigationToggleButton.NavigationVisible = true;
                navigationToggleButton.Visible = showNavigation;
            }
            if (collapsedNavigationToggleButton != null)
            {
                collapsedNavigationToggleButton.NavigationVisible = false;
                collapsedNavigationToggleButton.Visible = previewOnly && !focusMode;
                if (collapsedNavigationToggleButton.Visible) collapsedNavigationToggleButton.BringToFront();
            }
            if (navigationToolTip != null)
            {
                navigationToolTip.SetToolTip(navigationToggleButton, "隐藏导航栏  F5");
                navigationToolTip.SetToolTip(collapsedNavigationToggleButton, "显示导航栏  F5");
            }
        }
        private void ToggleTheme()
        {
            darkMode = !darkMode;
            SaveUserSettings();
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
            Color editorText = darkMode ? Color.FromArgb(216, 224, 235) : Color.FromArgb(24, 32, 41);
            Color outlineBg = darkMode ? Color.FromArgb(13, 19, 27) : Color.FromArgb(238, 242, 246);
            Color outlineText = darkMode ? Color.FromArgb(222, 230, 240) : Color.FromArgb(31, 42, 55);
            Color chrome = darkMode ? Color.FromArgb(8, 12, 17) : Color.FromArgb(245, 247, 250);
            Color workspaceBg = darkMode ? Color.FromArgb(10, 14, 20) : Color.FromArgb(229, 235, 242);
            Color previewBg = darkMode ? Color.FromArgb(13, 17, 23) : Color.FromArgb(238, 242, 246);
            Color splitter = darkMode ? Color.FromArgb(24, 34, 46) : Color.FromArgb(208, 216, 226);
            Color border = darkMode ? Color.FromArgb(25, 36, 48) : Color.FromArgb(196, 207, 220);
            Color searchCardBg = darkMode ? Color.FromArgb(16, 24, 34) : Color.White;
            Color searchCardBorder = darkMode ? Color.FromArgb(35, 49, 65) : Color.FromArgb(210, 219, 229);
            Color searchInputBg = darkMode ? Color.FromArgb(247, 249, 252) : Color.FromArgb(250, 251, 252);
            Color searchInputText = darkMode ? Color.FromArgb(20, 28, 38) : editorText;
            Color searchInputBorder = darkMode ? Color.FromArgb(188, 199, 212) : Color.FromArgb(196, 207, 220);
            Color searchAccent = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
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
            if (navigationToggleButton != null)
            {
                navigationToggleButton.DarkMode = darkMode;
                navigationToggleButton.NavigationVisible = true;
            }
            if (collapsedNavigationToggleButton != null)
            {
                collapsedNavigationToggleButton.DarkMode = darkMode;
                collapsedNavigationToggleButton.NavigationVisible = false;
            }
            outline.BackColor = outlineBg;
            outline.ForeColor = outlineText;

            if (MainMenuStrip != null) ApplyToolStripTheme(MainMenuStrip, chrome, outlineText, darkMode ? Color.FromArgb(14, 20, 28) : Color.White, border);
            Color historyIcon = darkMode ? Color.FromArgb(184, 196, 211) : Color.FromArgb(72, 84, 99);
            if (undoToolbarButton != null)
            {
                Image previous = undoToolbarButton.Image;
                undoToolbarButton.Image = CreateHistoryArrowImage(false, historyIcon);
                if (previous != null) previous.Dispose();
            }
            if (redoToolbarButton != null)
            {
                Image previous = redoToolbarButton.Image;
                redoToolbarButton.Image = CreateHistoryArrowImage(true, historyIcon);
                if (previous != null) previous.Dispose();
            }
            UpdateHistoryButtons();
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
                if (themedNavigation != null)
                {
                    themedNavigation.HeaderBackColor = outlineBg;
                    themedNavigation.BorderColor = darkMode ? outlineBg : border;
                    themedNavigation.SelectedBackColor = darkMode ? Color.FromArgb(24, 45, 48) : Color.FromArgb(226, 242, 239);
                    themedNavigation.UnselectedBackColor = outlineBg;
                    themedNavigation.SelectedForeColor = darkMode ? Color.FromArgb(235, 241, 248) : Color.FromArgb(24, 32, 41);
                    themedNavigation.UnselectedForeColor = darkMode ? Color.FromArgb(142, 154, 170) : Color.FromArgb(74, 86, 101);
                    themedNavigation.AccentColor = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
                }
            }
            ApplyTabPageTheme(filesPage, outlineBg, outlineText);
            ApplyTabPageTheme(outlinePage, outlineBg, outlineText);
            ApplyTabPageTheme(searchPage, outlineBg, outlineText);
            if (searchPageLayout != null) searchPageLayout.BackColor = outlineBg;
            if (searchCard != null)
            {
                searchCard.BackColor = outlineBg;
                searchCard.SurfaceColor = searchCardBg;
                searchCard.BorderColor = searchCardBorder;
            }
            if (searchControlsLayout != null) searchControlsLayout.BackColor = searchCardBg;
            if (searchOptionsPanel != null) searchOptionsPanel.BackColor = searchCardBg;
            if (documentTabs != null)
            {
                documentTabs.BackColor = chrome;
                documentTabs.ForeColor = outlineText;
                ThemedTabControl themedDocuments = documentTabs as ThemedTabControl;
                if (themedDocuments != null)
                {
                    themedDocuments.HeaderBackColor = chrome;
                    themedDocuments.BorderColor = darkMode ? chrome : border;
                    themedDocuments.SelectedBackColor = darkMode ? Color.FromArgb(15, 22, 30) : Color.White;
                    themedDocuments.UnselectedBackColor = darkMode ? Color.FromArgb(10, 15, 21) : Color.FromArgb(241, 244, 248);
                    themedDocuments.SelectedForeColor = darkMode ? Color.FromArgb(232, 238, 246) : Color.FromArgb(24, 32, 41);
                    themedDocuments.UnselectedForeColor = darkMode ? Color.FromArgb(142, 154, 170) : Color.FromArgb(74, 86, 101);
                    themedDocuments.AccentColor = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
                }
                for (int i = 0; i < documentTabs.TabPages.Count; i++) ApplyTabPageTheme(documentTabs.TabPages[i], chrome, outlineText);
            }
            if (fileTree != null)
            {
                fileTree.BackColor = outlineBg;
                fileTree.ForeColor = outlineText;
                fileTree.LineColor = border;
                FluentWorkspaceTree fluentTree = fileTree as FluentWorkspaceTree;
                if (fluentTree != null) fluentTree.DarkMode = darkMode;
            }
            if (workspaceHeader != null) workspaceHeader.BackColor = darkMode ? Color.FromArgb(16, 23, 32) : Color.FromArgb(247, 249, 252);
            if (workspaceCaptionLabel != null)
            {
                workspaceCaptionLabel.BackColor = workspaceHeader.BackColor;
                workspaceCaptionLabel.ForeColor = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
            }
            if (workspaceNameLabel != null)
            {
                workspaceNameLabel.BackColor = workspaceHeader.BackColor;
                workspaceNameLabel.ForeColor = darkMode ? Color.FromArgb(235, 241, 248) : Color.FromArgb(28, 39, 52);
            }
            if (workspacePathLabel != null)
            {
                workspacePathLabel.BackColor = workspaceHeader.BackColor;
                workspacePathLabel.ForeColor = darkMode ? Color.FromArgb(144, 158, 176) : Color.FromArgb(91, 106, 124);
            }
            if (workspaceBrowseButton != null)
            {
                workspaceBrowseButton.BackColor = darkMode ? Color.FromArgb(25, 36, 48) : Color.FromArgb(230, 235, 241);
                workspaceBrowseButton.ForeColor = darkMode ? Color.FromArgb(205, 216, 229) : Color.FromArgb(55, 69, 86);
                workspaceBrowseButton.FlatAppearance.MouseOverBackColor = darkMode ? Color.FromArgb(34, 49, 64) : Color.FromArgb(217, 225, 234);
                workspaceBrowseButton.FlatAppearance.MouseDownBackColor = darkMode ? Color.FromArgb(43, 61, 78) : Color.FromArgb(205, 216, 227);
            }
            if (searchResults != null)
            {
                searchResults.BackColor = outlineBg;
                searchResults.ForeColor = outlineText;
            }
            if (searchBox != null)
            {
                searchBox.BackColor = searchInputBg;
                searchBox.ForeColor = searchInputText;
                searchBox.BorderStyle = BorderStyle.None;
                if (searchBoxHost != null)
                {
                    searchBoxHost.SurfaceColor = searchInputBg;
                    searchBoxHost.TextColor = searchInputText;
                    searchBoxHost.BorderColor = searchInputBorder;
                    searchBoxHost.FocusBorderColor = searchAccent;
                }
            }
            if (replaceBox != null)
            {
                replaceBox.BackColor = searchInputBg;
                replaceBox.ForeColor = searchInputText;
                replaceBox.BorderStyle = BorderStyle.None;
                if (replaceBoxHost != null)
                {
                    replaceBoxHost.SurfaceColor = searchInputBg;
                    replaceBoxHost.TextColor = searchInputText;
                    replaceBoxHost.BorderColor = searchInputBorder;
                    replaceBoxHost.FocusBorderColor = searchAccent;
                }
            }
            ApplyButtonTheme(searchButton, searchCardBg, outlineText, searchCardBorder);
            ApplyButtonTheme(searchAllButton, searchCardBg, outlineText, searchCardBorder);
            ApplyButtonTheme(replaceButton, searchCardBg, outlineText, searchCardBorder);
            ApplyButtonTheme(replaceAllButton, searchCardBg, outlineText, searchCardBorder);
            ApplyCheckBoxTheme(searchCaseCheck, searchCardBg, outlineText);
            ApplyCheckBoxTheme(searchWholeWordCheck, searchCardBg, outlineText);
            ApplyCheckBoxTheme(searchRegexCheck, searchCardBg, outlineText);

            outline.Invalidate();
            if (fileTree != null) fileTree.Invalidate();
            if (searchResults != null) searchResults.Invalidate();
            if (documentTabs != null) documentTabs.Invalidate();
            if (navigationTabs != null) navigationTabs.Invalidate();
            if (darkModeMenuItem != null) darkModeMenuItem.Checked = darkMode;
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
            FluentButton fluent = button as FluentButton;
            if (fluent != null)
            {
                Color accent = darkMode ? Color.FromArgb(55, 128, 119) : Color.FromArgb(15, 118, 110);
                if (fluent.IsPrimary)
                {
                    fluent.SurfaceColor = accent;
                    fluent.HoverColor = darkMode ? Color.FromArgb(65, 148, 138) : Color.FromArgb(13, 104, 97);
                    fluent.PressedColor = darkMode ? Color.FromArgb(45, 108, 101) : Color.FromArgb(11, 88, 82);
                    fluent.BorderColor = accent;
                    fluent.TextColor = Color.White;
                }
                else
                {
                    fluent.SurfaceColor = darkMode ? Color.FromArgb(22, 33, 46) : Color.FromArgb(247, 249, 252);
                    fluent.HoverColor = darkMode ? Color.FromArgb(29, 43, 58) : Color.FromArgb(238, 243, 247);
                    fluent.PressedColor = darkMode ? Color.FromArgb(17, 27, 38) : Color.FromArgb(226, 233, 240);
                    fluent.BorderColor = darkMode ? Color.FromArgb(45, 61, 79) : Color.FromArgb(199, 210, 222);
                    fluent.TextColor = fore;
                }
                fluent.FocusColor = darkMode ? Color.FromArgb(110, 231, 216) : Color.FromArgb(15, 118, 110);
                fluent.BackColor = back;
                return;
            }
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = back;
            button.ForeColor = fore;
            button.FlatAppearance.BorderColor = border;
        }

        private void ApplyCheckBoxTheme(CheckBox checkBox, Color back, Color fore)
        {
            if (checkBox == null) return;
            FluentFilterCheckBox fluent = checkBox as FluentFilterCheckBox;
            if (fluent != null)
            {
                fluent.UseVisualStyleBackColor = false;
                fluent.BackColor = back;
                fluent.SurfaceColor = darkMode ? Color.FromArgb(20, 30, 42) : Color.FromArgb(248, 250, 252);
                fluent.HoverColor = darkMode ? Color.FromArgb(27, 41, 55) : Color.FromArgb(239, 244, 248);
                fluent.CheckedColor = darkMode ? Color.FromArgb(29, 66, 63) : Color.FromArgb(220, 239, 236);
                fluent.BorderColor = darkMode ? Color.FromArgb(45, 61, 79) : Color.FromArgb(199, 210, 222);
                fluent.AccentColor = darkMode ? Color.FromArgb(92, 214, 199) : Color.FromArgb(15, 118, 110);
                fluent.TextColor = fore;
                return;
            }
            checkBox.UseVisualStyleBackColor = false;
            checkBox.BackColor = back;
            checkBox.ForeColor = fore;
        }

        private void ApplyToolStripTheme(ToolStrip strip, Color back, Color fore, Color dropdownBack, Color border)
        {
            if (strip == null) return;
            strip.BackColor = back;
            strip.ForeColor = fore;
            strip.RenderMode = ToolStripRenderMode.Professional;
            strip.Renderer = new ToolStripProfessionalRenderer(new FlatToolStripColorTable(back, fore, dropdownBack, border));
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
            string modes = (focusMode ? "  |  专注" : "") + (typewriterMode ? "  |  打字机" : "") + (autoPairing ? "  |  代码补全" : "") + "  |  渲染编辑";
            status.Text = name + (dirty ? "  |  未保存" : "  |  已保存") + "  |  " + chars + " 字符  |  " + lines + " 行  |  " + contentZoom + "%  |  " + previewEngine + modes;
        }

        private bool ConfirmDiscard()
        {
            if (!dirty) return true;
            var result = MessageBox.Show(this, "当前文件尚未保存，是否先保存？", "MDreader", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (result == DialogResult.Cancel) return false;
            if (result == DialogResult.Yes) { Save(); return !dirty; }
            DeleteDraftForDocument(activeDocument);
            dirty = false;
            UpdateActiveDocumentState();
            return true;
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!ConfirmAllDocumentsSaved())
            {
                e.Cancel = true;
                return;
            }
            FlushDeferredDocumentWork();
            SaveSession();
            CancelWorkspaceSearch();
            CancelFileTreeRefresh();
            DisposeWorkspaceWatcher();
            if (fileTreeRefreshTimer != null) fileTreeRefreshTimer.Stop();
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
        public Color BorderColor { get; set; }
        public Color SelectedBackColor { get; set; }
        public Color UnselectedBackColor { get; set; }
        public Color SelectedForeColor { get; set; }
        public Color UnselectedForeColor { get; set; }
        public Color AccentColor { get; set; }
        public bool ShowCloseButton { get; set; }
        public bool CenterTabText { get; set; }
        public bool AccentOnTop { get; set; }
        public bool PillTabs { get; set; }

        public ThemedTabControl()
        {
            HeaderBackColor = Color.FromArgb(245, 247, 250);
            BorderColor = Color.FromArgb(196, 207, 220);
            SelectedBackColor = Color.White;
            UnselectedBackColor = Color.FromArgb(241, 244, 248);
            SelectedForeColor = Color.FromArgb(24, 32, 41);
            UnselectedForeColor = Color.FromArgb(74, 86, 101);
            AccentColor = Color.FromArgb(15, 118, 110);
            PillTabs = false;
            TabStop = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            const int WM_PAINT = 0x000F;
            if (m.Msg != WM_PAINT || !IsHandleCreated) return;
            try
            {
                using (Graphics g = Graphics.FromHwnd(Handle))
                using (var headerBrush = new SolidBrush(HeaderBackColor))
                using (var borderPen = new Pen(BorderColor))
                {
                    g.FillRectangle(headerBrush, ClientRectangle);
                    if (TabCount == 0)
                    {
                        g.DrawRectangle(borderPen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
                        return;
                    }

                    Rectangle first = GetTabRect(0);
                    Rectangle last = GetTabRect(TabCount - 1);
                    int headerBottom = Math.Min(Height, Math.Max(first.Bottom, last.Bottom) + 3);
                    Rectangle display = DisplayRectangle;
                    if (display.Width > 0 && display.Height > 0)
                    {
                        using (var contentBrush = new SolidBrush(HeaderBackColor))
                        {
                            if (display.Top > headerBottom) g.FillRectangle(contentBrush, new Rectangle(0, headerBottom, Width, display.Top - headerBottom));
                            if (display.Left > 0 && display.Top < Height) g.FillRectangle(contentBrush, new Rectangle(0, display.Top, display.Left, Height - display.Top));
                            if (display.Right < Width && display.Top < Height) g.FillRectangle(contentBrush, new Rectangle(display.Right, display.Top, Width - display.Right, Height - display.Top));
                            if (display.Bottom < Height) g.FillRectangle(contentBrush, new Rectangle(0, display.Bottom, Width, Height - display.Bottom));
                            int cover = 3;
                            g.FillRectangle(contentBrush, new Rectangle(display.Left, display.Top, display.Width, Math.Min(cover, display.Height)));
                            g.FillRectangle(contentBrush, new Rectangle(display.Left, Math.Max(display.Top, display.Bottom - cover), display.Width, Math.Min(cover, display.Height)));
                            g.FillRectangle(contentBrush, new Rectangle(display.Left, display.Top, Math.Min(cover, display.Width), display.Height));
                            g.FillRectangle(contentBrush, new Rectangle(Math.Max(display.Left, display.Right - cover), display.Top, Math.Min(cover, display.Width), display.Height));
                        }
                    }

                    for (int i = 0; i < TabCount; i++) DrawChromeTab(g, i);
                    g.DrawLine(borderPen, 0, Math.Max(0, headerBottom - 1), Width, Math.Max(0, headerBottom - 1));
                    g.DrawRectangle(borderPen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
                }
            }
            catch
            {
            }
        }

        private void DrawChromeTab(Graphics g, int index)
        {
            Rectangle bounds = GetTabRect(index);
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            bool selected = index == SelectedIndex;
            Rectangle clearRect = Rectangle.Inflate(bounds, 3, 3);
            clearRect.Intersect(ClientRectangle);
            using (var clearBrush = new SolidBrush(HeaderBackColor)) g.FillRectangle(clearBrush, clearRect);

            Rectangle tabRect = Rectangle.Inflate(bounds, -2, -3);
            if (tabRect.Height < 20) tabRect = new Rectangle(bounds.Left + 1, bounds.Top + 1, Math.Max(1, bounds.Width - 2), Math.Max(1, bounds.Height - 2));
            Color back = selected ? SelectedBackColor : UnselectedBackColor;
            Color fore = selected ? SelectedForeColor : UnselectedForeColor;
            if (PillTabs)
            {
                tabRect = Rectangle.Inflate(bounds, -4, -4);
                back = selected ? SelectedBackColor : HeaderBackColor;
                using (GraphicsPath path = FluentGeometry.RoundedRectangle(tabRect, 8))
                using (var backBrush = new SolidBrush(back))
                {
                    g.FillPath(backBrush, path);
                    if (selected)
                    {
                        using (var pillPen = new Pen(FluentGeometry.Blend(AccentColor, back, 0.48f)))
                        {
                            g.DrawPath(pillPen, path);
                        }
                    }
                }
            }
            else
            {
                using (var backBrush = new SolidBrush(back)) g.FillRectangle(backBrush, tabRect);
            }

            if (selected && !PillTabs)
            {
                if (AccentOnTop)
                {
                    using (var accentPen = new Pen(AccentColor, 2f)) g.DrawLine(accentPen, tabRect.Left + 8, tabRect.Top, tabRect.Right - 8, tabRect.Top);
                }
                else
                {
                    using (var accentPen = new Pen(AccentColor, 2f)) g.DrawLine(accentPen, tabRect.Left + 8, tabRect.Bottom - 2, tabRect.Right - 8, tabRect.Bottom - 2);
                }
            }

            string text = TabPages[index].Text ?? string.Empty;
            Rectangle textRect = tabRect;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (ShowCloseButton)
            {
                textRect = new Rectangle(tabRect.Left + 10, tabRect.Top, Math.Max(10, tabRect.Width - 36), tabRect.Height);
                flags |= TextFormatFlags.Left;
            }
            else
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            TextRenderer.DrawText(g, text, Font, textRect, fore, flags);
            if (ShowCloseButton)
            {
                Rectangle closeRect = GetCloseRect(bounds);
                TextRenderer.DrawText(g, "×", Font, closeRect, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private Rectangle GetCloseRect(Rectangle bounds)
        {
            int size = 16;
            int y = bounds.Top + Math.Max(2, (bounds.Height - size) / 2);
            return new Rectangle(bounds.Right - 26, y, size, size);
        }
    }

    public class FlatToolStripColorTable : ProfessionalColorTable
    {
        private readonly Color back;
        private readonly Color selected;
        private readonly Color border;

        public FlatToolStripColorTable(Color back, Color fore, Color dropdownBack, Color border)
        {
            this.back = dropdownBack;
            this.selected = Blend(dropdownBack, fore, 0.10f);
            this.border = border;
        }

        public override Color ToolStripDropDownBackground { get { return back; } }
        public override Color ImageMarginGradientBegin { get { return back; } }
        public override Color ImageMarginGradientMiddle { get { return back; } }
        public override Color ImageMarginGradientEnd { get { return back; } }
        public override Color MenuBorder { get { return border; } }
        public override Color MenuItemBorder { get { return border; } }
        public override Color MenuItemSelected { get { return selected; } }
        public override Color MenuItemSelectedGradientBegin { get { return selected; } }
        public override Color MenuItemSelectedGradientEnd { get { return selected; } }
        public override Color MenuItemPressedGradientBegin { get { return selected; } }
        public override Color MenuItemPressedGradientMiddle { get { return selected; } }
        public override Color MenuItemPressedGradientEnd { get { return selected; } }
        public override Color SeparatorDark { get { return border; } }
        public override Color SeparatorLight { get { return border; } }

        private static Color Blend(Color a, Color b, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            int r = a.R + (int)((b.R - a.R) * amount);
            int g = a.G + (int)((b.G - a.G) * amount);
            int bl = a.B + (int)((b.B - a.B) * amount);
            return Color.FromArgb(r, g, bl);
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
