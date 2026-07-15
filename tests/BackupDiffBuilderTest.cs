using System;

namespace MDreader.Tests
{
    internal static class BackupDiffBuilderTest
    {
        private static int failures;

        private static void Main()
        {
            string same = BackupDiffBuilder.BuildLineDiff("a\nb\n", "a\nb\n");
            Expect(same.Contains("内容一致"), "identical documents should report no changes");

            string diff = BackupDiffBuilder.BuildLineDiff("a\nold\nc\n", "a\nnew\nc\n");
            Expect(diff.Contains("- old"), "diff should show backup-only lines with minus prefix");
            Expect(diff.Contains("+ new"), "diff should show current-only lines with plus prefix");
            Expect(diff.Contains("  a"), "diff should keep unchanged context lines");

            string large = BackupDiffBuilder.BuildLineDiff("head\nbackup-only\ntail\n", "head\ncurrent-only\ntail\n", 1);
            Expect(large.Contains("轻量差异预览"), "large diff should use lightweight preview");
            Expect(large.Contains("- backup-only"), "large diff should keep backup changed lines");
            Expect(large.Contains("+ current-only"), "large diff should keep current changed lines");

            if (failures > 0) Environment.Exit(1);
        }

        private static void Expect(bool condition, string message)
        {
            if (condition) return;
            failures++;
            Console.Error.WriteLine("FAIL: " + message);
        }
    }
}