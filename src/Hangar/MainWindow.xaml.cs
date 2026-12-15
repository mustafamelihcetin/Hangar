using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Hangar.Core;

namespace Hangar;

public partial class MainWindow : Window
{
    private readonly HangarSettings _settings;
    private List<ProjectCard> _all = [];
    private List<ProjectCard> _shown = [];
    private bool _loading, _fetching;
    private string? _notice;

    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DispatcherTimer> _debounce = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _fetchTimer = new();

    private static string T(string en, string tr) => Ago.Turkish ? tr : en;

    public MainWindow()
    {
        InitializeComponent();
        _settings = HangarSettings.Load(HangarSettings.DefaultPath, Defaults);
        Label(RefreshButton, T("Refresh (F5)", "Yenile (F5)"));
        System.Windows.Automation.AutomationProperties.SetName(Search, T("Search projects", "Projelerde ara"));
        SearchHint.Text = T("Search projects or #tag", "Proje ya da #etiket ara");
        AttentionButton.ToolTip = T("Needs attention: only projects with something to do, most urgent first", "Yalnız işi olan projeler, en acili önce");
        PullButton.ToolTip = T("Fast-forward every clean repo that is behind. Never merges, never touches work in progress.",
                               "Geride kalan temiz repoları ileri sar. Asla birleştirme yapmaz, yarım işe dokunmaz.");
        Search.SetValue(Control.ToolTipProperty, T("Filter: name or #tag · Enter opens the first in VS Code · Ctrl+Alt+H from anywhere",
                                                   "Süz: ad ya da #etiket · Enter ilkini VS Code'da açar · her yerden Ctrl+Alt+H"));
        Loaded += async (_, _) => { NameClearButton(); await Reload(); await FetchAll(onlyStale: true); };
        Activated += async (_, _) => { if (_all.Count > 0 && !_loading) await Reload(); };

        if (_settings.FetchMinutes > 0)
        {
            _fetchTimer.Interval = TimeSpan.FromMinutes(_settings.FetchMinutes);
            _fetchTimer.Tick += async (_, _) => await FetchAll(onlyStale: false);
            _fetchTimer.Start();
        }
    }

