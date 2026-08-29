using System;
using System.Collections.Generic;
using System.IO;

namespace MDreader
{
    public static class WikiLinkResolver
    {
        private static readonly string[] DocumentExtensions = { ".md", ".markdown", ".mdown", ".mkd", ".txt" };

        public static string Resolve(string target, string sourceFile, string workspace, IList<string> workspaceFiles)
        {
            if (string.IsNullOrWhiteSpace(target)) return null;
            string normalized = target.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            while (normalized.StartsWith("." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) normalized = normalized.Substring(2);
            normalized = normalized.TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool hasDocumentExtension = IsDocumentPath(normalized);
            var names = new List<string> { normalized };
            if (!hasDocumentExtension)
            {
                for (int i = 0; i < DocumentExtensions.Length; i++) names.Add(normalized + DocumentExtensions[i]);
            }

            string sourceDirectory = string.IsNullOrWhiteSpace(sourceFile) ? null : Path.GetDirectoryName(sourceFile);
            string[] roots = { sourceDirectory, workspace };
            for (int r = 0; r < roots.Length; r++)
            {
                string root = roots[r];
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                for (int n = 0; n < names.Count; n++)
                {
                    string candidate;
                    try { candidate = Path.GetFullPath(Path.Combine(root, names[n])); }
                    catch { continue; }
                    if (File.Exists(candidate) && IsDocumentPath(candidate)) return candidate;
                }
            }

            string targetWithoutExtension = hasDocumentExtension ? Path.ChangeExtension(normalized, null) : normalized;
            string normalizedRelativeTarget = NormalizeRelative(targetWithoutExtension);
            string leafTarget = Path.GetFileName(targetWithoutExtension);
            string leafMatch = null;
            if (workspaceFiles == null) return null;
            for (int i = 0; i < workspaceFiles.Count; i++)
            {
                string file = workspaceFiles[i];
                if (string.IsNullOrWhiteSpace(file) || !IsDocumentPath(file)) continue;
                string relative = MakeRelativePath(workspace, file);
                string relativeWithoutExtension = NormalizeRelative(Path.ChangeExtension(relative, null));
                if (string.Equals(relativeWithoutExtension, normalizedRelativeTarget, StringComparison.CurrentCultureIgnoreCase)) return file;
                if (leafMatch == null && string.Equals(Path.GetFileNameWithoutExtension(file), leafTarget, StringComparison.CurrentCultureIgnoreCase)) leafMatch = file;
            }
            return leafMatch;
        }

        private static bool IsDocumentPath(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            for (int i = 0; i < DocumentExtensions.Length; i++)
            {
                if (extension == DocumentExtensions[i]) return true;
            }
            return false;
        }

        private static string MakeRelativePath(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(path)) return Path.GetFileName(path);
            string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)) return path.Substring(normalizedRoot.Length);
            return Path.GetFileName(path);
        }

        private static string NormalizeRelative(string value)
        {
            return (value ?? string.Empty).Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/').Trim('/');
        }
    }
}
