using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MDreader
{
    internal sealed class SavedFileBackupEntry
    {
        public string FilePath;
        public string SourcePath;
        public DateTime CreatedAtLocal;
        public long Length;

        public override string ToString()
        {
            return CreatedAtLocal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture) + "  " + FormatBytes(Length);
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            return (kb / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        }
    }

    internal sealed class SavedFileBackupStore
    {
        private const int DefaultMaxBackupsPerFile = 20;
        private static readonly TimeSpan DefaultAutoSaveInterval = TimeSpan.FromMinutes(2);
        private readonly Dictionary<string, DateTime> lastBackupTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> lastBackupFingerprints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly string rootDirectory;
        private readonly int maxBackupsPerFile;
        private readonly TimeSpan autoSaveBackupInterval;

        public SavedFileBackupStore(string stateDirectory)
            : this(stateDirectory, DefaultMaxBackupsPerFile, DefaultAutoSaveInterval)
        {
        }

        public SavedFileBackupStore(string stateDirectory, int maxBackupsPerFile, TimeSpan autoSaveBackupInterval)
        {
            if (string.IsNullOrWhiteSpace(stateDirectory)) throw new ArgumentException("State directory is required.", "stateDirectory");
            rootDirectory = Path.Combine(stateDirectory, "backups");
            this.maxBackupsPerFile = Math.Max(1, maxBackupsPerFile);
            this.autoSaveBackupInterval = autoSaveBackupInterval < TimeSpan.Zero ? TimeSpan.Zero : autoSaveBackupInterval;
        }

        public bool BackupBeforeOverwrite(string filePath, string nextText, bool force)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;

            string fullPath;
            try { fullPath = Path.GetFullPath(filePath); }
            catch { return false; }

            string previousText;
            try { previousText = ReadTextFile(fullPath); }
            catch { return false; }

            if (string.Equals(previousText, nextText ?? string.Empty, StringComparison.Ordinal)) return false;

            string fingerprint = ComputeTextFingerprint(previousText);
            DateTime now = DateTime.UtcNow;
            string lastFingerprint;
            if (lastBackupFingerprints.TryGetValue(fullPath, out lastFingerprint) &&
                string.Equals(lastFingerprint, fingerprint, StringComparison.Ordinal))
            {
                return false;
            }

            DateTime lastTime;
            if (!force &&
                lastBackupTimes.TryGetValue(fullPath, out lastTime) &&
                now - lastTime < autoSaveBackupInterval)
            {
                return false;
            }

            try
            {
                string directory = GetBackupDirectory(fullPath);
                Directory.CreateDirectory(directory);
                WriteSourceMarker(directory, fullPath);
                string target = CreateBackupFilePath(directory, Path.GetFileName(fullPath), null);
                File.WriteAllText(target, previousText, new UTF8Encoding(false));
                lastBackupFingerprints[fullPath] = fingerprint;
                lastBackupTimes[fullPath] = now;
                PruneBackups(directory);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool SaveSnapshot(string filePath, string text)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;

            string fullPath;
            try { fullPath = Path.GetFullPath(filePath); }
            catch { return false; }

            try
            {
                string directory = GetBackupDirectory(fullPath);
                Directory.CreateDirectory(directory);
                WriteSourceMarker(directory, fullPath);
                string snapshotText = text ?? string.Empty;

                string target = CreateBackupFilePath(directory, Path.GetFileName(fullPath), "before-restore");

                File.WriteAllText(target, snapshotText, new UTF8Encoding(false));

                lastBackupFingerprints[fullPath] = ComputeTextFingerprint(snapshotText);

                lastBackupTimes[fullPath] = DateTime.UtcNow;

                PruneBackups(directory);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public IList<SavedFileBackupEntry> ListBackupsForFile(string filePath)
        {
            var result = new List<SavedFileBackupEntry>();
            if (string.IsNullOrWhiteSpace(filePath)) return result;

            string fullPath;
            try { fullPath = Path.GetFullPath(filePath); }
            catch { return result; }

            string directory = GetBackupDirectory(fullPath);
            if (!Directory.Exists(directory)) return result;

            string[] files;
            try { files = Directory.GetFiles(directory); }
            catch { return result; }

            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (string.Equals(name, "source.txt", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var info = new FileInfo(files[i]);
                    if (!info.Exists) continue;
                    result.Add(new SavedFileBackupEntry
                    {
                        FilePath = info.FullName,
                        SourcePath = fullPath,
                        CreatedAtLocal = info.LastWriteTime,
                        Length = info.Length
                    });
                }
                catch
                {
                }
            }

            result.Sort(delegate(SavedFileBackupEntry left, SavedFileBackupEntry right)
            {
                int time = DateTime.Compare(right.CreatedAtLocal, left.CreatedAtLocal);
                if (time != 0) return time;
                return string.Compare(Path.GetFileName(right.FilePath), Path.GetFileName(left.FilePath), StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public string ReadBackupText(SavedFileBackupEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.FilePath)) throw new ArgumentException("Backup entry is required.", "entry");
            return ReadTextFile(entry.FilePath);
        }

        public bool DeleteBackup(SavedFileBackupEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.FilePath)) return false;
            try
            {
                string fullPath = Path.GetFullPath(entry.FilePath);
                if (!IsPathInsideBackupRoot(fullPath)) return false;
                if (string.Equals(Path.GetFileName(fullPath), "source.txt", StringComparison.OrdinalIgnoreCase)) return false;
                if (!File.Exists(fullPath)) return false;
                File.Delete(fullPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public string GetBackupDirectoryForFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return rootDirectory;
            try { return GetBackupDirectory(Path.GetFullPath(filePath)); }
            catch { return rootDirectory; }
        }

        public string GetBackupRootDirectory()
        {
            return rootDirectory;
        }

        private string GetBackupDirectory(string fullPath)
        {
            return Path.Combine(rootDirectory, ComputePathHash(fullPath));
        }

        private bool IsPathInsideBackupRoot(string fullPath)
        {
            string root = Path.GetFullPath(rootDirectory);
            if (!root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                !root.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                root += Path.DirectorySeparatorChar;
            }
            return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private static string CreateBackupFilePath(string directory, string sourceFileName, string tag)
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string safeName = MakeSafeFileName(sourceFileName);
            string name = string.IsNullOrWhiteSpace(tag) ? timestamp + "-" + safeName : timestamp + "-" + tag + "-" + safeName;
            if (string.IsNullOrWhiteSpace(Path.GetExtension(name))) name += ".md";
            return Path.Combine(directory, name);
        }

        private static void WriteSourceMarker(string directory, string fullPath)
        {
            string marker = Path.Combine(directory, "source.txt");
            if (File.Exists(marker)) return;
            File.WriteAllText(marker, fullPath, new UTF8Encoding(false));
        }

        private void PruneBackups(string directory)
        {
            string[] files = Directory.GetFiles(directory);
            var backups = new List<FileInfo>();
            for (int i = 0; i < files.Length; i++)
            {
                if (string.Equals(Path.GetFileName(files[i]), "source.txt", StringComparison.OrdinalIgnoreCase)) continue;
                backups.Add(new FileInfo(files[i]));
            }

            backups.Sort(delegate(FileInfo left, FileInfo right)
            {
                int time = DateTime.Compare(right.LastWriteTimeUtc, left.LastWriteTimeUtc);
                if (time != 0) return time;
                return string.Compare(right.Name, left.Name, StringComparison.OrdinalIgnoreCase);
            });

            for (int i = maxBackupsPerFile; i < backups.Count; i++)
            {
                try { backups[i].Delete(); }
                catch { }
            }
        }

        private static string ReadTextFile(string path)
        {
            try
            {
                using (var reader = new StreamReader(path, DetectEncoding(path), true))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (DecoderFallbackException)
            {
                return File.ReadAllText(path, Encoding.Default);
            }
        }

        private static Encoding DetectEncoding(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return new UTF8Encoding(true, true);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode;
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode;
            return new UTF8Encoding(false, true);
        }

        private static string ComputeTextFingerprint(string text)
        {
            return text.Length.ToString(CultureInfo.InvariantCulture) + ":" + ComputeHash(Encoding.UTF8.GetBytes(text));
        }

        private static string ComputePathHash(string text)
        {
            return ComputeHash(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
        }

        private static string ComputeHash(byte[] bytes)
        {
            using (var sha = new SHA1Managed())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        private static string MakeSafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "document.md";
            char[] invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                bool blocked = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (ch == invalid[j])
                    {
                        blocked = true;
                        break;
                    }
                }
                builder.Append(blocked ? '_' : ch);
            }
            return builder.ToString();
        }
    }
}