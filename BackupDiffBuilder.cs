using System;
using System.Globalization;
using System.Text;

namespace MDreader
{
    internal static class BackupDiffBuilder
    {
        private const int DefaultMaxCells = 400000;
        private const int MaxLargeDocumentPreviewLines = 120;

        public static string BuildLineDiff(string backupText, string currentText)
        {
            return BuildLineDiff(backupText, currentText, DefaultMaxCells);
        }

        internal static string BuildLineDiff(string backupText, string currentText, int maxCells)
        {
            string[] backupLines = SplitLines(backupText);
            string[] currentLines = SplitLines(currentText);
            if (LinesEqual(backupLines, currentLines)) return "选中备份与当前文档内容一致。";

            long cells = (long)(backupLines.Length + 1) * (long)(currentLines.Length + 1);
            var builder = new StringBuilder();
            builder.AppendLine("差异说明：- 只在选中备份中，+ 只在当前文档中。");
            builder.AppendLine("--- 选中备份  (" + backupLines.Length.ToString(CultureInfo.InvariantCulture) + " 行)");
            builder.AppendLine("+++ 当前文档  (" + currentLines.Length.ToString(CultureInfo.InvariantCulture) + " 行)");
            builder.AppendLine();

            if (cells > maxCells)
            {
                AppendLargeDocumentDiff(builder, backupLines, currentLines);
                return builder.ToString();
            }

            int[,] lcs = BuildLcsTable(backupLines, currentLines);
            int i = 0;
            int j = 0;
            while (i < backupLines.Length || j < currentLines.Length)
            {
                if (i < backupLines.Length && j < currentLines.Length && string.Equals(backupLines[i], currentLines[j], StringComparison.Ordinal))
                {
                    AppendDiffLine(builder, ' ', backupLines[i]);
                    i++;
                    j++;
                }
                else if (j < currentLines.Length && (i >= backupLines.Length || lcs[i, j + 1] >= lcs[i + 1, j]))
                {
                    AppendDiffLine(builder, '+', currentLines[j]);
                    j++;
                }
                else if (i < backupLines.Length)
                {
                    AppendDiffLine(builder, '-', backupLines[i]);
                    i++;
                }
            }
            return builder.ToString();
        }

        private static int[,] BuildLcsTable(string[] left, string[] right)
        {
            var lcs = new int[left.Length + 1, right.Length + 1];
            for (int i = left.Length - 1; i >= 0; i--)
            {
                for (int j = right.Length - 1; j >= 0; j--)
                {
                    if (string.Equals(left[i], right[j], StringComparison.Ordinal)) lcs[i, j] = lcs[i + 1, j + 1] + 1;
                    else lcs[i, j] = Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
                }
            }
            return lcs;
        }

        private static void AppendLargeDocumentDiff(StringBuilder builder, string[] backupLines, string[] currentLines)
        {
            int prefix = 0;
            while (prefix < backupLines.Length &&
                   prefix < currentLines.Length &&
                   string.Equals(backupLines[prefix], currentLines[prefix], StringComparison.Ordinal))
            {
                prefix++;
            }

            int suffix = 0;
            while (suffix < backupLines.Length - prefix &&
                   suffix < currentLines.Length - prefix &&
                   string.Equals(backupLines[backupLines.Length - 1 - suffix], currentLines[currentLines.Length - 1 - suffix], StringComparison.Ordinal))
            {
                suffix++;
            }

            builder.AppendLine("文档较大，已用轻量差异预览显示变更区域，避免历史窗口卡顿。");
            if (prefix > 0) builder.AppendLine("... 前面 " + prefix.ToString(CultureInfo.InvariantCulture) + " 行相同 ...");

            int backupStart = prefix;
            int backupEnd = backupLines.Length - suffix;
            int currentStart = prefix;
            int currentEnd = currentLines.Length - suffix;
            AppendLimitedChangedLines(builder, '-', backupLines, backupStart, backupEnd);
            AppendLimitedChangedLines(builder, '+', currentLines, currentStart, currentEnd);

            if (suffix > 0) builder.AppendLine("... 后面 " + suffix.ToString(CultureInfo.InvariantCulture) + " 行相同 ...");
        }

        private static void AppendLimitedChangedLines(StringBuilder builder, char prefix, string[] lines, int start, int end)
        {
            int count = Math.Max(0, end - start);
            int limit = Math.Min(count, MaxLargeDocumentPreviewLines);
            for (int i = 0; i < limit; i++) AppendDiffLine(builder, prefix, lines[start + i]);
            if (count > limit)
            {
                builder.Append(prefix);
                builder.Append(' ');
                builder.AppendLine("... 还有 " + (count - limit).ToString(CultureInfo.InvariantCulture) + " 行已省略 ...");
            }
        }

        private static void AppendDiffLine(StringBuilder builder, char prefix, string line)
        {
            builder.Append(prefix);
            builder.Append(' ');
            builder.AppendLine(line ?? string.Empty);
        }

        private static bool LinesEqual(string[] left, string[] right)
        {
            if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
            {
                if (!string.Equals(left[i], right[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static string[] SplitLines(string text)
        {
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            return normalized.Split('\n');
        }
    }
}