using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MakuTweakerNew
{
    public partial class StartupManager : Page
    {
        public class StartupItem : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;
            private void On(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

            private bool _enabled;
            public bool Enabled
            {
                get => _enabled;
                set
                {
                    if (_enabled == value) return;
                    _enabled = value;
                    On(nameof(Enabled));
                    On(nameof(StatusText));
                    if (SuppressChange || OwnerLabel == null) return;
                    StartupManager.ApplyEnabled(this, value);
                }
            }
            public string StatusText => Enabled ? (OwnerLabel("enabled", "Enabled")) : (OwnerLabel("disabled", "Disabled"));
            public Func<string, string, string> OwnerLabel { get; set; }
            public bool SuppressChange { get; set; }
            public string Name { get; set; } = "";
            public string Command { get; set; } = "";
            public string SourceKey { get; set; } = "";     // Run, RunOnce, Folder, Store
            public string SourceLabel { get; set; } = "";
            public string RegistryHive { get; set; } = "";  // HKCU / HKLM
            public RegistryView RegistryView { get; set; } = RegistryView.Registry64;
            public string RegistrySubKey { get; set; } = "";
            public string ValueName { get; set; } = "";
            public string FilePath { get; set; } = "";
            public string StartupTaskId { get; set; } = "";
            public ImageSource Icon { get; set; }
        }

        private readonly List<StartupItem> _all = new List<StartupItem>();
        private readonly ObservableCollection<StartupItem> _view = new ObservableCollection<StartupItem>();
        private string _query = "";
        private bool _loading;
        private dynamic _loc;
        private string L(string key, string fallback)
        {
            try { if (_loc != null && _loc["main"] != null && _loc["main"][key] != null) return _loc["main"][key].ToString(); } catch { }
            return fallback;
        }

        public StartupManager()
        {
            InitializeComponent();
            itemsList.ItemsSource = _view;
            _loc = MainWindow.Localization.LoadLocalization(Properties.Settings.Default.lang ?? "en", "startup");
            label.Text = L("label", "Startup Management");
            ((ComboBoxItem)sortCombo.Items[0]).Content = L("sortname", "Sort by name");
            ((ComboBoxItem)sortCombo.Items[1]).Content = L("sortstatus", "Sort by status");
            addBtn.Content = L("add", "Add application");
            refreshBtn.Content = L("refresh", "Refresh");
            foreach (var mi in itemsList.ContextMenu?.Items.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>())
            {
                if (mi.Header?.ToString() == "Delete from startup") mi.Header = L("delete", "Delete from startup");
                else if (mi.Header?.ToString() == "Open file location") mi.Header = L("openloc", "Open file location");
            }
            sortCombo.SelectedIndex = Math.Clamp(AppPrefs.Data.StartupSortMode, 0, 1);
            Loaded += async (_, __) => { if (!_loadedOnce) { _loadedOnce = true; await LoadAsync(); } };
        }

        private bool _loadedOnce;

        private async Task LoadAsync()
        {
            if (_loading) return;
            _loading = true;
            loadRing.IsActive = true;
            statusText.Text = L("loading", "Collecting startup items…");
            try
            {
                var list = await Task.Run(() =>
                {
                    var items = CollectStartupItems();
                    items.AddRange(CollectStoreStartupItems());
                    return items;
                });

                foreach (var it in list)
                {
                    it.OwnerLabel = L;
                    it.SourceLabel = LocalizeSource(it);
                }
                _all.Clear();
                _all.AddRange(list);
                ApplyFilter();
                statusText.Text = string.Format(L("status", "{0} startup items"), _view.Count);
            }
            catch (Exception ex) { statusText.Text = "Error: " + ex.Message; }
            finally { loadRing.IsActive = false; _loading = false; }
        }

        private static List<StartupItem> CollectStartupItems()
        {
            var list = new List<StartupItem>();

            void ReadRun(RegistryHive hive, RegistryView view, string subKey, string sourceKey, string sourceLabel)
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var key = root.OpenSubKey(subKey);
                    if (key == null) return;
                    foreach (var name in key.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(name)) continue;
                        string cmd = key.GetValue(name)?.ToString() ?? "";
                        if (string.IsNullOrWhiteSpace(cmd)) continue;
                        bool enabled = true;
                        try
                        {
                            string approvedKey = view == RegistryView.Registry32 && hive == RegistryHive.LocalMachine
                                ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"
                                : @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
                            using var appKey = root.OpenSubKey(approvedKey);
                            if (appKey?.GetValue(name) is byte[] bytes && bytes.Length > 0)
                                enabled = bytes[0] == 2 || bytes[0] == 6;
                        }
                        catch { }
                        list.Add(new StartupItem
                        {
                            Name = name,
                            Command = cmd,
                            SourceKey = sourceKey,
                            SourceLabel = sourceLabel,
                            RegistryHive = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM",
                            RegistryView = view,
                            RegistrySubKey = subKey,
                            ValueName = name,
                            Enabled = enabled,
                            Icon = GetIconForCommand(cmd)
                        });
                    }
                }
                catch { }
            }

            ReadRun(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "User");
            ReadRun(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "RunOnce", "User (once)");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "All users");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "RunOnce", "All users (once)");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Run", "All users (32-bit)");
            ReadRun(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "RunOnce", "All users (once, 32-bit)");

            void ReadFolder(Environment.SpecialFolder folder, string label, bool allUsers)
            {
                try
                {
                    string dir = Environment.GetFolderPath(folder);
                    if (!Directory.Exists(dir)) return;
                    foreach (var file in Directory.GetFiles(dir))
                    {
                        string name = Path.GetFileName(file);
                        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        bool enabled = true;
                        try
                        {
                            using var root = RegistryKey.OpenBaseKey(allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
                            using var appKey = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder");
                            if (appKey?.GetValue(name) is byte[] bytes && bytes.Length > 0)
                                enabled = bytes[0] == 2 || bytes[0] == 6;
                        }
                        catch { }
                        string target = file;
                        try
                        {
                            if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                            {
                                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                                if (shellType != null)
                                {
                                    dynamic sc = Activator.CreateInstance(shellType);
                                    dynamic shortcut = sc.CreateShortcut(file);
                                    target = (string)shortcut.TargetPath;
                                }
                            }
                            else if (file.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) target = "URL shortcut";
                        }
                        catch { }
                        list.Add(new StartupItem
                        {
                            Name = Path.GetFileNameWithoutExtension(name),
                            Command = target,
                            SourceKey = "Folder",
                            SourceLabel = label,
                            RegistryHive = allUsers ? "HKLM" : "HKCU",
                            RegistrySubKey = "Folder",
                            ValueName = name,
                            FilePath = file,
                            Enabled = enabled,
                            Icon = GetIconForPath(target)
                        });
                    }
                }
                catch { }
            }

            ReadFolder(Environment.SpecialFolder.Startup, "User folder", false);
            ReadFolder(Environment.SpecialFolder.CommonStartup, "All users folder", true);
            return list;
        }

        private static List<StartupItem> CollectStoreStartupItems()
        {
            // Store apps register startup tasks in the AppModel SystemAppData registry store.
            var list = new List<StartupItem>();
            try
            {
                using var root = Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData");
                if (root == null) return list;
                foreach (var pfn in root.GetSubKeyNames())
                {
                    using var pfnKey = root.OpenSubKey(pfn);
                    if (pfnKey == null) continue;
                    foreach (var appId in pfnKey.GetSubKeyNames())
                    {
                        using var appKey = pfnKey.OpenSubKey(appId);
                        if (appKey == null) continue;
                        foreach (var taskName in appKey.GetSubKeyNames())
                        {
                            if (!taskName.Contains("Startup", StringComparison.OrdinalIgnoreCase)) continue;
                            using var taskKey = appKey.OpenSubKey(taskName);
                            if (taskKey == null) continue;
                            object stateObj = taskKey.GetValue("State") ?? taskKey.GetValue("StartupTaskState");
                            if (stateObj == null) continue;
                            int state = 0;
                            try { state = Convert.ToInt32(stateObj); } catch { }
                            string display = pfn.Split('_')[0];
                            list.Add(new StartupItem
                            {
                                Name = display,
                                Command = $"{pfn}\\{appId}\\{taskName}",
                                SourceKey = "Store",
                                SourceLabel = "Microsoft Store",
                                RegistryHive = "HKCU",
                                RegistrySubKey = $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\{pfn}\{appId}\{taskName}",
                                ValueName = "State",
                                Enabled = state == 2 || state == 4
                            });
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private string LocalizeSource(StartupItem it)
        {
            if (it.SourceKey == "Store") return L("srcd_store", "Microsoft Store");
            if (it.SourceKey == "Folder")
                return it.RegistryHive == "HKLM" ? L("srcd_allfolder", "All users folder") : L("srcd_folder", "User folder");
            bool once = it.SourceKey == "RunOnce";
            if (it.RegistryHive == "HKLM")
                return once ? L("srcd_allonce", "All users (once)") : (it.RegistryView == RegistryView.Registry32 ? L("srcd_all32", "All users (32-bit)") : L("srcd_all", "All users"));
            return once ? L("srcd_useronce", "User (once)") : L("srcd_user", "User");
        }

        public static void ApplyEnabled(StartupItem item, bool enabled)
        {
            try
            {
                if (item.SourceKey == "Store")
                {
                    using var root = Registry.CurrentUser.CreateSubKey(item.RegistrySubKey, true);
                    if (root != null)
                    {
                        string valueName = root.GetValue("State") != null ? "State" : "StartupTaskState";
                        root.SetValue(valueName, enabled ? 2 : 1, RegistryValueKind.DWord);
                    }
                    return;
                }

                if (item.SourceKey == "Folder")
                {
                    bool allUsers = item.RegistryHive == "HKLM";
                    using var root = RegistryKey.OpenBaseKey(allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
                    using var appKey = root.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", true);
                    byte[] data = new byte[12];
                    data[0] = (byte)(enabled ? 2 : 3);
                    appKey?.SetValue(item.ValueName, data, RegistryValueKind.Binary);
                    return;
                }

                using (var root = RegistryKey.OpenBaseKey(item.RegistryHive == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, item.RegistryView))
                {
                    string approvedSub = item.RegistryView == RegistryView.Registry32 && item.RegistryHive == "HKLM"
                        ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"
                        : @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
                    using var appKey = root.CreateSubKey(approvedSub, true);
                    byte[] data = new byte[12];
                    data[0] = (byte)(enabled ? 2 : 3);
                    appKey?.SetValue(item.ValueName, data, RegistryValueKind.Binary);
                }
            }
            catch (Exception ex) { Debug.WriteLine("Could not change startup state: " + ex.Message); }
        }

        private static string CommandPath(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return "";
            string c = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (c.StartsWith("\""))
            {
                int e = c.IndexOf('"', 1);
                if (e > 1) return c.Substring(1, e - 1);
            }
            int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe > 0) return c.Substring(0, exe + 4).Trim();
            return c.Split(' ')[0];
        }

        private static ImageSource GetIconForCommand(string cmd) => GetIconForPath(CommandPath(cmd));

        private static ImageSource GetIconForPath(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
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

        private void ApplyFilter()
        {
            IEnumerable<StartupItem> q = _all;
            if (!string.IsNullOrWhiteSpace(_query))
            {
                string s = _query.Trim().ToLowerInvariant();
                q = q.Where(i => i.Name.ToLowerInvariant().Contains(s) ||
                                 (i.Command ?? "").ToLowerInvariant().Contains(s) ||
                                 (i.SourceLabel ?? "").ToLowerInvariant().Contains(s));
            }
            if (sortCombo.SelectedIndex == 1)
                q = q.OrderByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase);
            else
                q = q.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase);

            _view.Clear();
            foreach (var i in q) _view.Add(i);
            statusText.Text = string.Format(L("status", "{0} startup items"), _view.Count);
        }

        public void FilterStartup(string query)
        {
            _query = query ?? "";
            ApplyFilter();
        }

        private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            AppPrefs.Data.StartupSortMode = sortCombo.SelectedIndex;
            AppPrefs.Save();
            ApplyFilter();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select an application, shortcut or script",
                Filter = "Applications and scripts|*.exe;*.lnk;*.bat;*.cmd;*.vbs;*.ps1;*.url|All files|*.*",
                Multiselect = false
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                string file = dlg.FileName;
                if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                    Directory.CreateDirectory(startup);
                    File.Copy(file, Path.Combine(startup, Path.GetFileName(file)), true);
                    statusText.Text = string.Format(L("addshortcut", "Added shortcut to startup: {0}"), Path.GetFileName(file));
                }
                else
                {
                    using var key = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                    string name = Path.GetFileNameWithoutExtension(file);
                    string unique = name;
                    int n = 2;
                    while (key.GetValue(unique) != null) unique = $"{name} ({n++})";
                    key.SetValue(unique, $"\"{file}\"");
                    statusText.Text = string.Format(L("added", "Added to startup: {0}"), name);
                }
                _ = LoadAsync();
            }
            catch (Exception ex) { statusText.Text = "Error: " + ex.Message; }
        }

        private StartupItem Selected => itemsList.SelectedItem as StartupItem;

        private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelected();

        private void DeleteSelected()
        {
            var item = Selected;
            if (item == null) return;
            try
            {
                if (item.SourceKey == "Store")
                {
                    using var root = Registry.CurrentUser.CreateSubKey(item.RegistrySubKey, true);
                    if (root != null)
                    {
                        string valueName = root.GetValue("State") != null ? "State" : "StartupTaskState";
                        root.SetValue(valueName, 1, RegistryValueKind.DWord);
                    }
                }
                else if (item.SourceKey == "Folder")
                {
                    if (File.Exists(item.FilePath)) File.Delete(item.FilePath);
                }
                else
                {
                    using var root = RegistryKey.OpenBaseKey(item.RegistryHive == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, item.RegistryView);
                    using var key = root.OpenSubKey(item.RegistrySubKey, true);
                    key?.DeleteValue(item.ValueName, false);
                }
                _all.Remove(item);
                ApplyFilter();
            }
            catch (Exception ex) { statusText.Text = "Error: " + ex.Message; }
        }

        private void OpenLocation_Click(object sender, RoutedEventArgs e) => OpenLocation(Selected);

        private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(itemsList, d) is ListViewItem li && li.DataContext == Selected)
                OpenLocation(Selected);
        }

        private void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
        }

        private void Page_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete) { DeleteSelected(); e.Handled = true; }
        }

        private void OpenLocation(StartupItem item)
        {
            if (item == null) return;
            try
            {
                string path = item.SourceKey == "Folder" ? item.FilePath : CommandPath(item.Command);
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    Process.Start("explorer.exe", $"/select,\"{path}\"");
                else if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                    Process.Start("explorer.exe", $"\"{path}\"");
                else
                    statusText.Text = L("locationna", "File location is not available for this item.");
            }
            catch (Exception ex) { statusText.Text = ex.Message; }
        }
    }
}
