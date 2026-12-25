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
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]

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
            games.SelectionChanged += delegate { if (Current != null) RenderDetails(); };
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
                if (key == "Page" || key == "Card" || key == "Frame" || key == "Hover" || key == "Selected")
                    replacement = SystemColors.WindowBrush;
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
            public string Description { get { return Title + ", " + Sub + ", " + Status + "\n" + Item.Root; } }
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
            string sub = edition.Length == 0 ? Status(game.State) : edition;
            BitmapSource logo;
            icons.TryGetValue(game.Key, out logo);
            return new Row { Item = game, Title = title, Edition = edition, Logo = logo, Initials = logo == null ? initials : "", Status = Status(game.State),
                Sub = sub + "   ·   " + game.Root.Substring(0, 2), Tile = logo == null ? colors[index] : "Transparent", Ink = inks[index],
                Tint = Tint(game.State), Symbol = Symbol(game.State) };
        }

        private void Localize()
        {
            Label("LanguageLabel", de ? "DE" : "EN");
            Tip("Language", de ? "Switch to English" : "Auf Deutsch umstellen");
            View.Language = XmlLanguage.GetLanguage(de ? "de-DE" : "en-US");
            Caption();
#if !STORE
            Tip("Support", T("RealmLink unterstützen · 1 € über PayPal", "Support RealmLink · €1 via PayPal"));
#endif
            Label("HistoryLabel", T("Sicherungen", "Backups"));
            Label("GamesLabel", T("Spiele", "Games"));
            Label("ScanLabel", T("Neu prüfen", "Rescan"));
            Label("AddLabel", T("Ordner hinzufügen", "Add folder"));
            Label("DetailsTitle", T("Installationsdetails", "Installation details"));
            Tip("Scan", T("Spiele neu prüfen (F5)", "Rescan games (F5)"));
            Tip("EmptyScan", Btn("Scan").ToolTip.ToString());
            Tip("Exit", T("Schließen", "Close"));
            Tip("Minimize", T("Minimieren", "Minimize"));
            AutomationProperties.SetName(Btn("History"), Get<TextBlock>("HistoryLabel").Text);
            AutomationProperties.SetName(Btn("Add"), Get<TextBlock>("AddLabel").Text);
            AutomationProperties.SetName(games, T("Installierte Spiele", "Installed games"));
        }

        private Game[] Eligible()
        {
            return library.Where(g => g.State == LinkState.Missing && (g.Issue == null || g.Issue is Pending)).ToArray();
        }

        private void Enable(bool value)
        {
            foreach (string name in new[] { "Add", "Scan", "EmptyScan", "Action", "All", "Language", "History", "Games", "First" })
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
            games.SelectedItem = rows.FirstOrDefault(r => r.Item.Key == key || r.Item.Root == key)
                ?? rows.FirstOrDefault(r => r.Item.State == LinkState.Missing && r.Item.Issue == null)
                ?? rows.FirstOrDefault(r => r.Item.State != LinkState.Linked) ?? rows.FirstOrDefault();
            if (Current != null) games.ScrollIntoView(games.SelectedItem);
            else RenderDetails();
            Get<Grid>("Rail").Visibility = Show(items.Count > 0);
            Get<ProgressBar>("ScanProgress").Visibility = Visibility.Collapsed;
            int linked = items.Count(g => g.State == LinkState.Linked);
            int missing = items.Count(g => g.State == LinkState.Missing);
            int review = items.Count - linked - missing;
            var groups = new List<string>();
            if (linked > 0) groups.Add(linked + T(" verknüpft", " connected"));
            if (missing > 0) groups.Add(missing + T(" ohne Eintrag", " missing"));
            if (review > 0) groups.Add(review + T(" zu prüfen", " to review"));
            Label("Summary", groups.Count == 0 ? T("Keine Spiele gefunden", "No games found") :
                String.Join("  ·  ", groups.Select(group => group.Replace(' ', '\u00A0'))));
            int count = Eligible().Length;
            Btn("All").Content = T("Alle verknüpfen", "Reconnect all") + " (" + count + ")";
            Btn("All").Visibility = Show(count > 1);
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

        private void Check(string name, string glyph, string label, string detail, LinkState? state, Button accessory = null)
        {
            string result = !state.HasValue ? T("Nicht geprüft", "Not verified") :
                state == LinkState.Linked ? T("Bestätigt", "Verified") : Status(state.Value);
            Get<ContentControl>(name).Content = new { Glyph = glyph, Label = label, Detail = detail,
                Tint = state.HasValue ? Tint(state.Value) : View.Resources["Muted"].ToString(),
                Symbol = state.HasValue ? Symbol(state.Value) : "\uE738", Result = result, Accessory = accessory };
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
            bool missing = game != null && game.State == LinkState.Missing;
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
            Label("StateIcon", Symbol(state));
            Label("Intro", Status(state));
            Get<TextBlock>("Intro").Foreground = color;
            Get<TextBlock>("StateIcon").Foreground = color;
            var p = game.Product;
            string path = p == null ? game.Root : Path.Combine(game.Root, p.Folder);
            Check("First", "\uE8B7", T("Spielordner", "Game folder"), path,
                  game.FilesVerified ? (LinkState?)LinkState.Linked : null, CopyPath(path));
            string version = p == null ? T("Unbekanntes Format", "Unknown format") : p.Build + "   ·   " + p.Code;
            Check("Second", "\uE7B8", T("Lokale Version", "Local version"), version,
                game.FilesVerified ? LinkState.Linked : LinkState.Blocked);
            string detail = linked ? T("Battle.net erkennt diesen Spielordner", "Battle.net has this folder on record") :
                !missing ? T("Abgleich nicht möglich", "Could not verify this installation") :
                game.Issue is Pending ? T("Vorgang in Battle.net ausstehend", "Battle.net operation pending") :
                game.Issue != null ? T("Mehrere Installationen gefunden", "Multiple installations found") :
                T("Spiel installiert, aber nicht verknüpft", "Installed but not connected");
            Check("Third", "\uE71B", T("Battle.net-Eintrag", "Battle.net record"), detail, state);
            Label("AdviceIcon", game.Issue != null ? "\uE7BA" : linked ? "\uE946" : "\uEA18");
            Label("Advice", game.Issue != null ? game.Issue.Local(de) : linked ?
                T("Zeigt Battle.net noch „Installieren“ an? Starte den Launcher neu und prüfe die Edition.",
                  "Still seeing Install? Restart Battle.net and check the selected edition.") :
                T("Vor dem Verknüpfen sichert RealmLink die Datenbank.",
                  "RealmLink backs up the database before reconnecting."));
        }

        private async void Scan(string key)
        {
            if (scanning) return;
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
                    foreach (var item in items) artwork[item.Key] = GameArt.Load(item.Product);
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
            }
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
                ? T("Wähle im Battle.net-Menü „Verlassen“. Starte den Launcher neu und wähle dieselbe Edition wie in RealmLink. Warte, bis alle Updates abgeschlossen sind.",
                    "Choose Exit from the Battle.net menu. Reopen the launcher and select the same edition you chose in RealmLink. Wait for any updates to finish.")
                : T("Prüfe den Pfad und die Spielversion in Battle.net. Nutze „Spiel finden“ für eine vorhandene Installation oder „Scannen und reparieren“ für beschädigte Dateien.",
                    "Check the path and edition in Battle.net. Use Locate the game for an existing installation or Scan and Repair for damaged files."),
                Current.Root, "", null);
        }

