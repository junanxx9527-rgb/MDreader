using System;
using System.Collections.Generic;
using System.IO;
using MDreader;

public static class WikiLinkResolverTest
{
    private static int failures;

    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "MDreader-WikiLinkResolverTest-" + Guid.NewGuid().ToString("N"));
        string chapter = Path.Combine(root, "chapters");
        Directory.CreateDirectory(chapter);
        try
        {
            string index = Path.Combine(root, "Index.md");
            string activation = Path.Combine(root, "01 激活函数 activation function.md");
            string nested = Path.Combine(chapter, "Reference.markdown");
            File.WriteAllText(index, "[[01 激活函数 activation function]]");
            File.WriteAllText(activation, "# Activation");
            File.WriteAllText(nested, "# Reference");
            var files = new List<string> { index, activation, nested };

            RequireSame(activation, WikiLinkResolver.Resolve("01 激活函数 activation function", index, root, files), "extensionless workspace link");
            RequireSame(nested, WikiLinkResolver.Resolve("chapters/Reference", index, root, files), "relative nested link");
            RequireSame(nested, WikiLinkResolver.Resolve("Reference.markdown", index, root, files), "file-name fallback link");
            Require(WikiLinkResolver.Resolve("Missing", index, root, files) == null, "missing link stays unresolved");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        if (failures > 0)
        {
            Console.WriteLine("Wiki-link resolver tests failed: " + failures.ToString());
            return 1;
        }
        Console.WriteLine("Wiki-link resolver tests passed.");
        return 0;
    }

    private static void RequireSame(string expected, string actual, string name)
    {
        Require(string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase), name);
    }

    private static void Require(bool condition, string name)
    {
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }
}
