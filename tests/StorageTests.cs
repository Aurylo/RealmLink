using System;
using System.IO;
using System.Linq;
using Fixture = RealmLink.RecordTests;

namespace RealmLink
{
    // Synthetic local files only. No library scan, registry lookup or live Agent data.
    internal static class StorageTests
    {
        private static int checks;

        private static void Check(bool success, string name)
        {
            if (!success) throw new InvalidOperationException(name);
            checks++;
        }

        private static void Reject<T>(string name, Action operation) where T : Exception
        {
            try { operation(); }
            catch (T) { checks++; return; }
            throw new InvalidOperationException(name + " (unexpected success)");
        }

        private static Product CreateGame(string scratch, string name, string folder)
        {
            string root = Path.Combine(scratch, name);
            string binaries = Path.Combine(root, folder ?? "", "Binaries", "Win64");
            Directory.CreateDirectory(binaries);
            Directory.CreateDirectory(Path.Combine(root, "Data"));
            // These are inert placeholders. CheckFiles only inspects the directory and length.
            File.WriteAllText(Path.Combine(binaries, "client.exe"), "placeholder");
            File.WriteAllText(Path.Combine(root, "Data", "content.dat"), "placeholder");
            byte[] manifest = Fixture.Game(name, name + "_code", folder, root);
            File.WriteAllBytes(Path.Combine(root, ".product.db"), manifest);
            Product product = Records.ReadGames(manifest, root).Single();
            File.WriteAllText(Path.Combine(root, ".build.info"),
                "Active!DEC:1|Version!STRING:0|Product!STRING:0\r\n1|" +
                product.Build + "|" + product.Code + "\r\n");
            return product;
        }

        private static void FileChecks(Product game)
        {
            string folder = Path.Combine(game.Root, game.Folder);
            Check(Library.FindRoot(folder) == game.Root, "edition resolves to shared root");
            string build = Path.Combine(game.Root, ".build.info");
            string valid = File.ReadAllText(build);
            File.WriteAllText(build, "bad header");
            Reject<Problem>("invalid build columns", () => Library.CheckFiles(game));
            File.WriteAllText(build, valid.Replace(game.Build, "8.0.0"));
            Reject<Problem>("build mismatch", () => Library.CheckFiles(game));
            File.WriteAllText(build, valid.Replace("\r\n1|", "\r\n0|"));
            Reject<Problem>("inactive build", () => Library.CheckFiles(game));
            File.WriteAllText(build, valid);

            string client = Path.Combine(folder, "Binaries", "Win64", "client.exe");
            string launcher = Path.Combine(folder, "Launcher.exe");
            File.Move(client, launcher);
            Reject<Problem>("launcher alone", () => Library.CheckFiles(game));
            File.Move(launcher, client);
            string data = Path.Combine(game.Root, "Data", "content.dat");
            File.Delete(data);
            Reject<Problem>("empty data directory", () => Library.CheckFiles(game));
            File.WriteAllText(data, "placeholder");
            Library.CheckFiles(game);
        }

