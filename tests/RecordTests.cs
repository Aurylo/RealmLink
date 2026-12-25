using System;
using System.Linq;
using System.Text;

namespace RealmLink
{
    // All fixtures are synthetic and stay in memory.
    internal static class RecordTests
    {
        private const string Root = @"Z:\Fixture\Suite";
        private static int checks;

        internal static byte[] Join(params byte[][] parts)
        {
            return parts.SelectMany(part => part).ToArray();
        }

        // The fixture uses one-byte tags and payloads under 16 KiB.
        internal static byte[] Field(int number, byte[] bytes)
        {
            int length = bytes.Length;
            if (number > 15 || length >= 16384) throw new ArgumentOutOfRangeException();
            byte tag = (byte)(number * 8 + 2);
            byte[] header = length < 128
                ? new byte[] { tag, (byte)length }
                : new byte[] { tag, (byte)(128 + length % 128), (byte)(length / 128) };
            return Join(header, bytes);
        }

        internal static byte[] Text(int number, string value)
        {
            return Field(number, Encoding.UTF8.GetBytes(value));
        }

        internal static byte[] Game(string id, string code, string folder = "_main_",
                                   string path = Root, bool complete = true, string build = "9.0.4.0.76543")
        {
            byte[] settings = Text(1, path);
            if (folder != null) settings = Join(settings, Text(13, folder));
            byte[] flags = { 8, 1, 16, 1, 24, (byte)(complete ? 1 : 0) };
            byte[] install = Join(flags, Text(7, build));
            // Deliberately include a long unknown field to exercise multi-byte lengths.
            return Join(Text(1, id), Text(2, code), Field(3, settings),
                        Field(4, Field(1, install)), Text(15, new string('x', 142)));
        }

        private static void Check(bool success, string name)
        {
            if (!success) throw new InvalidOperationException(name);
            checks++;
        }

        private static Problem Reject(string name, Action operation, bool pending = false)
        {
            try { operation(); }
            catch (Problem error)
            {
                Check((error is Pending) == pending, name + " (wrong error)");
                return error;
            }
            throw new InvalidOperationException(name + " (unexpected success)");
        }

        private static Game MissingCopy(string directory, string id, string code, Problem issue = null)
        {
            string root = @"Z:\Fixture\" + directory;
            Product product = Records.ReadGames(Game(id, code, path: root), root).Single();
            return new Game(root, product, issue) { State = LinkState.Missing };
        }

        private static void DuplicateChecks()
        {
            var first = MissingCopy("North", "alpha", "one");
            var sameId = MissingCopy("East", "ALPHA", "two");
            var sameCode = MissingCopy("South", "beta", "ONE", new Pending());
            var unique = MissingCopy("West", "one", "alpha");
            var updating = MissingCopy("Other", "gamma", "three", new Pending());
            var unreadable = new Game(Root, null, new Problem("Fehler", "Error"));
            Library.MarkDuplicateCopies(new[] { first, sameId, sameCode, unique, updating, unreadable });
            Check(first.Issue != null && sameId.Issue != null, "shared ID requires manual selection");
            Check(sameCode.Issue != null && !(sameCode.Issue is Pending) && sameCode.HasPendingOperation,
                  "shared code overrides pending status");
            Check(new[] { first, sameId, sameCode }.All(g => g.State == LinkState.Missing),
                  "ambiguous copies remain individually selectable");
            Check(unique.Issue == null && updating.Issue is Pending, "ID and code use separate namespaces");
            Check(unreadable.Issue.English == "Error", "unreadable manifest retains its original problem");
        }

