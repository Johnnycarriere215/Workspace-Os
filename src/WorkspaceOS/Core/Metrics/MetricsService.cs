using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using WorkspaceOS.Core.Config;
using WorkspaceOS.Core.Interop;

namespace WorkspaceOS.Core.Metrics
{
    public class SystemSnapshot
    {
        public float CpuPercent;
        public float CpuTempC = -1;          // -1 = unavailable
        public ulong RamTotal;
        public ulong RamAvailable;
        public float RamPercent;
        public float GpuPercent = -1;
        public float GpuTempC = -1;
        public float VramUsedMB = -1;
        public double NetUpBps;
        public double NetDownBps;
        public long DiskFreeBytes;
        public long DiskTotalBytes;
        public float DiskReadBps = -1;
        public float DiskWriteBps = -1;
        public int BatteryPercent = -1;      // -1 = no battery
        public bool OnAc;
        public int VolumePercent = -1;
        public bool VolumeMuted;
    }

    public class ProcessInfoRow
    {
        public string Name { get; set; } = "";
        public int Pid { get; set; }
        public double CpuPercent { get; set; }
        public double MemoryMB { get; set; }
    }

    /// <summary>
    /// Polls system metrics. Cheap counters are read on every tick; expensive
    /// ones (GPU, temperatures) are refreshed less often and cached.
    /// </summary>
    public class MetricsService : IDisposable
    {
        private PerformanceCounter _cpu;
        private PerformanceCounter _diskRead, _diskWrite;
        private PerformanceCounterCategory _gpuEngineCategory, _gpuMemoryCategory;
        private readonly Dictionary<string, PerformanceCounter> _gpuEngines = new(StringComparer.OrdinalIgnoreCase);
        private List<PerformanceCounter> _vramCounters;
        private bool _gpuReady;
        private DateTime _lastVramRefresh = DateTime.MinValue;
        private DateTime _lastGpuRefresh = DateTime.MinValue;
        private DateTime _lastTempRefresh = DateTime.MinValue;
        private float _cachedGpu = -1, _cachedCpuTemp = -1, _cachedGpuTemp = -1, _cachedVram = -1;

        private long _lastNetSent, _lastNetRecv;
        private DateTime _lastNetTime = DateTime.MinValue;

        // GetSystemTimes() fallback — many Windows 11 installs have broken/disabled
        // performance counters ("CPU 0%" forever). These deltas always work.
        private ulong _prevIdle, _prevKernel, _prevUser;
        private bool _sysTimesReady;
        private readonly object _slowLock = new();
        private volatile bool _slowBusy;

        // process CPU tracking
        private readonly Dictionary<int, (TimeSpan cpu, DateTime at)> _procCpu = new();

        public SystemSnapshot Latest { get; private set; } = new();

