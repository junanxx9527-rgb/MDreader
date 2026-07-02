using System;
using MDreader;

public static class MarkdownSmokeTest
{
    public static int Main()
    {
        string markdown = "# Title\n\n[TOC]\n\nfirst line  \nsecond line\n\n- [x] task\n\n| A | B |\n| :-- | --: |\n| left | right |\n\n```mermaid\ngraph TD\nA-->B\n```\n\nInline $a+b$ math.\n";
        string html = Markdown.ToHtml(markdown);

        Require(html.Contains("<h1 id=\"title\">Title</h1>"), "heading");
        Require(html.Contains("<nav class=\"toc\">"), "toc");
        Require(html.Contains("first line<br>second line"), "hard break");
        Require(html.Contains("<input type=\"checkbox\" disabled checked>"), "task list");
        Require(html.Contains("<table>"), "table");
        Require(html.Contains("style=\"text-align:left\""), "left alignment");
        Require(html.Contains("style=\"text-align:right\""), "right alignment");
        Require(html.Contains("<pre class=\"mermaid\">"), "mermaid");
        Require(html.Contains("class=\"math-inline\""), "inline math");

        Console.WriteLine("Markdown smoke tests passed.");
        return 0;
    }

    private static void Require(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Markdown smoke test failed: " + name);
    }
}