        private static void SharedWowChecks(byte[] agent)
        {
            const string Away = @"Y:\Fixture\Old";
            byte[] retail = Field(1, Game("live", "wow", "_retail_"));
            byte[] classic = Field(1, Game("classic", "wow_classic", "_classic_"));
            byte[] stale = Field(1, Game("classic", "wow_classic", "_classic_", Away));
            byte[] era = Field(1, Game("era", "wow_classic_era", "_classic_era_", Away));
            byte[] forever = Field(1, Game("future", "wowf", "_forever_", @"X:\Other"));
            byte[] originalAgent = agent.ToArray();

            foreach (byte[] bytes in new[] { Join(retail, stale), Join(stale, retail) })
            {
                byte[] original = bytes.ToArray();
                Check(Reject("strict mixed roots", () => Records.ReadGames(bytes, Root)) is PathConflict,
                      "strict path conflict type");
                var scan = Records.ReadForScan(bytes, Root);
                Check(scan.Count == 2 && scan.All(p => p.ScanIssue is PathConflict && p.Root == Root),
                      "all editions blocked, only local root exposed");
                var here = scan.Single(p => p.PathMatches);
                var away = scan.Single(p => !p.PathMatches);
                Check(here.Id == "live" && away.Id == "classic" && here.Record.SequenceEqual(retail) &&
                      away.Record.SequenceEqual(stale), "diagnostic records retain exact source and identity");
                Check(here.ScanIssue.German != away.ScanIssue.German &&
                      here.ScanIssue.English != away.ScanIssue.English, "edition-specific advice in both languages");
                Check(scan.All(p => p.ScanIssue.German.Contains("Classic") && p.ScanIssue.English.Contains("Classic")
                            && !p.ScanIssue.German.Contains(Away) && !p.ScanIssue.English.Contains(Away)),
                      "either selection identifies the affected edition without exposing the stale path");
                foreach (var item in scan)
                    Check(Reject("diagnostic merge", () => Records.Merge(agent, item)) == item.ScanIssue,
                          "merge rejects the entire shared file");
                Check(bytes.SequenceEqual(original) && agent.SequenceEqual(originalAgent), "inputs unchanged");
            }

            var several = Records.ReadForScan(Join(stale, retail, era, forever), Root);
            Check(several.Count == 4 && several.All(p => p.ScanIssue is PathConflict) &&
                  several.Single(p => p.PathMatches).Code == "wow", "several stale paths");
            Check(Records.ReadForScan(Join(stale, era), Root).All(p => !p.PathMatches &&
                  p.ScanIssue is PathConflict && p.Root == Root), "no matching root");
            var healthy = Records.ReadForScan(Join(retail, classic), "z:/fixture/suite/");
            Check(healthy.Count == 2 && healthy.All(p => p.ScanIssue == null && p.PathMatches),
                  "matching roots stay writable");
            byte[] linked = Records.Merge(agent, healthy.First());
            Check(Records.Merge(linked, healthy.First()) == null, "healthy scan stays idempotent");
            Check(Reject("already linked diagnostic", () => Records.Merge(linked, several[1])) is PathConflict,
                  "scan block precedes linked status");

            Reject("single wrapped mismatch", () => Records.ReadForScan(stale, Root));
            Reject("standalone mismatch", () => Records.ReadForScan(Game("live", "wow", "_retail_", Away), Root));
            Reject("truncated after stale", () => Records.ReadForScan(Join(stale, retail).Take(
                stale.Length + retail.Length - 1).ToArray(), Root));
            Reject("duplicate code", () => Records.ReadForScan(Join(classic, stale), Root));
            Reject("duplicate id", () => Records.ReadForScan(Join(stale,
                Field(1, Game("CLASSIC", "wow", "_retail_"))), Root));
            Reject("extra platform", () => Records.ReadForScan(Join(stale, retail, Field(1, Game("agent", "agent"))), Root));
            Reject("non-WoW game", () => Records.ReadForScan(Join(stale, Field(1, Game("other", "ex"))), Root));
            Reject("unknown WoW code", () => Records.ReadForScan(Join(stale, Field(1, Game("test", "wowt", "_test_"))), Root));
            Reject("wrong edition folder", () => Records.ReadForScan(Join(stale,
                Field(1, Game("live", "wow", "_forever_"))), Root));
            Reject("incomplete edition", () => Records.ReadForScan(Join(stale,
                Field(1, Game("live", "wow", "_retail_", Root, false))), Root));
            Reject("invalid saved path", () => Records.ReadForScan(Join(retail,
                Field(1, Game("era", "wow_classic_era", "_classic_era_", @"\\host\share"))), Root));
        }

