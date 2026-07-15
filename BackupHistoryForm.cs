using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MDreader
{
    internal sealed class BackupHistoryForm : Form
    {
        private readonly SavedFileBackupStore store;
        private readonly string documentPath;
        private readonly string currentText;
        private readonly bool darkMode;
        private readonly ListBox backupList;
        private readonly TextBox previewBox;
        private readonly Label headerLabel;
        private readonly Button restoreButton;
        private readonly Button revealButton;
        private readonly Button deleteButton;
        private readonly CheckBox diffModeCheck;
        private IList<SavedFileBackupEntry> entries;

        public SavedFileBackupEntry SelectedBackup { get; private set; }

        public BackupHistoryForm(SavedFileBackupStore store, string documentPath, string currentText, bool darkMode, Font baseFont)
        {
            if (store == null) throw new ArgumentNullException("store");
            this.store = store;
            this.documentPath = documentPath;
            this.currentText = currentText ?? string.Empty;
            this.darkMode = darkMode;

            Text = "历史备份";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(980, 640);
            MinimumSize = new Size(760, 460);
            Font = baseFont ?? SystemFonts.MessageBoxFont;
            ShowIcon = false;
            ShowInTaskbar = false;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.RowCount = 3;
            root.ColumnCount = 1;
            root.Padding = new Padding(14);
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            headerLabel = new Label();
            headerLabel.Dock = DockStyle.Fill;
            headerLabel.AutoSize = true;
            headerLabel.Padding = new Padding(0, 0, 0, 10);
            root.Controls.Add(headerLabel, 0, 0);

            var split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.SplitterDistance = 280;
            split.Panel1MinSize = 220;
            split.Panel2MinSize = 320;
            root.Controls.Add(split, 0, 1);

            backupList = new ListBox();
            backupList.Dock = DockStyle.Fill;
            backupList.IntegralHeight = false;
            backupList.SelectedIndexChanged += OnSelectedBackupChanged;
            split.Panel1.Controls.Add(backupList);

            previewBox = new TextBox();
            previewBox.Dock = DockStyle.Fill;
            previewBox.Multiline = true;
            previewBox.ReadOnly = true;
            previewBox.ScrollBars = ScrollBars.Both;
            previewBox.WordWrap = false;
            previewBox.Font = new Font(FontFamily.GenericMonospace, Math.Max(9.0f, Font.Size));
            split.Panel2.Controls.Add(previewBox);

            var buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.AutoSize = true;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 12, 0, 0);
            root.Controls.Add(buttons, 0, 2);

            var closeButton = new Button();
            closeButton.Text = "关闭";
            closeButton.AutoSize = true;
            closeButton.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(closeButton);
            CancelButton = closeButton;

            revealButton = new Button();
            revealButton.Text = "打开备份目录";
            revealButton.AutoSize = true;
            revealButton.Click += delegate { RevealSelectedBackup(); };
            buttons.Controls.Add(revealButton);

            deleteButton = new Button();
            deleteButton.Text = "删除选中备份";
            deleteButton.AutoSize = true;
            deleteButton.Click += delegate { DeleteSelectedBackup(); };
            buttons.Controls.Add(deleteButton);

            diffModeCheck = new CheckBox();
            diffModeCheck.Text = "差异预览";
            diffModeCheck.AutoSize = true;
            diffModeCheck.Margin = new Padding(10, 7, 10, 0);
            diffModeCheck.CheckedChanged += delegate { UpdatePreview(GetSelectedEntry()); };
            buttons.Controls.Add(diffModeCheck);

            restoreButton = new Button();
            restoreButton.Text = "恢复选中版本";
            restoreButton.AutoSize = true;
            restoreButton.Click += delegate { RestoreSelectedBackup(); };
            buttons.Controls.Add(restoreButton);
            AcceptButton = restoreButton;

            ApplyTheme(root, split, buttons, closeButton);
            LoadBackups();
        }

        private void LoadBackups()
        {
            LoadBackups(-1);
        }

        private void LoadBackups(int preferredIndex)
        {
            entries = store.ListBackupsForFile(documentPath);
            backupList.Items.Clear();
            if (entries.Count == 0)
            {
                headerLabel.Text = "当前文档还没有历史备份。";
                previewBox.Text = "保存或自动保存覆盖旧内容后，这里会出现可恢复的历史版本。";
                restoreButton.Enabled = false;
                deleteButton.Enabled = false;
                diffModeCheck.Enabled = false;
                revealButton.Enabled = Directory.Exists(store.GetBackupDirectoryForFile(documentPath));
                return;
            }

            headerLabel.Text = Path.GetFileName(documentPath) + " 的历史备份，共 " + entries.Count.ToString() + " 个版本。";
            for (int i = 0; i < entries.Count; i++) backupList.Items.Add(entries[i]);
            if (preferredIndex < 0) preferredIndex = 0;
            backupList.SelectedIndex = Math.Min(preferredIndex, entries.Count - 1);
        }

        private void OnSelectedBackupChanged(object sender, EventArgs e)
        {
            SavedFileBackupEntry entry = GetSelectedEntry();
            restoreButton.Enabled = entry != null;
            revealButton.Enabled = entry != null;
            deleteButton.Enabled = entry != null;
            diffModeCheck.Enabled = entry != null;
            UpdatePreview(entry);
        }

        private void UpdatePreview(SavedFileBackupEntry entry)
        {
            if (entry == null)
            {
                previewBox.Clear();
                return;
            }

            try
            {
                string backupText = store.ReadBackupText(entry);
                previewBox.Text = diffModeCheck.Checked ? BackupDiffBuilder.BuildLineDiff(backupText, currentText) : backupText;
                previewBox.SelectionStart = 0;
                previewBox.SelectionLength = 0;
                previewBox.ScrollToCaret();
            }
            catch (Exception ex)
            {
                previewBox.Text = "无法读取这个备份：" + Environment.NewLine + ex.Message;
            }
        }

        private SavedFileBackupEntry GetSelectedEntry()
        {
            int index = backupList.SelectedIndex;
            if (index < 0 || entries == null || index >= entries.Count) return null;
            return entries[index];
        }

        private void RestoreSelectedBackup()
        {
            SelectedBackup = GetSelectedEntry();
            if (SelectedBackup == null) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void DeleteSelectedBackup()
        {
            SavedFileBackupEntry entry = GetSelectedEntry();
            if (entry == null) return;
            var result = MessageBox.Show(this,
                "只会删除这一份历史备份，不会影响当前文档。是否删除？",
                "删除历史备份",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            int previousIndex = backupList.SelectedIndex;
            if (!store.DeleteBackup(entry))
            {
                MessageBox.Show(this, "删除备份失败。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LoadBackups(previousIndex);
        }
        private void RevealSelectedBackup()
        {
            string target = null;
            SavedFileBackupEntry entry = GetSelectedEntry();
            if (entry != null && File.Exists(entry.FilePath)) target = entry.FilePath;
            if (string.IsNullOrWhiteSpace(target))
            {
                string directory = store.GetBackupDirectoryForFile(documentPath);
                if (Directory.Exists(directory)) target = directory;
            }
            if (string.IsNullOrWhiteSpace(target)) return;

            try
            {
                string args = File.Exists(target) ? "/select,\"" + target + "\"" : "\"" + target + "\"";
                Process.Start("explorer.exe", args);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开备份目录：\r\n" + ex.Message, "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyTheme(Control root, SplitContainer split, Control buttons, Button closeButton)
        {
            Color back = darkMode ? Color.FromArgb(10, 14, 20) : Color.FromArgb(245, 247, 250);
            Color panel = darkMode ? Color.FromArgb(13, 19, 27) : Color.White;
            Color text = darkMode ? Color.FromArgb(226, 234, 244) : Color.FromArgb(24, 32, 41);
            Color muted = darkMode ? Color.FromArgb(146, 158, 174) : Color.FromArgb(74, 86, 101);
            Color border = darkMode ? Color.FromArgb(25, 36, 48) : Color.FromArgb(196, 207, 220);

            BackColor = back;
            ForeColor = text;
            root.BackColor = back;
            root.ForeColor = text;
            split.BackColor = back;
            split.Panel1.BackColor = panel;
            split.Panel2.BackColor = panel;
            buttons.BackColor = back;
            buttons.ForeColor = text;
            headerLabel.BackColor = back;
            headerLabel.ForeColor = muted;
            backupList.BackColor = panel;
            backupList.ForeColor = text;
            previewBox.BackColor = panel;
            previewBox.ForeColor = text;
            previewBox.BorderStyle = darkMode ? BorderStyle.None : BorderStyle.FixedSingle;
            ApplyButtonTheme(restoreButton, back, text, border);
            ApplyButtonTheme(revealButton, back, text, border);
            ApplyButtonTheme(deleteButton, back, text, border);
            ApplyButtonTheme(closeButton, back, text, border);
            ApplyCheckBoxTheme(diffModeCheck, back, text);
        }

        private static void ApplyButtonTheme(Button button, Color back, Color fore, Color border)
        {
            if (button == null) return;
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = back;
            button.ForeColor = fore;
            button.FlatAppearance.BorderColor = border;
        }

        private static void ApplyCheckBoxTheme(CheckBox checkBox, Color back, Color fore)
        {
            if (checkBox == null) return;
            checkBox.UseVisualStyleBackColor = false;
            checkBox.BackColor = back;
            checkBox.ForeColor = fore;
        }
    }
}