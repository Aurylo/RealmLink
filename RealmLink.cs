using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("RealmLink")]
[assembly: AssemblyProduct("RealmLink")]
[assembly: AssemblyDescription("Local recovery for missing Battle.net game registrations")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]

namespace RealmLink
{
    internal sealed class MainWindow
    {
        internal readonly Window View;
        private readonly ListBox games;
        private readonly Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        private readonly Store store = new Store(Paths.Database, Paths.Backups, Paths.Busy);
        private readonly HashSet<string> extra = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<Game> library = new List<Game>();
        private bool de = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        private bool writing, scanning, modal;
        private CancellationTokenSource waiting;
        private Action confirm, more;
        private Game Current { get { return games.SelectedItem == null ? null : ((Row)games.SelectedItem).Item; } }
        private string T(string german, string english) { return de ? german : english; }
        private TControl Get<TControl>(string name) where TControl : FrameworkElement
        {
            return (TControl)View.FindName(name);
        }
        private Button Btn(string name) { return Get<Button>(name); }
        private void Label(string name, string text) { Get<TextBlock>(name).Text = text; }
        private static Visibility Show(bool value) { return value ? Visibility.Visible : Visibility.Collapsed; }

        [STAThread]
        private static void Main()
        {
            bool owns;
            using (var single = new Mutex(true, @"Local\RealmLink.Desktop.0", out owns))
            {
                if (!owns)
                {
                    MessageBox.Show(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"
                        ? "RealmLink ist bereits geöffnet." : "RealmLink is already open.", "RealmLink");
                    return;
                }
                try
                {
                    var app = new Application();
                    var main = new MainWindow();
                    main.View.ContentRendered += main.OnReady;
                    app.Run(main.View);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Problem.Explain(ex).Local(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de"), "RealmLink");
                }
            }
        }

        private void OnReady(object sender, EventArgs e)
        {
            View.ContentRendered -= OnReady;
            Scan(null);
        }

        internal MainWindow()
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var source = assembly.GetManifestResourceStream("Window.xaml"))
                View = (Window)XamlReader.Load(source);
            using (var icon = assembly.GetManifestResourceStream("RealmLink.ico"))
            {
                var decoder = new IconBitmapDecoder(icon, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                View.Icon = decoder.Frames.OrderBy(f => f.PixelWidth).Last();
                Get<Image>("Brand").Source = View.Icon;
            }
            double factor = Math.Min(1, Math.Min((SystemParameters.WorkArea.Height - 12) / 654,
                                                  (SystemParameters.WorkArea.Width - 12) / 900));
            View.Width = Math.Floor(900 * factor);
            View.Height = Math.Floor(654 * factor);
            games = Get<ListBox>("Games");
            games.SelectionChanged += delegate { if (Current != null) RenderDetails(); };
            Get<Border>("Header").MouseLeftButtonDown += delegate { if (Mouse.LeftButton == MouseButtonState.Pressed) View.DragMove(); };
            Btn("Exit").Click += delegate { View.Close(); };
            Btn("Minimize").Click += delegate { View.WindowState = WindowState.Minimized; };
            Btn("Language").Click += delegate { de = !de; Render(library, Current == null ? null : Current.Key, de); };
            Btn("Support").Click += delegate { Support(); };
            Btn("Action").Click += delegate
            {
                if (Current == null) AddFolder();
                else if (Current.State == LinkState.Missing) Review(new[] { Current });
                else Guide();
            };
            Btn("All").Click += delegate { Review(Eligible()); };
            Btn("Scan").Click += delegate { Scan(Current == null ? null : Current.Key); };
            Btn("Add").Click += delegate { AddFolder(); };
            Btn("History").Click += delegate { History(); };
            Btn("Confirm").Click += delegate { if (confirm != null) confirm(); };
            Btn("More").Click += delegate { if (more != null) more(); };
            Btn("Dismiss").Click += delegate { HideDialog(); };
            View.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && modal && !writing) { HideDialog(); e.Handled = true; }
                if (e.Key == Key.F5 && !modal && !scanning) { Scan(Current == null ? null : Current.Key); e.Handled = true; }
            };
            View.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (writing) e.Cancel = true;
                else if (waiting != null) waiting.Cancel();
            };
            Localize();
            Label("Headline", T("Spiele werden geprüft …", "Checking games…"));
            Label("Summary", T("Lokale Suche läuft …", "Scanning this PC…"));
            Enable(false);
        }

        private sealed class Row
        {
            public BitmapSource Logo { get; set; }
            public Game Item { get; set; }
            public string Title { get; set; }
            public string Sub { get; set; }
            public string Tile { get; set; }
            public string Ink { get; set; }
            public string Initials { get; set; }
            public string Status { get; set; }
            public string Symbol { get; set; }
            public string Tint { get; set; }
            public override string ToString() { return Title + ", " + Sub + ", " + Status; }
        }

        private string Status(LinkState state)
        {
            if (state == LinkState.Linked) return T("Verknüpft", "Connected");
            if (state == LinkState.Missing) return T("Eintrag fehlt", "Link missing");
            return T("Prüfung nötig", "Needs review");
        }

        private static string Tint(LinkState state)
        {
            return state == LinkState.Linked ? "#64D5B6" : state == LinkState.Missing ? "#F3C17B" : "#F19689";
        }

        private static string Symbol(LinkState state)
        {
            return state == LinkState.Linked ? "\uE930" : state == LinkState.Missing ? "\uE71B" : "\uE7BA";
        }

        private Row ToRow(Game game)
        {
            string[] name = game.Name.Split(new[] { " · " }, StringSplitOptions.RemoveEmptyEntries);
            string title = name[0];
            string id = game.Product == null ? "" : game.Product.Code;
            string[] colors = { "#233C54", "#2B3D35", "#383454", "#42372B", "#263F44", "#3B2E43" };
            string[] inks = { "#A4D7FF", "#B6E0B8", "#D1B7FD", "#FFD28C", "#97DDD2", "#EBB9E6" };
            int index = title.Sum(c => (int)c) % colors.Length;
            string initials = String.Concat(title.Split(' ').Where(w => w.Length > 0 && Char.IsUpper(w[0])).Take(2).Select(w => w[0]));
            if (String.IsNullOrEmpty(initials)) initials = title.Substring(0, 1).ToUpperInvariant();
            if (id.StartsWith("wow", StringComparison.OrdinalIgnoreCase))
            {
                title = "World of Warcraft";
                initials = "W";
                index = id == "wow" ? 3 : id == "wowf" ? 2 : 4;
            }
            if (id == "auks") { initials = "CD"; index = 1; }
            if (id == "pro") { initials = "OW"; index = 0; }
            string sub = name.Length > 1 ? name[1] : Status(game.State);
            BitmapSource logo;
            if (!icons.TryGetValue(game.Key, out logo)) icons[game.Key] = logo = GameArt.Load(game.Product);
            return new Row { Item = game, Title = title, Logo = logo, Initials = logo == null ? initials : "", Status = Status(game.State),
                Sub = sub + "   ·   " + game.Root.Substring(0, 2), Tile = logo == null ? colors[index] : "Transparent", Ink = inks[index],
                Tint = Tint(game.State), Symbol = Symbol(game.State) };
        }

        private void Localize()
        {
            Label("LanguageLabel", de ? "DE" : "EN");
            Btn("Language").ToolTip = de ? "Switch to English" : "Auf Deutsch umstellen";
            Btn("Support").ToolTip = T("RealmLink unterstützen · 1 € über PayPal", "Support RealmLink · €1 via PayPal");
            AutomationProperties.SetName(Btn("Support"), Btn("Support").ToolTip.ToString());
            AutomationProperties.SetName(Btn("Language"), Btn("Language").ToolTip.ToString());
            Label("HistoryLabel", T("Sicherungen", "Backups"));
            Label("GamesLabel", T("Spiele", "Games"));
            Label("ScanLabel", T("Neu prüfen", "Rescan"));
            Label("AddLabel", T("Ordner hinzufügen", "Add folder"));
            Btn("Scan").ToolTip = "F5";
            Btn("Exit").ToolTip = T("Schließen", "Close");
            Btn("Minimize").ToolTip = T("Minimieren", "Minimize");
            AutomationProperties.SetName(Btn("Exit"), Btn("Exit").ToolTip.ToString());
            AutomationProperties.SetName(Btn("Minimize"), Btn("Minimize").ToolTip.ToString());
            AutomationProperties.SetName(games, T("Installierte Spiele", "Installed games"));
        }

        private Game[] Eligible()
        {
            return library.Where(g => g.State == LinkState.Missing && (g.Issue == null || g.Issue is Pending)).ToArray();
        }

        private void Enable(bool value)
        {
            foreach (string name in new[] { "Add", "Scan", "Action", "All", "Language", "History", "Games", "Support" })
                Get<FrameworkElement>(name).IsEnabled = value;
        }

        internal void Render(List<Game> items, string key, bool german)
        {
            library = items;
            de = german;
            Localize();
            var rows = items.Select(ToRow).ToList();
            games.ItemsSource = rows;
            games.SelectedItem = rows.FirstOrDefault(r => r.Item.Key == key || r.Item.Root == key) ?? rows.FirstOrDefault();
            if (Current != null) games.ScrollIntoView(games.SelectedItem);
            RenderDetails();
            int linked = items.Count(g => g.State == LinkState.Linked);
            int missing = items.Count(g => g.State == LinkState.Missing);
            int review = items.Count - linked - missing;
            Label("Summary", items.Count == 0 ? T("Keine Spiele gefunden", "No games found") :
                linked + T(" verknüpft", " connected") + "    ·    " + missing + T(" ohne Eintrag", " missing") +
                (review == 0 ? "" : "    ·    " + review + T(" zu prüfen", " to review")));
            int count = Eligible().Length;
            Btn("All").Content = T("Alle verknüpfen", "Reconnect all") + " (" + count + ")";
            Btn("All").Visibility = Show(count > 0);
            Enable(!modal && !scanning);
        }

        private void Check(string name, string glyph, string label, string detail, LinkState state)
        {
            Get<ContentControl>(name).Content = new { Glyph = glyph, Label = label, Detail = detail,
                                                    Tint = Tint(state), Symbol = Symbol(state) };
        }

        private void RenderDetails()
        {
            Game game = Current;
            LinkState state = game == null ? LinkState.Blocked : game.State;
            bool linked = state == LinkState.Linked, missing = state == LinkState.Missing;
            Orbit.Draw(Get<Canvas>("Chart"), game == null ? "#91BFE7" : Tint(state),
                game == null ? "\uE721" : linked ? "\uE73E" : missing ? "\uE71B" : "\uE7BA");
            Label("Headline", game == null ? T("Kein Spiel gefunden", "No games found") : Status(state));
            Label("GameLabel", game == null ? "Battle.net" : game.Name);
            Btn("Action").Content = game == null ? T("Ordner wählen", "Select folder") :
                missing ? T("Verknüpfen", "Reconnect") : T("Nächste Schritte", "Next steps");
            Get<StackPanel>("Details").Visibility = Show(game != null);
            Get<StackPanel>("Empty").Visibility = Show(game == null);
            if (game == null)
            {
                Label("EmptyTitle", T("Spielordner suchen", "Find your game folder"));
                Label("EmptyBody", T("Stelle sicher, dass das Laufwerk angeschlossen ist. Wähle den Ordner mit der Datei .product.db.",
                    "Make sure the drive is connected. Select the folder that contains .product.db."));
                Label("Intro", T("Wähle den Ordner des bereits installierten Spiels.", "Select the folder of your installed game."));
                Label("Advice", T("Bei WoW wählst du den Ordner „World of Warcraft“.", "For WoW, select the World of Warcraft folder."));
                return;
            }
            Label("Intro", linked ? T("Battle.net kennt den Pfad dieser Installation.", "Battle.net has this installation on record.") :
                  missing ? T("Die Spieldateien sind vorhanden. In Battle.net fehlt die Verknüpfung.",
                              "The game is on disk. Its entry is missing in Battle.net.") :
                            T("Diese Installation erfordert eine manuelle Prüfung.", "This installation needs a manual check."));
            var p = game.Product;
            string path = p == null ? game.Root : Path.Combine(game.Root, p.Folder);
            Check("First", "\uE8B7", T("Spielordner", "Game folder"), path, LinkState.Linked);
            string version = p == null ? T("Unbekanntes Format", "Unknown format") : p.Build + "   ·   " + p.Code;
            Check("Second", "\uE9D9", T("Lokale Version", "Local version"), version,
                game.FilesVerified ? LinkState.Linked : LinkState.Blocked);
            string detail = linked ? T("Pfad und Produkt stimmen überein", "Game and installation path match") :
                missing ? T("Installation kann verknüpft werden", "Ready to reconnect") :
                T("Abgleich nicht möglich", "Could not match this installation");
            Check("Third", "\uE71B", T("Battle.net-Eintrag", "Battle.net record"), detail, state);
            Label("Advice", game.Issue != null ? game.Issue.Local(de) : linked ?
                T("Falls „Installieren“ angezeigt wird, starte Battle.net neu und prüfe die Spielversion.",
                  "If you see Install, restart Battle.net and check the selected version.") :
                T("RealmLink sichert die Datenbank vor der Reparatur.", "RealmLink backs up the database before repair."));
        }

        private async void Scan(string key)
        {
            if (scanning) return;
            scanning = true;
            Enable(false);
            Label("Summary", T("Spiele werden geprüft …", "Checking games…"));
            try
            {
                var roots = extra.ToArray();
                var result = await Task.Run(() => Library.Scan(roots));
                icons.Clear();
                Render(result, key, de);
            }
            catch (Exception ex) { Label("Summary", T("Suche angehalten", "Scan stopped")); Error(ex); }
            finally { scanning = false; Enable(!modal); }
        }

        private void AddFolder()
        {
            try
            {
                using (var picker = new Forms.FolderBrowserDialog())
                {
                    picker.ShowNewFolderButton = false;
                    picker.Description = T("Spielordner mit .product.db auswählen", "Choose the game folder containing .product.db");
                    if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                    string root = Library.FindRoot(picker.SelectedPath);
                    if (Records.ReadGames(Paths.Load(Path.Combine(root, ".product.db")), root).Count == 0)
                        throw new Problem("Wähle ein Spielverzeichnis.", "Select a game folder.");
                    extra.Add(root);
                    Scan(root);
                }
            }
            catch (Exception ex) { Error(ex); }
        }

        private void Guide()
        {
            bool linked = Current.State == LinkState.Linked;
            Dialog(Current.Name, linked
                ? T("Der Eintrag ist vorhanden. Beende Battle.net über „Verlassen“ und starte es erneut. Wähle die passende Spielversion und warte, bis alle Updates fertig sind.",
                    "This entry is present. Choose Exit in Battle.net, reopen it, select the matching game version and let updates finish.")
                : T("Prüfe den Pfad und die Spielversion in Battle.net. Nutze „Spiel finden“ für eine vorhandene Installation oder „Scannen und reparieren“ für beschädigte Dateien.",
                    "Check the path and edition in Battle.net. Use Locate the game for an existing installation or Scan and Repair for damaged files."),
                Current.Root, "", null);
        }

        private void Support()
        {
            Dialog(T("RealmLink unterstützen", "Support RealmLink"),
                T("RealmLink ist kostenlos. Wenn dir die App geholfen hat, kannst du über PayPal zum Beispiel 1 € geben.",
                  "RealmLink is free. If it helped you, you can leave a tip of €1 or another amount on PayPal."),
                T("PayPal öffnet sich im Browser. RealmLink übergibt keine Spieldaten. Den Betrag bestätigst du erst bei PayPal.",
                  "PayPal opens in your browser. RealmLink shares no game data. You confirm the amount on PayPal."),
                T("PayPal öffnen", "Open PayPal"), delegate
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo("https://paypal.biz/Aurylo") { UseShellExecute = true });
                        HideDialog();
                    }
                    catch (Exception)
                    {
                        Dialog("PayPal", T("Der Browser konnte nicht geöffnet werden.", "Could not open your browser."), "", "", null);
                    }
                });
        }

        private void Dialog(string title, string info, string data, string ok, Action callback, bool progress = false)
        {
            modal = true;
            Enable(false);
            Label("DialogHeading", title);
            Label("DialogInfo", info);
            Label("DialogData", data);
            Get<ScrollViewer>("DialogList").Visibility = Show(!String.IsNullOrEmpty(data));
            Get<ScrollViewer>("DialogList").ScrollToHome();
            Get<ProgressBar>("Progress").Visibility = Show(progress);
            Btn("Dismiss").Content = callback == null && !progress ? T("Schließen", "Close") : T("Abbrechen", "Cancel");
            Btn("Dismiss").Visibility = Show(!writing);
            Btn("Confirm").Content = ok;
            Btn("Confirm").Visibility = Show(callback != null);
            Btn("More").Visibility = Visibility.Collapsed;
            Get<Border>("Shade").Visibility = Visibility.Visible;
            confirm = callback;
            more = null;
            Btn("Dismiss").Focus();
        }

        private void HideDialog()
        {
            if (writing) return;
            if (waiting != null) waiting.Cancel();
            Get<Border>("Shade").Visibility = Visibility.Collapsed;
            modal = false;
            Enable(!scanning);
            games.Focus();
        }

        private void Error(Exception e)
        {
            Dialog(T("Vorgang angehalten", "Operation stopped"), Problem.Explain(e).Local(de), "", "", null);
        }

        private void History()
        {
            try
            {
                var last = store.Latest();
                string title = T("Sicherungen", "Backups");
                if (last == null)
                {
                    Dialog(title, T("Vor jeder Reparatur erstellt RealmLink eine lokale Sicherung. Bisher gab es keine Reparatur mit dieser App.",
                                    "RealmLink creates a local backup before each repair. No repairs have been made with this app yet."), "", "", null);
                    return;
                }
                Dialog(title, last.Restorable ? T("Du kannst die letzte Verknüpfung rückgängig machen.",
                    "You can undo the most recent repair.") :
                    T("Der aktuelle Stand weicht von der letzten Reparatur ab. Die Wiederherstellung ist gesperrt.",
                      "The database has changed since the last repair. Restore is disabled."),
                    last.Date.ToString("g", CultureInfo.CurrentCulture) + "   ·   " + last.Summary,
                    T("Rückgängig", "Undo repair"), last.Restorable ? (Action)(() => Begin(null, last)) : null);
                Btn("More").Visibility = Visibility.Visible;
                Btn("More").Content = T("Ordner öffnen", "Open folder");
                more = delegate
                {
                    try
                    {
                        Paths.RequireLocal(Paths.Backups);
                        if (!Directory.Exists(Paths.Backups)) throw new DirectoryNotFoundException();
                        Process.Start(new ProcessStartInfo(Paths.Backups) { UseShellExecute = true });
                    }
                    catch (Exception ex) { Error(ex); }
                };
            }
            catch (Exception ex) { Error(ex); }
        }

        private void Review(Game[] selected)
        {
            if (selected.Length == 0) return;
            string data = String.Join("\n\n", selected.Select(g => g.Name + "\n" + Path.Combine(g.Root, g.Product.Folder)));
            Dialog(T("Auswahl verknüpfen?", "Reconnect selection?"),
                T("RealmLink sichert die Battle.net-Datenbank und ergänzt die folgenden Installationen. Beende Battle.net vorher über „Verlassen“.",
                  "RealmLink will back up the Battle.net database and add these installations. Choose Exit in Battle.net first."),
                data, T("Verknüpfen", "Reconnect"), () => Begin(selected.Select(g => g.Product).ToArray(), null));
        }

        private async void Begin(Product[] selection, Snapshot undo)
        {
            var source = new CancellationTokenSource();
            waiting = source;
            string key = Current == null ? null : Current.Key;
            try
            {
                if (Paths.Busy())
                {
                    Dialog(T("Warte auf Battle.net", "Waiting for Battle.net"),
                        T("Wähle im Battle.net-Menü „Verlassen“. Sobald auch der Update-Agent beendet ist, geht es automatisch weiter.",
                          "Choose Exit in the Battle.net menu. RealmLink continues automatically once the Update Agent closes."),
                          "", "", null, true);
                    while (Paths.Busy()) await Task.Delay(750, source.Token);
                    await Task.Delay(700, source.Token);
                }
                source.Token.ThrowIfCancellationRequested();
                writing = true;
                Dialog(T("Datenbank wird geprüft …", "Checking database…"),
                       T("Änderungen werden überprüft.", "Verifying changes."), "", "", null, true);
                string info;
                if (undo == null)
                {
                    int count = await Task.Run(() => store.Connect(selection));
                    info = count == 0 ? T("Die Einträge sind bereits vorhanden.", "The entries already exist.") :
                        T("Neue Einträge in Battle.net", "New Battle.net records") + "  ·  " + count + "\n" +
                        T("Die Sicherung findest du unter „Sicherungen“.", "The previous state is available under Backups.");
                }
                else
                {
                    await Task.Run(() => store.Undo(undo));
                    info = T("Die letzte Änderung wurde rückgängig gemacht.", "The latest repair has been undone.");
                }
                writing = false;
                info += T("\nÖffne Battle.net und prüfe die Spielversion.", "\nReopen Battle.net and check the game version.");
                Dialog(T("Abgeschlossen", "Done"), info, store.Warning == null ? "" : store.Warning.Local(de), "", null);
                Btn("Dismiss").Content = T("Schließen", "Close");
                Scan(key);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { writing = false; Error(e); Scan(key); }
            finally
            {
                if (waiting == source) waiting = null;
                source.Dispose();
            }
        }
    }
}