    private static HangarSettings Defaults()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // First run looks in the user folder; more roots, hidden folders and a backup log go in settings.json.
        return new HangarSettings { Roots = [home] };
    }

    private IReadOnlyDictionary<string, DateTime> Backups() =>
        _settings.BackupLog is { } log ? BackupLog.Read(log) : new Dictionary<string, DateTime>();

    private async Task Reload()
    {
        _loading = true;
        if (_all.Count == 0) Summary.Text = T("Looking around…", "Bakılıyor…");
        var settings = _settings;
        _all = await Task.Run(() =>
        {
            var dirs = ProjectScanner.Scan(settings.Roots, settings.Hidden);
            var backups = Backups();
            return dirs.AsParallel().WithDegreeOfParallelism(8).Select(d => ProjectCard.Load(d, settings, backups)).ToList();
        });
        _loading = false;
        Watch();
        Render();
    }

    /// <summary>Reloads one card (after a file change, fetch or pull) without rescanning everything.</summary>
    private async Task ReloadCard(string dir)
    {
        var fresh = await Task.Run(() => ProjectCard.Load(dir, _settings, Backups()));
        int i = _all.FindIndex(c => string.Equals(c.Dir, dir, StringComparison.OrdinalIgnoreCase));
        if (i < 0) return;
        _all[i] = fresh;
        Render();
    }

    private void Render()
    {
        var q = Search.Text.Trim();
        bool attention = AttentionButton.IsChecked == true;
        var list = _all.Where(c => ProjectQuery.Matches(c.Name, c.Tags, q) && (!attention || c.Attention > 0));
        _shown = attention
            ? [.. list.OrderByDescending(c => c.Attention).ThenByDescending(c => c.Activity)]
            : [.. list.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.Activity)];
        Cards.ItemsSource = _shown;
        int a = _all.Count(c => c.Attention > 0);
        AttentionCount.Text = a > 0 ? a.ToString() : "";
        System.Windows.Automation.AutomationProperties.SetName(AttentionButton, T("Needs attention", "Dikkat isteyenler") + (a > 0 ? $" ({a})" : ""));
        System.Windows.Automation.AutomationProperties.SetName(PullButton, T("Pull", "Çek") + $" ({_all.Count(c => c.Git is { CanFastForward: true })})");
        bool empty = _shown.Count == 0 && !_loading;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (empty)
        {
            (EmptyTitle.Text, EmptyHint.Text) = _all.Count == 0
                ? (T("No projects yet", "Henüz proje yok"), T("Add folders to \"Roots\" in %AppData%\\Hangar\\settings.json.", "%AppData%\\Hangar\\settings.json içindeki \"Roots\" listesine klasör ekle."))
                : attention
                    ? (T("All clear", "Her şey yolunda"), T("No project needs attention right now.", "Şu an dikkat isteyen proje yok."))
                    : (T("No matches", "Eşleşen yok"), T("Try another name, or a tag like #work. Esc clears the search.", "Başka bir ad ya da #iş gibi bir etiket dene. Esc aramayı temizler."));
        }

        int pullable = _all.Count(c => c.Git is { CanFastForward: true });
        PullCount.Text = pullable > 0 ? pullable.ToString() : "";
        PullButton.IsEnabled = pullable > 0 && !_fetching;

        int dirty = _all.Count(c => c.Git is { Changed: > 0 });
        int ahead = _all.Count(c => c.Git is { Ahead: > 0 });
        int needs = _all.Count(c => c.Attention > 0);
        Summary.Text = (_notice is { } n ? n + "  ·  " : "") +
            T($"{_all.Count} projects · {needs} need attention · {dirty} uncommitted · {ahead} not pushed",
              $"{_all.Count} proje · {needs} dikkat istiyor · {dirty} kaydedilmemiş · {ahead} gönderilmemiş") +
            (_fetching ? T(" · checking remotes…", " · uzaklar kontrol ediliyor…") : "");
    }

    // ── Background fetch: keeps ↑↓ true (RepoZ and most dashboards only show what was last fetched) ──

    private async Task FetchAll(bool onlyStale)
    {
        if (_fetching || _settings.FetchMinutes <= 0) return;
        var now = DateTime.Now;
        var due = _all.Where(c => c.Git is { HasRemote: true } g &&
                                  (!onlyStale || g.LastFetch is not { } f || now - f > TimeSpan.FromMinutes(_settings.FetchMinutes)))
                      .Select(c => c.Dir).ToList();
        if (due.Count == 0) return;
        _fetching = true;
        Render();
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (dir, _) => await Task.Run(() => Git.Fetch(dir)));
        _fetching = false;
        foreach (var dir in due) await ReloadCard(dir);
        Render();
    }

    private async void OnPullAll(object sender, RoutedEventArgs e)
    {
        var targets = _all.Where(c => c.Git is { CanFastForward: true }).ToList();
        PullButton.IsEnabled = false;
        var failed = new List<string>();
        int done = 0;
        await Task.Run(() => Parallel.ForEach(targets, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            // Re-read right before acting: the tree may have changed since the card was drawn.
            var now = Git.Read(c.Dir);
            var r = now is null ? null : Git.PullIfSafe(c.Dir, now);
            if (r is { Ok: true }) Interlocked.Increment(ref done);
            else lock (failed) failed.Add(c.Name + (r is null ? "" : ": " + r.Error.Trim()));
        }));
        _notice = T($"{done} pulled", $"{done} güncellendi") + (failed.Count > 0 ? T($", {failed.Count} skipped", $", {failed.Count} atlandı") : "");
        foreach (var c in targets) await ReloadCard(c.Dir);
        if (failed.Count > 0)
            Dialog.Show(this, string.Join("\n", failed), T("Skipped — left untouched", "Atlananlar — dokunulmadı"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ── Live: a card updates within a second of a save, a commit or a checkout ──

    private void Watch()
    {
        var repos = _all.Where(c => c.Git is not null).Select(c => c.Dir).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in _watchers.Keys.Where(k => !repos.Contains(k)).ToList())
        {
            _watchers[gone].Dispose();
            _watchers.Remove(gone);
        }
        foreach (var dir in repos.Where(d => !_watchers.ContainsKey(d)))
        {
            try
            {
                var w = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    InternalBufferSize = 64 * 1024,
                };
                FileSystemEventHandler h = (_, ev) => { if (Matters(ev.FullPath, dir)) Dispatcher.BeginInvoke(() => Poke(dir)); };
                w.Changed += h; w.Created += h; w.Deleted += h;
                w.Renamed += (_, ev) => { if (Matters(ev.FullPath, dir)) Dispatcher.BeginInvoke(() => Poke(dir)); };
                w.Error += (_, _) => Dispatcher.BeginInvoke(() => Poke(dir));
                w.EnableRaisingEvents = true;
                _watchers[dir] = w;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Inside .git only HEAD, the index and refs mean something changed; lock files and objects are noise.</summary>
    private static bool Matters(string path, string dir)
    {
        var rel = Path.GetRelativePath(dir, path).Replace('\\', '/');
        if (!rel.StartsWith(".git/") && rel != ".git") return true;
        if (rel.EndsWith(".lock")) return false;
        return rel is ".git/HEAD" or ".git/index" or ".git/FETCH_HEAD" || rel.StartsWith(".git/refs/");
    }

    private void Poke(string dir)
    {
        if (!_debounce.TryGetValue(dir, out var t))
        {
            t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            t.Tick += async (_, _) => { t.Stop(); if (!_loading) await ReloadCard(dir); };
            _debounce[dir] = t;
        }
        t.Stop();
        t.Start();
    }

    // ── Global hotkey: open Hangar from anywhere, type, Enter (the launcher habit of Raycast/PowerToys Run) ──

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private const int HotkeyId = 0x4847;

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Rect value, int size);
    private struct Rect { public int Left, Top, Right, Bottom; }

    /// <summary>Leaves room for the system buttons as Windows actually draws them (their width changes with DPI),
    /// plus a gap, so our buttons never touch the minimize button.</summary>
    private void FitTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || DwmGetWindowAttribute(hwnd, 5 /* DWMWA_CAPTION_BUTTON_BOUNDS */, out var r, Marshal.SizeOf<Rect>()) != 0) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double width = (r.Right - r.Left) / dpi.DpiScaleX;
        double height = (r.Bottom - r.Top) / dpi.DpiScaleY;
        if (width <= 0 || height <= 0) return;
        TitleBar.Margin = new Thickness(16, 0, width + 8, 0);
        TitleBar.Height = height;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var src = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        src.AddHook(WndProc);
        Dispatcher.BeginInvoke(FitTitleBar, DispatcherPriority.Loaded);
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FitTitleBar, DispatcherPriority.Loaded);
        RegisterHotKey(src.Handle, HotkeyId, 0x0001 | 0x0002 | 0x4000 /* Alt+Ctrl, no repeat */, 0x48 /* H */);
    }

    protected override void OnClosed(EventArgs e)
    {
        UnregisterHotKey(new WindowInteropHelper(this).Handle, HotkeyId);
        foreach (var w in _watchers.Values) w.Dispose();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312 && wParam.ToInt32() == HotkeyId)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
            Search.Focus();
            Search.SelectAll();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _shown.Count > 0) { OpenCode(_shown[0].Dir); e.Handled = true; }
        else if (e.Key == Key.Escape) { Search.Clear(); e.Handled = true; }
    }

    // ── Cards ──

    private static ProjectCard CardOf(object sender) => (ProjectCard)((FrameworkElement)sender).Tag;

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        NameClearButton(); // the template can rebuild (theme change); keep the name on it
        Render();
    }

    // A chrome-less window hangs a few pixels off screen when maximized; pull the content back in.
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Dispatcher.BeginInvoke(FitTitleBar, DispatcherPriority.Loaded);
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.F5) { e.Handled = true; _notice = null; await Reload(); await FetchAll(onlyStale: false); }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); e.Handled = true; }
    }
    private void OnAttention(object sender, RoutedEventArgs e) => Render();
    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        _notice = null;
        await Reload();
        await FetchAll(onlyStale: false);
    }

    private void OnPin(object sender, RoutedEventArgs e)
    {
        var c = CardOf(sender);
        _settings.TogglePin(c.Dir);
        c.Pinned = _settings.IsPinned(c.Dir);
        _settings.Save(HangarSettings.DefaultPath);
        ((ToggleButton)sender).IsChecked = c.Pinned;
        Render();
    }

    private void OnHide(object sender, RoutedEventArgs e)
    {
        var c = CardOf(sender);
        _settings.Hidden.Add(c.Dir);
        _settings.Save(HangarSettings.DefaultPath);
        _all.Remove(c);
        Render();
    }

    private async void OnTags(object sender, RoutedEventArgs e)
    {
        var c = CardOf(sender);
        var box = new TextBox { Text = string.Join(", ", c.Tags), Margin = new Thickness(0, 8, 0, 12), MinWidth = 300 };
        var ok = new Button { Content = "OK", IsDefault = true, Padding = new Thickness(16, 4, 16, 4), HorizontalAlignment = HorizontalAlignment.Right };
        var dlg = new Window
        {
            Title = c.Name, Owner = this, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(18),
                Children = { new TextBlock { Text = T("Tags, separated by commas", "Etiketler, virgülle ayır") }, box, ok },
            },
        };
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        if (dlg.ShowDialog() != true) return;
        _settings.SetTags(c.Dir, ProjectQuery.ParseTags(box.Text));
        _settings.Save(HangarSettings.DefaultPath);
        await ReloadCard(c.Dir);
    }

    private void OnMenuLoaded(object sender, RoutedEventArgs e) =>
        ((MenuItem)sender).Header = T("Hide from Hangar", "Hangar'da gizle");
    private void OnTagsMenuLoaded(object sender, RoutedEventArgs e) =>
        ((MenuItem)sender).Header = T("Tags…", "Etiketler…");
    private void OnFolderLoaded(object sender, RoutedEventArgs e) => Label((FrameworkElement)sender, T("Open folder", "Klasörü aç"));
    private void OnTermLoaded(object sender, RoutedEventArgs e) => Label((FrameworkElement)sender, T("Open terminal here", "Burada terminal aç"));
    private void OnStarLoaded(object sender, RoutedEventArgs e) => Label((FrameworkElement)sender, T("Pin to top", "Üste sabitle"));

    /// <summary>Icon-only controls get a tooltip and a screen-reader name (ISO 9241-171, WCAG 4.1.2).</summary>
    private static void Label(FrameworkElement el, string text)
    {
        el.ToolTip = text;
        System.Windows.Automation.AutomationProperties.SetName(el, text);
    }

    /// <summary>Centres the search box on the window (not on the space left between brand and buttons),
    /// shrinking it when the window is narrow so it never covers either side.</summary>
    private void OnTitleSize(object sender, SizeChangedEventArgs e)
    {
        var col = TitleBar.ColumnDefinitions[1];
        double colLeft = TitleBar.ColumnDefinitions[0].ActualWidth, colWidth = col.ActualWidth - 48;
        if (colWidth <= 0) return;
        double width = Math.Min(360, colWidth);
        double centre = ActualWidth / 2 - TitleBar.Margin.Left - colLeft - 24;   // window centre in column coordinates
        double left = Math.Clamp(centre - width / 2, 0, colWidth - width);
        SearchBox.Width = width;
        SearchBox.Margin = new Thickness(24 + left, 0, 0, 0);
    }

    // The template's clear (×) button has no name of its own; give it one for screen readers.
    private void NameClearButton()
    {
        Search.ApplyTemplate();
        foreach (var b in Descendants<Button>(Search))
            Label(b, T("Clear search", "Aramayı temizle"));
    }

    private static IEnumerable<T1> Descendants<T1>(DependencyObject root) where T1 : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (c is T1 t) yield return t;
            foreach (var d in Descendants<T1>(c)) yield return d;
        }
    }

    // ── Layout: equal columns that fill the width, so the left and right gutters always match ──

    private WrapPanel? _panel;
    private const double MinCard = 300, Gap = 12;

    private void OnPanelLoaded(object sender, RoutedEventArgs e) { _panel = (WrapPanel)sender; FitColumns(); }
    // The viewport settles after SizeChanged; measure once layout has caught up.
    private void OnCardsSize(object sender, SizeChangedEventArgs e) => Dispatcher.BeginInvoke(FitColumns, DispatcherPriority.Loaded);

    private void FitColumns()
    {
        if (_panel is null) return;
        double avail = Scroller.ViewportWidth > 0 ? Scroller.ViewportWidth : Scroller.ActualWidth - 48;
        if (avail <= 0) return;
        int cols = Math.Max(1, (int)((avail + Gap) / (MinCard + Gap)));
        _panel.ItemWidth = Math.Floor((avail + Gap) / cols);
    }

    private void OnCardMouse(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { OpenCode(CardOf(sender).Dir); e.Handled = true; }
    }

    private void OnCode(object sender, RoutedEventArgs e) => OpenCode(CardOf(sender).Dir);
    private static void OpenCode(string dir) => Launch("cmd.exe", $"/c code \"{dir}\"", hidden: true);
    private void OnFolder(object sender, RoutedEventArgs e) =>
        Launch("explorer.exe", $"\"{CardOf(sender).Dir}\"");
    private void OnTerminal(object sender, RoutedEventArgs e) =>
        Launch("wt.exe", $"-d \"{CardOf(sender).Dir}\"");

    private static void Launch(string file, string args, bool hidden = false)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = !hidden, CreateNoWindow = hidden });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Dialog.Show(ex.Message, T("Couldn't open it", "Açılamadı"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
