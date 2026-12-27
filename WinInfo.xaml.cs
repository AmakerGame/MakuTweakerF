using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MakuTweakerNew
{
    public partial class WinInfo : Page
    {
        private dynamic _winInfo;
        private string _lang = "en";
        private readonly List<(FrameworkElement card, Func<string> text)> _cards = new List<(FrameworkElement, Func<string>)>();
        private readonly HashSet<FrameworkElement> _selected = new HashSet<FrameworkElement>();
        private readonly Dictionary<FrameworkElement, TextBlock> _valueBlocks = new Dictionary<FrameworkElement, TextBlock>();

        public WinInfo()
        {
            InitializeComponent();
            LoadLang();
            RegisterCards();
            _ = LoadAllAsync();
        }

        private void LoadLang()
        {
            _lang = Properties.Settings.Default.lang ?? "en";
            _winInfo = MainWindow.Localization.LoadLocalization(_lang, "wininfo");

            label.Text = _winInfo["main"]["label"];
            hintText.Text = _winInfo["main"]["copyhint"] ?? "Click a card to copy its value. Hold Ctrl and click several cards, then press Ctrl+C to copy them together.";

            osNameCard.Header = _winInfo["main"]["name"];
            osVersionCard.Header = _winInfo["main"]["version"];
            osEditionCard.Header = _winInfo["main"]["edition"];
            osBuildCard.Header = _winInfo["main"]["build"];
            installDateCard.Header = _winInfo["main"]["install_date"];
            activationCard.Header = _winInfo["main"]["activation"];

            localeSection.Header = _winInfo["main"]["locale_header"];
            isolationSection.Header = _winInfo["main"]["isolation_header"];
            protectionSection.Header = _winInfo["main"]["protection_header"];

            sysLanguageCard.Header = _winInfo["main"]["language"];
            regionCard.Header = _winInfo["main"]["region"];
            timezoneCard.Header = _winInfo["main"]["timezone"];
            coreIsolationCard.Header = _winInfo["main"]["coreisol"];
            uacCard.Header = _winInfo["main"]["uac"];

            foreach (var b in _valueBlocks.Values) b.Text = "…";
        }

        private void RegisterCards()
        {
            Register(osNameCard, () => osNameText.Text);
            Register(osVersionCard, () => osVersionText.Text);
            Register(osEditionCard, () => osEditionText.Text);
            Register(osBuildCard, () => osBuildText.Text);
            Register(installDateCard, () => installDateText.Text);
            Register(activationCard, () => activationText.Text);
            Register(sysLanguageCard, () => sysLanguageText.Text);
            Register(regionCard, () => regionText.Text);
            Register(timezoneCard, () => timezoneText.Text);
            Register(appControlCard, () => appControlText.Text);
            Register(vbsCard, () => vbsText.Text);
            Register(hypervCard, () => hypervText.Text);
            Register(defenderCard, () => defenderText.Text);
            Register(coreIsolationCard, () => coreIsolationText.Text);
            Register(uacCard, () => uacText.Text);
            Register(smartScreenCard, () => smartScreenText.Text);
        }

        private void Register(FrameworkElement card, Func<string> getValue)
        {
            if (card == null) return;
            _cards.Add((card, getValue));
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += Card_MouseLeftButtonUp;
            if (card is iNKORE.UI.WPF.Modern.Controls.SettingsCard sc)
            {
                foreach (var tb in FindTextBlocks(sc)) { _valueBlocks[sc] = tb; break; }
            }
        }

        private static IEnumerable<TextBlock> FindTextBlocks(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is TextBlock tb && !string.IsNullOrEmpty(tb.Name)) yield return tb;
                foreach (var inner in FindTextBlocks(child)) yield return inner;
            }
        }

        private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement card) return;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                if (!_selected.Remove(card))
                {
                    _selected.Add(card);
                    card.Opacity = 0.7;
                }
                else card.Opacity = 1.0;
                return;
            }
            var entry = _cards.FirstOrDefault(c => c.card == card);
            if (entry.card == null) return;
            try
            {
                string header = (card as iNKORE.UI.WPF.Modern.Controls.SettingsCard)?.Header?.ToString() ?? "";
                string value = entry.text?.Invoke() ?? "";
                Clipboard.SetText($"{header}: {value}");
                FlashCard(card);
            }
            catch { }
        }

        private async void FlashCard(FrameworkElement card)
        {
            card.Opacity = 0.55;
            await Task.Delay(160);
            if (!_selected.Contains(card)) card.Opacity = 1.0;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _selected.Count > 0)
            {
                var lines = new List<string>();
                foreach (var c in _selected)
                {
                    var entry = _cards.FirstOrDefault(x => x.card == c);
                    if (entry.card == null) continue;
                    string header = (c as iNKORE.UI.WPF.Modern.Controls.SettingsCard)?.Header?.ToString() ?? "";
                    lines.Add($"{header}: {entry.text?.Invoke() ?? ""}");
                }
                try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); } catch { }
                e.Handled = true;
            }
        }

        private async Task LoadAllAsync()
        {
            string[] results = new string[16];
            try
            {
                await Task.Run(() =>
                {
                    results[0] = GetOsName();
                    results[1] = GetOsVersion();
                    results[2] = GetOsEdition();
                    results[3] = GetOsBuild();
                    results[4] = GetInstallDate();
                    results[5] = GetActivation();
                    results[6] = CultureInfo.CurrentUICulture.DisplayName;
                    results[7] = RegionInfo.CurrentRegion.NativeName;
                    results[8] = TimeZoneInfo.Local.DisplayName;
                    results[9] = GetAppControl();
                    results[10] = GetVbs();
                    results[11] = GetHyperV();
                    results[12] = GetDefender();
                    results[13] = GetCoreIsolation();
                    results[14] = GetUac();
                    results[15] = GetSmartScreen();
                });
            }
            catch { }

            string[] targets = { "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—", "—" };
            string U(string key, string fallback) => _winInfo?["main"]?[key]?.ToString() ?? fallback;
            targets[0] = results[0] ?? U("unknown", "Unknown");
            targets[1] = results[1] ?? U("unknown", "Unknown");
            targets[2] = results[2] ?? U("unknown", "Unknown");
            targets[3] = results[3] ?? U("unknown", "Unknown");
            targets[4] = results[4] ?? U("unknown", "Unknown");
            targets[5] = results[5] ?? U("unknown", "Unknown");
            targets[6] = results[6] ?? "N/A";
            targets[7] = results[7] ?? "N/A";
            targets[8] = results[8] ?? "N/A";
            targets[9] = results[9] ?? U("unknown", "Unknown");
            targets[10] = results[10] ?? U("unknown", "Unknown");
            targets[11] = results[11] ?? U("unknown", "Unknown");
            targets[12] = results[12] ?? U("unknown", "Unknown");
            targets[13] = results[13] ?? U("unknown", "Unknown");
            targets[14] = results[14] ?? U("unknown", "Unknown");
            targets[15] = results[15] ?? U("unknown", "Unknown");

            osNameText.Text = targets[0];
            osVersionText.Text = targets[1];
            osEditionText.Text = targets[2];
            osBuildText.Text = targets[3];
            installDateText.Text = targets[4];
            activationText.Text = targets[5];
            sysLanguageText.Text = targets[6];
            regionText.Text = targets[7];
            timezoneText.Text = targets[8];
            appControlText.Text = targets[9];
            vbsText.Text = targets[10];
            hypervText.Text = targets[11];
            defenderText.Text = targets[12];
            coreIsolationText.Text = targets[13];
            uacText.Text = targets[14];
            smartScreenText.Text = targets[15];
        }

        private string U(string key, string fallback) => _winInfo?["main"]?[key]?.ToString() ?? fallback;

        private static string GetOsName()
        {
            string name = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", null)?.ToString() ?? "Windows";
            string display = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "")?.ToString() ?? "";
            string build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "")?.ToString()
                           ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "")?.ToString() ?? "";
            // На Windows 11 ProductName всё ещё "Windows 10" — исправляем
            if (int.TryParse(build, out int b) && b >= 22000 && name.Contains("Windows 10"))
                name = name.Replace("Windows 10", "Windows 11");
            return string.IsNullOrEmpty(display) ? name : $"{name} {display}";
        }

        private static string GetOsVersion()
        {
            string displayVersion = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", null)?.ToString();
            if (!string.IsNullOrEmpty(displayVersion)) return displayVersion;
            return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId", "—")?.ToString() ?? "—";
        }

        private static string GetOsEdition()
        {
            return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID", null)?.ToString()
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionSubEdition", "Unknown")?.ToString() ?? "Unknown";
        }

        private static string GetOsBuild()
        {
            string build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "")?.ToString() ?? "";
            string ubr = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", "")?.ToString() ?? "";
            return string.IsNullOrEmpty(ubr) ? build : $"{build}.{ubr}";
        }

        private static string GetInstallDate()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key?.GetValue("InstallDate") is int secs && secs > 0)
                    return DateTimeOffset.FromUnixTimeSeconds(secs).LocalDateTime.ToString("dd.MM.yyyy");
                if (key?.GetValue("InstallTime") is long ft)
                    return DateTime.FromFileTime(ft).ToString("dd.MM.yyyy");
            }
            catch { }
            return "—";
        }

        private string GetActivation()
        {
            bool activated = false;
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    @"root\CIMV2",
                    "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
                foreach (ManagementObject o in searcher.Get())
                {
                    if (Convert.ToInt32(o["LicenseStatus"]) == 1) { activated = true; break; }
                }
            }
            catch
            {
                // Fallback: реестр
                try
                {
                    var val = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\ProductOptions", "ProductType", "")?.ToString();
                    activated = val == "WinNT";
                }
                catch { }
            }
            return activated ? U("activated", "Activated") : U("not_activated", "Not activated");
        }

        private string GetAppControl()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard",
                    "SELECT CodeIntegrityPolicyEnforcementStatus FROM Win32_DeviceGuard");
                foreach (ManagementObject item in searcher.Get())
                {
                    int status = item["CodeIntegrityPolicyEnforcementStatus"] != null ? Convert.ToInt32(item["CodeIntegrityPolicyEnforcementStatus"]) : 0;
                    if (status == 2) return U("on_enforced", "On (enforced)");
                    if (status == 1) return U("on_audit", "On (audit)");
                }
            }
            catch { }
            try
            {
                int sac = Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState", 0) ?? 0);
                if (sac == 1) return U("on_enforced", "On (enforced)");
                if (sac == 2) return U("on_audit", "On (audit)");
            }
            catch { }
            return U("status_off", "Off");
        }

        private string GetVbs()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard",
                    "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard");
                foreach (ManagementObject item in searcher.Get())
                {
                    int st = Convert.ToInt32(item["VirtualizationBasedSecurityStatus"]);
                    return st == 2 ? U("working", "Running") : st == 1 ? U("on_not_working", "Enabled, not running") : U("status_off", "Off");
                }
            }
            catch { }
            return U("not_supported", "Not supported");
        }

        private string GetHyperV()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem");
                foreach (ManagementObject item in searcher.Get())
                {
                    bool present = Convert.ToBoolean(item["HypervisorPresent"]);
                    return present ? U("present", "Present") : U("status_off_or_not_found", "Off");
                }
            }
            catch { }
            return U("unknown", "Unknown");
        }

        private string GetDefender()
        {
            try
            {
                int disable = 0;
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Real-Time Protection"))
                {
                    disable = Convert.ToInt32(key?.GetValue("DisableRealtimeMonitoring") ?? 0);
                }
                int policyDisable = 0;
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows Defender"))
                {
                    policyDisable = Convert.ToInt32(key?.GetValue("DisableAntiSpyware") ?? 0);
                }
                bool running = Process.GetProcessesByName("MsMpEng").Length > 0;
                if (!running && policyDisable == 1) return U("status_off", "Off");
                if (!running) return U("status_off", "Off");
                return disable == 0 ? U("on_realtime", "On (real-time)") : U("status_off", "Off");
            }
            catch { return U("unknown", "Unknown"); }
        }

        private string GetCoreIsolation()
        {
            try
            {
                int hvci = Convert.ToInt32(Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity",
                    "Enabled", 0) ?? 0);
                return hvci == 1 ? U("status_on", "On") : U("status_off", "Off");
            }
            catch { return U("unknown", "Unknown"); }
        }

        private string GetUac()
        {
            try
            {
                object luaObj = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", 1);
                int enableLua = luaObj != null ? Convert.ToInt32(luaObj) : 1;
                int consent = Convert.ToInt32(Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System",
                    "ConsentPromptBehaviorAdmin", 5) ?? 5);
                if (enableLua == 0) return U("status_off", "Off");
                if (consent == 0) return U("uac_off_no_prompt", "On (no prompt)");
                if (consent == 5) return U("status_on", "On (default)");
                string tpl = U("uac_medium", "On (level {0})");
                try { return string.Format(tpl, consent); } catch { return tpl; }
            }
            catch { return U("unknown", "Unknown"); }
        }

        private string GetSmartScreen()
        {
            try
            {
                int policy = Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", -1) ?? -1);
                var val = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", null)?.ToString();
                int policyEnable = Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 1) ?? 1);
                if (policyEnable == 0) return U("status_off", "Off");
                if (string.IsNullOrEmpty(val)) return U("status_on", "On");
                bool off = val.Equals("Off", StringComparison.OrdinalIgnoreCase);
                return off ? U("status_off", "Off") : U("status_on", "On");
            }
            catch { return U("unknown", "Unknown"); }
        }
    }
}
