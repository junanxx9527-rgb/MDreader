using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MDreader
{
    public class TableEditorForm : Form
    {
        private readonly DataGridView grid;
        private readonly ComboBox alignmentBox;
        private readonly Button okButton;
        private readonly Button cancelButton;
        private string[] alignments;
        private bool loading;

        public List<string[]> Rows { get; private set; }
        public string[] Alignments { get { return alignments; } }

        public TableEditorForm(List<string[]> rows, string[] initialAlignments)
        {
            Text = "编辑表格";
            Width = 820;
            Height = 520;
            MinimumSize = new Size(620, 380);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.RowCount = 3;
            root.ColumnCount = 1;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var toolbar = new FlowLayoutPanel();
            toolbar.Dock = DockStyle.Fill;
            toolbar.AutoSize = true;
            toolbar.Padding = new Padding(10, 9, 10, 5);
            toolbar.WrapContents = true;
            root.Controls.Add(toolbar, 0, 0);

            toolbar.Controls.Add(MakeButton("添加行", delegate { AddRow(); }));
            toolbar.Controls.Add(MakeButton("删除行", delegate { RemoveRow(); }));
            toolbar.Controls.Add(MakeButton("添加列", delegate { AddColumn(); }));
            toolbar.Controls.Add(MakeButton("删除列", delegate { RemoveColumn(); }));
            toolbar.Controls.Add(MakeLabel("列对齐"));

            alignmentBox = new ComboBox();
            alignmentBox.DropDownStyle = ComboBoxStyle.DropDownList;
            alignmentBox.Width = 100;
            alignmentBox.Items.AddRange(new object[] { "默认", "左对齐", "居中", "右对齐" });
            alignmentBox.SelectedIndexChanged += delegate { ApplySelectedAlignment(); };
            toolbar.Controls.Add(alignmentBox);

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.RowHeadersWidth = 72;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.MultiSelect = false;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.SelectionChanged += delegate { SyncAlignmentBox(); };
            root.Controls.Add(grid, 0, 1);

            var footer = new FlowLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.AutoSize = true;
            footer.Padding = new Padding(10, 8, 10, 10);
            root.Controls.Add(footer, 0, 2);

            okButton = new Button();
            okButton.Text = "确定";
            okButton.Width = 88;
            okButton.DialogResult = DialogResult.OK;
            okButton.Click += delegate { CommitRows(); };
            footer.Controls.Add(okButton);

            cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Width = 88;
            cancelButton.DialogResult = DialogResult.Cancel;
            footer.Controls.Add(cancelButton);

            AcceptButton = okButton;
            CancelButton = cancelButton;

            Rows = CloneRows(rows);
            if (Rows.Count == 0) Rows.Add(new string[] { "列 1", "列 2", "列 3" });
            if (Rows.Count == 1) Rows.Add(new string[] { "", "", "" });
            alignments = NormalizeAlignments(initialAlignments, GetColumnCount(Rows));
            LoadGrid(Rows, alignments);
        }

        private Button MakeButton(string text, EventHandler handler)
        {
            var button = new Button();
            button.Text = text;
            button.AutoSize = true;
            button.Height = 30;
            button.Margin = new Padding(0, 0, 8, 4);
            button.Click += handler;
            return button;
        }

        private Label MakeLabel(string text)
        {
            var label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Margin = new Padding(10, 7, 6, 0);
            return label;
        }

        private void LoadGrid(List<string[]> rows, string[] rowAlignments)
        {
            loading = true;
            try
            {
                int columnCount = Math.Max(1, GetColumnCount(rows));
                alignments = NormalizeAlignments(rowAlignments, columnCount);
                grid.Columns.Clear();
                for (int c = 0; c < columnCount; c++)
                {
                    var column = new DataGridViewTextBoxColumn();
                    column.HeaderText = "列 " + (c + 1).ToString();
                    column.SortMode = DataGridViewColumnSortMode.NotSortable;
                    grid.Columns.Add(column);
                }

                grid.Rows.Clear();
                for (int r = 0; r < rows.Count; r++)
                {
                    grid.Rows.Add();
                    for (int c = 0; c < columnCount; c++)
                    {
                        grid.Rows[r].Cells[c].Value = c < rows[r].Length ? rows[r][c] : string.Empty;
                    }
                }
                UpdateRowHeaders();
            }
            finally
            {
                loading = false;
                SyncAlignmentBox();
            }
        }

        private void UpdateRowHeaders()
        {
            for (int r = 0; r < grid.Rows.Count; r++)
            {
                grid.Rows[r].HeaderCell.Value = r == 0 ? "表头" : "行 " + r.ToString();
            }
        }

        private void AddRow()
        {
            var rows = CollectRows();
            int columns = Math.Max(1, grid.ColumnCount);
            int current = grid.CurrentCell == null ? rows.Count - 1 : grid.CurrentCell.RowIndex;
            int insertAt = Math.Max(1, Math.Min(rows.Count, current + 1));
            rows.Insert(insertAt, EmptyRow(columns));
            LoadGrid(rows, alignments);
            SelectCell(insertAt, Math.Max(0, Math.Min(columns - 1, grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex)));
        }

        private void RemoveRow()
        {
            if (grid.CurrentCell == null) return;
            if (grid.CurrentCell.RowIndex == 0)
            {
                MessageBox.Show(this, "表头不能删除，可以直接修改表头文字。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (grid.Rows.Count <= 2)
            {
                MessageBox.Show(this, "至少保留一行数据。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var rows = CollectRows();
            int removeAt = grid.CurrentCell.RowIndex;
            rows.RemoveAt(removeAt);
            LoadGrid(rows, alignments);
            SelectCell(Math.Min(removeAt, rows.Count - 1), Math.Max(0, grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex));
        }

        private void AddColumn()
        {
            var rows = CollectRows();
            int current = grid.CurrentCell == null ? grid.ColumnCount - 1 : grid.CurrentCell.ColumnIndex;
            int insertAt = Math.Max(0, Math.Min(grid.ColumnCount, current + 1));
            for (int r = 0; r < rows.Count; r++)
            {
                var cells = new List<string>(rows[r]);
                cells.Insert(insertAt, string.Empty);
                rows[r] = cells.ToArray();
            }
            var newAlignments = new List<string>(NormalizeAlignments(alignments, grid.ColumnCount));
            newAlignments.Insert(insertAt, string.Empty);
            LoadGrid(rows, newAlignments.ToArray());
            SelectCell(Math.Max(0, grid.CurrentCell == null ? 0 : grid.CurrentCell.RowIndex), insertAt);
        }

        private void RemoveColumn()
        {
            if (grid.CurrentCell == null) return;
            if (grid.ColumnCount <= 1)
            {
                MessageBox.Show(this, "至少保留一列。", "MDreader", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int removeAt = grid.CurrentCell.ColumnIndex;
            var rows = CollectRows();
            for (int r = 0; r < rows.Count; r++)
            {
                var cells = new List<string>(rows[r]);
                if (removeAt >= 0 && removeAt < cells.Count) cells.RemoveAt(removeAt);
                rows[r] = cells.ToArray();
            }
            var newAlignments = new List<string>(NormalizeAlignments(alignments, grid.ColumnCount));
            if (removeAt >= 0 && removeAt < newAlignments.Count) newAlignments.RemoveAt(removeAt);
            LoadGrid(rows, newAlignments.ToArray());
            SelectCell(Math.Max(0, grid.CurrentCell == null ? 0 : grid.CurrentCell.RowIndex), Math.Min(removeAt, grid.ColumnCount - 1));
        }

        private void ApplySelectedAlignment()
        {
            if (loading || grid.CurrentCell == null || alignmentBox.SelectedIndex < 0) return;
            int column = grid.CurrentCell.ColumnIndex;
            if (column < 0 || column >= alignments.Length) return;
            alignments[column] = AlignmentFromIndex(alignmentBox.SelectedIndex);
        }

        private void SyncAlignmentBox()
        {
            if (alignmentBox == null) return;
            int column = grid.CurrentCell == null ? 0 : grid.CurrentCell.ColumnIndex;
            column = Math.Max(0, Math.Min(column, alignments == null ? 0 : alignments.Length - 1));
            loading = true;
            try
            {
                alignmentBox.SelectedIndex = AlignmentToIndex(alignments == null || alignments.Length == 0 ? string.Empty : alignments[column]);
            }
            finally
            {
                loading = false;
            }
        }

        private void SelectCell(int row, int column)
        {
            if (grid.Rows.Count == 0 || grid.Columns.Count == 0) return;
            row = Math.Max(0, Math.Min(row, grid.Rows.Count - 1));
            column = Math.Max(0, Math.Min(column, grid.Columns.Count - 1));
            grid.CurrentCell = grid.Rows[row].Cells[column];
        }

        private void CommitRows()
        {
            grid.EndEdit();
            Rows = CollectRows();
            alignments = NormalizeAlignments(alignments, Math.Max(1, GetColumnCount(Rows)));
        }

        private List<string[]> CollectRows()
        {
            grid.EndEdit();
            var rows = new List<string[]>();
            for (int r = 0; r < grid.Rows.Count; r++)
            {
                var cells = new string[grid.ColumnCount];
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    object value = grid.Rows[r].Cells[c].Value;
                    cells[c] = value == null ? string.Empty : value.ToString();
                }
                rows.Add(cells);
            }
            return rows;
        }

        private static string[] EmptyRow(int columns)
        {
            var row = new string[Math.Max(1, columns)];
            for (int i = 0; i < row.Length; i++) row[i] = string.Empty;
            return row;
        }

        private static List<string[]> CloneRows(List<string[]> rows)
        {
            var result = new List<string[]>();
            if (rows == null) return result;
            for (int i = 0; i < rows.Count; i++)
            {
                string[] source = rows[i] ?? new string[0];
                var copy = new string[source.Length];
                Array.Copy(source, copy, source.Length);
                result.Add(copy);
            }
            return result;
        }

        private static int GetColumnCount(List<string[]> rows)
        {
            int count = 0;
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && rows[i].Length > count) count = rows[i].Length;
                }
            }
            return Math.Max(1, count);
        }

        private static string[] NormalizeAlignments(string[] source, int count)
        {
            var result = new string[Math.Max(1, count)];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = source != null && i < source.Length ? NormalizeAlignment(source[i]) : string.Empty;
            }
            return result;
        }

        private static int AlignmentToIndex(string alignment)
        {
            switch (NormalizeAlignment(alignment))
            {
                case "left": return 1;
                case "center": return 2;
                case "right": return 3;
                default: return 0;
            }
        }

        private static string AlignmentFromIndex(int index)
        {
            switch (index)
            {
                case 1: return "left";
                case 2: return "center";
                case 3: return "right";
                default: return string.Empty;
            }
        }

        private static string NormalizeAlignment(string alignment)
        {
            if (string.IsNullOrWhiteSpace(alignment)) return string.Empty;
            alignment = alignment.Trim().ToLowerInvariant();
            return alignment == "left" || alignment == "center" || alignment == "right" ? alignment : string.Empty;
        }
    }
}