        private static void Run()
        {
            DuplicateChecks();
            byte[] raw = Game("example", "ex");
            byte[] wrapped = Field(1, raw);
            Product game = Records.ReadGames(raw, "z:/fixture/suite/").Single();
            Check(game.Id == "example" && game.Code == "ex" && game.Root == Root &&
                  game.Build == "9.0.4.0.76543" && game.Folder == "_main_", "standalone metadata");
            Check(game.Record.SequenceEqual(wrapped), "standalone envelope");
            byte[] other = Field(1, Game("alternate", "al", null));
            var shared = Records.ReadGames(Join(other, wrapped), Root);
            Check(shared.Count == 2 && shared[0].Folder == "" &&
                  shared[1].Record.SequenceEqual(wrapped), "shared folder selection");

            byte[] platform = Join(Field(1, Game("agent", "agent")), Field(1, Game("battle.net", "bna")));
            Check(Records.ReadGames(platform, Root).Count == 0, "platform excluded");
            byte[] prefix = Join(platform, Field(1, Game("third", "th", "_third_")));
            byte[] suffix = Join(new byte[] { 48, 129, 1, 85, 23, 45, 67, 89 },
                                 Text(9, "11111111-2222-4333-8444-555555555555"));
            byte[] database = Join(prefix, suffix);
            SharedWowChecks(database);
            Check(Records.ReadForScan(raw, Root).Single().Record.SequenceEqual(wrapped) &&
                  Records.ReadForScan(Join(other, wrapped), Root).All(p => p.PathMatches && p.ScanIssue == null),
                  "ordinary scan retains standalone and shared games");
            byte[] merged = Records.Merge(database, shared[1]);
            Check(database.SequenceEqual(Join(prefix, suffix)), "input preserved");
            Check(merged.SequenceEqual(Join(prefix, wrapped, suffix)), "only selected install inserted");
            Check(Records.Merge(merged, game) == null, "idempotent merge");
            byte[] both = Records.Merge(merged, shared[0]);
            Check(both.SequenceEqual(Join(prefix, wrapped, other, suffix)), "multiple additions");
            Check(Records.Merge(both, game) == null && Records.Merge(both, shared[0]) == null,
                  "both recognized");

            byte[] active = Join(database, Text(2, "pending"));
            Reject("pending operation", () => Records.Merge(active, game), true);
            Check(Records.Merge(Join(merged, Text(2, "pending")), game) == null, "linked during update");
            Reject("wrong root", () => Records.ReadGames(raw, @"Z:\Other"));
            Reject("unsafe folder", () => Records.ReadGames(Game("example", "ex", ".."), Root));
            Reject("unsafe path", () => Records.ReadGames(Game("example", "ex", path: @"Z:\..\Suite"), Root));
            Reject("duplicate local", () => Records.ReadGames(Join(wrapped, wrapped), Root));
            Reject("duplicate central", () => Records.Merge(Join(merged, wrapped), game));
            Check(Reject("conflicting path", () => Records.Merge(Join(database,
                Field(1, Game("example", "ex", path: @"Z:\Other"))), game)) is PathConflict,
                "central path conflict type");
            Reject("conflicting code", () => Records.Merge(Join(database,
                Field(1, Game("example", "other"))), game));
            Reject("conflicting id", () => Records.Merge(Join(database,
                Field(1, Game("other", "ex"))), game));
            Reject("partial install", () => Records.Merge(database,
                Records.ReadGames(Game("example", "ex", complete: false), Root).Single()));
            Reject("truncated local", () => Records.ReadGames(wrapped.Take(wrapped.Length - 1).ToArray(), Root));
            Reject("truncated central", () => Records.Merge(database.Take(database.Length - 1).ToArray(), game));
            Reject("oversized varint", () => Records.ReadGames(Enumerable.Repeat((byte)255, 11).ToArray(), Root));
            Reject("missing platform", () => Records.Merge(suffix, game));
        }

        internal static int Main()
        {
            try
            {
                Run();
                Console.WriteLine("Passed {0} record checks.", checks);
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
