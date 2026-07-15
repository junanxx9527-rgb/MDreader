using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MDreader
{
    public static class Markdown
    {
        private class HeadingInfo
        {
            public int Level;
            public string Text;
            public string Id;
        }

        private class FootnoteInfo
        {
            public string Id;
            public string Text;
        }

        public static string ToHtml(string markdown)
        {
            var lines = NormalizeNewlines(markdown).Split('\n');
            var headings = CollectHeadings(lines);
            var footnotes = CollectFootnotes(lines);
            int headingIndex = 0;
            var html = new StringBuilder();
            var paragraph = new List<string>();
            var code = new List<string>();
            var math = new List<string>();
            bool inCode = false;
            string codeLanguage = string.Empty;
            bool inMath = false;
            bool inFrontMatter = false;
            string listType = null;
            bool sectionOpen = false;

            Action ensureSection = delegate
            {
                if (sectionOpen) return;
                html.AppendLine("<div class=\"md-section md-section-intro\">");
                sectionOpen = true;
            };

            Action closeParagraph = delegate
            {
                if (paragraph.Count == 0) return;
                ensureSection();
                html.Append("<p>").Append(Inline(string.Join(" ", paragraph.ToArray())).Replace("\u001FBR\u001F ", "<br>").Replace("\u001FBR\u001F", "<br>")).AppendLine("</p>");
                paragraph.Clear();
            };

            Action closeList = delegate
            {
                if (listType == null) return;
                html.Append("</").Append(listType).AppendLine(">");
                listType = null;
            };

            for (int i = 0; i < lines.Length; i++)
            {
                var raw = lines[i];
                var line = raw.TrimEnd();

                if (i == 0 && line.Trim() == "---" && HasClosingFrontMatter(lines))
                {
                    inFrontMatter = true;
                    code.Clear();
                    continue;
                }

                if (inFrontMatter)
                {
                    if (line.Trim() == "---")
                    {
                        ensureSection();
                        html.Append("<details class=\"front-matter\"><summary>Front Matter</summary><pre><code>")
                            .Append(Escape(string.Join("\n", code.ToArray())))
                            .AppendLine("</code></pre></details>");
                        code.Clear();
                        inFrontMatter = false;
                    }
                    else code.Add(raw);
                    continue;
                }

                if (line.Trim() == "$$")
                {
                    if (inMath)
                    {
                        ensureSection();
                        html.Append("<div class=\"math-block\">\\[").Append(Escape(string.Join("\n", math.ToArray()))).AppendLine("\\]</div>");
                        math.Clear();
                        inMath = false;
                    }
                    else
                    {
                        closeParagraph();
                        closeList();
                        inMath = true;
                    }
                    continue;
                }

                if (inMath)
                {
                    math.Add(raw);
                    continue;
                }
                if (line.TrimStart().StartsWith("```"))
                {
                    if (inCode)
                    {
                        ensureSection();
                        AppendCodeBlock(html, codeLanguage, code);
                        code.Clear();
                        codeLanguage = string.Empty;
                        inCode = false;
                    }
                    else
                    {
                        closeParagraph();
                        closeList();
                        codeLanguage = ParseFenceLanguage(line);
                        inCode = true;
                    }
                    continue;
                }

                if (inCode)
                {
                    code.Add(raw);
                    continue;
                }

                if (IsFootnoteDefinition(line)) continue;

                if (string.IsNullOrWhiteSpace(line))
                {
                    closeParagraph();
                    closeList();
                    continue;
                }

                if (line.Trim().Equals("[TOC]", StringComparison.OrdinalIgnoreCase))
                {
                    closeParagraph();
                    closeList();
                    ensureSection();
                    html.Append(BuildToc(headings));
                    continue;
                }

                if (IsTableStart(lines, i))
                {
                    closeParagraph();
                    closeList();
                    if (TryTable(lines, ref i, html, ensureSection)) continue;
                }

                var heading = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
                if (heading.Success)
                {
                    closeParagraph();
                    closeList();
                    if (sectionOpen) html.AppendLine("</div>");
                    int level = heading.Groups[1].Value.Length;
                    string text = heading.Groups[2].Value.Trim().TrimEnd('#').Trim();
                    string id = headingIndex < headings.Count ? headings[headingIndex].Id : MakeSlug(text, new Dictionary<string, int>());
                    headingIndex++;
                    html.Append("<div class=\"md-section md-section-level-").Append(level).AppendLine("\">");
                    sectionOpen = true;
                    html.Append("<h").Append(level).Append(" id=\"").Append(EscapeAttribute(id)).Append("\">").Append(Inline(text)).Append("</h").Append(level).AppendLine(">");
                    continue;
                }

                var quote = Regex.Match(line, @"^>\s?(.*)$");
                if (quote.Success)
                {
                    closeParagraph();
                    closeList();
                    ensureSection();
                    string quoteText = quote.Groups[1].Value;
                    var alert = Regex.Match(quoteText, @"^\s*\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*(.*)$", RegexOptions.IgnoreCase);
                    if (alert.Success)
                    {
                        string kind = alert.Groups[1].Value.ToLowerInvariant();
                        string body = alert.Groups[2].Value.Trim();
                        html.Append("<div class=\"alert alert-").Append(kind).Append("\"><strong>").Append(AlertLabel(kind)).Append("</strong>");
                        if (body.Length > 0) html.Append("<p>").Append(Inline(body)).Append("</p>");
                        html.AppendLine("</div>");
                    }
                    else html.Append("<blockquote><p>").Append(Inline(quoteText)).AppendLine("</p></blockquote>");
                    continue;
                }

                var unordered = Regex.Match(line, @"^\s*[-*+]\s+(.+)$");
                var ordered = Regex.Match(line, @"^\s*\d+\.\s+(.+)$");
                if (unordered.Success || ordered.Success)
                {
                    closeParagraph();
                    ensureSection();
                    var type = ordered.Success ? "ol" : "ul";
                    if (listType != type)
                    {
                        closeList();
                        listType = type;
                        html.Append("<").Append(type).AppendLine(">");
                    }

                    var item = unordered.Success ? unordered.Groups[1].Value : ordered.Groups[1].Value;
                    var task = Regex.Match(item, @"^\[([ xX])\]\s+(.+)$");
                    html.Append("<li>");
                    if (task.Success)
                    {
                        bool isChecked = string.Equals(task.Groups[1].Value, "x", StringComparison.OrdinalIgnoreCase);
                        html.Append("<input type=\"checkbox\" disabled");
                        if (isChecked) html.Append(" checked");
                        html.Append("> ");
                        item = task.Groups[2].Value;
                    }
                    html.Append(Inline(item)).AppendLine("</li>");
                    continue;
                }

                if (Regex.IsMatch(line.Trim(), @"^(-{3,}|\*{3,})$"))
                {
                    closeParagraph();
                    closeList();
                    ensureSection();
                    html.AppendLine("<hr>");
                    continue;
                }

                string paragraphLine = line.Trim();
                if (raw.EndsWith("  ", StringComparison.Ordinal))
                {
                    paragraphLine += "\u001FBR\u001F";
                }
                else if (paragraphLine.EndsWith("\\", StringComparison.Ordinal))
                {
                    paragraphLine = paragraphLine.Substring(0, paragraphLine.Length - 1).TrimEnd() + "\u001FBR\u001F";
                }
                paragraph.Add(paragraphLine);
            }

            if (inFrontMatter)
            {
                ensureSection();
                html.Append("<pre><code>").Append(Escape("---\n" + string.Join("\n", code.ToArray()))).AppendLine("</code></pre>");
            }
            if (inMath)
            {
                ensureSection();
                html.Append("<div class=\"math-block\">\\[").Append(Escape(string.Join("\n", math.ToArray()))).AppendLine("\\]</div>");
            }
            if (inCode)
            {
                ensureSection();
                AppendCodeBlock(html, codeLanguage, code);
            }
            closeParagraph();
            closeList();
            if (footnotes.Count > 0)
            {
                ensureSection();
                html.Append(BuildFootnotes(footnotes));
            }
            if (sectionOpen) html.AppendLine("</div>");
            return html.ToString();
        }
        private static void AppendCodeBlock(StringBuilder html, string language, List<string> code)
        {
            string source = string.Join("\n", code.ToArray());
            string normalizedLanguage = string.IsNullOrWhiteSpace(language) ? string.Empty : language.Trim().ToLowerInvariant();
            if (normalizedLanguage == "mermaid")
            {
                html.Append("<pre class=\"mermaid\">").Append(Escape(source)).AppendLine("</pre>");
                return;
            }

            string label = DisplayCodeLanguage(normalizedLanguage);
            html.Append("<div class=\"code-block\"");
            if (normalizedLanguage.Length > 0)
            {
                html.Append(" data-language=\"").Append(EscapeAttribute(normalizedLanguage)).Append("\"");
            }
            html.Append("><div class=\"code-block-toolbar\"><span class=\"code-block-title\">代码</span><div class=\"code-block-actions\"><span class=\"code-block-language\">")
                .Append(Escape(label))
                .Append("</span><button type=\"button\" class=\"copy-code\" aria-label=\"复制代码\" title=\"复制代码\"><span class=\"copy-icon\" aria-hidden=\"true\"></span></button></div></div><pre><code");
            if (normalizedLanguage.Length > 0)
            {
                html.Append(" class=\"language-").Append(EscapeAttribute(normalizedLanguage)).Append("\"");
            }
            html.Append(">").Append(HighlightCode(source, normalizedLanguage)).AppendLine("</code></pre></div>");
        }

        private static string DisplayCodeLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language)) return "Code";
            switch (language.Trim().ToLowerInvariant())
            {
                case "py":
                case "python": return "Python";
                case "js":
                case "javascript": return "JavaScript";
                case "ts":
                case "typescript": return "TypeScript";
                case "cs":
                case "csharp": return "C#";
                case "ps":
                case "ps1":
                case "powershell": return "PowerShell";
                case "sh":
                case "shell":
                case "bash": return "Bash";
                case "html": return "HTML";
                case "css": return "CSS";
                case "json": return "JSON";
                case "xml": return "XML";
                case "sql": return "SQL";
                case "md":
                case "markdown": return "Markdown";
                default: return language.ToUpperInvariant();
            }
        }

        private static string HighlightCode(string source, string language)
        {
            if (source == null) return string.Empty;
            string normalized = string.IsNullOrWhiteSpace(language) ? string.Empty : language.Trim().ToLowerInvariant();
            if (IsPythonLanguage(normalized)) return HighlightPython(source);
            if (IsJavaScriptLanguage(normalized)) return HighlightGeneric(source, new HashSet<string>(new[] { "async", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "export", "extends", "finally", "for", "from", "function", "if", "import", "in", "instanceof", "let", "new", "of", "return", "static", "super", "switch", "this", "throw", "try", "typeof", "var", "void", "while", "with", "yield" }), new HashSet<string>(new[] { "false", "null", "true", "undefined" }), "//");
            if (IsCSharpLanguage(normalized)) return HighlightGeneric(source, new HashSet<string>(new[] { "abstract", "as", "async", "await", "base", "bool", "break", "case", "catch", "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "record", "ref", "return", "sealed", "short", "sizeof", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "using", "var", "virtual", "void", "volatile", "while" }), new HashSet<string>(new[] { "false", "null", "true" }), "//");
            if (IsPowerShellLanguage(normalized)) return HighlightGeneric(source, new HashSet<string>(new[] { "begin", "break", "catch", "class", "continue", "data", "do", "dynamicparam", "else", "elseif", "end", "exit", "filter", "finally", "for", "foreach", "from", "function", "if", "in", "param", "process", "return", "switch", "throw", "trap", "try", "until", "using", "var", "while" }), new HashSet<string>(new[] { "$false", "$null", "$true" }), "#");
            return Escape(source);
        }

        private static bool IsPythonLanguage(string language)
        {
            return language == "py" || language == "python";
        }

        private static bool IsJavaScriptLanguage(string language)
        {
            return language == "js" || language == "javascript" || language == "ts" || language == "typescript";
        }

        private static bool IsCSharpLanguage(string language)
        {
            return language == "cs" || language == "csharp";
        }

        private static bool IsPowerShellLanguage(string language)
        {
            return language == "ps" || language == "ps1" || language == "powershell";
        }

        private static string HighlightPython(string source)
        {
            var keywords = new HashSet<string>(new[] { "and", "as", "assert", "async", "await", "break", "class", "continue", "def", "del", "elif", "else", "except", "finally", "for", "from", "global", "if", "import", "in", "is", "lambda", "nonlocal", "not", "or", "pass", "raise", "return", "try", "while", "with", "yield" });
            var constants = new HashSet<string>(new[] { "False", "None", "True" });
            var builtins = new HashSet<string>(new[] { "abs", "all", "any", "bool", "dict", "enumerate", "float", "input", "int", "len", "list", "map", "max", "min", "open", "print", "range", "set", "str", "sum", "tuple", "zip" });
            return HighlightGeneric(source, keywords, constants, "#", builtins);
        }

        private static string HighlightGeneric(string source, HashSet<string> keywords, HashSet<string> constants, string lineComment)
        {
            return HighlightGeneric(source, keywords, constants, lineComment, new HashSet<string>());
        }

        private static string HighlightGeneric(string source, HashSet<string> keywords, HashSet<string> constants, string lineComment, HashSet<string> builtins)
        {
            string[] lines = source.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            var html = new StringBuilder(source.Length + 64);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) html.Append('\n');
                html.Append(HighlightCodeLine(lines[i], keywords, constants, lineComment, builtins));
            }
            return html.ToString();
        }

        private static string HighlightCodeLine(string line, HashSet<string> keywords, HashSet<string> constants, string lineComment, HashSet<string> builtins)
        {
            var html = new StringBuilder(line.Length + 32);
            string previousWord = string.Empty;
            int i = 0;
            while (i < line.Length)
            {
                if (!string.IsNullOrEmpty(lineComment) && lineComment.Length > 0 && MatchesAt(line, i, lineComment))
                {
                    html.Append("<span class=\"hl-comment\">").Append(Escape(line.Substring(i))).Append("</span>");
                    break;
                }

                char ch = line[i];
                if (ch == '\'' || ch == '"' || IsStringPrefixAt(line, i))
                {
                    int start = i;
                    int quoteIndex = (ch == '\'' || ch == '"') ? i : i + StringPrefixLength(line, i);
                    int end = FindStringEnd(line, quoteIndex);
                    html.Append("<span class=\"hl-string\">").Append(Escape(line.Substring(start, end - start))).Append("</span>");
                    i = end;
                    previousWord = string.Empty;
                    continue;
                }

                if (ch == '@' && i == FirstNonWhitespaceIndex(line))
                {
                    int end = i + 1;
                    while (end < line.Length && (IsIdentifierPart(line[end]) || line[end] == '.')) end++;
                    html.Append("<span class=\"hl-decorator\">").Append(Escape(line.Substring(i, end - i))).Append("</span>");
                    i = end;
                    previousWord = string.Empty;
                    continue;
                }

                if (char.IsDigit(ch))
                {
                    int end = i + 1;
                    while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_' || line[end] == '.')) end++;
                    html.Append("<span class=\"hl-number\">").Append(Escape(line.Substring(i, end - i))).Append("</span>");
                    i = end;
                    previousWord = string.Empty;
                    continue;
                }

                if (IsIdentifierStart(ch) || ch == '$')
                {
                    int end = i + 1;
                    while (end < line.Length && (IsIdentifierPart(line[end]) || line[end] == '-')) end++;
                    string word = line.Substring(i, end - i);
                    string css = null;
                    if (string.Equals(previousWord, "def", StringComparison.Ordinal) || string.Equals(previousWord, "function", StringComparison.Ordinal)) css = "hl-function";
                    else if (string.Equals(previousWord, "class", StringComparison.Ordinal)) css = "hl-class";
                    else if (keywords.Contains(word)) css = "hl-keyword";
                    else if (constants.Contains(word)) css = "hl-constant";
                    else if (builtins.Contains(word)) css = "hl-builtin";

                    if (css == null) html.Append(Escape(word));
                    else html.Append("<span class=\"").Append(css).Append("\">").Append(Escape(word)).Append("</span>");
                    previousWord = word;
                    i = end;
                    continue;
                }

                html.Append(Escape(ch.ToString()));
                if (!char.IsWhiteSpace(ch) && ch != '_' && ch != '.') previousWord = string.Empty;
                i++;
            }
            return html.ToString();
        }

        private static bool MatchesAt(string value, int index, string pattern)
        {
            if (index + pattern.Length > value.Length) return false;
            return string.Compare(value, index, pattern, 0, pattern.Length, StringComparison.Ordinal) == 0;
        }

        private static bool IsStringPrefixAt(string value, int index)
        {
            int length = StringPrefixLength(value, index);
            if (length == 0 || index + length >= value.Length) return false;
            char quote = value[index + length];
            return quote == '\'' || quote == '"';
        }

        private static int StringPrefixLength(string value, int index)
        {
            int length = 0;
            while (index + length < value.Length && length < 2)
            {
                char c = char.ToLowerInvariant(value[index + length]);
                if (c == 'r' || c == 'u' || c == 'b' || c == 'f') length++;
                else break;
            }
            return length;
        }

        private static int FindStringEnd(string line, int quoteIndex)
        {
            char quote = line[quoteIndex];
            bool triple = quoteIndex + 2 < line.Length && line[quoteIndex + 1] == quote && line[quoteIndex + 2] == quote;
            int i = quoteIndex + (triple ? 3 : 1);
            while (i < line.Length)
            {
                if (line[i] == '\\') { i += 2; continue; }
                if (triple)
                {
                    if (i + 2 < line.Length && line[i] == quote && line[i + 1] == quote && line[i + 2] == quote) return i + 3;
                    i++;
                    continue;
                }
                if (line[i] == quote) return i + 1;
                i++;
            }
            return line.Length;
        }

        private static int FirstNonWhitespaceIndex(string value)
        {
            for (int i = 0; i < value.Length; i++) if (!char.IsWhiteSpace(value[i])) return i;
            return -1;
        }

        private static bool IsIdentifierStart(char c)
        {
            return char.IsLetter(c) || c == '_';
        }

        private static bool IsIdentifierPart(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_';
        }
        private static bool HasClosingFrontMatter(string[] lines)
        {
            if (lines == null || lines.Length < 2) return false;
            if (!string.Equals(lines[0].Trim(), "---", StringComparison.Ordinal)) return false;
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.Equals(lines[i].Trim(), "---", StringComparison.Ordinal)) return true;
            }
            return false;
        }
        private static string ParseFenceLanguage(string line)
        {
            string trimmed = line.TrimStart();
            if (!trimmed.StartsWith("```", StringComparison.Ordinal)) return string.Empty;
            string rest = trimmed.Substring(3).Trim();
            if (rest.Length == 0) return string.Empty;
            int space = rest.IndexOfAny(new[] { ' ', '\t' });
            return space >= 0 ? rest.Substring(0, space) : rest;
        }
        private static bool IsTableStart(string[] lines, int index)
        {
            if (index + 1 >= lines.Length) return false;
            if (!lines[index].Contains("|")) return false;
            return Regex.IsMatch(lines[index + 1].Trim(), @"^\|?[\s:-]+\|[\s|:-]*$");
        }

        private static bool TryTable(string[] lines, ref int index, StringBuilder html, Action ensureSection)
        {
            if (!IsTableStart(lines, index)) return false;

            var rows = new List<string[]>();
            int cursor = index;
            while (cursor < lines.Length && lines[cursor].Contains("|") && !string.IsNullOrWhiteSpace(lines[cursor]))
            {
                rows.Add(SplitCells(lines[cursor]));
                cursor++;
            }

            if (rows.Count < 2) return false;
            var aligns = ParseAlignments(rows[1], rows[0].Length);
            ensureSection();
            html.Append("<div class=\"table-wrap\"><table><thead><tr>");
            for (int c = 0; c < rows[0].Length; c++)
            {
                html.Append("<th").Append(AlignAttribute(aligns, c)).Append(">").Append(Inline(rows[0][c].Trim())).Append("</th>");
            }
            html.Append("</tr></thead><tbody>");
            for (int r = 2; r < rows.Count; r++)
            {
                html.Append("<tr>");
                for (int c = 0; c < rows[r].Length; c++)
                {
                    html.Append("<td").Append(AlignAttribute(aligns, c)).Append(">").Append(Inline(rows[r][c].Trim())).Append("</td>");
                }
                html.Append("</tr>");
            }
            html.AppendLine("</tbody></table></div>");
            index = cursor - 1;
            return true;
        }

        private static string[] SplitCells(string line)
        {
            string text = (line ?? string.Empty).Trim();
            if (text.StartsWith("|", StringComparison.Ordinal)) text = text.Substring(1);
            if (EndsWithUnescapedPipe(text)) text = text.Substring(0, text.Length - 1);

            var cells = new List<string>();
            var cell = new StringBuilder();
            bool escaped = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '|' && !escaped)
                {
                    cells.Add(UnescapeTableCell(cell.ToString()));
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
            cells.Add(UnescapeTableCell(cell.ToString()));
            return cells.ToArray();
        }

        private static bool EndsWithUnescapedPipe(string value)
        {
            if (string.IsNullOrEmpty(value) || value[value.Length - 1] != '|') return false;
            int slashCount = 0;
            for (int i = value.Length - 2; i >= 0 && value[i] == '\\'; i--) slashCount++;
            return slashCount % 2 == 0;
        }

        private static string UnescapeTableCell(string value)
        {
            return (value ?? string.Empty).Replace("\\|", "|");
        }

        private static string[] ParseAlignments(string[] cells, int count)
        {
            var aligns = new string[Math.Max(count, cells.Length)];
            for (int i = 0; i < cells.Length; i++)
            {
                string cell = cells[i].Trim();
                bool left = cell.StartsWith(":");
                bool right = cell.EndsWith(":");
                if (left && right) aligns[i] = "center";
                else if (right) aligns[i] = "right";
                else if (left) aligns[i] = "left";
            }
            return aligns;
        }

        private static string AlignAttribute(string[] aligns, int index)
        {
            if (aligns == null || index < 0 || index >= aligns.Length || string.IsNullOrEmpty(aligns[index])) return string.Empty;
            return " style=\"text-align:" + aligns[index] + "\"";
        }

        private static bool IsFootnoteDefinition(string line)
        {
            return Regex.IsMatch(line, @"^\[\^([^\]]+)\]:\s+(.+)$");
        }

        private static Dictionary<string, FootnoteInfo> CollectFootnotes(string[] lines)
        {
            var footnotes = new Dictionary<string, FootnoteInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                var m = Regex.Match(lines[i], @"^\[\^([^\]]+)\]:\s+(.+)$");
                if (!m.Success) continue;
                string id = m.Groups[1].Value.Trim();
                footnotes[id] = new FootnoteInfo { Id = id, Text = m.Groups[2].Value.Trim() };
            }
            return footnotes;
        }

        private static string BuildFootnotes(Dictionary<string, FootnoteInfo> footnotes)
        {
            var html = new StringBuilder();
            html.Append("<section class=\"footnotes\"><h2>脚注</h2><ol>");
            foreach (var item in footnotes.Values)
            {
                html.Append("<li id=\"fn-").Append(EscapeAttribute(item.Id)).Append("\">")
                    .Append(Inline(item.Text))
                    .Append(" <a class=\"footnote-back\" href=\"#fnref-").Append(EscapeAttribute(item.Id)).Append("\">↩</a></li>");
            }
            html.Append("</ol></section>");
            return html.ToString();
        }

        private static List<HeadingInfo> CollectHeadings(string[] lines)
        {
            var headings = new List<HeadingInfo>();
            var used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                var m = Regex.Match(lines[i], @"^(#{1,6})\s+(.+)$");
                if (!m.Success) continue;
                string text = m.Groups[2].Value.Trim().TrimEnd('#').Trim();
                headings.Add(new HeadingInfo
                {
                    Level = m.Groups[1].Value.Length,
                    Text = StripInlineMarkdown(text),
                    Id = MakeSlug(text, used)
                });
            }
            return headings;
        }

        private static string BuildToc(List<HeadingInfo> headings)
        {
            if (headings.Count == 0) return "<nav class=\"toc\"><strong>目录</strong><p>暂无标题</p></nav>";
            var html = new StringBuilder();
            html.Append("<nav class=\"toc\"><strong>目录</strong><ul>");
            foreach (var heading in headings)
            {
                html.Append("<li class=\"toc-level-").Append(heading.Level).Append("\"><a href=\"#")
                    .Append(EscapeAttribute(heading.Id)).Append("\">").Append(Inline(heading.Text)).Append("</a></li>");
            }
            html.Append("</ul></nav>");
            return html.ToString();
        }
        private static string AlertLabel(string kind)
        {
            switch (kind)
            {
                case "tip": return "TIP";
                case "important": return "IMPORTANT";
                case "warning": return "WARNING";
                case "caution": return "CAUTION";
                default: return "NOTE";
            }
        }

        private static string MakeSlug(string source, Dictionary<string, int> used)
        {
            string text = StripInlineMarkdown(source).Trim().ToLowerInvariant();
            var slug = new StringBuilder();
            bool dash = false;
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c) || c > 127)
                {
                    slug.Append(c);
                    dash = false;
                }
                else if (!dash && slug.Length > 0)
                {
                    slug.Append('-');
                    dash = true;
                }
            }
            string baseSlug = slug.ToString().Trim('-');
            if (baseSlug.Length == 0) baseSlug = "section";
            int count;
            if (!used.TryGetValue(baseSlug, out count))
            {
                used[baseSlug] = 1;
                return baseSlug;
            }
            used[baseSlug] = count + 1;
            return baseSlug + "-" + (count + 1).ToString();
        }

        private static string StripInlineMarkdown(string source)
        {
            string text = source;
            text = Regex.Replace(text, @"!\[([^\]]*)\]\([^)]+\)", "$1");
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
            text = Regex.Replace(text, @"[`*_~]", string.Empty);
            return text;
        }

        private static string Inline(string source)
        {
            string html = Escape(source);
            html = Regex.Replace(html, @"!\[([^\]]*)\]\(([^)]+)\)", "<img alt=\"$1\" src=\"$2\">");
            html = Regex.Replace(html, @"\[([^\]]+)\]\(([^)]+)\)", "<a href=\"$2\">$1</a>");
            html = Regex.Replace(html, @"\[\^([^\]]+)\]", "<sup id=\"fnref-$1\"><a href=\"#fn-$1\">$1</a></sup>");
            html = Regex.Replace(html, @"\$([^$]+)\$", "<span class=\"math-inline\">\\($1\\)</span>");
            html = Regex.Replace(html, @"==([^=]+)==", "<mark>$1</mark>");
            html = Regex.Replace(html, @"`([^`]+)`", "<code>$1</code>");
            html = Regex.Replace(html, @"\*\*([^*]+)\*\*", "<strong>$1</strong>");
            html = Regex.Replace(html, @"__([^_]+)__", "<strong>$1</strong>");
            html = Regex.Replace(html, @"\*([^*]+)\*", "<em>$1</em>");
            html = Regex.Replace(html, @"_([^_]+)_", "<em>$1</em>");
            html = Regex.Replace(html, @"~~([^~]+)~~", "<del>$1</del>");
            return html;
        }

        private static string Escape(string value)
        {
            if (value == null) return string.Empty;
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;");
        }

        private static string EscapeAttribute(string value)
        {
            return Escape(value).Replace("'", "&#39;");
        }

        private static string NormalizeNewlines(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\r\n", "\n").Replace("\r", "\n");
        }
    }
}