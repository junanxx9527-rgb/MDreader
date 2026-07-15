using System;

namespace MDreader.Tests
{
    internal static class MarkdownStyleApplierTest
    {
        private static int failures;

        private static void Main()
        {
            ExpectStyleOrder("heading-1", "heading-2", "heading-3", "bold", "italic", "highlight", "strikethrough", "inline-code", "inline-math", "link", "image", "quote", "bullet", "numbered", "task", "table", "code-block", "math-block", "mermaid", "horizontal-rule");
            ExpectApply("title", 0, 5, "heading-2", "## title", 8, 0, "heading prefixes selected text");
            ExpectApply("hello world", 6, 5, "highlight", "hello ==world==", 15, 0, "highlight wraps selected text");
            ExpectApply("one\ntwo", 0, 7, "bullet", "- one\n- two", 11, 0, "bullet prefixes selected lines");
            ExpectApply("one\ntwo", 0, 7, "numbered", "1. one\n2. two", 13, 0, "numbered list prefixes selected lines");
            ExpectApply("", 0, 0, "inline-code", "`code`", 1, 4, "inline code inserts placeholder");
            ExpectApply("x+1", 0, 3, "inline-math", "$x+1$", 5, 0, "inline math wraps selected text");
            ExpectApply("Console.WriteLine();", 0, 20, "code-block", "```\nConsole.WriteLine();\n```", 28, 0, "code block wraps selected text");
            ExpectApply("OpenAI", 0, 6, "link", "[OpenAI](url)", 9, 3, "link selects url placeholder after wrapping text");
            ExpectApply("diagram.png", 0, 11, "image", "![diagram.png](path)", 15, 4, "image selects path placeholder after wrapping alt text");
            ExpectApply("", 0, 0, "table", "\n\n| 列一 | 列二 |\n| --- | --- |\n| 内容 | 内容 |\n\n", 30, 2, "table inserts block template");
            ExpectApply("E=mc^2", 0, 6, "math-block", "\n\n$$\nE=mc^2\n$$\n\n", 16, 0, "math block wraps selected text");
            ExpectApply("graph TD", 0, 8, "mermaid", "\n\n```mermaid\ngraph TD\n```\n\n", 27, 0, "mermaid block wraps selected text");
            ExpectApply("", 0, 0, "horizontal-rule", "\n\n---\n\n", 7, 0, "horizontal rule inserts block");

            if (failures > 0) Environment.Exit(1);
        }

        private static void ExpectStyleOrder(params string[] expectedIds)
        {
            if (MarkdownStyleCatalog.Styles.Count != expectedIds.Length)
            {
                failures++;
                Console.Error.WriteLine("FAIL: style count should be " + expectedIds.Length.ToString() + ", actual " + MarkdownStyleCatalog.Styles.Count.ToString());
                return;
            }

            for (int i = 0; i < expectedIds.Length; i++)
            {
                if (MarkdownStyleCatalog.Styles[i].Id == expectedIds[i]) continue;
                failures++;
                Console.Error.WriteLine("FAIL: style order at " + i.ToString() + " should be " + expectedIds[i] + ", actual " + MarkdownStyleCatalog.Styles[i].Id);
            }
        }

        private static void ExpectApply(string text, int start, int length, string styleId, string expectedText, int expectedSelectionStart, int expectedSelectionLength, string message)
        {
            MarkdownStyleDefinition style = MarkdownStyleCatalog.Find(styleId);
            MarkdownStyleResult result = MarkdownStyleApplier.Apply(text, start, length, style);
            if (result.Text == expectedText && result.SelectionStart == expectedSelectionStart && result.SelectionLength == expectedSelectionLength) return;
            failures++;
            Console.Error.WriteLine("FAIL: " + message);
            Console.Error.WriteLine("  Text: " + result.Text.Replace("\n", "\\n"));
            Console.Error.WriteLine("  Selection: " + result.SelectionStart.ToString() + "," + result.SelectionLength.ToString());
        }
    }
}
