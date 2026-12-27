using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MakuTweakerNew
{
    public partial class AppInstal : Page
    {
        public class AppEntry
        {
            public string Name { get; set; } = "";
            public string Publisher { get; set; } = "";
            public string InstallDateRaw { get; set; } = "";
            public DateTime InstallDate { get; set; } = DateTime.MinValue;
            public string InstallDateDisplay => InstallDate == DateTime.MinValue ? "—" : InstallDate.ToString("dd.MM.yyyy");
            public string Version { get; set; } = "";
            public string UninstallString { get; set; } = "";
            public string QuietUninstallString { get; set; } = "";
            public string InstallLocation { get; set; } = "";
            public string DisplayIcon { get; set; } = "";
            public string RegHive { get; set; } = "";
            public RegistryView RegView { get; set; } = RegistryView.Registry64;
            public string RegSubKey { get; set; } = "";
            public bool IsSystem { get; set; }
            public ImageSource Icon { get; set; }
        }

        private readonly ObservableCollection<AppEntry> _all = new ObservableCollection<AppEntry>();
        private readonly ObservableCollection<AppEntry> _view = new ObservableCollection<AppEntry>();
        private string _query = "";
        private bool _loaded;
        private dynamic _loc;
        private string L(string key, string fallback)
        {
            try { if (_loc != null && _loc["main"] != null && _loc["main"][key] != null) return _loc["main"][key].ToString(); } catch { }
            return fallback;
        }

        public AppInstal()
        {
            InitializeComponent();
            appsList.ItemsSource = _view;
            _loc = MainWindow.Localization.LoadLocalization(Properties.Settings.Default.lang ?? "en", "apps");
            ApplyLocalization();
            LoadPrefs();
            Loaded += async (_, __) => { if (!_loaded) await LoadAppsAsync(); };
        }

        private void ApplyLocalization()
        {
            label.Text = L("label", "Application Management");
            sort0.Content = L("sort_az", "Name (A–Z)");
            sort1.Content = L("sort_za", "Name (Z–A)");
            sort2.Content = L("sort_new", "Newest installed first");
            sort3.Content = L("sort_old", "Oldest installed first");
            exportBtn.Content = L("export", "Export to TXT");
            refreshBtn.Content = L("refresh", "Refresh");
            colName.Text = L("col_name", "Application");
            colPublisher.Text = L("col_publisher", "Publisher");
            colDate.Text = L("col_date", "Install date");
            colVersion.Text = L("col_version", "Version");
            showSystemCheck.Content = L("showsystem", "Show system components and Microsoft service entries");
            doubleClickCheck.Content = L("dblclick", "Uninstall on double click");
            clearHiddenBtn.Content = L("clearhidden", "Show all publishers");
            foreach (var mi in appsList.ContextMenu?.Items.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>())
            {
                if (mi.Header?.ToString() == "Uninstall") mi.Header = L("uninstall", "Uninstall");
                else if (mi.Header?.ToString() == "Open file location") mi.Header = L("openloc", "Open file location");
                else if (mi.Header?.ToString()?.StartsWith("Hide all") == true) mi.Header = L("hidepublisher", "Hide all apps of this publisher");
            }
            UpdateHiddenPublishersText();
        }

        private void List_Loaded(object sender, RoutedEventArgs e)
        {
        }

        private void LoadPrefs()
        {
            var p = AppPrefs.Data;
            showSystemCheck.IsChecked = p.AppsShowSystem;
            doubleClickCheck.IsChecked = p.AppsDoubleClickUninstall;
            sortCombo.SelectedIndex = Math.Clamp(p.AppsSortMode, 0, 3);
            UpdateHiddenPublishersText();
        }

        private void UpdateHiddenPublishersText()
        {
            var hidden = AppPrefs.Data.HiddenPublishers;
            hiddenPublishersText.Text = hidden.Count == 0
                ? L("hiddenpub_none", "Hidden publishers: none")
                : string.Format(L("hiddenpub", "Hidden publishers ({0}): {1}"), hidden.Count, string.Join(", ", hidden.Take(3)) + (hidden.Count > 3 ? "…" : ""));
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loaded) return;
            AppPrefs.Data.AppsShowSystem = showSystemCheck.IsChecked == true;
            AppPrefs.Data.AppsDoubleClickUninstall = doubleClickCheck.IsChecked == true;
            AppPrefs.Save();
            ApplyFilter();
        }

        private void ClearHidden_Click(object sender, RoutedEventArgs e)
        {
            AppPrefs.Data.HiddenPublishers.Clear();
            AppPrefs.Save();
            UpdateHiddenPublishersText();
            ApplyFilter();
        }

        private async Task LoadAppsAsync()
        {
            loadRing.IsActive = true;
            statusText.Text = L("loading", "Loading installed applications…");
            try
            {
                var list = await Task.Run(() => ReadInstalledApps());
                _all.Clear();
                foreach (var app in list) _all.Add(app);
                _loaded = true;
                ApplyFilter();
                statusText.Text = string.Format(L("shown", "{0} applications shown, {1} installed in total"), _view.Count, _all.Count);
            }
            catch (Exception ex)
            {
                statusText.Text = "Error: " + ex.Message;
            }
            finally { loadRing.IsActive = false; }
        }

        private static List<AppEntry> ReadInstalledApps()
        {
            var result = new List<AppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void ScanHive(RegistryHive hive, RegistryView view)
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall == null) return;

                    foreach (var subName in uninstall.GetSubKeyNames())
                    {
                        try
                        {
                            using var key = uninstall.OpenSubKey(subName);
                            if (key == null) continue;
                            string name = key.GetValue("DisplayName") as string;
                            if (string.IsNullOrWhiteSpace(name)) continue;

                            string uninstallStr = key.GetValue("UninstallString") as string ?? "";
                            string quietStr = key.GetValue("QuietUninstallString") as string ?? "";
                            string publisher = key.GetValue("Publisher") as string ?? "";
                            string version = key.GetValue("DisplayVersion") as string ?? "";
                            string dateRaw = key.GetValue("InstallDate") as string ?? "";
                            string installLoc = key.GetValue("InstallLocation") as string ?? "";
                            string displayIcon = key.GetValue("DisplayIcon") as string ?? "";
                            string releaseType = key.GetValue("ReleaseType") as string ?? "";
                            string parentKey = key.GetValue("ParentKeyName") as string ?? "";
                            int systemComponent = 0;
                            try { systemComponent = key.GetValue("SystemComponent") != null ? Convert.ToInt32(key.GetValue("SystemComponent")) : 0; } catch { }

                            if (string.IsNullOrWhiteSpace(uninstallStr) && string.IsNullOrWhiteSpace(quietStr)) continue;
                            if (seen.Contains(name + "|" + version)) continue;

                            bool isSystem = systemComponent == 1 ||
                                            (!string.IsNullOrEmpty(releaseType) &&
                                             (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                                              releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase) ||
                                              releaseType.Contains("Security", StringComparison.OrdinalIgnoreCase))) ||
                                            !string.IsNullOrEmpty(parentKey) ||
                                            name.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ||
                                            name.StartsWith("Update for", StringComparison.OrdinalIgnoreCase) ||
                                            name.StartsWith("Security Update", StringComparison.OrdinalIgnoreCase) ||
                                            name.StartsWith("Hotfix", StringComparison.OrdinalIgnoreCase);

                            DateTime parsedDate = DateTime.MinValue;
                            if (!string.IsNullOrWhiteSpace(dateRaw))
                            {
                                if (DateTime.TryParseExact(dateRaw.Trim(), new[] { "yyyyMMdd", "yyyy-MM-dd", "yyyy/MM/dd" },
                                        System.Globalization.CultureInfo.InvariantCulture,
                                        System.Globalization.DateTimeStyles.None, out var dt))
                                    parsedDate = dt;
                            }

                            string hiveName = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";
                            string regPath = $@"{(hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE")}\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{subName}";

                            var entry = new AppEntry
                            {
                                Name = name.Trim(),
                                Publisher = publisher.Trim(),
                                Version = version.Trim(),
                                InstallDateRaw = dateRaw,
                                InstallDate = parsedDate,
                                UninstallString = uninstallStr.Trim(),
                                QuietUninstallString = quietStr.Trim(),
                                InstallLocation = installLoc.Trim().Trim('"'),
                                DisplayIcon = displayIcon.Trim(),
                                RegHive = hiveName,
                                RegView = view,
                                RegSubKey = subName,
                                IsSystem = isSystem,
                                Icon = ExtractIcon(displayIcon, installLoc, uninstallStr)
                            };
                            seen.Add(name + "|" + version);
                            result.Add(entry);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64);
            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Registry64);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Registry32);
            return result;
        }

        private static string CleanPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string v = value.Trim();
            int comma = v.IndexOf(',');
            if (comma > 0 && !v.Contains(".exe", StringComparison.OrdinalIgnoreCase)) v = v.Substring(0, comma);
            comma = v.IndexOf(",", StringComparison.Ordinal);
            if (v.EndsWith(".exe") == false && v.Contains(',') && v.ToLower().Contains(".ico"))
                v = v.Substring(0, comma);
            v = v.Trim().Trim('"');
            return Environment.ExpandEnvironmentVariables(v);
        }

        private static ImageSource ExtractIcon(string displayIcon, string installLocation, string uninstallString)
        {
            try
            {
                string candidate = CleanPath(displayIcon);
                if (string.IsNullOrEmpty(candidate) || (!File.Exists(candidate) && !Directory.Exists(candidate)))
                {
                    if (!string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation))
                    {
                        candidate = Directory.GetFiles(installLocation, "*.exe", SearchOption.TopDirectoryOnly)
                            .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() ?? "";
                    }
                }
                if ((string.IsNullOrEmpty(candidate) || !File.Exists(candidate)) && !string.IsNullOrWhiteSpace(uninstallString))
                {
                    string exe = ExtractExecutableFromCommand(uninstallString);
                    if (File.Exists(exe)) candidate = exe;
                }
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate) &&
                    (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || candidate.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)))
                {
                    using var icon = Icon.ExtractAssociatedIcon(candidate);
                    if (icon != null)
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string ExtractExecutableFromCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return "";
            string cmd = Environment.ExpandEnvironmentVariables(command.Trim());
            if (cmd.StartsWith("\""))
            {
                int end = cmd.IndexOf('"', 1);
                if (end > 1) return cmd.Substring(1, end - 1);
            }
            int exeIdx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0) return cmd.Substring(0, exeIdx + 4).Trim().Trim('"');
            return cmd.Split(' ')[0].Trim('"');
        }

        private void ApplyFilter()
        {
            if (!_loaded) return;
            var hidden = AppPrefs.Data.HiddenPublishers;
            IEnumerable<AppEntry> q = _all;
            if (!AppPrefs.Data.AppsShowSystem) q = q.Where(a => !a.IsSystem);
            if (hidden.Count > 0) q = q.Where(a => !hidden.Contains(a.Publisher, StringComparer.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(_query))
            {
                string s = _query.Trim().ToLowerInvariant();
                q = q.Where(a => a.Name.ToLowerInvariant().Contains(s) || a.Publisher.ToLowerInvariant().Contains(s));
            }

            switch (sortCombo.SelectedIndex)
            {
                case 1: q = q.OrderByDescending(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
                case 2: q = q.OrderByDescending(a => a.InstallDate == DateTime.MinValue ? DateTime.MinValue : a.InstallDate).ThenBy(a => a.Name); break;
                case 3: q = q.OrderBy(a => a.InstallDate == DateTime.MinValue ? DateTime.MaxValue : a.InstallDate).ThenBy(a => a.Name); break;
                default: q = q.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
            }

            _view.Clear();
            foreach (var a in q) _view.Add(a);
            statusText.Text = string.Format(L("shown", "{0} applications shown, {1} installed in total"), _view.Count, _all.Count);
        }

        public void FilterApps(string query)
        {
            _query = query ?? "";
            ApplyFilter();
        }

        private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            AppPrefs.Data.AppsSortMode = sortCombo.SelectedIndex;
            AppPrefs.Save();
            ApplyFilter();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAppsAsync();

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            settingsPanel.Visibility = settingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text file (*.txt)|*.txt",
                FileName = $"MakuTweaker Apps {DateTime.Now:yyyy-MM-dd}.txt"
            };
            if (dlg.ShowDialog() != true) return;
            var sb = new StringBuilder();
            sb.AppendLine("MakuTweaker // Installed applications");
            sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(new string('-', 80));
            foreach (var a in _view)
                sb.AppendLine($"{a.Name}\t{a.Version}\t{a.Publisher}\t{a.InstallDateDisplay}");
            File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
            statusText.Text = string.Format(L("exported", "Exported {0} applications to {1}"), _view.Count, Path.GetFileName(dlg.FileName));
        }

        private AppEntry Selected => appsList.SelectedItem as AppEntry;

        private void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete) { UninstallSelected(); e.Handled = true; }
        }

        private void Page_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete) { UninstallSelected(); e.Handled = true; }
        }

        private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (AppPrefs.Data.AppsDoubleClickUninstall) UninstallSelected();
            else OpenLocation(Selected);
        }

        private void Uninstall_Click(object sender, RoutedEventArgs e) => UninstallSelected();

        private void OpenLocation_Click(object sender, RoutedEventArgs e) => OpenLocation(Selected);

        private void HidePublisher_Click(object sender, RoutedEventArgs e)
        {
            var app = Selected;
            if (app == null || string.IsNullOrWhiteSpace(app.Publisher)) return;
            if (!AppPrefs.Data.HiddenPublishers.Contains(app.Publisher, StringComparer.OrdinalIgnoreCase))
            {
                AppPrefs.Data.HiddenPublishers.Add(app.Publisher);
                AppPrefs.Save();
            }
            UpdateHiddenPublishersText();
            ApplyFilter();
        }

        private void OpenLocation(AppEntry app)
        {
            if (app == null) return;
            try
            {
                string path = app.InstallLocation;
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                {
                    string exe = ExtractExecutableFromCommand(app.UninstallString);
                    if (File.Exists(exe)) path = exe;
                }
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    Process.Start("explorer.exe", $"/select,\"{path}\"");
                else if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                    Process.Start("explorer.exe", $"\"{path}\"");
                else
                    statusText.Text = L("locationna", "File location is not available for this application.");
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
        }

        private async void UninstallSelected()
        {
            var app = Selected;
            if (app == null) return;

            string cmd = !string.IsNullOrWhiteSpace(app.QuietUninstallString) ? app.QuietUninstallString : app.UninstallString;
            bool started = false;
            int exitCode = 0;

            try
            {
                if (cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string args = cmd.Substring(cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) + 7).Trim();
                    if (args.StartsWith("/I", StringComparison.OrdinalIgnoreCase)) args = "/X" + args.Substring(2);
                    else if (args.StartsWith("/i")) args = "/x" + args.Substring(2);
                    var psi = new ProcessStartInfo("msiexec.exe", args) { UseShellExecute = true };
                    var p = Process.Start(psi);
                    if (p != null) { await p.WaitForExitAsync(); exitCode = p.ExitCode; started = true; }
                }
                else
                {
                    string exe = ExtractExecutableFromCommand(cmd);
                    if (!File.Exists(exe)) { started = false; }
                    else
                    {
                        string args = cmd.StartsWith("\"")
                            ? (cmd.IndexOf('"', 1) is int q && q > 0 ? cmd.Substring(q + 1).Trim() : "")
                            : cmd.Substring(exe.Length).Trim();
                        var psi = new ProcessStartInfo(exe) { Arguments = args, UseShellExecute = true };
                        var p = Process.Start(psi);
                        if (p != null) { await p.WaitForExitAsync(); exitCode = p.ExitCode; started = true; }
                        else started = false;
                    }
                }
            }
            catch { started = false; exitCode = -1; }

            if (!started || exitCode != 0)
            {
                string reason = !started
                    ? L("notfound", "The uninstaller was not found or could not be started.")
                    : string.Format(L("errorcode", "The uninstaller finished with an error (code {0})."), exitCode);
                var res = iNKORE.UI.WPF.Modern.Controls.MessageBox.Show(
                    $"{reason}\n\n{L("cleanupq", "Do you want to completely remove this entry from the MakuTweaker list and the Windows registry?")}",
                    "MakuTweaker — " + L("label", "Application Management"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res == MessageBoxResult.Yes)
                {
                    bool removed = RemoveRegistryEntry(app);
                    if (removed)
                    {
                        _all.Remove(app);
                        ApplyFilter();
                        statusText.Text = string.Format(L("removed", "Removed leftover entry: {0}"), app.Name);
                    }
                    else statusText.Text = L("removefail", "Could not remove the registry entry (run as administrator).");
                }
            }
            else
            {
                _all.Remove(app);
                ApplyFilter();
                statusText.Text = string.Format(L("uninstalled", "Uninstalled: {0}"), app.Name);
            }
        }

        private static bool RemoveRegistryEntry(AppEntry app)
        {
            try
            {
                RegistryHive hive = app.RegHive == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
                using var root = RegistryKey.OpenBaseKey(hive, app.RegView);
                root.DeleteSubKeyTree($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{app.RegSubKey}", false);
                return true;
            }
            catch { return false; }
        }
    }
}