        private static void PostCommitChecks(string scratch, Product[] games, byte[] original, byte[] next)
        {
            string database = Path.Combine(scratch, "pending.db");
            string backups = Path.Combine(scratch, "PendingBackups");
            File.WriteAllBytes(database, original);
            Directory.CreateDirectory(backups);
            FileStream held = null;
            var store = new Store(database, backups, delegate
            {
                string path = Directory.GetFiles(backups, "*.snapshot").SingleOrDefault();
                if (path != null && held == null)
                    held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                return false;
            });
            try
            {
                Check(store.Connect(games) == 2 && store.Warning != null, "blocked promotion reports success with warning");
                Check(File.ReadAllBytes(database).SequenceEqual(next), "committed bytes survive blocked promotion");
            }
            finally { if (held != null) held.Dispose(); }

            var reopened = new Store(database, backups, () => false);
            Snapshot latest = reopened.Latest();
            Check(latest.Restorable && latest.PathName.EndsWith(".snapshot"), "pending checkpoint discovered after restart");
            reopened.Undo(latest);
            Check(File.ReadAllBytes(database).SequenceEqual(original), "pending checkpoint undo");
            Check(reopened.Latest() == null, "unmatched pending checkpoint ignored");

            // Reproduce the exact state immediately after a swap, without racing a thread.
            string previous = Path.Combine(scratch, "pending.tmp.previous");
            File.WriteAllBytes(database, next);
            File.WriteAllBytes(previous, original);
            File.SetAttributes(previous, FileAttributes.ReadOnly);
            try
            {
                reopened.FinishReplacement(original, next, null, previous);
                Check(reopened.Warning != null && reopened.Warning.English.Contains(previous), "failed cleanup warning");
            }
            finally { File.SetAttributes(previous, FileAttributes.Normal); }
            Check(reopened.Connect(games) == 0 && reopened.Warning == null, "warning cleared for next operation");

            byte[] thirdParty = Fixture.Join(original, Fixture.Text(15, "concurrent rename"));
            File.WriteAllBytes(previous, thirdParty);
            File.WriteAllText(database + ".new", "update pending");
            try
            {
                reopened.FinishReplacement(original, next, null, previous);
                throw new InvalidOperationException("concurrent change accepted");
            }
            catch (Problem error)
            {
                Check(error.English.Contains(previous) && error.German.Contains(previous), "conflict identifies displaced file");
            }
            Check(File.ReadAllBytes(previous).SequenceEqual(thirdParty) &&
                  File.ReadAllBytes(database).SequenceEqual(next), "pending update prevents rollback");
            File.Delete(database + ".new");
            Reject<Problem>("concurrent replacement reported",
                () => reopened.FinishReplacement(original, next, null, previous));
            Check(File.ReadAllBytes(database).SequenceEqual(thirdParty), "concurrent replacement recovered");
        }

