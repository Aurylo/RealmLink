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
            string uninstall = Path.Combine(folder, "unins000.exe");
            File.Move(launcher, uninstall);
            Reject<UnknownLayout>("uninstaller alone", () => Library.CheckFiles(game));
            File.Move(uninstall, launcher);
            File.Move(launcher, client);
            string data = Path.Combine(game.Root, "Data", "content.dat");
            File.Delete(data);
            Reject<Problem>("empty data directory", () => Library.CheckFiles(game));
            string sub = Directory.CreateDirectory(Path.Combine(game.Root, "Data", "empty")).FullName;
            File.WriteAllBytes(Path.Combine(sub, "empty.dat"), new byte[0]);
            Reject<UnknownLayout>("empty nested payload", () => Library.CheckFiles(game));
            File.WriteAllText(data, "placeholder");
            Library.CheckFiles(game);
        }

        // A tiny versioned test assembly gives FileVersionInfo genuine Windows metadata.
        // Neither the fixture nor a game executable is launched.
        private static void WriteVersionedFixture(string path, string version)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var compiler = new Microsoft.CSharp.CSharpCodeProvider())
            {
                var options = new System.CodeDom.Compiler.CompilerParameters {
                    OutputAssembly = path, GenerateExecutable = true, CompilerOptions = "/platform:x64",
                    TempFiles = new System.CodeDom.Compiler.TempFileCollection(Path.GetDirectoryName(path), false)
                };
                const string source = "[assembly:System.Reflection.AssemblyFileVersion(\"{0}\")]\n" +
                    "class Fixture {{ static void Main() {{ }} }}";
                var result = compiler.CompileAssemblyFromSource(options, String.Format(source, version));
                if (result.Errors.HasErrors) throw new InvalidOperationException(result.Errors[0].ToString());
            }
        }

        private static void StarCraftChecks(string scratch, byte[] original)
        {
            // The final component exceeds UInt16. Read the full version string, never the truncated PE word.
            const string version = "5.0.13.92028";
            string root = Directory.CreateDirectory(Path.Combine(scratch, "StarCraft II")).FullName;
            string manifest = Path.Combine(root, ".product.db");
            byte[] bytes = Fixture.Game("s2_enus", "s2", null, root, build: version);
            File.WriteAllBytes(manifest, bytes);
            Product product = Records.ReadGames(bytes, root).Single();
            string build = Path.Combine(root, ".build.info");
            const string info = "Branch!STRING:0|Active!DEC:1|Version!STRING:0|CDN Path!STRING:0\r\n" +
                "us|1|5.0.13.92028|tpr/sc2\r\neu|0|5.0.0.51000|tpr/sc2\r\n";
            File.WriteAllText(build, info);
            string support = Directory.CreateDirectory(Path.Combine(root, "Support64")).FullName;
            string switcher = Path.Combine(support, "SC2Switcher_x64.exe");
            string client = Path.Combine(root, "Versions", "Base92028", "SC2_x64.exe");
            string archive = Directory.CreateDirectory(Path.Combine(root, "SC2Data", "data")).FullName;
            string payload = Path.Combine(archive, "data.000");
            string index = Path.Combine(archive, "0a00000001.idx");
            string replay = Directory.CreateDirectory(Path.Combine(root, "Replays")).FullName;
            File.WriteAllText(Path.Combine(replay, "match.SC2Replay"), "fixture");
            Reject<Problem>("a Replays folder is not an installation", () => Library.CheckFiles(product));
            File.WriteAllText(switcher, "fixture");
            File.WriteAllText(Path.Combine(root, "StarCraft II Launcher.exe"), "fixture");
            File.WriteAllText(Path.Combine(root, "other.exe"), "fixture");
            File.WriteAllText(payload, "fixture");
            File.WriteAllText(index, "fixture");
            Directory.CreateDirectory(Path.GetDirectoryName(client));
            Reject<Problem>("switcher and unrelated exe cannot replace the client", () => Library.CheckFiles(product));
            File.WriteAllText(client, "not a versioned client");
            Reject<Problem>("renamed non-executable", () => Library.CheckFiles(product));
            WriteVersionedFixture(client, "5.0.0.51000");
            Reject<Problem>("wrong client inside correct build directory", () => Library.CheckFiles(product));
            WriteVersionedFixture(client, version);
            var scanned = Library.ScanFolders(new[] {root}, original, null).Single();
            Check(scanned.Name == "StarCraft II" && scanned.State == LinkState.Missing &&
                  scanned.Verification == VerificationLevel.GameSpecific, "recognized s2 locale and legacy CDN row");
            Check(Library.FindRoot(support) == root, "Support64 resolves to actual root");
            Reject<UnknownLayout>("selecting Replays must not promote the parent", () => Library.FindRoot(replay));
            Reject<UnknownLayout>("trailing slash on Replays does not bypass the guard", () => Library.FindRoot(replay + "\\"));
            string oldClient = Path.Combine(root, "Versions", "Base51000", "SC2_x64.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(oldClient));
            File.Move(client, oldClient);
            Reject<Problem>("never choose a replay build", () => Library.CheckFiles(product));
            File.Move(oldClient, client);

            const string modern = "Active|Version|Product\r\n1|5.0.13.92028|s2\r\n";
            File.WriteAllText(build, modern);
            Library.CheckFiles(product);
            foreach (string invalid in new[] {
                info.Replace("tpr/sc2", "tpr/wow"), info.Replace("us|1|", "us|0|"),
                info.Replace("eu|0|", "eu|1|"), info.Replace("CDN Path", "Path"),
                modern.Replace("|s2", "|pro"), modern.Replace("92028", "92029"),
                modern.Replace("Product", "Product|Product").Replace("|s2", "|s2|pro"),
                "Active|Version|Product|CDN Path\n1|5.0.13.92028|s2|tpr/other" })
            {
                File.WriteAllText(build, invalid);
                Reject<Problem>("inactive, ambiguous or mismatched SC2 build", () => Library.CheckFiles(product));
            }
            File.WriteAllText(build, modern);
            foreach (string file in new[] {switcher, payload, index})
            {
                File.Move(file, file + ".old");
                Reject<Problem>("missing " + Path.GetFileName(file), () => Library.CheckFiles(product));
                File.WriteAllBytes(file, new byte[0]);
                Reject<Problem>("empty " + Path.GetFileName(file), () => Library.CheckFiles(product));
                File.Delete(file);
                File.Move(file + ".old", file);
            }
            File.Move(index, Path.Combine(archive, "other.idx"));
            Reject<Problem>("unrelated index", () => Library.CheckFiles(product));
            File.Move(Path.Combine(archive, "other.idx"), index);
            foreach (var other in new[] {
                Fixture.Game("s2", "s2", "Replays", root, build: version),
                Fixture.Game("s2", "other", null, root, build: version),
                Fixture.Game("sc2", "other", null, root, build: version),
                Fixture.Game("other", "s2_ptr", null, root, build: version),
                Fixture.Game("other", "s2", null, root, build: version) })
                Reject<UnknownLayout>("unsupported SC2 layout cannot fall back to Basic",
                    () => Library.CheckFiles(Records.ReadGames(other, root).Single()));

            string database = Path.Combine(scratch, "sc2-test.db");
            string backup = Path.Combine(scratch, "sc2-backup");
            File.WriteAllBytes(database, original);
            var store = new Store(database, backup, () => false);
            File.Delete(payload);
            Reject<Problem>("payload disappeared since scan", () => store.Connect(new[] {product}));
            Check(!Directory.Exists(backup) && File.ReadAllBytes(database).SequenceEqual(original),
                  "failed SC2 check changes nothing");
            File.WriteAllText(payload, "fixture");
            Check(store.Connect(new[] {product}) == 1 && store.Connect(new[] {product}) == 0,
                  "SC2 connects once and preserves the localized ID");
            store.Undo(store.Latest());
            Check(File.ReadAllBytes(database).SequenceEqual(original), "SC2 undo restores the synthetic database");
        }

        private static void SharedRootChecks(string scratch, byte[] original)
        {
            string root = Directory.CreateDirectory(Path.Combine(scratch, "World of Warcraft")).FullName;
            string manifest = Path.Combine(root, ".product.db");
            byte[] retail = Fixture.Field(1, Fixture.Game("wow", "wow", "_retail_", root, build: "5.0.1.54321"));
            byte[] stale = Fixture.Field(1, Fixture.Game("wow_classic", "wow_classic", "_classic_",
                                                       Path.Combine(scratch, "old location")));
            string database = Path.Combine(scratch, "wow-test.db");
            File.WriteAllBytes(database, original);
            string backup = Path.Combine(scratch, "wow-backup");
            var store = new Store(database, backup, () => false);
            foreach (byte[] mixed in new[] {Fixture.Join(retail, stale), Fixture.Join(stale, retail)})
            {
                File.WriteAllBytes(manifest, mixed);
                var scan = Library.ScanFolders(new[] {root}, original, null);
                Check(scan.Count == 2 && scan[0].Product.PathMatches && !scan[1].Product.PathMatches &&
                      scan.All(g => g.State == LinkState.Blocked && g.Issue is PathConflict &&
                          g.Verification == VerificationLevel.None && g.Root == root), "both editions visible and blocked");
                foreach (Game item in scan)
                    Reject<PathConflict>("strict reread prevents any write", () => store.Connect(new[] {item.Product}));
                Check(!Directory.Exists(backup) && File.ReadAllBytes(database).SequenceEqual(original) &&
                      File.ReadAllBytes(manifest).SequenceEqual(mixed), "neither source nor agent altered");
            }
            File.WriteAllBytes(manifest, retail);
            string folder = Directory.CreateDirectory(Path.Combine(root, "_retail_")).FullName;
            WriteVersionedFixture(Path.Combine(folder, "Wow.exe"), "5.0.1.54321");
            File.WriteAllText(Path.Combine(folder, ".flavor.info"), "wow");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Data", "wow")).FullName, "a.idx"), "index");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Data", "data")).FullName, "data.000"), "data");
            string info = Path.Combine(root, ".build.info");
            File.WriteAllText(info, "Active|Version|Product\n1|1.0.0.55555|wow_classic");
            Product game = Records.ReadGames(retail, root).Single();
            Library.CheckFiles(game);
            File.AppendAllText(info, "\n1|5.0.1.54321|wow\n1|5.0.1.54322|wow\n");
            Reject<Problem>("index cannot override a conflicting active WoW build", () => Library.CheckFiles(game));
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
            StarCraftChecks(scratch, original);
            SharedRootChecks(scratch, original);
            var basic = Library.ScanFolders(new[] {games[0].Root}, original, null).Single();
            Check(basic.Verification == VerificationLevel.Basic && basic.FilesVerified &&
                  basic.VerificationText(false) == "Nur Basisprüfung" &&
                  basic.VerificationText(true) == "Basic check only", "generic check is labelled in both languages");
            File.WriteAllBytes(database, original);
            var store = new Store(database, backups, () => false);
            var busy = new Store(database, backups, () => true);
            Reject<Pending>("running launcher", () => busy.Connect(games));
            using (File.Open(database, FileMode.Open, FileAccess.Read, FileShare.None))
                Reject<IOException>("exclusive database lock", () => store.Connect(games));
            File.WriteAllText(database + ".new", "updating");
            Reject<Pending>("database replacement pending", () => store.Connect(games));
            string[] roots = games.Select(p => p.Root).ToArray();
            var pending = Library.ScanFolders(roots, original, null, database);
            Check(pending.Count == 2 && pending.All(g => g.HasPendingOperation && g.State == LinkState.Missing),
                  "central replacement blocks all missing entries at scan time");
            byte[] present = Records.Merge(original, games[0]);
            var linked = Library.ScanFolders(roots, present, null, database).Single(g => g.Root == roots[0]);
            Check(linked.State == LinkState.Linked && !linked.HasPendingOperation, "linked entry stays linked");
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
            pending = Library.ScanFolders(roots, original, null, database);
            Check(pending.Single(g => g.HasPendingOperation).Root == roots[1] &&
                  pending.Single(g => !g.HasPendingOperation).Root == roots[0], "only affected manifest is pending");
            Library.MarkDuplicateCopies(pending.Concat(new[] {
                new Game(scratch, games[1], null) {State = LinkState.Missing}
            }));
            Check(pending.Single(g => g.HasMultipleCopies).HasPendingOperation, "copy warning retains .new marker");
            File.Delete(manifest + ".new");
            Check(Library.ScanFolders(roots, original, null, database).All(g => g.Issue == null),
                  "rescan clears removed replacement markers");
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
