using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace MDreader.Tests
{
    internal static class SavedFileBackupStoreTest
    {
        private static int failures;

        private static void Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "MDreader-backup-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string stateDir = Path.Combine(root, "state");
                string docsDir = Path.Combine(root, "docs");
                Directory.CreateDirectory(docsDir);
                string document = Path.Combine(docsDir, "note.md");
                Write(document, "# Version 1\r\n");

                var store = new SavedFileBackupStore(stateDir, 2, TimeSpan.FromHours(1));

                Expect(store.BackupBeforeOverwrite(document, "# Version 2\r\n", false), "first auto-save backup should be created");
                Pause();
                Write(document, "# Version 2\r\n");
                Expect(!store.BackupBeforeOverwrite(document, "# Version 3\r\n", false), "auto-save backup should be throttled");
                Expect(store.BackupBeforeOverwrite(document, "# Version 3\r\n", true), "manual save should force a backup");
                Pause();
                Write(document, "# Version 3\r\n");
                Expect(store.BackupBeforeOverwrite(document, "# Version 4\r\n", true), "forced backup should capture the next saved state");
                Pause();
                Write(document, "# Version 4\r\n");

                string backupRoot = store.GetBackupRootDirectory();
                string[] backups = Directory.GetFiles(backupRoot, "*.md", SearchOption.AllDirectories);
                Expect(backups.Length == 2, "backup pruning should keep the newest two versions, actual " + backups.Length);

                IList<SavedFileBackupEntry> entries = store.ListBackupsForFile(document);
                Expect(entries.Count == 2, "backup listing should return the newest two versions, actual " + entries.Count);
                if (entries.Count > 0)
                {
                    string newest = store.ReadBackupText(entries[0]);
                    Expect(string.Equals(newest, "# Version 3\r\n", StringComparison.Ordinal), "newest listed backup should contain Version 3");
                    Expect(entries[0].Length > 0, "backup entry should expose file length");
                }

                Expect(store.SaveSnapshot(document, "# Unsaved before restore\r\n"), "restore should be able to save the current editor text as a snapshot");
                Pause();
                entries = store.ListBackupsForFile(document);
                Expect(entries.Count == 2, "snapshot backup should still respect pruning, actual " + entries.Count);
                if (entries.Count > 0)
                {
                    string snapshot = store.ReadBackupText(entries[0]);
                    Expect(string.Equals(snapshot, "# Unsaved before restore\r\n", StringComparison.Ordinal), "snapshot should be the newest recoverable version");
                }

                Write(document, "# Unsaved before restore\r\n");
                Expect(!store.BackupBeforeOverwrite(document, "# Restored\r\n", false), "snapshot should prevent an immediate duplicate auto-save backup");

                entries = store.ListBackupsForFile(document);
                if (entries.Count > 0)
                {
                    int beforeDelete = entries.Count;
                    string deletedPath = entries[0].FilePath;
                    Expect(store.DeleteBackup(entries[0]), "delete backup should remove a selected backup file");
                    Expect(!File.Exists(deletedPath), "deleted backup file should be gone from disk");
                    Expect(store.ListBackupsForFile(document).Count == beforeDelete - 1, "backup list should shrink after deletion");
                }

                var outsideEntry = new SavedFileBackupEntry { FilePath = document, SourcePath = document };
                Expect(!store.DeleteBackup(outsideEntry), "delete backup should reject paths outside backup root");
                Expect(File.Exists(document), "outside document should not be deleted by backup cleanup");
                string backupDirectory = store.GetBackupDirectoryForFile(document);
                Expect(Directory.Exists(backupDirectory), "backup directory lookup should point to an existing directory");

                string[] sourceMarkers = Directory.GetFiles(backupRoot, "source.txt", SearchOption.AllDirectories);
                Expect(sourceMarkers.Length == 1, "source marker should be written once");
                if (sourceMarkers.Length == 1)
                {
                    string marker = File.ReadAllText(sourceMarkers[0], Encoding.UTF8);
                    Expect(string.Equals(marker, document, StringComparison.OrdinalIgnoreCase), "source marker should contain the original document path");
                }
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                catch { }
            }

            if (failures > 0) Environment.Exit(1);
        }

        private static void Write(string path, string text)
        {
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private static void Pause()
        {
            Thread.Sleep(20);
        }

        private static void Expect(bool condition, string message)
        {
            if (condition) return;
            failures++;
            Console.Error.WriteLine("FAIL: " + message);
        }
    }
}