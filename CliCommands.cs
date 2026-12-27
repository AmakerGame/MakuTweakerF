using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MakuTweakerNew
{
    public static class CliCommands
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;

        private static void WriteLine(string text = "")
        {
            try { Console.WriteLine(text); } catch { }
        }

        /// <summary>Returns true when the command line was fully handled and the app must exit.</summary>
        public static bool TryHandle(string[] args, out bool openAppsPage)
        {
            openAppsPage = false;
            if (args == null || args.Length < 2) return false;
            string first = args[1].Trim().TrimStart('/', '-').ToLowerInvariant();
            if (first == "app" || first == "apps") { openAppsPage = true; return false; }

            if (first == "fetch")
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
                RunFetch();
                return true;
            }
            if (first == "s" || first == "shutdown")
            {
                if (args.Length >= 3 && int.TryParse(args[2], out int minutes) && minutes > 0)
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                    Process.Start("shutdown.exe", $"-s -t {minutes * 60}");
                    WriteLine($"MakuTweaker: shutdown scheduled in {minutes} minute(s).");
                    Thread.Sleep(300);
                    return true;
                }
                AttachConsole(ATTACH_PARENT_PROCESS);
                WriteLine("Usage: mt s <minutes>");
                Thread.Sleep(300);
                return true;
            }
            return false;
        }

        private static void RunFetch()
        {
            var sb = new StringBuilder();
            string user = Environment.UserName;
            string host = Environment.MachineName;
            sb.AppendLine($"{user}@{host}");
            sb.AppendLine(new string('-', 24));

            string osName = "Windows";
            string osVersion = "";
            string osBuild = "";
            try
            {
                osName = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", "Windows")?.ToString() ?? "Windows";
                osVersion = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "")?.ToString() ?? "";
                string build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "")?.ToString() ?? "";
                string ubr = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", "")?.ToString() ?? "";
                osBuild = $"{build}.{ubr}";
            }
            catch { }
            sb.AppendLine($"OS      : {osName} {osVersion} (build {osBuild})");

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor");
                foreach (ManagementObject o in s.Get())
                {
                    sb.AppendLine($"CPU     : {o["Name"]}");
                    sb.AppendLine($"Cores   : {o["NumberOfCores"]} cores / {o["NumberOfLogicalProcessors"]} threads @ {o["MaxClockSpeed"]} MHz");
                    break;
                }
            }
            catch { }

            try
            {
                long total = 0;
                using var s = new ManagementObjectSearcher("SELECT Capacity, Speed, SMBIOSMemoryType, Manufacturer FROM Win32_PhysicalMemory");
                foreach (ManagementObject o in s.Get())
                {
                    if (o["Capacity"] != null) total += Convert.ToInt64(o["Capacity"]);
                }
                string type = "";
                try
                {
                    using var s2 = new ManagementObjectSearcher("SELECT SMBIOSMemoryType FROM Win32_PhysicalMemory");
                    foreach (ManagementObject o in s2.Get())
                    {
                        int t = o["SMBIOSMemoryType"] != null ? Convert.ToInt32(o["SMBIOSMemoryType"]) : 0;
                        type = t switch { 34 => "DDR5", 26 => "DDR4", 24 => "DDR3", 21 => "DDR2", 20 => "DDR", _ => "" };
                        break;
                    }
                }
                catch { }
                sb.AppendLine($"Memory  : {total / 1073741824.0:0.##} GB {type}");
            }
            catch { }

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController");
                foreach (ManagementObject o in s.Get())
                {
                    double vramGb = o["AdapterRAM"] != null ? Convert.ToUInt64(o["AdapterRAM"]) / 1073741824.0 : 0;
                    sb.AppendLine($"GPU     : {o["Name"]}{(vramGb > 0 ? $" ({vramGb:0.#} GB)" : "")}");
                }
            }
            catch { }

            sb.AppendLine("Disks   :");
            try
            {
                foreach (var d in SystemHelpers.GetDisksWithSmart())
                {
                    string type = d.Type;
                    var meta = SystemHelpers.GetPhysicalDiskMeta(d.Index);
                    if (meta.bus > 0 || meta.media > 0)
                        type = SystemHelpers.DescribeBusType(meta.bus, meta.media, d.Model, d.BusType);
                    string smart = d.Smart.Available
                        ? $" | health {d.Smart.HealthText}{(d.Smart.PowerOnHours >= 0 ? $", {d.Smart.PowerOnHours} h" : "")}{(d.Smart.PowerOnCount >= 0 ? $", {d.Smart.PowerOnCount} starts" : "")}"
                        : "";
                    sb.AppendLine($"  [{d.Index}] {d.Model} — {d.SizeBytes / 1073741824.0:0.#} GB, {type}{smart}");
                }
            }
            catch { }

            try
            {
                foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady && x.DriveType == DriveType.Fixed))
                    sb.AppendLine($"  {d.Name} {d.TotalSize / 1073741824.0 - d.AvailableFreeSpace / 1073741824.0:0.#} / {d.TotalSize / 1073741824.0:0.#} GB used");
            }
            catch { }

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Caption, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController");
                foreach (ManagementObject o in s.Get())
                {
                    if (o["CurrentHorizontalResolution"] != null)
                        sb.AppendLine($"Display : {o["CurrentHorizontalResolution"]}x{o["CurrentVerticalResolution"]} @ {o["CurrentRefreshRate"]} Hz");
                }
            }
            catch { }

            WriteLine(sb.ToString());
            Thread.Sleep(400);
        }
    }
}
