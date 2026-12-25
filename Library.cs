using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RealmLink
{
    internal enum LinkState { Linked, Missing, Blocked }
    internal enum VerificationLevel { None, Basic, GameSpecific }

    internal sealed class UnknownLayout : Problem
    {
        internal UnknownLayout(string german, string english) : base(german, english) { }
    }

    internal sealed class Game
    {
        internal Product Product;
        internal string Name, Root;
        internal LinkState State;
        internal bool FilesVerified;
        internal Problem Issue;
        internal bool HasMultipleCopies { get; private set; }
        private bool pendingCopy;
        internal bool HasPendingOperation { get { return pendingCopy || Issue is Pending; } }
        internal VerificationLevel Verification
        {
            get
            {
                if (!FilesVerified || Product == null || !Product.PathMatches) return VerificationLevel.None;
                return Library.HasSpecificCheck(Product.Code) ? VerificationLevel.GameSpecific : VerificationLevel.Basic;
            }
        }

        internal string VerificationText(bool english)
        {
            switch (Verification)
            {
                case VerificationLevel.GameSpecific:
                    return english ? "Game files checked" : "Spieldateien geprüft";
                case VerificationLevel.Basic:
                    return english ? "Basic check only" : "Nur Basisprüfung";
                default:
                    return english ? "Not verified" : "Nicht geprüft";
            }
        }

        internal void MarkMultipleCopies()
        {
            HasMultipleCopies = true;
            pendingCopy = HasPendingOperation;
            Issue = new Problem("Mehrere Kopien gefunden. Prüfe den ausgewählten Ordner vor dem Verknüpfen.",
                                "Multiple copies found. Check the selected folder before reconnecting.");
        }
        internal string Key { get { return Root + "|" + (Product == null ? "" : Product.Id); } }

        internal Game(string root, Product product, Problem issue)
        {
            Product = product;
            Root = root;
            Issue = issue;
            Name = new DirectoryInfo(root).Name;
            State = LinkState.Blocked;
            if (product == null) return;
            switch (product.Code)
            {
                case "wow": Name = "World of Warcraft · Retail"; break;
                case "wow_classic": Name = "World of Warcraft · Classic"; break;
                case "wow_classic_era": Name = "WoW · Classic Era"; break;
                case "wowf": Name = "WoW · Forever"; break;
                case "pro": Name = "Overwatch"; break;
                case "auks": Name = "Call of Duty"; break;
                case "s2": Name = "StarCraft II"; break;
                default:
                    if (product.Folder.Length != 0 && product.Folder != "_retail_")
                        Name += " · " + product.Folder.Trim('_');
                    break;
            }
        }
    }

    internal static class Library
    {
        private static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

        internal static string FindRoot(string path)
        {
            if (!Paths.IsRegularDirectory(path) || path.TrimEnd('\\').Length < 4)
                throw new Problem("Wähle einen lokalen Spielordner ohne Umleitungen.",
                                  "Choose a local game folder without links or junctions.");
            // Never promote a replay directory to the game installed one level above it.
            if (Same.Equals(Path.GetFileName(path.TrimEnd('\\')), "Replays"))
                throw new UnknownLayout("Das ist ein Replay-Ordner. Wähle den Spielordner mit der Datei .product.db.",
                                        "This folder contains replays. Select the game folder containing .product.db.");
            if (Paths.IsRegularFile(Path.Combine(path, ".product.db"))) return path.TrimEnd('\\');
            var parent = Directory.GetParent(path);
            if (parent != null && parent.FullName.Length > 3 &&
                Paths.IsRegularFile(Path.Combine(parent.FullName, ".product.db"))) return parent.FullName;
            throw new Problem("Wähle den Spielordner mit der Datei .product.db.",
                              "Choose the game folder containing .product.db.");
        }

        // Scan only the immediate children of local game libraries. Other locations can be added manually.
        private static IEnumerable<string> Discover(string[] extra)
        {
            var paths = new HashSet<string>(Same);
            var locations = new HashSet<string>(Paths.Locations(), Same);
            foreach (DriveInfo disk in DriveInfo.GetDrives())
            {
                if (disk.DriveType != DriveType.Fixed || !disk.IsReady) continue;
                foreach (string library in new[] { "", "Games", "Spiele", "Blizzard", "Battle.net", "Blizzard Games",
                                                  "Program Files", "Program Files (x86)" })
                {
                    string path = Path.Combine(disk.RootDirectory.FullName, library);
                    try
                    {
                        if (!Paths.IsRegularDirectory(path)) continue;
                        foreach (string dir in Directory.EnumerateDirectories(path))
                            locations.Add(dir);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            foreach (string path in locations)
            {
                string root = path.TrimEnd('\\');
                if (root.Length > 3 && Paths.IsRegularFile(Path.Combine(root, ".product.db"))) paths.Add(root);
            }
            foreach (string path in extra)
                if (Paths.IsRegularDirectory(path) && path.TrimEnd('\\').Length > 3) paths.Add(path.TrimEnd('\\'));
            return paths;
        }

        internal static List<Game> Scan(string[] extra)
        {
            byte[] database = null;
            Problem agentError = null;
            try { database = Paths.Load(Paths.Database); }
            catch (Exception)
            {
                agentError = new Problem("Öffne Battle.net einmal und prüfe dann erneut. Die zentrale Datenbank fehlt oder ist gesperrt.",
                                         "Open Battle.net once and check again. The launcher database is missing or locked.");
            }

            return ScanFolders(Discover(extra), database, agentError, Paths.Database);
        }

        // The scan is read-only. Store.Connect reopens every manifest through the strict reader.
        internal static List<Game> ScanFolders(IEnumerable<string> roots, byte[] database, Problem agentError,
                                               string databasePath = null)
        {
            var games = new List<Game>();
            // Only check sibling markers after the corresponding local path has been validated.
            bool agentPending = agentError == null && databasePath != null &&
                                Paths.IsRegularFile(databasePath) && File.Exists(databasePath + ".new");
            foreach (string root in roots)
            {
                List<Product> products;
                string manifest = Path.Combine(root, ".product.db");
                try { products = Records.ReadForScan(Paths.Load(manifest), root); }
                catch (Exception e)
                {
                    games.Add(new Game(root, null, Problem.Explain(e)));
                    continue;
                }
                bool pending = agentPending || File.Exists(manifest + ".new");
                foreach (var product in products)
                {
                    var game = new Game(root, product, product.ScanIssue ?? agentError);
                    games.Add(game);
                    if (product.ScanIssue != null) continue;
                    try
                    {
                        CheckFiles(product);
                        game.FilesVerified = true;
                        if (agentError != null) continue;
                        game.State = Records.Merge(database, product) == null ? LinkState.Linked : LinkState.Missing;
                        if (game.State == LinkState.Missing && pending) game.Issue = new Pending();
                    }
                    catch (Pending ex)
                    {
                        game.State = LinkState.Missing;
                        game.Issue = ex;
                    }
                    catch (Exception e) { game.Issue = Problem.Explain(e); }
                }
            }
            MarkDuplicateCopies(games);
            return games.OrderBy(g => g.Product != null && g.Product.Code == "wow" ? 0 : 1)
                        .ThenBy(g => g.Name).ThenBy(g => g.Root).ToList();
        }

        internal static void MarkDuplicateCopies(IEnumerable<Game> games)
        {
            // Records.Merge matches either field. A collision on either requires a manual choice.
            var known = games.Where(g => g.Product != null).ToList();
            var groups = known.GroupBy(g => g.Product.Id, Same)
                .Concat(known.GroupBy(g => g.Product.Code, Same));
            var copies = groups.Where(group => group.Count() > 1 && group.All(g => g.State != LinkState.Linked))
                .SelectMany(group => group).Where(g => g.State == LinkState.Missing).Distinct();
            foreach (var game in copies) game.MarkMultipleCopies();
        }

        internal static bool HasSpecificCheck(string code)
        {
            return code == "wow" || code == "wow_classic" || code == "wow_classic_era" ||
                   code == "wowf" || code == "pro" || code == "auks" || code == "s2";
        }

        private static bool ActiveBuild(Product product)
        {
            string info = Path.Combine(product.Root, ".build.info");
            if (!Paths.IsRegularFile(info)) return false;
            var lines = Encoding.UTF8.GetString(Paths.Load(info)).Split('\n');
            var columns = lines[0].TrimStart('\uFEFF').TrimEnd('\r').Split('|').Select(s => s.Split('!')[0]).ToList();
            int version = columns.IndexOf("Version"), active = columns.IndexOf("Active"), code = columns.IndexOf("Product");
            bool sc2 = product.Code == "s2";
            int cdn = columns.IndexOf("CDN Path");
            if (version < 0 || active < 0 || (code < 0 && (!sc2 || cdn < 0))) return false;
            if (sc2 && columns.Distinct(Same).Count() != columns.Count) return false;
            bool found = false;
            bool wow = product.Code.StartsWith("wow", StringComparison.OrdinalIgnoreCase);
            foreach (string line in lines.Skip(1))
            {
                string[] fields = line.TrimEnd('\r').Split('|');
                if (fields.Length != columns.Count)
                {
                    if (sc2 && !String.IsNullOrWhiteSpace(line)) return false;
                    continue;
                }
                if (fields[active] != "1") continue;
                bool matches = code >= 0 && (fields[code] == product.Code || fields[code] == product.Id);
                if (!sc2)
                {
                    if (!matches) continue;
                    if (fields[version] != product.Build)
                    {
                        // A different WoW edition may be the only active product. An
                        // explicit conflict for this edition must never fall back to its index.
                        if (wow) throw Mismatch();
                        continue;
                    }
                    found = true;
                    continue;
                }
                // Older SC2 manifests have no Product column. Never use another game's
                // active row or an inactive replay build as evidence of this installation.
                if ((code >= 0 && !matches) || (cdn >= 0 && fields[cdn] != "tpr/sc2") ||
                    fields[version] != product.Build) return false;
                found = true;
            }
            return found;
        }

        internal static IEnumerable<string> Executables(string folder)
        {
            var directories = new[] { folder, Path.Combine(folder, "x86_64"), Path.Combine(folder, "x64"),
                                      Path.Combine(folder, "bin"), Path.Combine(folder, "Binaries", "Win64") };
            return directories.Where(Paths.IsRegularDirectory)
                .SelectMany(d => Directory.EnumerateFiles(d, "*.exe")).Where(Paths.IsRegularFile);
        }

        private static bool HasIndex(string path)
        {
            return Paths.IsRegularDirectory(path) && Directory.EnumerateFiles(path, "*.idx")
                .Any(p => Same.Equals(Path.GetExtension(p), ".idx") && NonEmptyFile(p));
        }

        private static bool NonEmptyFile(string path)
        {
            return Paths.IsRegularFile(path) && new FileInfo(path).Length > 0;
        }

        private static bool StarCraftIdentifier(string value)
        {
            return Same.Equals(value, "s2") || Same.Equals(value, "sc2") ||
                   value.StartsWith("s2_", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("sc2_", StringComparison.OrdinalIgnoreCase);
        }

        private static void CheckStarCraftII(Product game)
        {
            // Support64 is a working directory, not the game client. Use only the exact
            // client for this build, even when older Base directories still exist.
            if (game.Code != "s2" || !Regex.IsMatch(game.Id, @"\As2(?:_[a-z]{4})?\z"))
                throw new UnknownLayout("RealmLink kennt diese StarCraft-II-Version nicht. Prüfe sie direkt in Battle.net.",
                                        "RealmLink doesn’t recognize this StarCraft II edition. Check it in Battle.net.");
            if (game.Folder.Length != 0 || game.Root.Split('\\').Any(p => Same.Equals(p, "Replays")))
                throw new UnknownLayout("Wähle den StarCraft-II-Ordner mit „Support64“ und „Versions“.",
                                        "Select the StarCraft II folder containing Support64 and Versions.");
            var version = Regex.Match(game.Build, @"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\.([1-9][0-9]{4,8})\z");
            if (!version.Success || !ActiveBuild(game))
                throw new Problem("Die aktive StarCraft-II-Version lässt sich in .build.info nicht bestätigen. Prüfe die Updates.",
                                  "The .build.info file doesn’t confirm the active StarCraft II version. Check for updates.");
            string client = Path.Combine(game.Root, "Versions", "Base" + version.Groups[1].Value, "SC2_x64.exe");
            string switcher = Path.Combine(game.Root, "Support64", "SC2Switcher_x64.exe");
            if (!NonEmptyFile(client))
                throw new Problem("SC2_x64.exe fehlt für die aktive Version. Prüfe die Spieldateien in Battle.net.",
                                  "SC2_x64.exe is missing for the active version. Check the game files in Battle.net.");
            if (!NonEmptyFile(switcher))
                throw new Problem("SC2Switcher_x64.exe fehlt in „Support64“. Prüfe die Spieldateien in Battle.net.",
                                  "SC2Switcher_x64.exe is missing from Support64. Check the game files in Battle.net.");
            var details = FileVersionInfo.GetVersionInfo(client);
            if (details.FileVersion != game.Build) throw Mismatch();

            string archive = Path.Combine(game.Root, "SC2Data", "data");
            if (!NonEmptyFile(Path.Combine(archive, "data.000")) ||
                !Directory.EnumerateFiles(archive, "*.idx").Any(p =>
                    Regex.IsMatch(Path.GetFileName(p), @"\A[0-9a-f]{10}\.idx\z",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && NonEmptyFile(p)))
                throw new Problem("In „SC2Data“ fehlen Spieldaten oder der Index. Prüfe die Installation in Battle.net.",
                                  "Game data or the index is missing from SC2Data. Check the installation in Battle.net.");
        }

        internal static void CheckFiles(Product game)
        {
            if (game.ScanIssue != null) throw game.ScanIssue;
            string folder = Path.Combine(game.Root, game.Folder);
            if (!Paths.IsRegularDirectory(folder)) throw Mismatch();
            if (StarCraftIdentifier(game.Code) || StarCraftIdentifier(game.Id))
            {
                CheckStarCraftII(game);
                return;
            }
            bool active = ActiveBuild(game);
            bool isWow = game.Code.StartsWith("wow", StringComparison.OrdinalIgnoreCase);
            if (isWow)
            {
                string flavor = Encoding.UTF8.GetString(Paths.Load(Path.Combine(folder, ".flavor.info")));
                bool exe = new[] { "Wow.exe", "WowClassic.exe", "WowT.exe", "WowClassicT.exe", "WowB.exe" }
                    .Select(n => Path.Combine(folder, n)).Where(Paths.IsRegularFile)
                    .Any(f => FileVersionInfo.GetVersionInfo(f).FileVersion == game.Build);
                if (!exe || flavor.Trim().Split('\n').Last().Trim() != game.Code ||
                    (game.Code == "wow" && game.Folder != "_retail_")) throw Mismatch();
                // WoW sometimes only lists the last active flavor in .build.info.
                string index = Path.Combine(game.Root, "Data", game.Code);
                active = active || HasIndex(index);
            }
            if (!active || !Regex.IsMatch(game.Build, @"^[A-Za-z0-9._+\-]{1,100}$")) throw Mismatch();
            if (isWow || game.Code == "pro" || game.Code == "auks")
            {
                string archive = Path.Combine(game.Root, "Data");
                if (game.Code == "pro") archive = Path.Combine(archive, "casc");
                if (!HasIndex(Path.Combine(archive, game.Code)) ||
                    !NonEmptyFile(Path.Combine(archive, "data", "data.000")) ||
                    (!isWow && !NonEmptyFile(Path.Combine(folder, game.Code == "pro" ? "Overwatch.exe" : "cod.exe"))))
                    throw new Problem("Spieldateien fehlen. Prüfe die Installation in Battle.net.",
                                      "Game files are missing. Check this installation in Battle.net.");
                return;
            }
            bool binary = Executables(folder).Any(f => new FileInfo(f).Length > 0 &&
                Same.Equals(Path.GetExtension(f), ".exe") &&
                !Regex.IsMatch(Path.GetFileNameWithoutExtension(f), @"launcher|^(setup|unins|installshield|sc2switcher)",
                               RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
            bool data = new[] { game.Root, folder }.Distinct(Same).Where(Paths.IsRegularDirectory).SelectMany(Directory.EnumerateDirectories)
                .Where(d => Regex.IsMatch(Path.GetFileName(d), @"^(data(_.+)?|.+_data|versions|assets|content)$", RegexOptions.IgnoreCase))
                .Any(d => Paths.IsRegularDirectory(d) && (Directory.EnumerateFiles(d).Any(NonEmptyFile) ||
                    Directory.EnumerateDirectories(d).Where(Paths.IsRegularDirectory)
                        .Any(sub => Directory.EnumerateFiles(sub).Any(NonEmptyFile))));
            if (!binary || !data)
                throw new UnknownLayout("RealmLink erkennt die Ordnerstruktur nicht. Wähle den Installationsordner des Spiels.",
                                        "RealmLink can’t identify this layout. Select the game’s installation folder.");
        }

        private static Problem Mismatch()
        {
            return new Problem("Spielversion und Installationsdaten stimmen nicht überein. Prüfe die Updates in Battle.net.",
                               "The game version and installation data differ. Check for updates in Battle.net.");
        }
    }
}
