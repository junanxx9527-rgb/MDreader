using System;
using System.Collections.Generic;

namespace MDreader
{
    internal static class MarkdownTableMutation
    {
        internal static int GetPhysicalLineStart(string text, int lineIndex)
        {
            if (lineIndex < 0) return -1;
            string value = text ?? string.Empty;
            if (lineIndex == 0) return 0;
            int line = 0;
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] != '\n') continue;
                line++;
                if (line == lineIndex) return i + 1;
            }
            return -1;
        }

        internal static string ReplacePhysicalLineRange(string text, int startLine, int endLine, string replacement)
        {
            string value = text ?? string.Empty;
            if (startLine < 0 || endLine < startLine) return value;
            int start = GetPhysicalLineStart(value, startLine);
            if (start < 0) return value;
            int end = GetPhysicalLineStart(value, endLine + 1);
            if (end < 0) end = value.Length;

            string newline = value.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            string inserted = NormalizeLineEndings(replacement ?? string.Empty, newline);
            bool rangeHadTrailingNewline = end > start && value[end - 1] == '\n';
            bool needsTrailingNewline = end < value.Length || (end == value.Length && rangeHadTrailingNewline);
            if (needsTrailingNewline && !inserted.EndsWith("\n", StringComparison.Ordinal)) inserted += newline;
            return value.Substring(0, start) + inserted + value.Substring(end);
        }

        private static string NormalizeLineEndings(string value, string newline)
        {
            return (value ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", newline);
        }

        internal static int AppendRow(List<string[]> rows, int columnCount)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            int columns = Math.Max(1, columnCount);
            NormalizeRows(rows, columns);
            rows.Add(new string[columns]);
            return rows.Count - 1;
        }

        internal static int AppendColumn(List<string[]> rows, ref string[] alignments, int columnCount)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            int columns = Math.Max(1, columnCount);
            NormalizeRows(rows, columns);
            for (int r = 0; r < rows.Count; r++)
            {
                var cells = new List<string>(rows[r]);
                cells.Add(string.Empty);
                rows[r] = cells.ToArray();
            }

            var normalizedAlignments = NormalizeAlignments(alignments, columns);
            normalizedAlignments.Add(string.Empty);
            alignments = normalizedAlignments.ToArray();
            return columns;
        }

        internal static int MoveRow(List<string[]> rows, int fromRow, int toRow)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            if (rows.Count <= 2) return -1;
            if (fromRow < 1 || fromRow >= rows.Count) return -1;
            if (toRow < 1 || toRow > rows.Count) return -1;
            if (toRow == fromRow || toRow == fromRow + 1) return -1;

            string[] row = rows[fromRow];
            rows.RemoveAt(fromRow);
            int insertAt = toRow > fromRow ? toRow - 1 : toRow;
            insertAt = Math.Max(1, Math.Min(rows.Count, insertAt));
            rows.Insert(insertAt, row);
            return insertAt;
        }

        internal static int MoveColumn(List<string[]> rows, ref string[] alignments, int columnCount, int fromColumn, int toColumn)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            int columns = Math.Max(1, columnCount);
            if (columns <= 1) return -1;
            if (fromColumn < 0 || fromColumn >= columns) return -1;
            if (toColumn < 0 || toColumn > columns) return -1;
            if (toColumn == fromColumn || toColumn == fromColumn + 1) return -1;

            NormalizeRows(rows, columns);
            int insertAt = toColumn > fromColumn ? toColumn - 1 : toColumn;
            for (int r = 0; r < rows.Count; r++)
            {
                var cells = new List<string>(rows[r]);
                string cell = cells[fromColumn];
                cells.RemoveAt(fromColumn);
                int rowInsertAt = Math.Max(0, Math.Min(cells.Count, insertAt));
                cells.Insert(rowInsertAt, cell);
                rows[r] = cells.ToArray();
            }

            var normalizedAlignments = NormalizeAlignments(alignments, columns);
            string alignment = normalizedAlignments[fromColumn];
            normalizedAlignments.RemoveAt(fromColumn);
            insertAt = Math.Max(0, Math.Min(normalizedAlignments.Count, insertAt));
            normalizedAlignments.Insert(insertAt, alignment);
            alignments = normalizedAlignments.ToArray();
            return insertAt;
        }

        private static void NormalizeRows(List<string[]> rows, int columns)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                string[] source = rows[r] ?? new string[0];
                if (source.Length == columns) continue;
                var normalized = new string[columns];
                Array.Copy(source, normalized, Math.Min(source.Length, columns));
                rows[r] = normalized;
            }
        }

        private static List<string> NormalizeAlignments(string[] alignments, int columns)
        {
            var result = new List<string>(columns);
            for (int i = 0; i < columns; i++)
            {
                result.Add(alignments != null && i < alignments.Length ? alignments[i] ?? string.Empty : string.Empty);
            }
            return result;
        }
    }
}
