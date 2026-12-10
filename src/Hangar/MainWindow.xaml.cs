using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Hangar.Core;

namespace Hangar;

public partial class MainWindow : Window
{
    private readonly HangarSettings _settings;
    private List<ProjectCard> _all = [];

    private static string T(string en, string tr) => Ago.Turkish ? tr : en;

    public MainWindow()
    {
        InitializeComponent();
        _settings = HangarSettings.Load(HangarSettings.DefaultPath, Defaults);
        RefreshButton.Content = T("Refresh", "Yenile");
        Search.SetValue(Control.ToolTipProperty, T("Filter projects", "Projeleri süz"));
        Loaded += async (_, _) => await Reload();
        Activated += async (_, _) => { if (_all.Count > 0 && !_loading) await Reload(); };
    }

    private static HangarSettings Defaults()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // First run looks in the user folder; more roots, hidden folders and a backup log go in settings.json.
        return new HangarSettings { Roots = [home] };
    }

    private bool _loading;

    private async Task Reload()
    {
        _loading = true;
        Summary.Text = T("Looking around…", "Bakılıyor…");
        var settings = _settings;
        _all = await Task.Run(() =>
        {
            var dirs = ProjectScanner.Scan(settings.Roots, settings.Hidden);
            var backups = settings.BackupLog is { } log ? BackupLog.Read(log) : [];
            return dirs.AsParallel().WithDegreeOfParallelism(8).Select(d => ProjectCard.Load(d, settings, backups)).ToList();
        });
        _loading = false;
        Render();
    }

    private void Render()
    {
        var q = Search.Text.Trim();
        var shown = _all
            .Where(c => q.Length == 0 || c.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(c => c.Pinned)
            .ThenByDescending(c => c.Activity)
            .ToList();
        Cards.ItemsSource = shown;

        int dirty = _all.Count(c => c.Git is { Changed: > 0 });
        int ahead = _all.Count(c => c.Git is { Ahead: > 0 });
        Summary.Text = T($"{_all.Count} projects · {dirty} with uncommitted changes · {ahead} not pushed",
                         $"{_all.Count} proje · {dirty} tanesinde kaydedilmemiş değişiklik · {ahead} tanesi gönderilmemiş");
    }

    private static ProjectCard CardOf(object sender) => (ProjectCard)((FrameworkElement)sender).Tag;

    private void OnSearch(object sender, TextChangedEventArgs e) => Render();
    private async void OnRefresh(object sender, RoutedEventArgs e) => await Reload();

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

    private void OnMenuLoaded(object sender, RoutedEventArgs e) =>
        ((MenuItem)sender).Header = T("Hide from Hangar", "Hangar'da gizle");
    private void OnFolderLoaded(object sender, RoutedEventArgs e) => ((Button)sender).Content = T("Folder", "Klasör");
    private void OnTermLoaded(object sender, RoutedEventArgs e) => ((Button)sender).Content = "Terminal";

    private void OnCode(object sender, RoutedEventArgs e) =>
        Launch("cmd.exe", $"/c code \"{CardOf(sender).Dir}\"", hidden: true);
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
            MessageBox.Show(ex.Message, "Hangar");
        }
    }
}
