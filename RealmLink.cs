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
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("RealmLink")]
[assembly: AssemblyProduct("RealmLink")]
[assembly: AssemblyDescription("Local recovery for missing Battle.net game registrations")]
[assembly: AssemblyVersion("0.3.0.0")]
[assembly: AssemblyFileVersion("0.3.0.0")]

namespace RealmLink
{
    internal sealed class MainWindow
    {
        internal readonly Window View;
        private readonly ListBox games;
        private Dictionary<string, BitmapSource> icons = new Dictionary<string, BitmapSource>();
        private readonly Store store = new Store(Paths.Database, Paths.Backups, Paths.Busy);
        private readonly HashSet<string> extra = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<Game> library = new List<Game>();
        private bool de = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        private bool writing, scanning, modal;
        private UIElement restoreFocus;
        private readonly Brush scene;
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
            using (var stream = assembly.GetManifestResourceStream("Portal.png"))
            {
                var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                scene = new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
                scene.Freeze();
            }
            Label("Version", assembly.GetName().Version.ToString(3));
            ConfigureWindow();
            games = Get<ListBox>("Games");
            games.SelectionChanged += delegate { RenderDetails(); };
            Btn("Exit").Click += delegate { View.Close(); };
            Btn("Minimize").Click += delegate { View.WindowState = WindowState.Minimized; };
            Btn("Maximize").Click += delegate
            {
                View.WindowState = View.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
            Btn("EmptyScan").Click += delegate { Scan(null); };
            Btn("Language").Click += delegate { de = !de; Render(library, Current == null ? null : Current.Key, de); };
#if !STORE
            Btn("Support").Click += delegate { Support(); };
#endif
            Btn("Action").Click += delegate
            {
                if (Current == null) AddFolder();
                else if (CanReconnect(Current)) Review(new[] { Current });
                else Guide();
            };
            Btn("All").Click += delegate { Review(Eligible()); };
            Btn("Scan").Click += delegate { Scan(Current == null ? null : Current.Key); };
            Btn("Add").Click += delegate { AddFolder(); };
            Btn("History").Click += delegate { History(); };
            Btn("Help").Click += delegate { Guide(); };
            foreach (string name in new[] { "DialogMessage", "DialogList" })
            {
                var viewer = Get<ScrollViewer>(name);
                viewer.ScrollChanged += delegate { viewer.Focusable = viewer.ScrollableHeight > 0; };
            }
            Btn("Confirm").Click += delegate { if (confirm != null) confirm(); };
            Btn("More").Click += delegate { if (more != null) more(); };
            Btn("Dismiss").Click += delegate { HideDialog(); };
            View.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && modal && !writing) { HideDialog(); e.Handled = true; }
                if (e.Key != Key.F1 && e.Key != Key.F5) return;
                e.Handled = true;
                if (modal || scanning || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
                if (e.Key == Key.F1) Guide();
                else Scan(Current == null ? null : Current.Key);
            };
            View.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (writing) e.Cancel = true;
                else if (waiting != null) waiting.Cancel();
            };
            Localize();
            Get<Grid>("Rail").Visibility = Visibility.Collapsed;
            Label("GameLabel", "Battle.net");
            Label("Headline", T("Spiele werden geprüft …", "Checking games…"));
            Label("Summary", T("Lokale Suche läuft …", "Scanning this PC…"));
            Enable(false);
        }

        private void ConfigureWindow()
        {
            // Keep native dragging, snapping, resizing and the system menu on a custom title bar.
            WindowChrome.SetWindowChrome(View, new WindowChrome {
                CaptionHeight = 44, ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false
            });
            var area = SystemParameters.WorkArea;
            View.MinWidth = Math.Min(900, area.Width - 12);
            View.MinHeight = Math.Min(640, area.Height - 12);
            View.Width = Math.Min(View.Width, area.Width - 12);
            View.Height = Math.Min(View.Height, area.Height - 12);
            var viewport = Get<Grid>("Host");
            var root = Get<Border>("Root");
            viewport.SizeChanged += delegate
            {
                // Preserve the text size down to the minimum layout. Scale only on smaller desktops.
                double w = viewport.ActualWidth, h = viewport.ActualHeight;
                if (w < 1 || h < 1) return;
                double ratio = Math.Max(1, Math.Max(900 / w, 640 / h));
                root.Width = w * ratio;
                root.Height = h * ratio;
            };
            var pane = Get<Grid>("Pane");
            pane.SizeChanged += delegate
            {
                // In a tall, narrow window the gate must stay to the right of the title.
                pane.RowDefinitions[0].MaxHeight = Math.Min(336, pane.ActualWidth / 2.42);
            };
            View.StateChanged += delegate { Caption(); };
            ApplyTheme(SystemParameters.HighContrast);
            System.ComponentModel.PropertyChangedEventHandler change = delegate(object sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName == "HighContrast")
                {
                    ApplyTheme(SystemParameters.HighContrast);
                    if (!scanning) Render(library, Current == null ? null : Current.Key, de);
                }
            };
            SystemParameters.StaticPropertyChanged += change;
            View.Closed += delegate { SystemParameters.StaticPropertyChanged -= change; };
        }

        private readonly Dictionary<string, Brush> palette = new Dictionary<string, Brush>();
        private bool highContrast;
        internal void ApplyTheme(bool high)
        {
            highContrast = high;
            foreach (string key in new[] { "Page", "Frame", "Card", "Text", "Muted", "Accent", "OnAccent",
                                           "Focus", "Selected", "Line", "Hover" })
            {
                if (!palette.ContainsKey(key)) palette[key] = (Brush)View.Resources[key];
                Brush replacement = SystemColors.WindowTextBrush;
                if (key == "Page" || key == "Card" || key == "Frame" || key == "Selected")
                    replacement = SystemColors.WindowBrush;
                if (key == "Hover") replacement = Brushes.Transparent;
                if (key == "Accent") replacement = SystemColors.HighlightBrush;
                if (key == "OnAccent") replacement = SystemColors.HighlightTextBrush;
                View.Resources[key] = high ? replacement : palette[key];
            }
            View.Foreground = (Brush)View.Resources["Text"];
            View.Background = (Brush)View.Resources["Frame"];
            Get<Border>("Scene").Background = high ? SystemColors.WindowBrush : scene;
            var veil = Get<Border>("Veil");
            if (!palette.ContainsKey("Veil")) palette["Veil"] = veil.Background;
            veil.Background = high ? SystemColors.WindowBrush : palette["Veil"];
            Get<TextBlock>("GameLabel").Foreground = high ? SystemColors.WindowTextBrush :
                new SolidColorBrush(Color.FromRgb(215, 227, 250));
        }

        private void Tip(string name, string text)
        {
            Btn(name).ToolTip = text;
            AutomationProperties.SetName(Btn(name), text);
        }

        private void Caption()
        {
            bool max = View.WindowState == WindowState.Maximized;
            Btn("Maximize").Content = max ? "\uE923" : "\uE922";
            Tip("Maximize", max ? T("Wiederherstellen", "Restore") : T("Maximieren", "Maximize"));
            Get<Grid>("Host").Margin = max ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        }

        private sealed class Row
        {
            public BitmapSource Logo { get; set; }
            public Game Item { get; set; }
            public string Title { get; set; }
            public string Sub { get; set; }
            public string Edition { get; set; }
            public string Tile { get; set; }
            public string Ink { get; set; }
            public string Initials { get; set; }
            public string Status { get; set; }
            public string Symbol { get; set; }
            public string Tint { get; set; }
            public string Description { get { return Title + (Edition == "" ? "" : ", " + Edition) + ", " + Status + "\n" + Folder(Item); } }
        }

        private static string Folder(Game game)
        {
            return game.Product == null || !game.Product.PathMatches ? game.Root : Path.Combine(game.Root, game.Product.Folder);
        }

        private static bool CanReconnect(Game game)
        {
            return game.State == LinkState.Missing && game.Verification != VerificationLevel.None &&
                   !game.HasPendingOperation && (game.Issue == null || game.HasMultipleCopies);
        }

        private string Status(Game game)
        {
            if (game.HasPendingOperation) return T("Aktion ausstehend", "Action pending");
            if (game.HasMultipleCopies && CanReconnect(game)) return T("Kopie auswählen", "Choose a copy");
            if (game.Issue is PathConflict) return T("Pfad prüfen", "Check path");
            if (game.Issue is UnknownLayout) return T("Ordner prüfen", "Check folder");
            return Status(game.State);
        }

        private string Status(LinkState state)
        {
            if (state == LinkState.Linked) return T("Verknüpft", "Connected");
            if (state == LinkState.Missing) return T("Eintrag fehlt", "Link missing");
            return T("Prüfung nötig", "Needs review");
        }

        private string Tint(LinkState state)
        {
            if (highContrast) return SystemColors.WindowTextColor.ToString();
            return state == LinkState.Linked ? "#74DEBC" : state == LinkState.Missing ? "#FFCB80" : "#FFA796";
        }

        private static string Symbol(LinkState state)
        {
            return state == LinkState.Linked ? "\uE930" : state == LinkState.Missing ? "\uE71B" : "\uE7BA";
        }

        private Row ToRow(Game game)
        {
            string[] name = game.Name.Split(new[] { " · " }, 2, StringSplitOptions.None);
            string title = String.IsNullOrWhiteSpace(name[0]) ? game.Name : name[0];
            string id = game.Product == null ? "" : game.Product.Code;
            string[] colors = { "#233C54", "#2B3D35", "#383454", "#42372B", "#263F44", "#3B2E43" };
            string[] inks = { "#A4D7FF", "#B6E0B8", "#D1B7FD", "#FFD28C", "#97DDD2", "#EBB9E6" };
            int index = title.Sum(c => (int)c) % colors.Length;
            string initials = String.Concat(title.Split(' ').Where(w => w.Length > 0 && Char.IsUpper(w[0])).Take(2).Select(w => w[0]));
            if (String.IsNullOrEmpty(initials)) initials = StringInfo.GetNextTextElement(title).ToUpperInvariant();
            if (id.StartsWith("wow", StringComparison.OrdinalIgnoreCase))
            {
                title = "World of Warcraft";
                initials = "W";
                index = id == "wow" ? 3 : id == "wowf" ? 2 : 4;
            }
            if (id == "auks") { initials = "CD"; index = 1; }
            if (id == "pro") { initials = "OW"; index = 0; }
            string edition = name.Length > 1 ? name[1] : "";
            string status = Status(game);
            string sub = edition.Length == 0 ? status : edition;
            string location = game.Root.Substring(0, 2);
            if (game.HasMultipleCopies)
            {
                location = CopyLocation(game);
                if (edition.Length == 0) sub = T("Kopie", "Copy");
            }
            BitmapSource logo;
            icons.TryGetValue(game.Key, out logo);
            return new Row { Item = game, Title = title, Edition = edition, Logo = logo, Initials = logo == null ? initials : "", Status = status,
                Sub = sub + "   ·   " + location, Tile = logo == null ? colors[index] : "Transparent", Ink = inks[index],
                Tint = Tint(game.State), Symbol = game.HasPendingOperation ? "\uE823" : Symbol(game.State) };
        }

        private string CopyLocation(Game game)
        {
            // Use the parent when both game folders have the same name.
            var peers = library.Where(g => g.HasMultipleCopies && g.Product != null &&
                (String.Equals(g.Product.Id, game.Product.Id, StringComparison.OrdinalIgnoreCase) ||
                 String.Equals(g.Product.Code, game.Product.Code, StringComparison.OrdinalIgnoreCase)))
                .Where(g => g.Root.StartsWith(game.Root.Substring(0, 2), StringComparison.OrdinalIgnoreCase)).ToList();
            string drive = game.Root.Substring(0, 2);
            if (peers.Count == 1) return drive;
            bool sameName = peers.All(g => String.Equals(Path.GetFileName(g.Root), Path.GetFileName(game.Root),
                                                          StringComparison.OrdinalIgnoreCase));
            Func<Game, string> leaf = g => Path.GetFileName(sameName ? Path.GetDirectoryName(g.Root) : g.Root);
            string label = leaf(game);
            if (label.Length == 0 || label.Length > 11 ||
                peers.Count(g => String.Equals(leaf(g), label, StringComparison.OrdinalIgnoreCase)) > 1)
                label = (peers.IndexOf(game) + 1) + "/" + peers.Count;
            return drive + " · " + label;
        }

        private void Localize()
        {
            Label("LanguageLabel", de ? "DE" : "EN");
            Tip("Language", de ? "Switch to English" : "Auf Deutsch umstellen");
            View.Language = XmlLanguage.GetLanguage(de ? "de-DE" : "en-US");
            Caption();
#if !STORE
            Tip("Support", T("RealmLink über PayPal unterstützen", "Support RealmLink via PayPal"));
#endif
            Label("HistoryLabel", T("Sicherungen", "Backups"));
            Label("GamesLabel", T("Spiele", "Games"));
            Label("ScanLabel", T("Neu prüfen", "Rescan"));
            Label("AddLabel", T("Ordner hinzufügen", "Add folder"));
            Label("DetailsTitle", T("Installationsdetails", "Installation details"));
            Tip("Scan", T("Spiele neu prüfen (F5)", "Rescan games (F5)"));
            Tip("Help", T("Hilfe zur Auswahl (F1)", "Help for this selection (F1)"));
            Tip("EmptyScan", Btn("Scan").ToolTip.ToString());
            Tip("Exit", T("Schließen", "Close"));
            Tip("Minimize", T("Minimieren", "Minimize"));
            AutomationProperties.SetName(Btn("History"), Get<TextBlock>("HistoryLabel").Text);
            AutomationProperties.SetName(Btn("Add"), Get<TextBlock>("AddLabel").Text);
            AutomationProperties.SetName(games, T("Installierte Spiele", "Installed games"));
        }

        private Game[] Eligible()
        {
            return library.Where(g => CanReconnect(g) && !g.HasMultipleCopies).ToArray();
        }

        private void Enable(bool value)
        {
            foreach (string name in new[] { "Add", "Scan", "EmptyScan", "Action", "All", "Language", "History", "Help", "Games", "First" })
                Get<FrameworkElement>(name).IsEnabled = value;
#if !STORE
            Btn("Support").IsEnabled = value;
#endif
        }

        internal void Render(List<Game> items, string key, bool german)
        {
            library = items;
            de = german;
            Localize();
            var rows = items.Select(ToRow).ToList();
            games.ItemsSource = rows;
            games.SelectedItem = rows.FirstOrDefault(r => String.Equals(r.Item.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? rows.FirstOrDefault(r => String.Equals(Folder(r.Item), key, StringComparison.OrdinalIgnoreCase))
                ?? rows.FirstOrDefault(r => String.Equals(r.Item.Root, key, StringComparison.OrdinalIgnoreCase))
                ?? rows.FirstOrDefault(r => CanReconnect(r.Item) && !r.Item.HasMultipleCopies)
                ?? rows.FirstOrDefault(r => r.Item.State != LinkState.Linked) ?? rows.FirstOrDefault();
            if (Current != null) games.ScrollIntoView(games.SelectedItem);
            else RenderDetails();
            Get<Grid>("Rail").Visibility = Show(items.Count > 0);
            Get<ProgressBar>("ScanProgress").Visibility = Visibility.Collapsed;
            int linked = items.Count(g => g.State == LinkState.Linked);
            int missing = Eligible().Length;
            int pending = items.Count(g => g.HasPendingOperation);
            int review = items.Count - linked - missing - pending;
            var groups = new List<string>();
            if (linked > 0) groups.Add(linked + T(" verknüpft", " connected"));
            if (missing > 0) groups.Add(missing + T(" ohne Eintrag", " missing"));
            if (pending > 0) groups.Add(pending + T(" ausstehend", " pending"));
            if (review > 0) groups.Add(review + T(" zu prüfen", " to review"));
            Label("Summary", groups.Count == 0 ? T("Keine Spiele gefunden", "No games found") :
                String.Join(" · ", groups.Select(group => group.Replace(' ', '\u00A0'))));
            Btn("All").Content = T("Alle verknüpfen", "Reconnect all") + " (" + missing + ")";
            Btn("All").Visibility = Show(missing > 1);
            Btn("All").ToolTip = T("Nur Spiele mit eindeutigem Ordner und ohne ausstehende Aktion",
                                   "Only games with a single matching folder and no pending action");
            Enable(!modal && !scanning);
        }

        private Button CopyPath(string path)
        {
            var control = new Button { Content = "\uE8C8", Width = 36, Padding = new Thickness(0),
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16,
                ToolTip = T("Pfad kopieren", "Copy path") };
            AutomationProperties.SetName(control, control.ToolTip.ToString());
            control.Click += async delegate
            {
                try { Clipboard.SetText(path); }
                catch (System.Runtime.InteropServices.COMException)
                {
                    Dialog(T("Pfad kopieren", "Copy path"),
                           T("Die Zwischenablage ist gerade belegt. Versuche es erneut.",
                             "The clipboard is busy. Please try again."), path, "", null);
                    return;
                }
                control.Content = "\uE73E";
                control.ToolTip = T("Pfad kopiert", "Path copied");
                await Task.Delay(1700);
                control.Content = "\uE8C8";
                control.ToolTip = T("Pfad kopieren", "Copy path");
            };
            return control;
        }

        private void Check(string name, string glyph, string label, string detail, LinkState? state, Button accessory = null,
                           string description = null, string symbol = null)
        {
            string result = !state.HasValue ? T("Nicht geprüft", "Not verified") :
                state == LinkState.Linked ? T("Bestätigt", "Verified") : Status(state.Value);
            Get<ContentControl>(name).Content = new { Glyph = glyph, Label = label, Detail = detail,
                Tint = state.HasValue ? Tint(state.Value) : View.Resources["Muted"].ToString(),
                Symbol = symbol ?? (state.HasValue ? Symbol(state.Value) : "\uE738"), Result = description ?? result, Accessory = accessory };
        }

        private void RenderDetails()
        {
            var row = games.SelectedItem as Row;
            Game game = Current;
            Get<FrameworkElement>("Details").Visibility = Show(game != null);
            Get<Grid>("Empty").Visibility = Show(game == null);
            Get<Grid>("ActionArea").Visibility = Visibility.Visible;
            Get<StackPanel>("State").Visibility = Show(game != null);
            var heading = Get<TextBlock>("Headline");
            heading.Text = game == null ? T("Kein Spiel gefunden", "No games found") : row.Title;
            heading.ToolTip = heading.Text;
            heading.FontSize = heading.Text.Length > 20 ? 28 : 34;
            Label("GameLabel", game == null || row.Edition.Length == 0 ? "Battle.net" : "Battle.net   /   " + row.Edition);
            Get<TextBlock>("GameLabel").ToolTip = Get<TextBlock>("GameLabel").Text;
            bool missing = game != null && CanReconnect(game);
            string action = game == null ? T("Ordner hinzufügen", "Add folder") :
                missing ? T("Verknüpfen", "Reconnect") : T("Nächste Schritte", "Next steps");
            Label("ActionLabel", action);
            Label("ActionIcon", game == null ? "\uE8F4" : missing ? "\uE71B" : "\uE897");
            AutomationProperties.SetName(Btn("Action"), action);
            Btn("Action").Style = (Style)View.Resources[game == null || missing ? "Primary" : "Outline"];
            if (game == null)
            {
                Label("EmptyTitle", T("Wo ist dein Spiel installiert?", "Where is your game installed?"));
                Label("EmptyBody", T("Wähle den Spielordner mit der Datei .product.db. Bei WoW ist das der Ordner „World of Warcraft“, eine Ebene über „_retail_“.",
                    "Select the game folder containing .product.db. For WoW, choose the World of Warcraft folder one level above _retail_."));
                Label("SampleLabel", T("Beispiel für World of Warcraft", "World of Warcraft example"));
                Label("AdviceIcon", "\uE946");
                Label("Advice", T("Fehlt ein Laufwerk? Schließe es an und wähle „Neu prüfen“.",
                    "Missing a drive? Connect it and select Rescan."));
                return;
            }

            LinkState state = game.State;
            bool linked = state == LinkState.Linked;
            var color = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Tint(state)));
            Label("StateIcon", row.Symbol);
            Label("Intro", row.Status);
            Get<TextBlock>("Intro").Foreground = color;
            Get<TextBlock>("StateIcon").Foreground = color;
            var p = game.Product;
            string path = Folder(game);
            bool verified = game.Verification != VerificationLevel.None;
            Check("First", "\uE8B7", T("Spielordner", "Game folder"), path,
                  verified ? (LinkState?)LinkState.Linked : null, CopyPath(path));
            string version = p == null || !p.PathMatches ? T("Nicht ermittelt", "Unavailable") :
                game.VerificationText(!de) + "   ·   " + p.Build;
            Check("Second", "\uE7B8", T("Lokale Version", "Local version"), version,
                verified ? LinkState.Linked : LinkState.Blocked, description: game.VerificationText(!de));
            string detail = linked ? T("Der Spielordner ist in Battle.net eingetragen", "Battle.net has this folder on record") :
                game.HasPendingOperation ? T("Verknüpfen erst nach Abschluss der Aktion", "Finish the pending action before reconnecting") :
                game.Issue is PathConflict && verified ? T("Eintrag für einen anderen Ordner", "Registered to a different folder") :
                !missing ? T("Eintrag nicht geprüft", "Record not verified") :
                game.HasMultipleCopies ? T("Für diese Kopie fehlt der Eintrag", "No record for this copy") :
                T("Der Spielordner ist nicht eingetragen", "No record for this folder");
            Check("Third", "\uE71B", T("Battle.net-Eintrag", "Battle.net record"), detail, state,
                description: row.Status, symbol: row.Symbol);
            Label("AdviceIcon", game.Issue != null ? "\uE7BA" : linked ? "\uE946" : "\uEA18");
            Label("Advice", Advice(game));
        }

        private string Advice(Game game)
        {
            if (game.HasPendingOperation)
                return T("Warte, bis die Aktion abgeschlossen ist. Beende Battle.net und wähle „Neu prüfen“.",
                         "Wait for Battle.net to finish. Exit Battle.net, then select Rescan.");
            if (game.HasMultipleCopies)
                return T("Vergleiche die Ordner. Nur die ausgewählte Kopie wird verknüpft.",
                         "Compare the folders. Only the selected copy will be reconnected.");
            if (game.Issue is PathConflict && game.Verification != VerificationLevel.None)
                return T("Prüfe den Laufwerksbuchstaben. Hast du das Spiel verschoben, wähle in Battle.net „Spiel finden“.",
                         "Check the drive letter. If you moved the game, use Locate the game in Battle.net.");
            if (game.Issue != null) return game.Issue.Local(de);
            if (game.State == LinkState.Linked && game.Product != null)
            {
                if (game.Product.Code == "auks")
                    return T("Fehlt ein Modus? Öffne in Call of Duty „Dateien verwalten“.",
                             "Missing a mode? Open Manage Files in Call of Duty.");
                if (game.Product.Code.StartsWith("wow", StringComparison.OrdinalIgnoreCase))
                    return T("Prüfe in Battle.net, welche WoW-Version du ausgewählt hast.",
                             "Check which version of WoW is selected in Battle.net.");
                if (game.Product.Code == "pro")
                    return T("Verwendest du die Steam-Version? Öffne Overwatch in Steam.",
                             "Using the Steam version? Open Overwatch in Steam.");
                return T("Zeigt Battle.net noch „Installieren“ an? Prüfe die ausgewählte Version.",
                         "Still seeing Install? Check the version selected in Battle.net.");
            }
            return T("Vor dem Verknüpfen sichert RealmLink die Datenbank.",
                     "RealmLink backs up the database before reconnecting.");
        }

        private async void Scan(string key)
        {
            if (scanning) return;
            if (!modal) restoreFocus = Keyboard.FocusedElement as UIElement;
            scanning = true;
            Get<ProgressBar>("ScanProgress").Visibility = Visibility.Visible;
            Enable(false);
            Label("Summary", T("Spiele werden geprüft …", "Checking games…"));
            try
            {
                var roots = extra.ToArray();
                var result = await Task.Run(delegate
                {
                    var items = Library.Scan(roots);
                    var artwork = new Dictionary<string, BitmapSource>();
                    foreach (var item in items)
                        if (item.Product != null && item.Product.PathMatches)
                            artwork[item.Key] = GameArt.Load(item.Product);
                    return new { Items = items, Artwork = artwork };
                });
                icons = result.Artwork;
                Render(result.Items, key, de);
            }
            catch (Exception ex)
            {
                Render(new List<Game>(), null, de);
                Label("Headline", T("Suche angehalten", "Scan stopped"));
                Error(ex);
            }
            finally
            {
                scanning = false;
                Get<ProgressBar>("ScanProgress").Visibility = Visibility.Collapsed;
                Enable(!modal);
                if (!modal && restoreFocus != null) RestoreKeyboardFocus();
            }
        }

        private void AddFolder()
        {
            try
            {
                using (var picker = new Forms.FolderBrowserDialog())
                {
                    picker.ShowNewFolderButton = false;
                    picker.Description = T("Wähle den Hauptordner des Spiels. Er enthält die Datei .product.db.",
                                           "Choose the game's main folder, the one containing .product.db.");
                    if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                    string root = Library.FindRoot(picker.SelectedPath);
                    string key;
                    try
                    {
                        var records = Records.ReadForScan(Paths.Load(Path.Combine(root, ".product.db")), root);
                        if (records.Count == 0)
                            throw new Problem("Die Datei .product.db enthält keinen Spieleintrag. Wähle den Hauptordner des Spiels.",
                                              "No game was listed in .product.db. Choose the game's main folder.");
                        key = SelectionKey(records, root, picker.SelectedPath);
                    }
                    catch (PathConflict) { key = root; } // Show this folder with the scan's diagnosis.
                    extra.Add(root);
                    Scan(key);
                }
            }
            catch (Exception ex) { Error(ex); }
        }

        internal static string SelectionKey(IEnumerable<Product> records, string root, string chosen)
        {
            var edition = records.FirstOrDefault(p => p.Folder.Length > 0 &&
                String.Equals(Path.Combine(root, p.Folder), chosen.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            return edition == null ? root : root + "|" + edition.Id;
        }

        private void Guide()
        {
            Game game = Current;
            string title = game == null ? T("Spielordner finden", "Find your game folder") : game.Name;
            string path = game == null ? "" : Folder(game);
            Dialog(title, Instructions(game), path, "", null);
#if !STORE
            string address = HelpUrl(game == null || game.Product == null ? null : game.Product.Code, de);
            Btn("More").Content = T("Hilfe im Browser öffnen", "Open help in browser");
            Btn("More").ToolTip = address;
            Btn("More").Visibility = Visibility.Visible;
            more = delegate
            {
                try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
                catch (Exception)
                {
                    Dialog("realmlink.de", T("Der Browser konnte nicht geöffnet werden.", "Could not open your browser."),
                           address, "", null);
                }
            };
#endif
        }

        private string Instructions(Game game)
        {
            string folder = T("Wähle über „Ordner hinzufügen“ den Hauptordner des Spiels. Dort liegt die Datei .product.db.",
                              "Select Add folder and choose the game's main folder. It contains the file .product.db.");
            if (game == null)
                return folder + "\n\n" + T("Bei WoW ist das „World of Warcraft“, eine Ebene über „_retail_“ oder „_classic_“.",
                                          "For WoW, choose World of Warcraft, one level above _retail_ or _classic_.");
            if (game.HasPendingOperation)
            {
                string wait = T("Warte, bis alle Downloads und Updates abgeschlossen sind. Wähle im Battle.net-Menü „Verlassen“ und anschließend in RealmLink „Neu prüfen“ (F5).",
                                "Battle.net still has a pending action. Let downloads and updates finish. Choose Exit in the Battle.net menu, then select Rescan (F5) in RealmLink.");
                return game.HasMultipleCopies ? wait + "\n\n" + game.Issue.Local(de) : wait;
            }
            if (game.Issue is PathConflict)
                return game.Issue.Local(de) + "\n\n" +
                    T("Prüfe den Laufwerksbuchstaben und den Ordner. Hast du das Spiel verschoben, wähle in Battle.net „Spiel finden“ und gib den aktuellen Ordner an. RealmLink ändert gespeicherte Pfade nicht.",
                      "Check the drive letter and folder. If you moved the game, use Locate the game in Battle.net and select its current folder. RealmLink leaves saved paths unchanged.");
            if (game.Issue is UnknownLayout && game.Product != null && game.Product.Code == "s2")
                return game.Issue.Local(de) + "\n\n" +
                    T("Prüfe, ob die Datei .product.db im selben Ordner liegt. Ist das der Fall, prüfe die Installation in Battle.net.",
                      "Check that .product.db is in the same folder. If it is, check the installation in Battle.net.");
            if (game.Issue is UnknownLayout)
                return game.Issue.Local(de) + "\n\n" +
                    T("Suche im Hauptordner des Spiels nach .product.db. Liegt die Datei dort, prüfe die Installation direkt in Battle.net.",
                      "Look for .product.db in the game's main folder. If the file is there, check the installation in Battle.net.");
            if (game.HasMultipleCopies)
                return T("Wähle links die Kopie aus, die du spielen möchtest. Prüfe den Pfad und klicke auf „Verknüpfen“. „Alle verknüpfen“ überspringt dieses Spiel.",
                         "Compare the path below with the copy you want to play. Select that copy on the left and choose Reconnect. Reconnect all skips every copy of this game.");
            if (game.Issue != null)
                return game.Issue.Local(de) + "\n\n" + (game.Product == null ? folder :
                    T("Wähle danach „Neu prüfen“ (F5).", "Then select Rescan (F5)."));
            if (CanReconnect(game))
            {
                string reconnect = T("Stimmt der Ordner unten? Wähle „Verknüpfen“, um den fehlenden Eintrag wiederherzustellen. RealmLink sichert die Datenbank, sobald du bestätigst.",
                                     "Is this the right folder? Choose Reconnect to restore the missing record. RealmLink backs up the database when you confirm.");
                return game.Product.Code == "auks" ? reconnect + "\n\n" +
                    T("Fehlt nur ein Modus, öffne in Call of Duty „Dateien verwalten“. Eine Lizenz lässt sich durch Verknüpfen nicht aktivieren.",
                      "If only a mode is missing, open Manage Files in Call of Duty. Reconnecting cannot activate a license.") : reconnect;
            }
            if (game.State != LinkState.Linked || game.Product == null) return folder;
            string code = game.Product.Code;
            if (code == "auks")
                return T("Fehlt ein Modus? Öffne oben rechts „Dateien verwalten“. Wähle das Spiel und installiere die fehlenden Inhalte.\n\nVerlangt das Spiel eine Aktivierung, prüfe, mit welchem Konto du es gekauft hast. RealmLink kann keine Lizenzen freischalten.",
                         "Missing a mode? Open Manage Files in the top right of Call of Duty. Select your title and install the missing content.\n\nIf the game asks for activation, check which account you used to buy it. RealmLink cannot activate licenses.");
            string first = code.StartsWith("wow", StringComparison.OrdinalIgnoreCase)
                ? T("Wähle in Battle.net unter „Spielversion“ die oben angezeigte WoW-Edition.",
                    "In Battle.net, select the WoW edition shown above under Game Version.")
                : code == "pro"
                ? T("Prüfe, ob der Ordner unten zu deiner Battle.net-Installation von Overwatch gehört. Die Steam-Version verwaltest du in Steam.",
                    "Check that the folder below belongs to the Battle.net installation of Overwatch. Manage the Steam version in Steam.")
                : T("Prüfe, ob in Battle.net die installierte Version ausgewählt ist.",
                    "Check that the installed version is selected in Battle.net.");
            return first + "\n\n" +
                T("Steht dort noch „Installieren“? Wähle im Battle.net-Menü „Verlassen“ und öffne Battle.net erneut. Der Ordner ist bereits eingetragen.",
                  "Still seeing Install? Choose Exit from the Battle.net menu and reopen Battle.net. The folder is already on record.");
        }

#if !STORE
        // Only these public pages can open. Never put a local value into a URL.
        internal static string HelpUrl(string code, bool german)
        {
            const string site = "https://realmlink.de/";
            switch (code)
            {
                case "wow": return site + (german ? "battle-net-erkennt-wow-nicht" : "battle-net-not-detecting-wow");
                case "pro": return site + (german ? "battle-net-erkennt-overwatch-nicht" : "battle-net-not-detecting-overwatch");
                case "auks": return site + (german ? "battle-net-erkennt-call-of-duty-nicht" : "battle-net-not-detecting-call-of-duty");
                default: return site + (german ? "spiele" : "games");
            }
        }

        private void Support()
        {
            Dialog(T("RealmLink unterstützen", "Support RealmLink"),
                T("RealmLink ist kostenlos. Mit einem freiwilligen Beitrag über PayPal kannst du die Entwicklung unterstützen.",
                  "RealmLink is free. If you’d like to support development, you can leave a tip via PayPal."),
                T("„PayPal öffnen“ startet deinen Browser. Du wählst und bestätigst den Betrag direkt bei PayPal. RealmLink übermittelt keine Spieldaten.",
                  "Select Open PayPal to continue in your browser. You choose and confirm the amount on PayPal. RealmLink sends no game data."),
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

#endif
        private void Dialog(string title, string info, string data, string ok, Action callback, bool progress = false)
        {
            if (!modal && !scanning) restoreFocus = Keyboard.FocusedElement as UIElement;
            modal = true;
            Enable(false);
            Get<DockPanel>("Header").IsEnabled = false;
            Label("DialogHeading", title);
            Label("DialogInfo", info);
            Label("DialogData", data);
            Get<ScrollViewer>("DialogMessage").ScrollToHome();
            Get<ScrollViewer>("DialogList").Visibility = Show(!String.IsNullOrEmpty(data));
            Get<ScrollViewer>("DialogList").ScrollToHome();
            Get<ProgressBar>("Progress").Visibility = Show(progress);
            Btn("Dismiss").Content = callback == null && !progress ? T("Schließen", "Close") : T("Abbrechen", "Cancel");
            Btn("Dismiss").Visibility = Show(!writing);
            Btn("Confirm").Content = ok;
            Btn("Confirm").Visibility = Show(callback != null);
            Btn("More").Visibility = Visibility.Collapsed;
            Btn("More").ToolTip = null;
            Get<Border>("Shade").Visibility = Visibility.Visible;
            confirm = callback;
            more = null;
            if (writing) Keyboard.ClearFocus();
            else Btn("Dismiss").Focus();
        }

        private void HideDialog()
        {
            if (writing) return;
            if (waiting != null) waiting.Cancel();
            Get<Border>("Shade").Visibility = Visibility.Collapsed;
            modal = false;
            more = confirm = null;
            Enable(!scanning);
            Get<DockPanel>("Header").IsEnabled = true;
            if (!scanning) RestoreKeyboardFocus();
        }

        private void RestoreKeyboardFocus()
        {
            var target = restoreFocus;
            restoreFocus = null;
            if (target != null && target.IsVisible && target.IsEnabled && target.Focus()) return;
            if (games.SelectedItem == null || !games.Focus()) Btn("Action").Focus();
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
                    Dialog(title, T("Es ist keine Sicherung verfügbar. RealmLink legt vor jeder Reparatur eine Kopie der Battle.net-Datenbank auf deinem PC an.",
                                    "RealmLink creates a local backup before each repair. No backup is currently available."), "", "", null);
                    return;
                }
                Dialog(title, last.Restorable ? T("Du kannst die letzte Verknüpfung rückgängig machen.",
                    "You can undo the most recent repair.") :
                    T("Die Datenbank hat sich seit der letzten Reparatur geändert. Eine Wiederherstellung würde neuere Änderungen überschreiben und ist deshalb gesperrt.",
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
            if (selected.Length == 0 || selected.Any(g => !CanReconnect(g)) ||
                (selected.Length > 1 && selected.Any(g => g.HasMultipleCopies))) return;
            string data = String.Join("\n\n", selected.Select(g => g.Name +
                (g.Verification == VerificationLevel.Basic ? " · " + g.VerificationText(!de) : "") + "\n" + Folder(g)));
            bool copy = selected[0].HasMultipleCopies;
            string title = copy ? T("Diese Kopie verknüpfen?", "Reconnect this copy?") :
                selected.Length == 1 ? T("Spiel verknüpfen?", "Reconnect game?") : T("Auswahl verknüpfen?", "Reconnect selection?");
            string prompt = copy ? T("Prüfe den Pfad. Nur diese Kopie wird eingetragen. ", "Check the path. Only this copy will be registered. ") : "";
            Dialog(title, prompt +
                T("Warte, bis alle Updates abgeschlossen sind. Wähle dann im Battle.net-Menü „Verlassen“. RealmLink sichert die Datenbank und ergänzt die fehlenden Einträge.",
                  "Let updates finish, then choose Exit in the Battle.net menu. RealmLink will back up the database and add the missing records."),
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
                        T("Wähle im Battle.net-Menü „Verlassen“. RealmLink fährt fort, sobald der Update-Agent beendet ist.",
                          "Choose Exit in the Battle.net menu. RealmLink continues automatically once the Update Agent closes."),
                          "", "", null, true);
                    while (Paths.Busy()) await Task.Delay(750, source.Token);
                    await Task.Delay(700, source.Token);
                }
                source.Token.ThrowIfCancellationRequested();
                writing = true;
                Dialog(T("Datenbank wird geprüft …", "Checking database…"),
                       T("RealmLink prüft die Einträge und speichert die Änderungen.", "RealmLink is checking the records and saving changes."), "", "", null, true);
                string info;
                if (undo == null)
                {
                    int count = await Task.Run(() => store.Connect(selection));
                    info = count == 0 ? T("Die Einträge sind bereits vorhanden.", "The entries already exist.") :
                        (count == 1 ? T("Der Spielordner ist jetzt in Battle.net eingetragen.", "The game folder is now on record in Battle.net.") :
                            T("RealmLink hat ", "RealmLink added ") + count + T(" Einträge ergänzt.", " records.")) + "\n" +
                        T("Unter „Sicherungen“ kannst du die Änderung vor dem nächsten Start von Battle.net rückgängig machen.", "To undo the change, open Backups before restarting Battle.net.");
                    info += T("\n\nÖffne Battle.net und prüfe, ob bei der gewählten Edition „Spielen“ erscheint.", "\n\nReopen Battle.net and check that the selected edition shows Play.");
                }
                else
                {
                    await Task.Run(() => store.Undo(undo));
                    info = T("Die letzte Änderung wurde rückgängig gemacht.", "The latest repair has been undone.");
                }
                writing = false;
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