#if !STORE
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
            if (!modal) restoreFocus = Keyboard.FocusedElement as UIElement;
            modal = true;
            Enable(false);
            Get<DockPanel>("Header").IsEnabled = false;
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
            if (writing) Keyboard.ClearFocus();
            else Btn("Dismiss").Focus();
        }

        private void HideDialog()
        {
            if (writing) return;
            if (waiting != null) waiting.Cancel();
            Get<Border>("Shade").Visibility = Visibility.Collapsed;
            modal = false;
            Enable(!scanning);
            Get<DockPanel>("Header").IsEnabled = true;
            if (restoreFocus == null || !restoreFocus.Focus()) games.Focus();
            restoreFocus = null;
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
            if (selected.Length == 0) return;
            string data = String.Join("\n\n", selected.Select(g => g.Name + "\n" + Path.Combine(g.Root, g.Product.Folder)));
            Dialog(T("Auswahl verknüpfen?", "Reconnect selection?"),
                T("Warte, bis alle Updates abgeschlossen sind. Wähle dann im Battle.net-Menü „Verlassen“. RealmLink sichert die Datenbank und trägt die ausgewählten Spiele ein.",
                  "Let updates finish, then choose Exit in Battle.net. RealmLink will back up the database and add the missing records for this selection."),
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
                        (count == 1 ? T("RealmLink hat ein Spiel verknüpft.", "RealmLink reconnected one game.") :
                            T("RealmLink hat ", "RealmLink reconnected ") + count + T(" Spiele verknüpft.", " games.")) + "\n" +
                        T("Unter „Sicherungen“ kannst du die Änderung vor dem nächsten Start von Battle.net rückgängig machen.", "To undo the change, open Backups before restarting Battle.net.");
                }
                else
                {
                    await Task.Run(() => store.Undo(undo));
                    info = T("Die letzte Änderung wurde rückgängig gemacht.", "The latest repair has been undone.");
                }
                writing = false;
                info += T("\n\nÖffne Battle.net und prüfe, ob bei der gewählten Edition „Spielen“ erscheint.", "\n\nReopen Battle.net and check that the selected edition shows Play.");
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
