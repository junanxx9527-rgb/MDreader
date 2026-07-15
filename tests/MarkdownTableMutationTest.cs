using System;
using System.Collections.Generic;

namespace MDreader
{
    internal static class MarkdownTableMutationTest
    {
        private static int failures;

        private static void Main()
        {
            AppendRowAndColumnAtEnd();
            AppendColumnUsesWidestMarkdownRow();
            MoveRowsFromLeftHandle();
            MoveColumnsFromTopHandle();
            MoveRowsAndColumnsInBothDirections();
            RejectStaleDragIndexes();
            ReplaceLongWrappedTableByPhysicalLines();

            if (failures > 0)
            {
                Console.Error.WriteLine("Markdown table mutation test failed: " + failures);
                Environment.Exit(1);
            }
            Console.WriteLine("Markdown table mutation test passed.");
        }

        private static void AppendRowAndColumnAtEnd()
        {
            var rows = new List<string[]>
            {
                new[] { "H1", "H2" },
                new[] { "A", "B" }
            };
            string[] alignments = { "left", "right" };

            int row = MarkdownTableMutation.AppendRow(rows, 2);
            int column = MarkdownTableMutation.AppendColumn(rows, ref alignments, 2);

            Expect(row == 2, "bottom row index");
            Expect(column == 2, "right column index");
            Expect(rows.Count == 3, "row appended");
            Expect(rows[0].Length == 3 && rows[1].Length == 3 && rows[2].Length == 3, "column appended to every row");
            Expect(rows[2][0] == null && rows[2][1] == null && rows[2][2] == string.Empty, "new bottom row stays empty");
            Expect(alignments.Length == 3 && alignments[2] == string.Empty, "right column alignment appended");
        }

        private static void AppendColumnUsesWidestMarkdownRow()
        {
            var rows = new List<string[]>
            {
                new[] { "H1", "H2" },
                new[] { "A", "B", "C" }
            };
            string[] alignments = { "", "", "" };

            int column = MarkdownTableMutation.AppendColumn(rows, ref alignments, 3);

            Expect(column == 3, "ragged table appends after actual widest column");
            Expect(rows[0].Length == 4 && rows[1].Length == 4, "ragged rows normalized before append");
            Expect(rows[1][2] == "C", "existing rightmost cell preserved");
        }

        private static void MoveRowsFromLeftHandle()
        {
            var rows = new List<string[]>
            {
                new[] { "H" },
                new[] { "A" },
                new[] { "B" },
                new[] { "C" }
            };

            int movedTo = MarkdownTableMutation.MoveRow(rows, 1, 4);

            Expect(movedTo == 3, "row insertion index");
            Expect(rows[1][0] == "B" && rows[2][0] == "C" && rows[3][0] == "A", "left handle moves row to bottom");
        }

        private static void MoveColumnsFromTopHandle()
        {
            var rows = new List<string[]>
            {
                new[] { "H1", "H2", "H3" },
                new[] { "A", "B", "C" }
            };
            string[] alignments = { "left", "center", "right" };

            int movedTo = MarkdownTableMutation.MoveColumn(rows, ref alignments, 3, 0, 3);

            Expect(movedTo == 2, "column insertion index");
            Expect(rows[0][0] == "H2" && rows[0][2] == "H1", "top handle moves header column");
            Expect(rows[1][0] == "B" && rows[1][2] == "A", "top handle moves body column");
            Expect(alignments[0] == "center" && alignments[2] == "left", "column alignment moves with data");
        }

        private static void MoveRowsAndColumnsInBothDirections()
        {
            var rows = new List<string[]>
            {
                new[] { "H1", "H2", "H3" },
                new[] { "A1", "A2", "A3" },
                new[] { "B1", "B2", "B3" },
                new[] { "C1", "C2", "C3" }
            };
            string[] alignments = { "left", "center", "right" };

            int row = MarkdownTableMutation.MoveRow(rows, 3, 1);
            int column = MarkdownTableMutation.MoveColumn(rows, ref alignments, 3, 2, 0);

            Expect(row == 1 && rows[1][0] == "C3", "body row moves upward and keeps its cells");
            Expect(column == 0 && rows[0][0] == "H3", "column moves left and keeps header data");
            Expect(alignments[0] == "right", "column alignment moves left with data");
        }

        private static void RejectStaleDragIndexes()
        {
            var rows = new List<string[]>
            {
                new[] { "H1", "H2" },
                new[] { "A", "B" },
                new[] { "C", "D" }
            };
            string[] alignments = { "", "right" };

            int badRow = MarkdownTableMutation.MoveRow(rows, 99, 1);
            int badColumn = MarkdownTableMutation.MoveColumn(rows, ref alignments, 2, -1, 2);

            Expect(badRow == -1 && rows[1][0] == "A" && rows[2][0] == "C", "stale row drag is ignored");
            Expect(badColumn == -1 && rows[0][0] == "H1" && alignments[1] == "right", "stale column drag is ignored");
        }

        private static void ReplaceLongWrappedTableByPhysicalLines()
        {
            string paragraph = new string('x', 600);
            string original = "# 标题\r\n\r\n" + paragraph + "\r\n\r\n| H1 | H2 |\r\n| --- | --- |\r\n| A | B |\r\n\r\n表格后正文";
            string formatted = "| H1 | H2 |\r\n| --- | --- |\r\n| A | B |\r\n|   |   |";

            string updated = MarkdownTableMutation.ReplacePhysicalLineRange(original, 4, 6, formatted);

            Expect(updated.StartsWith("# 标题\r\n\r\n" + paragraph + "\r\n\r\n", StringComparison.Ordinal), "long paragraph before table remains intact");
            Expect(CountOccurrences(updated, "| H1 | H2 |") == 1, "table header is not duplicated");
            Expect(CountOccurrences(updated, "| A | B |") == 1, "table body is not duplicated");
            Expect(updated.EndsWith("\r\n\r\n表格后正文", StringComparison.Ordinal), "content after table remains intact");
        }

        private static int CountOccurrences(string value, string term)
        {
            int count = 0;
            int index = 0;
            while ((index = value.IndexOf(term, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += term.Length;
            }
            return count;
        }

        private static void Expect(bool condition, string name)
        {
            if (condition) return;
            failures++;
            Console.Error.WriteLine("FAIL: " + name);
        }
    }
}
