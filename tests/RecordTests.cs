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
                                   string path = Root, bool complete = true)
        {
            byte[] settings = Text(1, path);
            if (folder != null) settings = Join(settings, Text(13, folder));
            byte[] flags = { 8, 1, 16, 1, 24, (byte)(complete ? 1 : 0) };
            byte[] install = Join(flags, Text(7, "9.0.4.0.76543"));
            // Deliberately include a long unknown field to exercise multi-byte lengths.
            return Join(Text(1, id), Text(2, code), Field(3, settings),
                        Field(4, Field(1, install)), Text(15, new string('x', 142)));
        }

        private static void Check(bool success, string name)
        {
            if (!success) throw new InvalidOperationException(name);
            checks++;
        }

        private static void Reject(string name, Action operation, bool pending = false)
        {
            try { operation(); }
            catch (Problem error)
            {
                Check((error is Pending) == pending, name + " (wrong error)");
                return;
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
            Check(sameCode.Issue != null && !(sameCode.Issue is Pending), "shared code overrides pending status");
            Check(new[] { first, sameId, sameCode }.All(g => g.State == LinkState.Missing),
                  "ambiguous copies remain individually selectable");
            Check(unique.Issue == null && updating.Issue is Pending, "ID and code use separate namespaces");
            Check(unreadable.Issue.English == "Error", "unreadable manifest retains its original problem");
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
            Reject("conflicting path", () => Records.Merge(Join(database,
                Field(1, Game("example", "ex", path: @"Z:\Other"))), game));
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
