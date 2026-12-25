using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RealmLink
{
    internal sealed class PathConflict : Problem
    {
        internal PathConflict(string german, string english) : base(german, english) { }
    }

    internal sealed class Product
    {
        internal readonly string Id, Code, Root, Folder, Build;
        internal readonly byte[] Record;
        internal readonly bool Complete, PathMatches;
        internal readonly Problem ScanIssue;

        internal Product(string id, string code, string root, string folder, string build,
                         byte[] record, bool complete, Problem scanIssue = null, bool pathMatches = true)
        {
            Id = id;
            Code = code;
            Root = root;
            Folder = folder;
            Build = build;
            Record = record;
            Complete = complete;
            ScanIssue = scanIssue;
            PathMatches = pathMatches;
        }
    }

    // Both files contain protobuf messages. Decode the fields used for identification
    // and splice the original bytes so extension fields survive a round trip.
    internal static class Records
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

        internal static List<Product> ReadGames(byte[] game, string gameRoot)
        {
            return ReadLocal(game, gameRoot, false);
        }

        internal static List<Product> ReadForScan(byte[] game, string gameRoot)
        {
            return ReadLocal(game, gameRoot, true);
        }

        private static List<Product> ReadLocal(byte[] game, string gameRoot, bool scan)
        {
            string root = Normalize(gameRoot);
            List<Field> file = Read(game);
            var results = new List<Product>();
            // A standalone game stores the installation directly. A shared
            // directory stores a list of installations, each in field 1.
            if (file.All(f => f.Number == 1))
            {
                bool inspect = scan && file.Count >= 2 && file.Count <= 4;
                foreach (Field item in file)
                {
                    byte[] record = new byte[item.End - item.Start];
                    Buffer.BlockCopy(game, item.Start, record, 0, record.Length);
                    AddGame(results, Read(item.Payload()), record, root, inspect);
                }
                if (inspect && results.Any(p => !IgnoreCase.Equals(p.Root, root)))
                {
                    // A skipped platform record or unknown edition disqualifies the whole file.
                    if (results.Count != file.Count || !results.All(IsKnownWowEdition))
                        throw DifferentRoot();
                    var conflicts = results.Where(p => !IgnoreCase.Equals(p.Root, root)).ToList();
                    var other = conflicts.Count == 1
                        ? new PathConflict("Dieser Pfad stimmt. Prüfe in Battle.net den Ordner für " + EditionName(conflicts[0]) + ".",
                                           "This path matches. Check the " + EditionName(conflicts[0]) + " folder in Battle.net.")
                        : new PathConflict("Dieser Pfad stimmt. Prüfe die Ordner der anderen WoW-Versionen in Battle.net.",
                                           "This path matches. Check the folders for the other WoW versions in Battle.net.");
                    return results.Select(p => BlockEdition(p, root, other)).ToList();
                }
            }
            else
            {
                AddGame(results, file, Wrap(game), root, false);
            }
            return results;
        }

        private static bool IsKnownWowEdition(Product game)
        {
            if (!game.Complete) return false;
            switch (game.Code)
            {
                case "wow": return game.Folder == "_retail_";
                case "wow_classic": return game.Folder == "_classic_";
                case "wow_classic_era": return game.Folder == "_classic_era_";
                case "wowf": return game.Folder == "_forever_";
                default: return false;
            }
        }

        private static string EditionName(Product game)
        {
            switch (game.Code)
            {
                case "wow": return "Retail";
                case "wow_classic": return "Classic";
                case "wow_classic_era": return "Classic Era";
                case "wowf": return "Forever";
                default: throw Invalid();
            }
        }

        private static Product BlockEdition(Product game, string root, PathConflict other)
        {
            bool matches = IgnoreCase.Equals(game.Root, root);
            var issue = matches ? other
                : new PathConflict(EditionName(game) + " verweist auf einen anderen Ordner. Prüfe den Pfad in Battle.net.",
                                   EditionName(game) + " points to a different folder. Check its path in Battle.net.");
            // Downstream file and icon checks must never receive the stale root.
            return new Product(game.Id, game.Code, root, game.Folder, game.Build, game.Record,
                               game.Complete, issue, matches);
        }

        private static PathConflict DifferentRoot()
        {
            return new PathConflict("Der gespeicherte Spielpfad weicht vom gewählten Ordner ab.",
                                    "The saved game path differs from the selected folder.");
        }

        private static void AddGame(List<Product> results, List<Field> fields, byte[] record, string root,
                                    bool inspect)
        {
            string id = Identifier(fields, 1);
            string code = Identifier(fields, 2);
            if (IsPlatform(id) || IsPlatform(code)) return;
            List<Field> settings = Read(One(fields, 3).Payload());
            string path = Normalize(Text(settings, 1));
            if (path.Split('\\').Any(part => IgnoreCase.Equals(part, "Battle.net_components"))) return;
            if (!inspect && !IgnoreCase.Equals(path, root)) throw DifferentRoot();
            string folder = Subfolder(settings);
            if (results.Any(p => IgnoreCase.Equals(p.Id, id) || IgnoreCase.Equals(p.Code, code)))
                throw Duplicate();

            List<Field> state = Read(One(fields, 4).Payload());
            List<Field> install = Read(One(state, 1).Payload());
            string build = Text(install, 7);
            bool complete = One(install, 1).IsTrue && One(install, 2).IsTrue && One(install, 3).IsTrue;
            results.Add(new Product(id, code, path, folder, build, record, complete));
        }

        internal static byte[] Merge(byte[] agent, Product game)
        {
            if (game.ScanIssue != null) throw game.ScanIssue;
            if (!game.PathMatches) throw DifferentRoot();
            List<Field> database = Read(agent);
            Guid id;
            if (!Guid.TryParseExact(Text(database, 9), "D", out id) || id == Guid.Empty)
                throw Invalid();

            var ids = new HashSet<string>(IgnoreCase);
            bool linked = false;
            int insertAt = 0;
            foreach (Field install in database.Where(f => f.Number == 1))
            {
                List<Field> product = Read(install.Payload());
                string key = Identifier(product, 1);
                string code = Identifier(product, 2);
                if (!ids.Add(key)) throw Duplicate();
                insertAt = install.End;
                if (!IgnoreCase.Equals(key, game.Id) && !IgnoreCase.Equals(code, game.Code)) continue;
                if (linked || key != game.Id || code != game.Code) throw Duplicate();

                List<Field> settings = Read(One(product, 3).Payload());
                if (!IgnoreCase.Equals(Normalize(Text(settings, 1)), game.Root) ||
                    !IgnoreCase.Equals(Subfolder(settings), game.Folder))
                    throw new PathConflict("Battle.net hat für dieses Spiel bereits einen anderen Pfad gespeichert.",
                                           "Battle.net has already registered a different path for this game.");
                // Updates can change the central build. A valid state record must still exist.
                var state = Read(One(product, 4).Payload());
                var active = Read(One(state, 1).Payload());
                if (!One(active, 1).IsTrue) throw Invalid();
                linked = true;
            }

            if (!ids.Contains("agent") || !ids.Contains("battle.net")) throw Invalid();
            if (!game.Complete)
                throw new Problem("Die Installation ist unvollständig. Prüfe ausstehende Updates in Battle.net.",
                                  "Installation is incomplete. Check for pending updates in Battle.net.");
            if (linked) return null;
            if (database.Any(f => f.Number == 2)) throw new Pending();

            byte[] result = new byte[agent.Length + game.Record.Length];
            Buffer.BlockCopy(agent, 0, result, 0, insertAt);
            Buffer.BlockCopy(game.Record, 0, result, insertAt, game.Record.Length);
            Buffer.BlockCopy(agent, insertAt, result, insertAt + game.Record.Length, agent.Length - insertAt);
            return result;
        }

        private static bool IsPlatform(string value)
        {
            return IgnoreCase.Equals(value, "agent") || IgnoreCase.Equals(value, "battle.net") ||
                   IgnoreCase.Equals(value, "bna") || IgnoreCase.Equals(value, "components") ||
                   value.StartsWith("randgrid", StringComparison.OrdinalIgnoreCase);
        }

        private static string Identifier(List<Field> fields, int number)
        {
            string value = Text(fields, number);
            if (value.Length > 128 || value.Any(c => c > 127 ||
                !(Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))) throw Invalid();
            return value;
        }

        private static string Subfolder(List<Field> settings)
        {
            if (!settings.Any(f => f.Number == 13)) return String.Empty;
            Field field = One(settings, 13);
            if (field.Wire != 2) throw Invalid();
            if (field.Body == field.End) return String.Empty;
            string name = Text(settings, 13);
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.EndsWith(".", StringComparison.Ordinal)) throw Invalid();
            return name;
        }

        private static string Normalize(string path)
        {
            if (String.IsNullOrEmpty(path)) throw Invalid();
            string value = path.Replace('/', '\\').TrimEnd('\\');
            if (value.Length < 4 || !Char.IsLetter(value[0]) || value[0] > 127 ||
                value[1] != ':' || value[2] != '\\' ||
                value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                value.IndexOf(':', 2) >= 0 || value.IndexOfAny(new[] { '?', '*' }) >= 0)
                throw Invalid();
            foreach (string part in value.Substring(3).Split('\\'))
                if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                    part.EndsWith(" ", StringComparison.Ordinal)) throw Invalid();
            return value;
        }

        private static byte[] Wrap(byte[] payload)
        {
            using (var stream = new MemoryStream())
            {
                stream.WriteByte(10); // Field 1, length-delimited.
                int size = payload.Length;
                while (size >= 128)
                {
                    stream.WriteByte((byte)((size & 127) | 128));
                    size >>= 7;
                }
                stream.WriteByte((byte)size);
                stream.Write(payload, 0, payload.Length);
                return stream.ToArray();
            }
        }

        private sealed class Field
        {
            internal int Number, Wire, Start, Body, End;
            internal ulong Value;
            internal byte[] Source;

            internal bool IsTrue { get { return Wire == 0 && Value == 1; } }

            internal byte[] Payload()
            {
                if (Wire != 2 || Body == End) throw Invalid();
                byte[] result = new byte[End - Body];
                Buffer.BlockCopy(Source, Body, result, 0, result.Length);
                return result;
            }
        }

        private static List<Field> Read(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 16 * 1024 * 1024) throw Invalid();
            var fields = new List<Field>();
            int position = 0;
            while (position < data.Length)
            {
                if (fields.Count >= 65536) throw Invalid();
                var field = new Field { Start = position, Source = data };
                ulong tag = Varint(data, ref position);
                if (tag < 8 || tag > UInt32.MaxValue) throw Invalid();
                field.Number = (int)(tag >> 3);
                field.Wire = (int)(tag & 7);
                ulong length = 0;
                switch (field.Wire)
                {
                    case 0: field.Value = Varint(data, ref position); break;
                    case 1: length = 8; break;
                    case 2: length = Varint(data, ref position); break;
                    case 5: length = 4; break;
                    default: throw Invalid();
                }
                field.Body = position;
                if (length > (ulong)(data.Length - position)) throw Invalid();
                position += (int)length;
                field.End = position;
                fields.Add(field);
            }
            return fields;
        }

        private static ulong Varint(byte[] data, ref int position)
        {
            ulong value = 0;
            for (int shift = 0; shift <= 63; shift += 7)
            {
                if (position == data.Length) throw Invalid();
                byte current = data[position++];
                if (shift == 63 && current > 1) throw Invalid();
                value |= (ulong)(current & 127) << shift;
                if (current < 128) return value;
            }
            throw Invalid();
        }

        private static Field One(List<Field> fields, int number)
        {
            Field match = null;
            foreach (Field field in fields)
            {
                if (field.Number != number) continue;
                if (match != null) throw Invalid();
                match = field;
            }
            if (match == null) throw Invalid();
            return match;
        }

        private static string Text(List<Field> fields, int number)
        {
            Field field = One(fields, number);
            if (field.Wire != 2 || field.Body == field.End || field.End - field.Body > 32768)
                throw Invalid();
            try
            {
                string value = Utf8.GetString(field.Source, field.Body, field.End - field.Body);
                if (value.Any(Char.IsControl) || value.Trim() != value) throw Invalid();
                return value;
            }
            catch (DecoderFallbackException) { throw Invalid(); }
        }

        private static Problem Invalid()
        {
            return new Problem("Die Installationsdaten sind unvollständig oder das Format ist unbekannt.",
                               "The install records are incomplete or their format is unsupported.");
        }

        private static Problem Duplicate()
        {
            return new Problem("Mehrere Einträge für dasselbe Produkt gefunden. Die Zuordnung ist unklar.",
                               "Multiple entries for the same product were found. The link is ambiguous.");
        }

    }
}
