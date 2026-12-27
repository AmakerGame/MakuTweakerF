using iNKORE.UI.WPF.Modern.Controls;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace MakuTweakerNew
{
    public partial class UWP : System.Windows.Controls.Page
    {
        private class AppDef
        {
            public string Key;
            public string Title;
            public string LocKey;
            public string[] PackageIds;
            public string[] ExtraPackages;
            public int Mode; // 1 bloatware, 2 popular, 3 necessary
            public string InstallLocation;
            public ImageSource Icon;
            public CheckBox Box;
            public Border Row;
            public TextBlock TitleBlock;
        }

        private readonly List<AppDef> _apps = new List<AppDef>();
        private Dictionary<string, string> _installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<AppDef> _selected = new List<AppDef>();
        private dynamic _uwp;
        private bool _checking;

        public UWP()
        {
            InitializeComponent();
            LoadLang();
            BuildAppList();
            Loaded += async (_, __) => await CheckInstalledAsync();
        }

        private void LoadLang()
        {
            var languageCode = Properties.Settings.Default.lang ?? "en";
            _uwp = MainWindow.Localization.LoadLocalization(languageCode, "uwp");
            label.Text = _uwp["main"]["label"];
            info2.Message = _uwp["main"]["info1"];
            b.Content = _uwp["main"]["b"];
            mode1Item.Content = _uwp["main"]["mode1"];
            selectAll.Content = _uwp["main"]["selectall"] ?? "Select all";
            removeXboxExtra.Content = _uwp["main"]["removexbox"] ?? "Also remove all Xbox components";
            mode2Item.Content = _uwp["main"]["mode2"];
            mode3Item.Content = _uwp["main"]["mode3"];
        }

        private static readonly (string key, string title, string loc, int mode, string[] ids, string[] extra)[] Defs =
        {
            ("copilot", "Microsoft 365 Copilot", "u31", 1, new[]{"Microsoft.Copilot","Microsoft.MicrosoftOfficeHub"}, null),
            ("teams", "Microsoft Teams", "u29", 1, new[]{"MSTeams"}, null),
            ("todos", "Microsoft To Do", "u30", 1, new[]{"Microsoft.Todos"}, null),
            ("solitaire", "Solitaire Collection", "u2", 1, new[]{"Microsoft.MicrosoftSolitaireCollection"}, null),
            ("messaging", "Messaging", "u3", 1, new[]{"Microsoft.Messaging"}, null),
            ("cortana", "Cortana", "u4", 1, new[]{"Microsoft.549981C3F5F10"}, null),
            ("gethelp", "Get Help", "u5", 1, new[]{"Microsoft.GetHelp"}, null),
            ("feedback", "Feedback Hub", "u6", 1, new[]{"Microsoft.WindowsFeedbackHub"}, null),
            ("3d", "3D Viewer, Paint 3D", "u8", 1, new[]{"Microsoft.Microsoft3DViewer","Microsoft.MSPaint","Microsoft.3DBuilder"}, null),
            ("phone", "Phone Link", "u9", 1, new[]{"Microsoft.YourPhone"}, null),
            ("maps", "Maps", "u10", 1, new[]{"Microsoft.WindowsMaps"}, null),
            ("powerautomate", "Power Automate", "u11", 1, new[]{"Microsoft.PowerAutomateDesktop"}, null),
            ("clipchamp", "Clipchamp", "u12", 1, new[]{"Clipchamp.Clipchamp"}, null),
            ("mail", "Mail, Calendar, People", "u13", 1, new[]{"microsoft.windowscommunicationsapps","Microsoft.People"}, null),
            ("onenote", "OneNote", "u14", 1, new[]{"Microsoft.Office.OneNote"}, null),
            ("devhome", "Dev Home", "u7", 1, new[]{"Microsoft.Windows.DevHome"}, null),
            ("quickassist", "Quick Assist", "u33", 1, new[]{"MicrosoftCorporationII.QuickAssist"}, null),
            ("xbox", "Xbox", "u24", 1, new[]{"Microsoft.XboxApp","Microsoft.GamingApp"},
                new[]{"Microsoft.XboxIdentityProvider","Microsoft.Xbox.TCUI","Microsoft.XboxSpeechToTextOverlay","Microsoft.XboxGamingOverlay","Microsoft.XboxGameOverlay","Microsoft.XboxGameCallableUI","Microsoft.Xbox.Core","Microsoft.Xbox.Interactive"}),
            ("onedrive", "OneDrive", "u32", 1, new[]{"OneDrive"}, null),
            ("skype", "Skype", "u26", 1, new[]{"Microsoft.SkypeApp"}, null),
            ("mixedreality", "Mixed Reality Portal", "u1", 1, new[]{"Microsoft.MixedReality.Portal"}, null),
            ("music", "Media Player", "u15", 2, new[]{"Microsoft.ZuneMusic"}, null),
            ("video", "Movies & TV", "u16", 2, new[]{"Microsoft.ZuneVideo"}, null),
            ("camera", "Camera", "u17", 2, new[]{"Microsoft.WindowsCamera"}, null),
            ("news", "News", "u18", 2, new[]{"Microsoft.BingNews"}, null),
            ("weather", "Weather", "u19", 2, new[]{"Microsoft.BingWeather"}, null),
            ("sticky", "Sticky Notes", "u20", 2, new[]{"Microsoft.MicrosoftStickyNotes"}, null),
            ("soundrecorder", "Sound Recorder", "u22", 2, new[]{"Microsoft.WindowsSoundRecorder"}, null),
            ("getstarted", "Tips", "u21", 2, new[]{"Microsoft.Getstarted"}, null),
            ("alarms", "Alarms & Clock", "u27", 2, new[]{"Microsoft.WindowsAlarms"}, null),
            ("outlook", "Outlook", "u28", 3, new[]{"Microsoft.OutlookForWindows"}, null),
            ("store", "Microsoft Store", "u23", 3, new[]{"Microsoft.WindowsStore"}, null),
            ("paint", "Paint", "u37", 3, new[]{"Microsoft.Paint"}, null),
            ("notepad", "Notepad", "u38", 3, new[]{"Microsoft.WindowsNotepad"}, null),
            ("calculator", "Calculator", "u39", 3, new[]{"Microsoft.WindowsCalculator"}, null),
        };

        private void BuildAppList()
        {
            _apps.Clear();
            var locMain = _uwp != null ? _uwp["main"] : null;
            foreach (var d in Defs)
            {
                string title = d.title;
                try
                {
                    if (locMain != null && locMain[d.loc] != null) title = locMain[d.loc].ToString();
                }
                catch { if (d.key == "mail" || d.key == "3d" || d.key == "xbox" || d.key == "onedrive") title = d.title; }
                _apps.Add(new AppDef
                {
                    Key = d.key,
                    Title = title,
                    LocKey = d.loc,
                    PackageIds = d.ids,
                    ExtraPackages = d.extra,
                    Mode = d.mode
                });
            }
            RebuildRows();
        }

        private void RebuildRows()
        {
            appsPanel.Children.Clear();
            int mode = modeCombo.SelectedIndex + 1;
            foreach (var app in _apps.Where(a => a.Mode == mode))
            {
                var image = new Image { Width = 24, Height = 24, Margin = new Thickness(0, 0, 12, 0), Source = app.Icon };
                var title = new TextBlock { Text = app.Title, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
                var sub = new TextBlock { Text = "", FontSize = 11, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center, IsChecked = _selected.Contains(app), Margin = new Thickness(0, 0, 12, 0) };
                check.Checked += (s, e) => { if (!_selected.Contains(app)) _selected.Add(app); UpdateStartButton(); };
                check.Unchecked += (s, e) => { _selected.Remove(app); UpdateStartButton(); };

                var grid = new StackPanel { Orientation = Orientation.Horizontal };
                grid.Children.Add(check);
                grid.Children.Add(image);
                grid.Children.Add(title);
                grid.Children.Add(sub);
                var row = new Border
                {
                    Child = grid,
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 4),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                    Cursor = Cursors.Hand,
                    Tag = app
                };
                row.MouseLeftButtonUp += Row_MouseLeftButtonUp;
                app.Box = check;
                app.Row = row;
                app.TitleBlock = sub;
                appsPanel.Children.Add(row);
                UpdateRowState(app);
            }
        }

        private void Row_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border row && row.Tag is AppDef app && app.Box != null && app.Box.IsEnabled)
                app.Box.IsChecked = app.Box.IsChecked != true;
        }

        private void UpdateRowState(AppDef app)
        {
            bool installed = IsInstalled(app);
            if (app.Row != null)
            {
                app.Row.Opacity = installed ? 1.0 : 0.45;
                app.Row.IsEnabled = installed;
            }
            if (app.Box != null) app.Box.IsEnabled = installed;
            if (app.TitleBlock != null)
                app.TitleBlock.Text = installed ? (_uwp != null ? _uwp["main"]["is"].ToString() : "installed") : (_uwp != null ? _uwp["main"]["isnt"].ToString() : "not installed");
            if (!installed) { _selected.Remove(app); if (app.Box != null) app.Box.IsChecked = false; }
        }

        private bool IsInstalled(AppDef app)
        {
            if (app.Key == "onedrive")
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                return new[] { Path.Combine(local, "Microsoft", "OneDrive", "OneDrive.exe"), Path.Combine(pf, "Microsoft OneDrive", "OneDrive.exe"), Path.Combine(pf86, "Microsoft OneDrive", "OneDrive.exe") }.Any(File.Exists);
            }
            return app.PackageIds.Any(id => _installed.Keys.Any(k => k.Equals(id, StringComparison.OrdinalIgnoreCase) || k.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase)));
        }

        private async Task CheckInstalledAsync()
        {
            if (_checking) return;
            _checking = true;
            checkRing.IsActive = true;
            statusText.Text = _uwp != null ? _uwp["main"]["chk"].ToString() : "Checking installed UWP apps…";
            try
            {
                _installed = await GetInstalledPackagesAsync();
                var iconTasks = new List<Task>();
                foreach (var app in _apps)
                {
                    UpdateRowState(app);
                    if (IsInstalled(app) && app.Icon == null)
                    {
                        var loc = app.PackageIds.Select(id => _installed.Keys.FirstOrDefault(k => k.Equals(id, StringComparison.OrdinalIgnoreCase) || k.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase)))
                            .Where(k => k != null).Select(k => _installed[k]).FirstOrDefault();
                        if (!string.IsNullOrEmpty(loc))
                        {
                            iconTasks.Add(Task.Run(() => LoadIcon(app, loc)).ContinueWith(t =>
                            {
                                app.Icon = t.Result;
                                Dispatcher.Invoke(() => { app.Row?.GetChild<Image>()?.SetValue(Image.SourceProperty, app.Icon); });
                            }));
                        }
                    }
                }
                await Task.WhenAll(iconTasks);
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
            finally { checkRing.IsActive = false; _checking = false; }
            UpdateStartButton();
            statusText.Text = _uwp != null ? _uwp["main"]["comp"].ToString() : "Done";
        }

        private static ImageSource LoadIcon(AppDef app, string installLocation)
        {
            try
            {
                if (string.IsNullOrEmpty(installLocation) || !Directory.Exists(installLocation)) return null;
                string[] preferred = { "Square44x44Logo.png", "Square150x150Logo.png", "Square30x30Logo.png" };
                string[] files = Directory.GetFiles(installLocation, "*.png", SearchOption.AllDirectories);
                foreach (var p in preferred)
                {
                    var match = files.FirstOrDefault(f => Path.GetFileName(f).StartsWith(p, StringComparison.OrdinalIgnoreCase) && !f.Contains("contrast", StringComparison.OrdinalIgnoreCase));
                    if (match == null) match = files.FirstOrDefault(f => f.IndexOf(p.Replace(".png", ""), StringComparison.OrdinalIgnoreCase) >= 0);
                    if (match != null)
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(match);
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch { }
            return null;
        }

        private static async Task<Dictionary<string, string>> GetInstalledPackagesAsync()
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string script = "Get-AppxPackage | ForEach-Object { \"$($_.Name)|$($_.InstallLocation)\" }";
            string output = await RunPowerShellAsync(script, 15000);
            foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length >= 2) dict[parts[0].Trim()] = parts[1].Trim();
            }
            return dict;
        }

        private static async Task<string> RunPowerShellAsync(string script, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                if (p == null) return "";
                var stdoutTask = p.StandardOutput.ReadToEndAsync();
                var stderrTask = p.StandardError.ReadToEndAsync();
                var finished = await Task.WhenAny(Task.WhenAll(stdoutTask, stderrTask), Task.Delay(timeoutMs)) == Task.WhenAll(stdoutTask, stderrTask);
                if (!finished)
                {
                    try { p.Kill(true); } catch { }
                    return "";
                }
                return await stdoutTask;
            }
            catch { return ""; }
        }

        private void UpdateStartButton()
        {
            if (b != null) b.IsEnabled = _selected.Any(s => s.Mode == (modeCombo.SelectedIndex + 1));
        }

        private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsInitialized) return;
            RebuildRows();
            selectAll.IsChecked = false;
            UpdateStartButton();
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool on = selectAll.IsChecked == true;
            int mode = modeCombo.SelectedIndex + 1;
            foreach (var app in _apps.Where(a => a.Mode == mode && a.Box != null && a.Box.IsEnabled))
                app.Box.IsChecked = on;
        }

        private async void b_Click(object sender, RoutedEventArgs e)
        {
            int mode = modeCombo.SelectedIndex + 1;
            var selected = _apps.Where(a => a.Mode == mode && a.Box != null && a.Box.IsChecked == true && IsInstalled(a)).ToList();
            if (selected.Count == 0)
            {
                statusText.Text = _uwp != null ? _uwp["status"]["noapps"].ToString() : "No apps selected.";
                return;
            }

            var dialog = new ILOVEMAKUTWEAKERDialog(string.Join(", ", selected.Select(s => s.Title).Take(4)) + (selected.Count > 4 ? "…" : ""));
            await dialog.ShowAsync();
            int result = await dialog.TaskCompletionSource.Task;
            if (result == 0) return;

            foreach (var app in selected)
                foreach (var id in app.PackageIds) _selected.Remove(app);

            loadingPanel.Visibility = Visibility.Visible;
            loadingPanel.Opacity = 1;
            ring.IsActive = true;
            t.Text = _uwp != null ? _uwp["status"]["started"].ToString() : "Removing selected UWP apps…";
            if (Application.Current.MainWindow is MainWindow mw) mw.NavigationView_Root.IsEnabled = false;

            var removed = await Task.Run(() => RemoveApps(selected));

            ring.IsActive = false;
            loadingPanel.Visibility = Visibility.Collapsed;
            if (Application.Current.MainWindow is MainWindow mw2) mw2.NavigationView_Root.IsEnabled = true;

            ShowSuccess();
            statusText.Text = _uwp != null ? _uwp["status"]["complete"].ToString() : "Done";
            await CheckInstalledAsync();
        }

        private static async Task<int> RemoveApps(List<AppDef> apps)
        {
            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            foreach (var app in apps)
            {
                if (app.Key == "onedrive")
                {
                    sb.AppendLine("Stop-Process -Name OneDrive -Force -ErrorAction SilentlyContinue");
                    sb.AppendLine("if (Test-Path \"$env:SystemRoot\\System32\\OneDriveSetup.exe\") { Start-Process \"$env:SystemRoot\\System32\\OneDriveSetup.exe\" -ArgumentList '/uninstall' -WindowStyle Hidden -Wait }");
                    sb.AppendLine("foreach ($p in @(\"$env:LocalAppData\\Microsoft\\OneDrive\", \"$env:ProgramData\\Microsoft OneDrive\", \"$env:UserProfile\\OneDrive\")) { if ((Test-Path $p) -and -not (Get-ChildItem $p -Force -ErrorAction SilentlyContinue | Select-Object -First 1)) { Remove-Item $p -Recurse -Force -ErrorAction SilentlyContinue } }");
                    sb.AppendLine("Remove-ItemProperty -Path 'HKCU:\\Software\\Microsoft\\OneDrive' -Name * -ErrorAction SilentlyContinue");
                    continue;
                }
                var ids = app.PackageIds.Concat(app.Key == "xbox" && app.ExtraPackages != null ? app.ExtraPackages : Array.Empty<string>()).ToArray();
                foreach (var id in ids)
                {
                    sb.AppendLine($"Get-AppxPackage -AllUsers -Name '{id}' | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue");
                    sb.AppendLine($"Get-AppxProvisionedPackage -Online | Where-Object {{ $_.DisplayName -eq '{id}' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue");
                }
            }
            await RunPowerShellAsync(sb.ToString(), 180000);
            return apps.Count;
        }

        private async void ShowSuccess()
        {
            SuccessOverlay.Visibility = Visibility.Visible;
            SuccessOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
            await Task.Delay(1600);
            SuccessOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300)));
            await Task.Delay(320);
            SuccessOverlay.Visibility = Visibility.Collapsed;
            SuccessOverlay.Opacity = 0;
        }
    }

    internal static class VisualExtensions
    {
        public static T GetChild<T>(this DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var res = GetChild<T>(child);
                if (res != null) return res;
            }
            return null;
        }
    }
}
