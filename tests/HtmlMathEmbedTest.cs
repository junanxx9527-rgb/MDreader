using System;
using MDreader;

public static class HtmlMathEmbedTest
{
    private static int failures;

    public static int Main()
    {
        string markdown =
            "<div class=\"card\" style=\"color: red\" onclick=\"steal()\">\n" +
            "<u>Raw HTML</u><script>alert('blocked')</script>\n" +
            "</div>\n\n" +
            "Inline <span style=\"font-weight: bold\">HTML **stays literal**</span> and $\\ce{H2O}$.\n\n" +
            "<iframe src=\"https://example.com/embed\" onload=\"steal()\"></iframe>\n\n" +
            "<iframe src=\"obsidian://new?name=unsafe\"></iframe>\n\n" +
            "<math><mfrac><mn>1</mn><mn>2</mn></mfrac></math>\n\n" +
            "$$ \\begin{aligned} a &= b \\\\ c &= d \\end{aligned} $$\n\n" +
            "![](https://www.youtube.com/watch?v=dQw4w9WgXcQ)\n\n" +
            "![](https://cdn.example.com/audio/demo.mp3)\n\n" +
            "[unsafe](javascript:evil)\n";

        string html = Markdown.ToHtml(markdown);
        RequireContains(html, "<div class=\"html-block\"><div class=\"card\" style=\"color:red\">", "sanitized block HTML renders");
        RequireContains(html, "<u>Raw HTML</u>", "underline tag renders");
        RequireNotContains(html, "<script", "script element removed");
        RequireNotContains(html, "onclick=", "event handler removed");
        RequireContains(html, "<span style=\"font-weight:bold\">HTML **stays literal**</span>", "Markdown stays literal inside inline HTML");
        RequireContains(html, "<span class=\"math-inline\">\\(\\ce{H2O}\\)</span>", "advanced inline TeX preserved");
        RequireContains(html, "<iframe src=\"https://example.com/embed\"", "iframe renders");
        RequireContains(html, "sandbox=\"allow-scripts allow-forms allow-popups allow-popups-to-escape-sandbox allow-presentation\"", "iframe sandbox forced");
        RequireNotContains(html, "src=\"obsidian:", "active app protocol blocked in iframe source");
        RequireContains(html, "<math><mfrac><mn>1</mn><mn>2</mn></mfrac></math>", "MathML preserved");
        RequireContains(html, "<div class=\"math-block\">\\[\\begin{aligned} a &amp;= b \\\\ c &amp;= d \\end{aligned}\\]</div>", "single-line display math");
        RequireContains(html, "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ", "YouTube external embed");
        RequireContains(html, "<audio src=\"https://cdn.example.com/audio/demo.mp3\" controls>", "external audio embed");
        RequireNotContains(html, "href=\"javascript:", "unsafe link protocol removed");

        if (failures > 0)
        {
            Console.WriteLine("HTML/math/embed tests failed: " + failures.ToString());
            return 1;
        }
        Console.WriteLine("HTML/math/embed tests passed.");
        return 0;
    }

    private static void RequireContains(string html, string expected, string name)
    {
        if (html.IndexOf(expected, StringComparison.Ordinal) >= 0) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static void RequireNotContains(string html, string unexpected, string name)
    {
        if (html.IndexOf(unexpected, StringComparison.OrdinalIgnoreCase) < 0) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }
}
