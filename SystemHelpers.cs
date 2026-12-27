using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MakuTweakerNew
{
    public class SmartInfo
    {
        public bool Available { get; set; }
        public int HealthPercent { get; set; } = -1;
        public string HealthText { get; set; } = "";
        public long PowerOnHours { get; set; } = -1;
        public long PowerOnCount { get; set; } = -1;
        public string Firmware { get; set; } = "";
        public string Serial { get; set; } = "";
    }

    public class DiskSmartRecord
    {
        public int Index { get; set; }
        public string Model { get; set; } = "";
        public string Type { get; set; } = "";
        public ulong SizeBytes { get; set; }
        public string PnpId { get; set; } = "";
        public string BusType { get; set; } = "";
        public SmartInfo Smart { get; set; } = new SmartInfo();
        public double FreeSpaceGB { get; set; }
    }

    public static class SystemHelpers
    {
        private static bool? _isVm;
        private static readonly Dictionary<int, SmartInfo> _smartCache = new Dictionary<int, SmartInfo>();
        private static DateTime _smartCacheTime = DateTime.MinValue;

        [DllImport("ntdll.dll")]
        private static extern int NtSuspendProcess(IntPtr processHandle);
        [DllImport("ntdll.dll")]
        private static extern int NtResumeProcess(IntPtr processHandle);

        public static bool SuspendProcess(Process p)
        {
            try { return NtSuspendProcess(p.Handle) == 0; } catch { return false; }
        }

        public static bool ResumeProcess(Process p)
        {
            try { return NtResumeProcess(p.Handle) == 0; } catch { return false; }
        }

        public static bool IsVirtualMachine()
        {
            if (_isVm.HasValue) return _isVm.Value;
            bool vm = false;
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Manufacturer, Model, HypervisorPresent FROM Win32_ComputerSystem");
                foreach (ManagementObject o in s.Get())
                {
                    string m = (o["Manufacturer"]?.ToString() + " " + o["Model"]?.ToString()).ToLowerInvariant();
                    if (m.Contains("vmware") || m.Contains("virtualbox") || m.Contains("virtual machine") ||
                        m.Contains("kvm") || m.Contains("qemu") || m.Contains("xen") || m.Contains("parallels") ||
                        m.Contains("bochs") || m.Contains("hyper-v") || m.Contains("virtual"))
                        vm = true;
                    if (o["HypervisorPresent"] is bool hp && hp && (m.Contains("microsoft corporation") || m.Contains("virtual")))
                        vm = true;
                }
            }
            catch { }
            _isVm = vm;
            return vm;
        }

        public static string DescribeBusType(int busType, int mediaType, string model, string interfaceType)
        {
            string m = model?.ToUpperInvariant() ?? "";
            string it = interfaceType?.ToUpperInvariant() ?? "";
            switch (busType)
            {
                case 17: return "NVMe SSD";
                case 16: return "Storage Spaces";
                case 14:
                case 15: return "Virtual Disk";
                case 12:
                case 13: return "SD Card";
                case 11: return mediaType == 3 ? "HDD (SATA)" : mediaType == 4 ? "SSD (SATA)" : "SATA";
                case 10: return "SAS";
                case 8: return "RAID";
                case 7: return "USB";
                case 3:
                case 2: return mediaType == 3 ? "HDD (IDE/ATA)" : "IDE/ATA";
                case 1: return "SCSI";
            }
            if (it.Contains("RAID")) return "RAID";
            if (it.Contains("SCSI")) return "SCSI";
            if (it.Contains("IDE") || it.Contains("ATA")) return "IDE/ATA";
            if (it.Contains("SD") || it.Contains("MMC") || m.Contains("SDXC") || m.Contains("SDHC")) return "SD Card";
            if (m.Contains("NVME")) return "NVMe SSD";
            if (mediaType == 4) return "SSD";
            if (mediaType == 3) return "HDD";
            return "Unknown";
        }

        /// <summary>Collects disks with SMART information. The list hides empty unlettered disks.</summary>
        public static List<DiskSmartRecord> GetDisksWithSmart(bool includeEmpty = false)
        {
            var result = new List<DiskSmartRecord>();
            var smart = GetSmartMap();
            var letters = new Dictionary<int, (double sizeGb, double freeGb, bool hasLetter)>();

            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
                        int idx = -1;
                        string target = d.Name.TrimEnd('\\');
                        using var partSearcher = new ManagementObjectSearcher(
                            $"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{target}'}} WHERE AssocClass=Win32_LogicalDiskToPartition");
                        foreach (ManagementObject part in partSearcher.Get())
                        {
                            using var diskSearcher = new ManagementObjectSearcher(
                                $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{part["DeviceID"]}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition");
                            foreach (ManagementObject disk in diskSearcher.Get())
                            {
                                if (int.TryParse(disk["Index"]?.ToString(), out int di)) idx = di;
                            }
                        }
                        if (idx >= 0)
                        {
                            letters.TryGetValue(idx, out var cur);
                            cur.sizeGb += d.TotalSize / 1073741824.0;
                            cur.freeGb += d.AvailableFreeSpace / 1073741824.0;
                            cur.hasLetter = true;
                            letters[idx] = cur;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Index, Model, Size, DeviceID, InterfaceType, MediaType FROM Win32_DiskDrive");
                foreach (ManagementObject o in s.Get())
                {
                    if (!int.TryParse(o["Index"]?.ToString(), out int index)) continue;
                    string model = o["Model"]?.ToString()?.Trim() ?? "Disk";
                    ulong size = 0;
                    if (o["Size"] != null) ulong.TryParse(o["Size"].ToString(), out size);

                    bool hasLetter = letters.TryGetValue(index, out var l) && l.hasLetter;
                    bool isVirtual = model.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     model.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     model.IndexOf("Msft Virtual", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!includeEmpty && !hasLetter && size == 0) continue;
                    if (!includeEmpty && !hasLetter && IsVirtualMachine() && isVirtual) continue;
                    if (!includeEmpty && !hasLetter && size < 64UL * 1024 * 1024) continue;

                    string bus = "";
                    var rec = new DiskSmartRecord
                    {
                        Index = index,
                        Model = model,
                        SizeBytes = size,
                        PnpId = o["DeviceID"]?.ToString() ?? "",
                        FreeSpaceGB = hasLetter ? l.freeGb : 0
                    };
                    rec.BusType = o["InterfaceType"]?.ToString() ?? "";
                    if (rec.BusType.ToUpperInvariant().Contains("SCSI") && model.Contains("NVMe", StringComparison.OrdinalIgnoreCase))
                        rec.BusType = "NVMe";
                    rec.Type = rec.BusType;
                    rec.Smart = smart.TryGetValue(index, out var si) ? si : new SmartInfo();
                    result.Add(rec);
                }
            }
            catch { }
            return result.OrderBy(d => d.Index).ToList();
        }

        private static Dictionary<int, SmartInfo> GetSmartMap()
        {
            if (_smartCacheTime > DateTime.Now.AddSeconds(-5) && _smartCache.Count > 0)
                return _smartCache;
            var map = new Dictionary<int, SmartInfo>();
            var diskIds = new Dictionary<string, int>();     // DeviceId -> index
            var objectIds = new Dictionary<int, string>();   // index -> storage ObjectId
            try
            {
                // Physical disk metadata from Storage namespace
                var busByIndex = new Dictionary<int, (int bus, int media, string firmware, string serial)>();
                using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                    "SELECT DeviceId, ObjectId, MediaType, BusType, FirmwareVersion, SerialNumber FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (!int.TryParse(o["DeviceId"]?.ToString(), out int idx)) continue;
                        int bus = o["BusType"] != null ? Convert.ToInt32(o["BusType"]) : 0;
                        int media = o["MediaType"] != null ? Convert.ToInt32(o["MediaType"]) : 0;
                        string fw = o["FirmwareVersion"]?.ToString() ?? "";
                        string serial = o["SerialNumber"]?.ToString()?.Trim() ?? "";
                        busByIndex[idx] = (bus, media, fw, serial);
                        if (o["ObjectId"] != null) objectIds[idx] = o["ObjectId"].ToString();
                    }
                }
                // Health + reliability counters
                var healthByObject = new Dictionary<string, (int health, long hours, long cycles)>();
                try
                {
                    using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                        "SELECT ObjectId, PowerOnHours, StartStopCycles FROM MSFT_StorageReliabilityCounter");
                    foreach (ManagementObject o in s.Get())
                    {
                        string oid = o["ObjectId"]?.ToString() ?? "";
                        long hours = o["PowerOnHours"] != null ? Convert.ToInt64(o["PowerOnHours"]) : -1;
                        long cycles = o["StartStopCycles"] != null ? Convert.ToInt64(o["StartStopCycles"]) : -1;
                        healthByObject[oid] = (0, hours, cycles);
                    }
                }
                catch { }

                using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                    "SELECT DeviceId, ObjectId, HealthStatus FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (!int.TryParse(o["DeviceId"]?.ToString(), out int idx)) continue;
                        int hs = o["HealthStatus"] != null ? Convert.ToInt32(o["HealthStatus"]) : 0;
                        string oid = o["ObjectId"]?.ToString() ?? "";
                        long hours = -1, cycles = -1;
                        if (healthByObject.TryGetValue(oid, out var rc)) { hours = rc.hours; cycles = rc.cycles; }

                        var info = new SmartInfo
                        {
                            Available = true,
                            HealthPercent = hs == 0 ? 100 : hs == 1 ? 50 : 0,
                            HealthText = hs == 0 ? "Healthy" : hs == 1 ? "Warning" : "Unhealthy",
                            PowerOnHours = hours,
                            PowerOnCount = cycles
                        };
                        if (busByIndex.TryGetValue(idx, out var meta))
                        {
                            info.Firmware = meta.firmware;
                            info.Serial = meta.serial;
                        }
                        map[idx] = info;
                    }
                }
                // Fallback: ATA SMART attributes for HDD/SSD
                try
                {
                    var rawData = new Dictionary<string, byte[]>();
                    using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            string name = o["InstanceName"]?.ToString() ?? "";
                            var vs = o["VendorSpecific"] as byte[];
                            if (vs != null) rawData[name] = vs;
                        }
                    }
                    foreach (var kv in rawData)
                    {
                        // match instance to disk index via PNP id prefix
                        int idx = -1;
                        try
                        {
                            string key = kv.Key.ToLowerInvariant().Replace("\\", "&").Split('_')[0];
                            using var ds = new ManagementObjectSearcher("SELECT Index, PNPDeviceID FROM Win32_DiskDrive");
                            foreach (ManagementObject d in ds.Get())
                            {
                                string pnp = (d["PNPDeviceID"]?.ToString() ?? "").ToLowerInvariant().Replace("\\", "&");
                                if (pnp.Contains(key.Split('&')[1]) || key.Contains(pnp.Split('&')[1]))
                                {
                                    if (int.TryParse(d["Index"]?.ToString(), out int di)) { idx = di; break; }
                                }
                            }
                        }
                        catch { }
                        if (idx < 0 || !map.TryGetValue(idx, out var info)) continue;
                        var data = kv.Value;
                        if (data.Length < 362) continue;
                        long hours = -1, cycles = -1;
                        for (int a = 2; a + 12 <= data.Length && a < 362; a += 12)
                        {
                            byte id = data[a];
                            long raw = data[a + 5] | ((long)data[a + 6] << 8) | ((long)data[a + 7] << 16) | ((long)data[a + 8] << 24);
                            if (id == 0x09) hours = raw;
                            if (id == 0x0C) cycles = raw;
                        }
                        if (info.PowerOnHours < 0 && hours >= 0) info.PowerOnHours = hours;
                        if (info.PowerOnCount < 0 && cycles >= 0) info.PowerOnCount = cycles;
                    }
                }
                catch { }
            }
            catch { }
            _smartCache.Clear();
            foreach (var kv in map) _smartCache[kv.Key] = kv.Value;
            _smartCacheTime = DateTime.Now;
            return _smartCache;
        }

        public static (int bus, int media, string firmware, string serial) GetPhysicalDiskMeta(int index)
        {
            try
            {
                using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                    $"SELECT DeviceId, MediaType, BusType, FirmwareVersion, SerialNumber FROM MSFT_PhysicalDisk WHERE DeviceId LIKE '{index}%'");
                foreach (ManagementObject o in s.Get())
                {
                    return (o["BusType"] != null ? Convert.ToInt32(o["BusType"]) : 0,
                            o["MediaType"] != null ? Convert.ToInt32(o["MediaType"]) : 0,
                            o["FirmwareVersion"]?.ToString() ?? "",
                            o["SerialNumber"]?.ToString()?.Trim() ?? "");
                }
            }
            catch { }
            return (0, 0, "", "");
        }

        public static void FlushDns()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ipconfig", "/flushdns") { CreateNoWindow = true, UseShellExecute = false });
            }
            catch { }
        }

        public static void RestartExplorer()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("explorer"))
                    try { p.Kill(); } catch { }
                Process.Start("explorer.exe");
            }
            catch { }
        }
    }

    /// <summary>Small persistent preferences that are not part of the legacy settings file.</summary>
    public static class AppPrefs
    {
        public class PrefsData
        {
            public bool AppsShowSystem { get; set; } = false;
            public bool AppsDoubleClickUninstall { get; set; } = false;
            public int AppsSortMode { get; set; } = 0;
            public int StartupSortMode { get; set; } = 0;
            public List<string> ProcessColumns { get; set; } = new List<string> { "CPU", "Memory", "Disk", "Network", "PID", "GPU", "VRAM" };
            public string ProcessSortColumn { get; set; } = "";
            public bool ProcessSortAsc { get; set; } = false;
            public string GpuLuid { get; set; } = "";
            public List<string> HiddenPublishers { get; set; } = new List<string>();
            public Dictionary<string, int> WinInfoSelected { get; set; } = new Dictionary<string, int>();
        }

        private static PrefsData _data;
        private static readonly object _lock = new object();
        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MakuTweaker", "prefs.json");

        public static PrefsData Data
        {
            get
            {
                lock (_lock)
                {
                    if (_data == null) Load();
                    return _data;
                }
            }
        }

        private static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    _data = JsonConvert.DeserializeObject<PrefsData>(File.ReadAllText(FilePath)) ?? new PrefsData();
                else
                    _data = new PrefsData();
            }
            catch { _data = new PrefsData(); }
        }

        public static void Save()
        {
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.WriteAllText(FilePath, JsonConvert.SerializeObject(_data, Formatting.Indented));
                }
                catch { }
            }
        }
    }

    public class GpuBenchmarkResult
    {
        public bool Success { get; set; }
        public string Error { get; set; } = "";
        public string AdapterName { get; set; } = "";
        public double ComputeScore { get; set; }      // условные баллы
        public double MemoryBandwidthGBs { get; set; }
        public double AverageScore { get; set; }
        public double ComputeGFlops { get; set; }
    }

}