        public void Initialize()
        {
            try { _cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total", true); _cpu.NextValue(); }
            catch (Exception ex) { ConfigService.Log("CPU counter unavailable: " + ex.Message); }
            try
            {
                _diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total", true);
                _diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total", true);
                _diskRead.NextValue(); _diskWrite.NextValue();
            }
            catch (Exception ex) { ConfigService.Log("Disk counters unavailable: " + ex.Message); }
        }

        public SystemSnapshot Poll()
        {
            var s = new SystemSnapshot();

            if (_cpu != null)
            {
                try { s.CpuPercent = _cpu.NextValue(); }
                catch { _cpu = null; }   // counters unavailable on this machine — use kernel times
            }
            if (_cpu == null) s.CpuPercent = PollCpuFallback();

            var mem = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                s.RamTotal = mem.ullTotalPhys;
                s.RamAvailable = mem.ullAvailPhys;
                s.RamPercent = mem.dwMemoryLoad;
            }

            PollNetwork(s);

            try
            {
                var sys = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
                s.DiskFreeBytes = sys.AvailableFreeSpace;
                s.DiskTotalBytes = sys.TotalSize;
            }
            catch { }

            try { s.DiskReadBps = _diskRead?.NextValue() ?? -1; s.DiskWriteBps = _diskWrite?.NextValue() ?? -1; } catch { }

            if (NativeMethods.GetSystemPowerStatus(out var power))
            {
                s.OnAc = power.ACLineStatus == 1;
                s.BatteryPercent = power.BatteryLifePercent == 255 || (power.BatteryFlag & 128) != 0
                    ? -1 : power.BatteryLifePercent;
            }

            try
            {
                s.VolumePercent = (int)Math.Round(CoreAudio.GetMasterVolume() * 100);
                s.VolumeMuted = CoreAudio.GetMasterMute();
            }
            catch { s.VolumePercent = -1; }

            // GPU enumeration and WMI thermals are slow (tens to hundreds of ms).
            // Never run them on the UI thread or the bar visibly hitches — poll the
            // cached values here and refresh them in the background.
            if (!_slowBusy && (DateTime.UtcNow - _lastGpuRefresh).TotalSeconds >= 5)
            {
                _lastGpuRefresh = DateTime.UtcNow;
                _slowBusy = true;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        lock (_slowLock)
                        {
                            RefreshGpu();
                            if ((DateTime.UtcNow - _lastTempRefresh).TotalSeconds >= 10)
                            {
                                _lastTempRefresh = DateTime.UtcNow;
                                RefreshTemps();
                            }
                        }
                    }
                    catch { }
                    finally { _slowBusy = false; }
                });
            }
            s.GpuPercent = _cachedGpu;
            s.VramUsedMB = _cachedVram;
            s.CpuTempC = _cachedCpuTemp;
            s.GpuTempC = _cachedGpuTemp;

            Latest = s;
            return s;
        }

        private void PollNetwork(SystemSnapshot s)
        {
            long sent = 0, recv = 0;
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var st = nic.GetIPStatistics();
                    sent += st.BytesSent;
                    recv += st.BytesReceived;
                }
            }
            catch { }

            var now = DateTime.UtcNow;
            if (_lastNetTime != DateTime.MinValue)
            {
                double secs = (now - _lastNetTime).TotalSeconds;
                if (secs > 0.2)
                {
                    s.NetUpBps = Math.Max(0, (sent - _lastNetSent) / secs);
                    s.NetDownBps = Math.Max(0, (recv - _lastNetRecv) / secs);
                }
            }
            _lastNetSent = sent; _lastNetRecv = recv; _lastNetTime = now;
        }

        /// <summary>CPU usage from kernel/user/idle time deltas (always available).</summary>
        private float PollCpuFallback()
        {
            if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
            ulong i = ToU64(idle), k = ToU64(kernel), u = ToU64(user);
            if (!_sysTimesReady)
            {
                _prevIdle = i; _prevKernel = k; _prevUser = u; _sysTimesReady = true;
                return 0;
            }
            ulong dIdle = i - _prevIdle, dKernel = k - _prevKernel, dUser = u - _prevUser;
            _prevIdle = i; _prevKernel = k; _prevUser = u;
            ulong total = dKernel + dUser;   // kernel time includes idle time
            if (total == 0) return 0;
            return Math.Clamp((total - dIdle) * 100f / total, 0f, 100f);
        }

        private static ulong ToU64(FILETIME t) => ((ulong)t.HighDateTime << 32) | t.LowDateTime;

        private void RefreshGpu()
        {
            try
            {
                _gpuEngineCategory ??= new PerformanceCounterCategory("GPU Engine");

                // Instances come and go with every process that touches the GPU.
                // Enumerating once meant a game started after the bar did had no
                // counter at all, so its load never appeared.
                var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var instance in _gpuEngineCategory.GetInstanceNames())
                {
                    if (!instance.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
                    live.Add(instance);
                    if (_gpuEngines.ContainsKey(instance)) continue;

                    try
                    {
                        var counter = new PerformanceCounter("GPU Engine", "Utilization Percentage", instance, true);
                        counter.NextValue();       // first sample of a new counter is always 0
                        _gpuEngines[instance] = counter;
                    }
                    catch { }
                }

                // Release the counters of engines that no longer exist, so a long
                // session does not accumulate a handle per process that ever ran.
                foreach (var dead in _gpuEngines.Keys.Where(k => !live.Contains(k)).ToList())
                {
                    try { _gpuEngines[dead].Dispose(); } catch { }
                    _gpuEngines.Remove(dead);
                }

                if (!_gpuReady)
                {
                    // Everything was just primed; the next sample carries a rate.
                    if (_gpuEngines.Count > 0) _gpuReady = true;
                }
                else if (_gpuEngines.Count == 0)
                {
                    // Every 3D engine is gone (the game it belonged to closed), so
                    // report idle instead of pinning the last reading to the bar.
                    _cachedGpu = 0;
                }
                else
                {
                    float total = 0;
                    foreach (var counter in _gpuEngines.Values)
                    {
                        try { total += counter.NextValue(); } catch { }
                    }
                    _cachedGpu = Math.Min(100, total);
                }

                // Adapter memory counters are stable; rebuilding them every five
                // seconds created and disposed dozens of handles for no new data.
                _gpuMemoryCategory ??= new PerformanceCounterCategory("GPU Adapter Memory");
                if (_vramCounters == null || (DateTime.UtcNow - _lastVramRefresh).TotalSeconds >= 30)
                {
                    _lastVramRefresh = DateTime.UtcNow;
                    if (_vramCounters != null)
                        foreach (var c in _vramCounters) { try { c.Dispose(); } catch { } }

                    _vramCounters = new List<PerformanceCounter>();
                    foreach (var instance in _gpuMemoryCategory.GetInstanceNames())
                    {
                        try { _vramCounters.Add(new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", instance, true)); }
                        catch { }
                    }
                }

                float vram = 0;
                foreach (var c in _vramCounters) { try { vram += c.NextValue(); } catch { } }
                _cachedVram = vram / (1024f * 1024f);
            }
            catch
            {
                _cachedGpu = -1; _cachedVram = -1;
            }
        }

        private void RefreshTemps()
        {
            // Best effort: MSAcpi thermal zone (often absent / BIOS-dependent).
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher(
                    @"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                foreach (var obj in searcher.Get())
                {
                    var deciKelvin = Convert.ToDouble(obj["CurrentTemperature"]);
                    _cachedCpuTemp = (float)(deciKelvin / 10.0 - 273.15);
                    return;
                }
            }
            catch { _cachedCpuTemp = -1; }
            _cachedGpuTemp = -1; // vendor-specific; not exposed by Windows without vendor SDKs
        }

        public List<ProcessInfoRow> TopProcesses(int count)
        {
            var rows = new List<ProcessInfoRow>();
            var now = DateTime.UtcNow;
            int cores = Environment.ProcessorCount;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    double cpu = 0;
                    var total = p.TotalProcessorTime;
                    if (_procCpu.TryGetValue(p.Id, out var prev))
                    {
                        double secs = (now - prev.at).TotalSeconds;
                        if (secs > 0.2) cpu = (total - prev.cpu).TotalSeconds / secs / cores * 100.0;
                    }
                    _procCpu[p.Id] = (total, now);
                    rows.Add(new ProcessInfoRow
                    {
                        Name = p.ProcessName,
                        Pid = p.Id,
                        CpuPercent = Math.Max(0, Math.Round(cpu, 1)),
                        MemoryMB = Math.Round(p.WorkingSet64 / 1024.0 / 1024.0, 1)
                    });
                }
                catch { } // access denied on system processes is normal
            }
            return rows.OrderByDescending(r => r.CpuPercent).ThenByDescending(r => r.MemoryMB).Take(count).ToList();
        }

        public static string FormatBytes(double bps)
        {
            if (bps < 0) return "--";
            if (bps < 1024) return $"{bps:0}B";
            if (bps < 1024 * 1024) return $"{bps / 1024:0.0}K";
            if (bps < 1024L * 1024 * 1024) return $"{bps / (1024.0 * 1024):0.0}M";
            return $"{bps / (1024.0 * 1024 * 1024):0.0}G";
        }

        public void Dispose()
        {
            _cpu?.Dispose(); _diskRead?.Dispose(); _diskWrite?.Dispose();
            foreach (var c in _gpuEngines.Values) { try { c.Dispose(); } catch { } }
            _gpuEngines.Clear();
            if (_vramCounters != null)
                foreach (var c in _vramCounters) { try { c.Dispose(); } catch { } }
        }
    }
}
