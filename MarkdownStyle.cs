using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MDreader
{
    internal sealed class MarkdownStyleDefinition
    {
        public string Id;
        public string Label;
        public string Example;
        public string Mode;
        public string Prefix;
        public string Suffix;
        public string Placeholder;
        public string Block;
    }

    internal static class MarkdownStyleCatalog
    {
        private static readonly MarkdownStyleDefinition[] styles = new MarkdownStyleDefinition[]
        {
            new MarkdownStyleDefinition { Id = "heading-1", Label = "一级标题", Example = "# 标题", Mode = "linePrefix", Prefix = "# ", Placeholder = "一级标题" },
            new MarkdownStyleDefinition { Id = "heading-2", Label = "二级标题", Example = "## 标题", Mode = "linePrefix", Prefix = "## ", Placeholder = "二级标题" },
            new MarkdownStyleDefinition { Id = "heading-3", Label = "三级标题", Example = "### 标题", Mode = "linePrefix", Prefix = "### ", Placeholder = "三级标题" },
            new MarkdownStyleDefinition { Id = "bold", Label = "加粗", Example = "**文本**", Mode = "wrap", Prefix = "**", Suffix = "**", Placeholder = "加粗文本" },
            new MarkdownStyleDefinition { Id = "italic", Label = "斜体", Example = "*文本*", Mode = "wrap", Prefix = "*", Suffix = "*", Placeholder = "斜体文本" },
            new MarkdownStyleDefinition { Id = "highlight", Label = "高亮", Example = "==文本==", Mode = "wrap", Prefix = "==", Suffix = "==", Placeholder = "高亮文本" },
            new MarkdownStyleDefinition { Id = "strikethrough", Label = "删除线", Example = "~~文本~~", Mode = "wrap", Prefix = "~~", Suffix = "~~", Placeholder = "删除线文本" },
            new MarkdownStyleDefinition { Id = "inline-code", Label = "行内代码", Example = "`code`", Mode = "wrap", Prefix = "`", Suffix = "`", Placeholder = "code" },
            new MarkdownStyleDefinition { Id = "inline-math", Label = "行内公式", Example = "$x$", Mode = "wrap", Prefix = "$", Suffix = "$", Placeholder = "x" },
            new MarkdownStyleDefinition { Id = "link", Label = "链接", Example = "[文本](url)", Mode = "link", Placeholder = "链接文本" },
            new MarkdownStyleDefinition { Id = "image", Label = "图片", Example = "![说明](path)", Mode = "image", Placeholder = "图片说明" },
            new MarkdownStyleDefinition { Id = "quote", Label = "引用", Example = "> 文本", Mode = "linePrefix", Prefix = "> ", Placeholder = "引用内容" },
            new MarkdownStyleDefinition { Id = "bullet", Label = "分点", Example = "- 文本", Mode = "linePrefix", Prefix = "- ", Placeholder = "列表项" },
            new MarkdownStyleDefinition { Id = "numbered", Label = "编号", Example = "1. 文本", Mode = "numbered", Placeholder = "列表项" },
            new MarkdownStyleDefinition { Id = "task", Label = "任务", Example = "- [ ] 文本", Mode = "linePrefix", Prefix = "- [ ] ", Placeholder = "待办事项" },
            new MarkdownStyleDefinition { Id = "table", Label = "表格", Example = "| 列 | 列 |", Mode = "block", Block = "| 列一 | 列二 |\n| --- | --- |\n| 内容 | 内容 |" },
            new MarkdownStyleDefinition { Id = "code-block", Label = "代码块", Example = "``` 代码 ```", Mode = "codeBlock", Placeholder = "代码" },
            new MarkdownStyleDefinition { Id = "math-block", Label = "公式块", Example = "$$ 公式 $$", Mode = "block", Block = "$$\n内容\n$$" },
            new MarkdownStyleDefinition { Id = "mermaid", Label = "Mermaid 图表", Example = "```mermaid", Mode = "block", Block = "```mermaid\n内容\n```" },
            new MarkdownStyleDefinition { Id = "horizontal-rule", Label = "分割线", Example = "---", Mode = "block", Block = "---" }
        };

        public static IList<MarkdownStyleDefinition> Styles
        {
            get { return styles; }
        }

        public static MarkdownStyleDefinition Find(string id)
        {
            for (int i = 0; i < styles.Length; i++)
            {
                if (string.Equals(styles[i].Id, id, StringComparison.OrdinalIgnoreCase)) return styles[i];
            }
            return null;
        }
    }

    internal static class MarkdownStyleApplier
    {
        public static MarkdownStyleResult Apply(string text, int start, int length, MarkdownStyleDefinition style)
        {
            if (text == null) text = string.Empty;
            if (style == null) return new MarkdownStyleResult(text, Math.Max(0, Math.Min(start, text.Length)), 0);
            start = Math.Max(0, Math.Min(start, text.Length));
            length = Math.Max(0, Math.Min(length, text.Length - start));

            string selected = text.Substring(start, length);
            string replacement;
            int caretOffset;
            int selectionLength;
            BuildReplacement(selected, style, out replacement, out caretOffset, out selectionLength);

            string result = text.Substring(0, start) + replacement + text.Substring(start + length);
            return new MarkdownStyleResult(result, start + caretOffset, selectionLength);
        }

        private static void BuildReplacement(string selected, MarkdownStyleDefinition style, out string replacement, out int caretOffset, out int selectionLength)
        {
            string mode = style.Mode ?? "wrap";
            string content = string.IsNullOrEmpty(selected) ? (style.Placeholder ?? "文本") : selected;
            selectionLength = string.IsNullOrEmpty(selected) ? content.Length : 0;

            if (string.Equals(mode, "wrap", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = style.Prefix ?? string.Empty;
                string suffix = style.Suffix ?? string.Empty;
                replacement = prefix + content + suffix;
                caretOffset = prefix.Length + (string.IsNullOrEmpty(selected) ? 0 : replacement.Length - prefix.Length);
                if (!string.IsNullOrEmpty(selected)) caretOffset = replacement.Length;
                return;
            }

            if (string.Equals(mode, "linePrefix", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = style.Prefix ?? string.Empty;
                replacement = PrefixLines(content, prefix, false);
                caretOffset = prefix.Length;
                if (!string.IsNullOrEmpty(selected)) caretOffset = replacement.Length;
                return;
            }

            if (string.Equals(mode, "numbered", StringComparison.OrdinalIgnoreCase))
            {
                replacement = PrefixLines(content, string.Empty, true);
                caretOffset = "1. ".Length;
                if (!string.IsNullOrEmpty(selected)) caretOffset = replacement.Length;
                return;
            }

            if (string.Equals(mode, "codeBlock", StringComparison.OrdinalIgnoreCase))
            {
                string body = NormalizeLineEndings(content);
                replacement = "```\n" + body + "\n```";
                caretOffset = "```\n".Length;
                if (!string.IsNullOrEmpty(selected)) caretOffset = replacement.Length;
                return;
            }

            if (string.Equals(mode, "link", StringComparison.OrdinalIgnoreCase))
            {
                replacement = "[" + content + "](url)";
                caretOffset = string.IsNullOrEmpty(selected) ? 1 : replacement.Length - "url)".Length;
                selectionLength = string.IsNullOrEmpty(selected) ? content.Length : "url".Length;
                return;
            }

            if (string.Equals(mode, "image", StringComparison.OrdinalIgnoreCase))
            {
                replacement = "![" + content + "](path)";
                caretOffset = string.IsNullOrEmpty(selected) ? 2 : replacement.Length - "path)".Length;
                selectionLength = string.IsNullOrEmpty(selected) ? content.Length : "path".Length;
                return;
            }

            if (string.Equals(mode, "block", StringComparison.OrdinalIgnoreCase))
            {
                string block = style.Block ?? string.Empty;
                if (!string.IsNullOrEmpty(selected)) block = block.Replace("内容", selected);
                replacement = EnsureBlockPadding(block);
                int marker = replacement.IndexOf("内容", StringComparison.Ordinal);
                caretOffset = marker >= 0 ? marker : replacement.Length;
                selectionLength = marker >= 0 ? "内容".Length : 0;
                return;
            }

            replacement = content;
            caretOffset = replacement.Length;
        }

        private static string PrefixLines(string value, string prefix, bool numbered)
        {
            string normalized = NormalizeLineEndings(value);
            string[] lines = normalized.Split('\n');
            var builder = new StringBuilder(normalized.Length + lines.Length * 6);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) builder.Append('\n');
                string linePrefix = numbered ? (i + 1).ToString(CultureInfo.InvariantCulture) + ". " : prefix;
                builder.Append(linePrefix).Append(lines[i]);
            }
            return builder.ToString();
        }

        private static string EnsureBlockPadding(string value)
        {
            string block = NormalizeLineEndings(value).Trim('\n');
            return "\n\n" + block + "\n\n";
        }

        private static string NormalizeLineEndings(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\r\n", "\n").Replace("\r", "\n");
        }
    }

    internal sealed class MarkdownStyleResult
    {
        public readonly string Text;
        public readonly int SelectionStart;
        public readonly int SelectionLength;

        public MarkdownStyleResult(string text, int selectionStart, int selectionLength)
        {
            Text = text ?? string.Empty;
            SelectionStart = Math.Max(0, selectionStart);
            SelectionLength = Math.Max(0, selectionLength);
        }
    }
}
