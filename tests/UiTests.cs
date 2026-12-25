using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RealmLink
{
    // MainWindow.Main is the only entry point that attaches the live scan.
    // This runner supplies synthetic records and dismisses every review dialog.
    internal sealed class UiTests
    {
        private readonly MainWindow main = new MainWindow();
        private Window View { get { return main.View; } }
        private ListBox Games { get { return (ListBox)View.FindName("Games"); } }
        private string output;
        private int checks;

        private static Game Entry(string folder, string id, string code, string build, LinkState state,
                                  string edition = "_retail_", Problem issue = null)
        {
            string root = Path.Combine(@"D:\Games", folder);
            var product = new Product(id, code, root, edition, build, new byte[0], true);
            return new Game(root, product, issue) { State = state, FilesVerified = true };
        }

        private static List<Game> Sample(bool linked, bool review = false)
        {
            var state = linked ? LinkState.Linked : LinkState.Missing;
            var mismatch = new PathConflict("Battle.net hat für dieses Spiel bereits einen anderen Pfad gespeichert.",
                                       "Battle.net has already registered a different path for this game.");
            return new List<Game> {
                Entry("World of Warcraft", "wow", "wow", "12.1.7.71586", state),
                Entry("Overwatch", "prometheus", "pro", "2.25.1.0.155284", LinkState.Linked, ""),
                Entry("Call of Duty", "auks", "auks", "4.3.0.30137993",
                      review ? LinkState.Blocked : LinkState.Linked, "", issue: review ? mismatch : null),
                Entry("World of Warcraft", "wow_classic_era", "wow_classic_era", "1.15.9.71313",
                      LinkState.Linked, "_classic_era_"),
                Entry("World of Warcraft", "wowf", "wowf", "1.60.1.71542", state, "_forever_")
            };
        }

        private void Check(bool success, string description)
        {
            if (!success) throw new InvalidOperationException(description);
            checks++;
        }

        private bool Visible(string name) { return ((FrameworkElement)View.FindName(name)).IsVisible; }
        private string Text(string name) { return ((TextBlock)View.FindName(name)).Text; }
        private Button ButtonNamed(string name) { return (Button)View.FindName(name); }

        private static string Field(object item, string property)
        {
            return (string)item.GetType().GetProperty(property).GetValue(item, null);
        }

        private string Detail(string name)
        {
            return Field(((ContentControl)View.FindName(name)).Content, "Detail");
        }

        private void Press(Key key)
        {
            // Route keys only within this off-screen test window. Never rescan real folders.
            if (key == Key.F5 && !Visible("Shade")) throw new InvalidOperationException("F5 outside a dialog");
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(View), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            View.RaiseEvent(args);
            Layout();
            Check(args.Handled, "handled " + key);
        }

        private void Layout()
        {
            View.UpdateLayout();
            View.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
            View.UpdateLayout();
        }

        private void Click(string name)
        {
            var button = (Button)View.FindName(name);
            var root = (FrameworkElement)View.Content;
            var bounds = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
            var viewport = new Rect(root.RenderSize);
            viewport.Inflate(1, 1); // Allow layout rounding at fractional display scales.
            Check(button.IsVisible && button.IsEnabled && bounds.Width > 0 && bounds.Height > 0 &&
                  viewport.Contains(bounds), name + " is available within the window");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout();
        }

        private void Render(List<Game> items, int selected, bool de)
        {
            // Only the production scan loads game icons. These records never touch the disk.
            main.Render(items, selected < 0 ? null : items[selected].Key, de);
            Layout();
            Check(Games.Items.Count == items.Count && Games.SelectedIndex == selected, "selected game after render");
            Check(Visible("Empty") == (selected < 0) && Visible("Details") == (selected >= 0), "library layout");
            Check(Text("AddLabel") == (de ? "Ordner hinzufügen" : "Add folder"), "localized folder action");
            Check(!Visible("Shade") && Text("Headline").Length > 0 && Text("Summary").Length > 0, "library ready");
        }

        private void Capture(string state, bool de)
        {
            if (output == null) return;
            var bitmap = new RenderTargetBitmap((int)(View.ActualWidth * 1.5), (int)(View.ActualHeight * 1.5),
                                                144, 144, PixelFormats.Pbgra32);
            bitmap.Render((Visual)View.Content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0)));
            string target = Path.Combine(output, state + (de ? "-de.png" : "-en.png"));
            using (var file = File.Create(target)) encoder.Save(file);
        }

        private void LibraryChecks(bool de)
        {
            var items = Sample(false);
            Render(items, 0, de);
            string reconnect = de ? "Verknüpfen" : "Reconnect";
            Check(Visible("All") && Text("ActionLabel") == reconnect, "two unambiguous entries");
            Capture("missing", de);

            Click("All");
            Check(Visible("Shade") && Visible("Confirm") && !Games.IsEnabled, "modal review");
            Check(Text("DialogData").Contains("_retail_") && Text("DialogData").Contains("_forever_") &&
                  !Text("DialogData").Contains("Overwatch"), "review lists only missing installations");
            Check((string)((Button)View.FindName("Dismiss")).Content == (de ? "Abbrechen" : "Cancel"),
                  "localized cancel action");
            Capture("dialog", de);
            Click("Dismiss");
            Check(!Visible("Shade") && Games.IsEnabled && Games.SelectedIndex == 0, "cancel returns to selection");

            Render(Sample(true), 0, de);
            Check(!Visible("All") && Text("ActionLabel") != reconnect, "linked game has no repair action");
            Capture("linked", de);

            var blocked = Sample(true, true);
            Render(blocked, 2, de);
            Check(Detail("Third").Contains(de ? "anderen Ordner" : "different folder") &&
                  Text("Advice").Contains(de ? "Spiel finden" : "Locate the game") && Text("ActionLabel") != reconnect,
                  "conflicting path shows both cause and remedy");
            Check(((TextBlock)View.FindName("Summary")).ActualHeight < 25 && !Text("Summary").Contains("0"),
                  "omit empty groups and fit the review summary on one line");
            Capture("review", de);

            Render(new List<Game>(), -1, de);
            Check(!Visible("All") && Visible("EmptyScan") && Text("EmptyBody").Length > 0, "empty library guidance");
            Capture("empty", de);

            items[4].State = LinkState.Linked;
            Render(items, 0, de);
            Check(!Visible("All") && Text("ActionLabel") == reconnect, "single repair has no bulk action");
            items[4].State = LinkState.Missing;
            items.Add(Entry("Another copy", "other", "WOWF", "1.60.1.71542", LinkState.Missing, "_forever_"));
            Library.MarkDuplicateCopies(items);
            Render(items, 4, de);
            Check(!Visible("All") && Text("ActionLabel") == reconnect, "ambiguous copies require manual choice");
        }

        private void SmallWindowChecks()
        {
            View.Width = 900;
            View.Height = 640;
            var items = Sample(false);
            string folder = Path.Combine("Bibliothek Süd", new string('a', 92), new string('b', 84), "World of Warcraft");
            items.Add(Entry(folder, "wow_classic", "wow_classic", "1.15.9.71313", LinkState.Missing, "_classic_"));
            Render(items, 0, true);
            int selected = items.Count - 1;
            Games.SelectedIndex = selected;
            Layout();
            for (int i = 0; i < 4; i++)
            {
                Click("Language");
                Check(Text("AddLabel") == (i % 2 == 0 ? "Add folder" : "Ordner hinzufügen"), "language changed");
                Check(Games.SelectedIndex == selected, "language switch keeps the selected edition");
            }
            Click("Action");
            string path = Path.Combine(items[selected].Root, items[selected].Product.Folder);
            Check(Visible("Shade") && Text("DialogData").Contains(path), "full selected path in single review");
            Check(!Text("DialogData").Contains("_forever_"), "other missing editions are excluded");
            Click("Dismiss");
            Check(!Visible("Shade") && Games.SelectedIndex == selected, "single review cancelled");
            foreach (bool de in new[] {true, false})
            {
                var many = Enumerable.Range(1,12).Select(i => Entry(Path.Combine("Games " + i, folder),
                    "id" + i, "code" + i, "1.0", LinkState.Missing, "")).ToList();
                Render(many, 0, de);
                var first = (ListBoxItem)Games.ItemContainerGenerator.ContainerFromIndex(0);
                Check(AutomationProperties.GetName(first).Contains(many[0].Root), "screen reader gets full path");
                ButtonNamed("All").Focus();
                Click("All");
                var list = (ScrollViewer)View.FindName("DialogList");
                Check(list.ScrollableHeight > 0 && list.Focusable && Text("DialogData").Contains(many.Last().Root),
                      "long list fully available via keyboard");
                ButtonNamed("Dismiss").MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                var focused = Keyboard.FocusedElement as FrameworkElement;
                Check(list.IsKeyboardFocusWithin, "Tab wraps to scrollable list, focus was on " +
                      (focused == null ? "nothing" : focused.GetType().Name + " " + focused.Name));
                list.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
                Check(ButtonNamed("Dismiss").IsFocused, "Shift+Tab wraps to cancel");
                list.ScrollToEnd();
                Layout();
                Check(list.VerticalOffset > 0, "end of selection reachable");
                Press(Key.Escape);
                Check(ButtonNamed("All").IsFocused, "batch focus restored");
                Click("All");
                Check(list.VerticalOffset == 0, "review reopens at first folder");
                Press(Key.Escape);

                var odd = Entry(new string('W', 179), "test", "test", "1.0", LinkState.Blocked, "",
                    new UnknownLayout("Unbekannte Ordnerstruktur.", "Unknown folder structure."));
                odd.FilesVerified = false;
                Render(new List<Game>{odd}, 0, de);
                Click("Action");
                var message = (ScrollViewer)View.FindName("DialogMessage");
                Check(message.ScrollableHeight > 0 && message.Focusable && Text("DialogData") == odd.Root,
                      "long heading scrolls without displacing actions");
                message.ScrollToEnd();
                Layout();
                Check(message.VerticalOffset > 0, "long message can be read to the end");
                Click("Dismiss");
                Click("Action");
                Check(message.VerticalOffset == 0, "long help reopens at heading");
                Press(Key.Escape);

                var three = Sample(false, true);
                Render(three, 2, de);
                Check(((TextBlock)View.FindName("Summary")).ActualHeight < 25,
                      "summary with all three states fits on one line");
                Capture("compact", de);
                Click("Action");
                Check(Text("DialogInfo").Contains(three[2].Issue.Local(de)) && message.VerticalOffset == 0,
                      "compact window keeps localized diagnosis");
                Capture("conflict", de);
                Click("Dismiss");
                Games.SelectedIndex = -1;
                Layout();
                Check(!Visible("Details") && Text("ActionLabel") == Text("AddLabel"), "no stale reconnect action");
            }
        }

        private void InteractionChecks()
        {
            var items = Sample(true);
            items[2].State = LinkState.Missing;
            main.Render(items, null, true);
            Layout();
            Check(Games.SelectedIndex == 2, "start with a missing record");
            Check(((FrameworkElement)View.FindName("Root")).ActualHeight == 704, "the design fills its viewport");
            var action = (Button)View.FindName("Action");
            action.Focus();
            Click("Action");
            Check(((Button)View.FindName("Dismiss")).IsFocused, "review focuses cancel");
            Click("Dismiss");
            Check(action.IsFocused, "return focus to previous action");
            items[2].Issue = new Pending();
            Render(items, 2, true);
            Check(Text("Advice").Contains("Neu prüfen") && Text("Intro") == "Aktion ausstehend",
                  "pending status and next action are visible");
            var broken = new Game(@"D:\Games\Example", null, new Problem("Lesefehler", "Read error"));
            Render(new List<Game>{broken}, 0, true);
            var content = ((ContentControl)View.FindName("First")).Content;
            Check((string)content.GetType().GetProperty("Result").GetValue(content, null) == "Nicht geprüft",
                  "an unverified folder never displays a success state");
            main.ApplyTheme(true);
            Render(items, 1, false);
            var scene = (Border)View.FindName("Scene");
            Check(scene.Background == SystemColors.WindowBrush && View.Foreground == SystemColors.WindowTextBrush,
                  "contrast mode respects the Windows colors and removes artwork");
            Check(View.Resources["Hover"] == Brushes.Transparent, "hover does not cover the high-contrast accent");
            main.ApplyTheme(false);
            Check(scene.Background is ImageBrush, "re-enable artwork in the default theme");
        }

        private void PendingAndCopies(bool de)
        {
            var items = Sample(false);
            items[0].Issue = new Pending();
            Render(items, 0, de);
            string next = de ? "Nächste Schritte" : "Next steps";
            Check(!Visible("All") && Text("ActionLabel") == next, "pending record cannot be reconnected");
            Check(Text("Summary").Contains(de ? "ausstehend" : "pending") &&
                  Text("Intro") == (de ? "Aktion ausstehend" : "Action pending"), "pending in rail and title");
            Check(Field(Games.Items[0], "Description").Contains(Text("Intro")), "accessible pending label");
            Capture("pending", de);
            Click("Action");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains("F5"), "pending steps cannot be confirmed");
            Press(Key.F5);
            Check(Visible("Shade") && !Visible("ScanProgress"), "no rescan behind the dialog");
            Press(Key.Escape);
            items[1].State = LinkState.Missing;
            Render(items, 0, de);
            Click("All");
            Check(!Text("DialogData").Contains("Retail") && Text("DialogData").Contains("Overwatch") &&
                Text("DialogData").Contains("Forever"), "batch omits pending entries");
            Click("Dismiss");
            items.Add(Entry(@"Archiv\World of Warcraft", "wow", "wow", "12.1.7.71586", LinkState.Missing,
                            issue: new Pending()));
            Library.MarkDuplicateCopies(items);
            Render(items, 0, de);
            Check(items[0].HasMultipleCopies && items[0].HasPendingOperation && Text("ActionLabel") == next,
                  "duplicate warning cannot mask pending action");
            Click("Action");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains("F5") &&
                Text("DialogInfo").Contains(items[0].Issue.Local(de)), "show both causes");
            Click("Dismiss");
            items = Sample(false);
            items[1].State = LinkState.Missing;
            items.Add(Entry(@"Archiv\World of Warcraft", "wow", "wow", "12.1.7.71586", LinkState.Missing));
            Library.MarkDuplicateCopies(items);
            Render(items, 5, de);
            Check(Field(Games.Items[0], "Sub") != Field(Games.Items[5], "Sub"), "distinguish copies on same drive");
            Capture("copies", de);
            Click("All");
            Check(!Text("DialogData").Contains("Retail") && !Text("DialogData").Contains("Archiv") &&
                  Text("DialogData").Contains("Overwatch") && Text("DialogData").Contains("Forever"),
                  "batch skips both ambiguous copies");
            Click("Dismiss");
            foreach (int i in new[]{0,5})
            {
                Games.SelectedIndex = i;
                Layout();
                Click("Action");
                Check(Text("DialogHeading").Contains(de ? "Kopie" : "copy") && Visible("Confirm") &&
                      Text("DialogData").Contains(items[i].Root) && !Text("DialogData").Contains(items[5-i].Root),
                      "only the selected copy appears for confirmation");
                Click("Dismiss");
            }
        }

        private void Guides(bool de)
        {
            var items = Sample(true);
            string[] hints = de ? new[] { "Spielversion", "Steam", "Dateien verwalten" } :
                                  new[] { "Game Version", "Steam", "Manage Files" };
            for (int i = 0; i < hints.Length; i++)
            {
                Render(items, i, de);
                Check(Detail("Third") == (de ? "Der Spielordner ist in Battle.net eingetragen" :
                                              "Battle.net has this folder on record"), "record only, no launcher claim");
                ButtonNamed("Action").Focus();
                Press(Key.F1);
                Check(Text("DialogInfo").Contains(hints[i]) && !Visible("Confirm"), "game-specific offline instructions");
                Check(Text("DialogData") == Detail("First"), "help includes full installation folder");
                if (i == 2) Check(Text("DialogInfo").Contains(de ? "Aktivierung" : "activation"), "license guidance");
#if STORE
                Check(!Visible("More") && View.FindName("Support") == null, "store version stays offline");
#else
                string slug = new[] { "wow", "overwatch", "call-of-duty" }[i];
                string expected = "https://realmlink.de/" + (de ? "battle-net-erkennt-" + slug + "-nicht" :
                                                              "battle-net-not-detecting-" + slug);
                Check(Visible("More") && (string)ButtonNamed("More").ToolTip == expected,
                      "only the fixed localized public guide is offered");
#endif
                if (i == 2) Capture("guide-cod", de);
                Press(Key.Escape);
                Check(ButtonNamed("Action").IsFocused && !Visible("Shade"), "Escape restores focus");
            }
            Render(new List<Game>(), -1, de);
            Click("Help");
            Check(Text("DialogInfo").Contains(".product.db") && Text("DialogInfo").Contains("_classic_") &&
                  !Visible("DialogList") && !Visible("Confirm"), "root folder explained without a game");
#if !STORE
            foreach (string value in new[] { null, "wow_classic", "wowf", @"D:\private", "pro?key=private", "x/y" })
                Check(MainWindow.HelpUrl(value, de) == "https://realmlink.de/" + (de ? "spiele" : "games"),
                    "unknown input cannot enter the help address");
#endif
            Click("Dismiss");
            var blocked = Sample(true, true);
            Render(blocked, 2, de);
            Click("Action");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains(blocked[2].Issue.Local(de)) &&
                Text("DialogInfo").Contains(de ? "Laufwerk" : "drive"), "saved path conflict and remedy");
            Click("Dismiss");
            var other = Entry("Example", "custom", "custom", "1.2.3", LinkState.Blocked, "",
                              new UnknownLayout("Unbekannte Ordnerstruktur.", "Unknown folder structure."));
            other.FilesVerified = false;
            Render(new List<Game>{other}, 0, de);
            Click("Action");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains(other.Issue.Local(de)) &&
                Text("DialogInfo").Contains(".product.db") && !Text("DialogInfo").Contains("WoW"), "unrecognized game layout");
            Click("Dismiss");
            other.State = LinkState.Missing;
            other.Issue = null;
            other.FilesVerified = true;
            Render(new List<Game>{other}, 0, de);
            string basic = de ? "Nur Basisprüfung" : "Basic check only";
            Check(Detail("Second").Contains(basic), "basic verification clearly identified");
            Click("Action");
            Check(Text("DialogData").Contains(basic), "basic check shown at confirmation");
            Click("Dismiss");
            var sc = Entry("StarCraft II", "s2", "s2", "5.0.15.54321", LinkState.Blocked, "",
                new UnknownLayout("Wähle den StarCraft-II-Ordner mit „Support64“ und „Versions“.",
                                  "Select the StarCraft II folder containing Support64 and Versions."));
            sc.FilesVerified = false;
            Render(new List<Game>{sc}, 0, de);
            Click("Action");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains("Support64") &&
                  Text("DialogInfo").Contains("Versions") && Text("DialogInfo").Contains(".product.db") &&
                  !Text("DialogInfo").Contains("WoW"), "StarCraft II layout assistance");
            Click("Dismiss");
            items[2].State = LinkState.Missing;
            Render(items, 2, de);
            Click("Help");
            Check(!Visible("Confirm") && Text("DialogInfo").Contains(hints[2]) &&
                Text("DialogInfo").Contains(de ? "Lizenz" : "license"), "registration cannot activate content");
            Press(Key.Escape);
        }

        private void EditionChecks(bool de)
        {
            var items = Sample(false);
            string root = items[0].Root;
            var products = items.Where(g => g.Root == root).Select(g => g.Product);
            string chosen = MainWindow.SelectionKey(products, root, root + @"\_CLASSIC_ERA_\");
            main.Render(items, chosen, de);
            Layout();
            Check(Games.SelectedIndex == 3 && Detail("First").EndsWith("_classic_era_"), "keep the chosen edition");
            Check(MainWindow.SelectionKey(products, root, root) == root, "root selection stays at root");
            string issue = de ? "Diese Edition verweist auf einen anderen Ordner." : "This edition points to another folder.";
            var conflict = new PathConflict(issue, issue);
            var product = new Product("wow", "wow", root, "_retail_", "1.2", new byte[0], true, conflict, false);
            Render(new List<Game>{new Game(root, product, conflict)}, 0, de);
            Check(Detail("First") == root && !Detail("Second").Contains("1.2") && Text("Advice") == issue,
                  "do not present an unverified edition path or build as local");
            Check(Detail("Third") == (de ? "Eintrag nicht geprüft" : "Record not verified"),
                  "local conflict never implies a central database match");
            Click("Action");
            Check(Text("DialogData") == root && !Visible("Confirm"), "mismatched paths stay blocked");
            Click("Dismiss");
            var peers = new[] { @"A\Live", @"A\Test", @"B\Live", @"B\Test" }
                .Select(p => Entry(p + @"\World of Warcraft", "wow", "wow", "2.0", LinkState.Missing)).ToList();
            Library.MarkDuplicateCopies(peers);
            Render(peers, 0, de);
            Check(Games.Items.Cast<object>().Select(r => Field(r, "Sub")).Distinct().Count() == 4,
                  "matching parent names get distinct copy labels");
        }

        private void Run(string directory)
        {
            if (directory != null) output = Directory.CreateDirectory(directory).FullName;
            View.WindowStartupLocation = WindowStartupLocation.Manual;
            View.ShowInTaskbar = false;
            View.ShowActivated = false;
            View.Left = View.Top = -20000;
            View.Width = 1024;
            View.Height = 704;
            View.Show();
            try
            {
                LibraryChecks(true);
                LibraryChecks(false);
                InteractionChecks();
                foreach (bool de in new[] {true, false})
                {
                    PendingAndCopies(de);
                    Guides(de);
                    EditionChecks(de);
                }
                SmallWindowChecks();
                Console.WriteLine("Passed {0} WPF checks.", checks);
            }
            finally { View.Close(); }
        }

        [STAThread]
        internal static int Main(string[] args)
        {
            if (args.Length != 0 && (args.Length != 2 || args[0] != "--screens"))
            {
                Console.Error.WriteLine("Usage: test.cmd [--screens <directory>]");
                return 2;
            }
            if (StorageTests.Main() != 0) return 1;
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                try { new UiTests().Run(args.Length == 0 ? null : args[1]); }
                finally { app.Shutdown(); }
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
