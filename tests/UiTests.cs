using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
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
            var mismatch = new Problem("Battle.net hat für dieses Spiel bereits einen anderen Pfad gespeichert.",
                                       "Battle.net has already registered a different path for this game.");
            return new List<Game> {
                Entry("World of Warcraft", "wow", "wow", "12.1.7.71586", state),
                Entry("Overwatch", "prometheus", "pro", "2.25.1.0.155284", LinkState.Linked),
                Entry("Call of Duty", "auks", "auks", "4.3.0.30137993",
                      review ? LinkState.Blocked : LinkState.Linked, issue: review ? mismatch : null),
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
            var bitmap = new RenderTargetBitmap(1536, 1056, 144, 144, PixelFormats.Pbgra32);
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
            Check(Text("Advice").Contains(blocked[2].Issue.Local(de)) && Text("ActionLabel") != reconnect,
                  "conflicting path shows the localized cause");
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
            Check(Text("Advice") == items[2].Issue.Local(true), "pending steps are visible");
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
            main.ApplyTheme(false);
            Check(scene.Background is ImageBrush, "re-enable artwork in the default theme");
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