        private static void Run(string scratch)
        {
            Check(!Paths.IsLocal(@"\\example.invalid\games"), "no network shares");
            Check(!Paths.IsLocal(@"\\?\C:\games"), "no device paths");
            Check(!Paths.IsLocal(Path.Combine(scratch, "NUL.txt")), "no reserved devices");
            Check(!Paths.IsLocal(Path.Combine(scratch, "file:stream")), "no alternate streams");
            Check(!Paths.IsLocal(Path.Combine(scratch, @"..\games")), "no parent traversal");
            var games = new[] { CreateGame(scratch, "north", "_live_"), CreateGame(scratch, "south", null) };
            FileChecks(games[0]);
            string database = Path.Combine(scratch, "product.db");
            string backups = Path.Combine(scratch, "Backups");
            byte[] prefix = Fixture.Join(Fixture.Field(1, Fixture.Game("agent", "agent")),
                                         Fixture.Field(1, Fixture.Game("battle.net", "bna")));
            byte[] tail = Fixture.Text(9, "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
            byte[] original = Fixture.Join(prefix, tail);
            File.WriteAllBytes(database, original);
            var store = new Store(database, backups, () => false);
            var busy = new Store(database, backups, () => true);
            Reject<Pending>("running launcher", () => busy.Connect(games));
            using (File.Open(database, FileMode.Open, FileAccess.Read, FileShare.None))
                Reject<IOException>("exclusive database lock", () => store.Connect(games));
            File.WriteAllText(database + ".new", "updating");
            Reject<Pending>("database replacement pending", () => store.Connect(games));
            File.Delete(database + ".new");

            string manifest = Path.Combine(games[1].Root, ".product.db");
            byte[] saved = File.ReadAllBytes(manifest);
            File.WriteAllBytes(manifest, new byte[] { 10, 128 });
            Reject<Problem>("malformed second manifest", () => store.Connect(games));
            File.WriteAllBytes(manifest, Fixture.Join(saved, Fixture.Text(11, "changed")));
            Reject<Problem>("manifest changed since scan", () => store.Connect(games));
            File.WriteAllBytes(manifest, saved);
            File.WriteAllText(manifest + ".new", "updating");
            Reject<Problem>("manifest replacement pending", () => store.Connect(games));
            File.Delete(manifest + ".new");
            Check(!Directory.Exists(backups) && File.ReadAllBytes(database).SequenceEqual(original),
                  "failed batch writes nothing");

            // Force a checkpoint failure without changing any system permissions.
            File.WriteAllText(backups, "occupied");
            Reject<IOException>("invalid backup directory", () => store.Connect(games));
            Check(File.ReadAllBytes(database).SequenceEqual(original), "checkpoint required");
            File.Delete(backups);

            // Inject another writer after Connect reads the original, before it locks the file.
            byte[] newer = Fixture.Join(original, Fixture.Text(15, "another writer"));
            int calls = 0;
            var concurrent = new Store(database, backups, delegate
            {
                if (++calls == 2) File.WriteAllBytes(database, newer);
                return false;
            });
            Reject<Problem>("concurrent modification", () => concurrent.Connect(games));
            Check(File.ReadAllBytes(database).SequenceEqual(newer), "newer bytes preserved");
            Check(!Directory.EnumerateFiles(scratch, "*.tmp*").Any(), "failed writes cleaned up");
            File.WriteAllBytes(database, original);

            File.SetAttributes(database, FileAttributes.Hidden);
            Check(store.Connect(games) == 2, "two games connected");
            byte[] expected = Fixture.Join(prefix, games[0].Record, games[1].Record, tail);
            Check(File.ReadAllBytes(database).SequenceEqual(expected), "exact batch contents");
            Check((File.GetAttributes(database) & FileAttributes.Hidden) != 0, "hidden attribute retained");
            Snapshot snapshot = store.Latest();
            Check(snapshot.Restorable && File.ReadAllBytes(snapshot.PathName).SequenceEqual(original),
                  "verified original checkpoint");
            Check(store.Connect(games) == 0 && Directory.GetFiles(backups, "*.before").Length == 1,
                  "idempotent batch with one checkpoint");
            Reject<Pending>("undo with running launcher", () => busy.Undo(snapshot));
            store.Undo(snapshot);
            Check(File.ReadAllBytes(database).SequenceEqual(original), "undo byte equality");
            Reject<Problem>("repeated undo", () => store.Undo(snapshot));

            store.Connect(games);
            Snapshot latest = store.Latest();
            Reject<Problem>("stale checkpoint", () => store.Undo(snapshot));
            File.AppendAllText(database, "update");
            byte[] updated = File.ReadAllBytes(database);
            Check(!store.Latest().Restorable, "launcher change disables undo");
            Reject<Problem>("conflicting undo", () => store.Undo(latest));
            Check(File.ReadAllBytes(database).SequenceEqual(updated), "launcher update preserved");
            File.AppendAllText(latest.PathName, "damaged");
            Reject<Problem>("damaged checkpoint", () => store.Latest());
            PostCommitChecks(scratch, games, original, expected);
        }

        internal static int Main()
        {
            if (RecordTests.Main() != 0) return 1;
            try
            {
                string parent = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
                Paths.RequireLocal(parent);
                string scratch = Path.GetFullPath(Path.Combine(parent, "test-" + Guid.NewGuid().ToString("N")));
                if (!scratch.StartsWith(parent, StringComparison.OrdinalIgnoreCase) || Directory.Exists(scratch))
                    throw new IOException("Invalid test directory.");
                Directory.CreateDirectory(scratch);
                try { Run(scratch); }
                finally
                {
                    Paths.RequireLocal(scratch);
                    Directory.Delete(scratch, true);
                }
                Console.WriteLine("Passed {0} storage checks.", checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}
