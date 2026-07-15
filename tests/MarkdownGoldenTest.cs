using System;
using System.IO;
using MDreader;

public static class MarkdownGoldenTest
{
    private static int failures;

    public static int Main()
    {
        string root = Directory.GetCurrentDirectory();
        string fixturePath = Path.Combine(root, "tests", "fixtures", "markdown-golden.md");
        string markdown = File.ReadAllText(fixturePath);
        string html = Markdown.ToHtml(markdown);

        RequireContains(html, "<details class=\"front-matter\">", "front matter block");
        RequireContains(html, "<h1 id=\"alpha-beta\">Alpha <strong>Beta</strong></h1>", "first heading with inline markup");
        RequireContains(html, "<h2 id=\"alpha-beta-2\">Alpha <strong>Beta</strong></h2>", "duplicate heading slug");
        RequireContains(html, "<nav class=\"toc\">", "toc block");
        RequireContains(html, "href=\"#alpha-beta-2\"", "toc duplicate heading link");
        RequireContains(html, "<div class=\"alert alert-warning\"><strong>WARNING</strong><p>Mind the gap</p></div>", "warning alert");
        RequireContains(html, "<a href=\"https://example.com/a?x=1&amp;y=2\">site</a>", "escaped link href");
        RequireContains(html, "<img alt=\"Alt\" src=\"images/pic.png\">", "image inline");
        RequireContains(html, "<mark>mark</mark>", "highlight inline");
        RequireContains(html, "<code>code</code>", "inline code");
        RequireContains(html, "<del>gone</del>", "strikethrough inline");
        RequireContains(html, "<span class=\"math-inline\">\\(a_b\\)</span>", "inline math");
        RequireContains(html, "<td style=\"text-align:left\">A|B</td>", "escaped table pipe");
        RequireContains(html, "<td style=\"text-align:right\"><strong>12</strong></td>", "right aligned table cell");
        RequireContains(html, "<td style=\"text-align:center\">centered</td>", "center aligned table cell");
        RequireContains(html, "<input type=\"checkbox\" disabled>", "unchecked task");
        RequireContains(html, "<input type=\"checkbox\" disabled checked>", "checked task");
        RequireContains(html, "<sup id=\"fnref-note\"><a href=\"#fn-note\">note</a></sup>", "footnote reference");
        RequireContains(html, "<li id=\"fn-note\">Footnote <strong>text</strong>", "footnote body");
        RequireContains(html, "<div class=\"math-block\">\\[E = mc^2\\]</div>", "math block");
        RequireContains(html, "<pre class=\"mermaid\">graph TD", "mermaid block");
        RequireContains(html, "<div class=\"code-block\"", "regular code block");

        if (failures > 0)
        {
            Console.WriteLine("Markdown golden tests failed: " + failures.ToString());
            return 1;
        }
        Console.WriteLine("Markdown golden tests passed.");
        return 0;
    }

    private static void RequireContains(string html, string expected, string name)
    {
        if (html.IndexOf(expected, StringComparison.Ordinal) >= 0) return;
        failures++;
        Console.WriteLine("FAIL " + name + " expectedLen=" + expected.Length.ToString() + " actualLen=" + html.Length.ToString());
    }
}