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

    internal sealed class Game
    {
        internal Product Product;
        internal string Name, Root;
        internal LinkState State;
        internal bool FilesVerified;
        internal Problem Issue;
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
            var games = new List<Game>();
            byte[] database = null;
            Problem agentError = null;
            try { database = Paths.Load(Paths.Database); }
            catch (Exception)
            {
                agentError = new Problem("Öffne Battle.net einmal und prüfe dann erneut. Die zentrale Datenbank fehlt oder ist gesperrt.",
                                         "Open Battle.net once and check again. The launcher database is missing or locked.");
            }

            foreach (string root in Discover(extra))
            {
                List<Product> products;
                try { products = Records.ReadGames(Paths.Load(Path.Combine(root, ".product.db")), root); }
                catch (Exception e)
                {
                    games.Add(new Game(root, null, Problem.Explain(e)));
                    continue;
                }
                foreach (var product in products)
                {
                    var game = new Game(root, product, agentError);
                    games.Add(game);
                    try
                    {
                        CheckFiles(product);
                        game.FilesVerified = true;
                        if (agentError != null) continue;
                        game.State = Records.Merge(database, product) == null ? LinkState.Linked : LinkState.Missing;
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
            foreach (var game in copies)
                game.Issue = new Problem("Mehrere Kopien gefunden. Prüfe den ausgewählten Ordner vor dem Verknüpfen.",
                                         "Multiple copies found. Check the selected folder before reconnecting.");
        }

        private static bool ActiveBuild(Product product)
        {
            string info = Path.Combine(product.Root, ".build.info");
            if (!Paths.IsRegularFile(info)) return false;
            var lines = Encoding.UTF8.GetString(Paths.Load(info)).Split('\n');
            var columns = lines[0].TrimStart('\uFEFF').Split('|').Select(s => s.Split('!')[0]).ToList();
            int version = columns.IndexOf("Version"), active = columns.IndexOf("Active"), code = columns.IndexOf("Product");
            if (version < 0 || code < 0 || active < 0) return false;
            foreach (string line in lines.Skip(1))
            {
                string[] fields = line.TrimEnd('\r').Split('|');
                if (fields.Length != columns.Count || fields[active] != "1") continue;
                if ((fields[code] == product.Code || fields[code] == product.Id) && fields[version] == product.Build)
                    return true;
            }
            return false;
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
            return Paths.IsRegularDirectory(path) && Directory.EnumerateFiles(path, "*.idx").Any(Paths.IsRegularFile);
        }

        internal static void CheckFiles(Product game)
        {
            string folder = Path.Combine(game.Root, game.Folder);
            if (!Paths.IsRegularDirectory(folder)) throw Mismatch();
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
            bool binary = Executables(folder)
                .Any(f => new FileInfo(f).Length > 0 && Path.GetFileName(f).IndexOf("launcher.exe", StringComparison.OrdinalIgnoreCase) < 0);
            bool data = new[] { game.Root, folder }.Distinct(Same).Where(Paths.IsRegularDirectory).SelectMany(Directory.EnumerateDirectories)
                .Where(d => Regex.IsMatch(Path.GetFileName(d), @"^(data(_.+)?|.+_data|versions|assets|content)$", RegexOptions.IgnoreCase))
                .Any(d => Paths.IsRegularDirectory(d) && Directory.EnumerateFileSystemEntries(d)
                    .Any(entry => Paths.IsRegularFile(entry) || Paths.IsRegularDirectory(entry)));
            if (isWow || game.Code == "pro" || game.Code == "auks")
            {
                string archive = Path.Combine(game.Root, "Data");
                if (game.Code == "pro") archive = Path.Combine(archive, "casc");
                string index = Path.Combine(archive, game.Code);
                string payload = Path.Combine(archive, "data", "data.000");
                data = data && HasIndex(index) && Paths.IsRegularFile(payload) && new FileInfo(payload).Length > 0;
                if (!isWow) binary = Paths.IsRegularFile(Path.Combine(folder, game.Code == "pro" ? "Overwatch.exe" : "cod.exe"));
            }
            if (!binary || !data)
                throw new Problem("Spieldateien fehlen. Prüfe die Installation in Battle.net.",
                                  "Game files are missing. Check this installation in Battle.net.");
        }

        private static Problem Mismatch()
        {
            return new Problem("Spielversion und Installationsdaten stimmen nicht überein. Prüfe die Updates in Battle.net.",
                               "The game version and installation data differ. Check for updates in Battle.net.");
        }
    }
}
