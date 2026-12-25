using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace RealmLink
{
    internal sealed class Snapshot
    {
        internal readonly string PathName, Summary;
        internal readonly DateTime Date;
        internal readonly bool Restorable;
        internal Snapshot(string file, string summary, bool canRestore)
        {
            PathName = file;
            Summary = summary;
            Restorable = canRestore;
            Date = File.GetCreationTime(file);
        }
    }

    // One replacement per batch. A snapshot can only be used while the installed
    // database still matches the post-repair hash, including other games.
    internal sealed class Store
    {
        private readonly string file, backups;
        private readonly Func<bool> busy;
        internal Problem Warning { get; private set; }

        internal Store(string file, string backups, Func<bool> busy)
        {
            this.file = file;
            this.backups = backups;
            this.busy = busy;
        }

        private static string Digest(byte[] bytes)
        {
            using (var provider = SHA256.Create())
                return BitConverter.ToString(provider.ComputeHash(bytes)).Replace("-", "");
        }

        private static void SaveNew(string destination, byte[] bytes)
        {
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            if (!Paths.Load(destination).SequenceEqual(bytes)) throw new IOException();
        }

        private static string[] ReadNote(string candidate)
        {
            string path = Path.ChangeExtension(candidate, "txt");
            Paths.RequireLocal(path);
            if (new FileInfo(path).Length > 65536) throw Changed();
            return File.ReadAllLines(path, Encoding.UTF8);
        }

        internal Snapshot Latest()
        {
            if (!Paths.IsRegularDirectory(backups)) return null;
            var candidates = Directory.GetFiles(backups, "*.before")
                .Concat(Directory.GetFiles(backups, "*.snapshot"))
                .OrderByDescending(name => name, StringComparer.Ordinal);
            string current = null;
            foreach (string candidate in candidates)
            {
                if (current == null) current = Digest(Paths.Load(file));
                string[] note = ReadNote(candidate);
                bool matches = note.Length == 3 && note[1] == current;
                if (Path.GetExtension(candidate) == ".snapshot")
                {
                    // A snapshot can outlive an aborted write or a blocked final rename.
                    if (!matches) continue;
                    string token = Path.GetFileNameWithoutExtension(candidate).Split('-').Last();
                    string previous = Path.Combine(Path.GetDirectoryName(file), "RealmLink-" + token + ".tmp.previous");
                    if (File.Exists(previous) && Digest(Paths.Load(previous)) != note[0])
                        throw Conflict(previous);
                }
                if (note.Length != 3 || note[0] != Digest(Paths.Load(candidate))) throw Changed();
                return new Snapshot(candidate, note[2], matches);
            }
            return null;
        }

        internal void Undo(Snapshot requested)
        {
            Warning = null;
            if (busy()) throw new Pending();
            byte[] current = Paths.Load(file);
            Snapshot last = Latest();
            if (last == null || !last.Restorable || requested.PathName != last.PathName) throw Changed();
            byte[] original = Paths.Load(last.PathName);
            string[] note = ReadNote(last.PathName);
            if (note.Length != 3 || note[0] != Digest(original) || note[1] != Digest(current)) throw Changed();
            Replace(current, original, null);
        }

        internal int Connect(Product[] selection)
        {
            Warning = null;
            if (busy()) throw new Pending();
            byte[] original = Paths.Load(file);
            byte[] changed = original;
            var inserted = new List<Product>();
            foreach (Product expected in selection)
            {
                string manifest = Path.Combine(expected.Root, ".product.db");
                Product product = Records.ReadGames(Paths.Load(manifest), expected.Root)
                    .SingleOrDefault(p => p.Id == expected.Id && p.Record.SequenceEqual(expected.Record));
                if (product == null || File.Exists(manifest + ".new")) throw Changed();
                Library.CheckFiles(product);
                byte[] result = Records.Merge(changed, product);
                if (result == null) continue;
                inserted.Add(product);
                changed = result;
            }
            if (inserted.Count == 0) return 0;
            if (changed.Length != original.Length + inserted.Sum(p => p.Record.Length) ||
                inserted.Any(p => Records.Merge(changed, p) != null)) throw Changed();
            Replace(original, changed, String.Join(", ", inserted.Select(p => p.Code)));
            return inserted.Count;
        }

        private static Problem Changed()
        {
            return new Problem("Die Daten haben sich geändert. Prüfe die Spiele erneut.",
                               "The records have changed. Scan your games again.");
        }

        private static Problem Conflict(string displaced)
        {
            return new Problem("Die Datenbank wurde gleichzeitig geändert. Prüfe die vorherige Datei unter " + displaced,
                               "The database changed concurrently. Check the previous file at " + displaced);
        }

        private static bool TryFileAction(Action action)
        {
            try { action(); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal void FinishReplacement(byte[] expected, byte[] next, string prefix, string displaced)
        {
            bool restored = false;
            bool verified = TryFileAction(delegate
            {
                if (!Paths.Load(displaced).SequenceEqual(expected))
                {
                    if (busy() || File.Exists(file + ".new") || !Paths.Load(file).SequenceEqual(next))
                        throw Conflict(displaced);
                    File.Replace(displaced, file, displaced + ".conflict");
                    restored = true;
                }
                else if (!Paths.Load(file).SequenceEqual(next)) throw Conflict(displaced);
            });
            if (!verified) throw Conflict(displaced);
            if (restored) throw Changed();

            // Both sides of the swap are verified. Finalizing the checkpoint and
            // removing the old copy are best-effort maintenance after commit.
            if (prefix != null && !TryFileAction(() => File.Move(prefix + ".snapshot", prefix + ".before")))
                Warning = new Problem("Die Sicherung liegt noch unter " + prefix + ".snapshot",
                                      "The backup is still stored at " + prefix + ".snapshot");
            if (!TryFileAction(() => File.Delete(displaced)))
                Warning = new Problem("Die vorherige Datei liegt noch unter " + displaced,
                                      "The previous file is still stored at " + displaced);
        }

        private void Replace(byte[] expected, byte[] next, string summary)
        {
            if (busy() || File.Exists(file + ".new")) throw new Pending();
            Paths.RequireLocal(file);
            string token = Guid.NewGuid().ToString("N");
            string staged = Path.Combine(Path.GetDirectoryName(file), "RealmLink-" + token + ".tmp");
            string displaced = staged + ".previous";
            string prefix = null;
            try
            {
                SaveNew(staged, next);
                File.SetAttributes(staged, File.GetAttributes(file));
                using (var guard = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (!Paths.Read(guard).SequenceEqual(expected)) throw Changed();
                    if (summary != null)
                    {
                        Paths.EnsureLocalDirectory(backups);
                        string name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + "-" + token;
                        prefix = Path.Combine(backups, name);
                        SaveNew(prefix + ".txt", Encoding.UTF8.GetBytes(Digest(expected) + "\n" + Digest(next) + "\n" + summary));
                        SaveNew(prefix + ".snapshot", expected);
                    }
                    if (busy() || File.Exists(file + ".new")) throw new Pending();
                    if (!Paths.Load(file).SequenceEqual(expected)) throw Changed();
                    File.Replace(staged, file, displaced);
                }
                FinishReplacement(expected, next, prefix, displaced);
            }
            finally
            {
                if (File.Exists(staged)) File.Delete(staged);
            }
        }
    }
}
