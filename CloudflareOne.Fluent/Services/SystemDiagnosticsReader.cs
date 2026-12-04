using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace CloudflareOne_Fluent.Services;

public record ProcessUsageItem(string Name, double Percent, string PercentText);

public record SystemMetricsSnapshot(
    double CpuPercent,
    double MemoryPercent,
    int TotalMemoryGb,
    int LogicalProcessors,
    string BatterySummary,
    string DiskSummary,
    IReadOnlyList<ProcessUsageItem> TopCpuApps,
    IReadOnlyList<ProcessUsageItem> TopMemoryApps);

public sealed class SystemDiagnosticsReader
{
    private readonly Dictionary<(int Pid, long StartTicks), long> _prevProcCpuTicks = new();
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private long _prevWallTicks;
    private bool _hasBaseline;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    public async Task<SystemMetricsSnapshot> SampleAsync() => await Task.Run(SampleCore);

    internal static (string IPv4, string IPv6) ReadTunnelAddresses()
    {
        try
        {
            var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(item =>
                item.OperationalStatus == OperationalStatus.Up
                && (item.Name.Equals("CloudflareWARP", StringComparison.OrdinalIgnoreCase)
                    || item.Description.Equals("Cloudflare WARP Interface Tunnel", StringComparison.OrdinalIgnoreCase)));
            var addresses = adapter?.GetIPProperties().UnicastAddresses.Select(item => item.Address).ToArray() ?? [];
            return (addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "Not reported",
                addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv6LinkLocal)?.ToString() ?? "Not reported");
        }
        catch (NetworkInformationException error)
        {
            Trace.TraceWarning($"WARP tunnel addresses could not be read: {error.HResult:X8}");
            return ("Not reported", "Not reported");
        }
    }

    private SystemMetricsSnapshot SampleCore()
    {
        if (!_hasBaseline)
        {
            CaptureBaseline();
            Thread.Sleep(120);
        }

        var cpuPercent = SampleSystemCpu();
        var (memPercent, totalBytes, totalGb) = ReadMemory();
        var (topCpu, topMem) = SampleProcesses(totalBytes);
        return new SystemMetricsSnapshot(
            cpuPercent,
            memPercent,
            totalGb,
            Environment.ProcessorCount,
            ReadBattery(),
            ReadDisk(),
            topCpu,
            topMem);
    }

    private void CaptureBaseline()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _prevIdle = idle.ToUInt64();
            _prevKernel = kernel.ToUInt64();
            _prevUser = user.ToUInt64();
        }
        _prevWallTicks = DateTime.UtcNow.Ticks;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id != 0)
                    _prevProcCpuTicks[(proc.Id, proc.StartTime.Ticks)] = proc.TotalProcessorTime.Ticks;
            }
            catch { }
            finally { proc.Dispose(); }
        }
        _hasBaseline = true;
    }

    private double SampleSystemCpu()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt)) return 0;
        var idle = idleFt.ToUInt64();
        var kernel = kernelFt.ToUInt64();
        var user = userFt.ToUInt64();
        var idleDelta = idle - _prevIdle;
        var totalDelta = (kernel - _prevKernel) + (user - _prevUser);
        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;
        if (totalDelta == 0) return 0;
        var busy = totalDelta > idleDelta ? totalDelta - idleDelta : 0;
        return Math.Clamp(busy * 100.0 / totalDelta, 0, 100);
    }

    private static (double Percent, ulong TotalBytes, int TotalGb) ReadMemory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem)) return (0, 0, 0);
        var gb = (int)Math.Round(mem.ullTotalPhys / 1073741824.0);
        return (mem.dwMemoryLoad, mem.ullTotalPhys, Math.Max(gb, 1));
    }

    private (IReadOnlyList<ProcessUsageItem> TopCpu, IReadOnlyList<ProcessUsageItem> TopMemory) SampleProcesses(ulong totalBytes)
    {
        var nowTicks = DateTime.UtcNow.Ticks;
        var wallDelta = Math.Max(1, nowTicks - _prevWallTicks);
        _prevWallTicks = nowTicks;
        var divisor = wallDelta * (double)Environment.ProcessorCount;

        var currentTicks = new Dictionary<(int Pid, long StartTicks), long>();
        var cpuByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var memByName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id == 0) continue;
                var name = proc.ProcessName;
                var ws = proc.WorkingSet64;
                memByName[name] = memByName.GetValueOrDefault(name) + ws;

                var key = (proc.Id, proc.StartTime.Ticks);
                var cpuTicks = proc.TotalProcessorTime.Ticks;
                currentTicks[key] = cpuTicks;
                if (_prevProcCpuTicks.TryGetValue(key, out var prev) && cpuTicks >= prev)
                {
                    var pct = (cpuTicks - prev) * 100.0 / divisor;
                    cpuByName[name] = cpuByName.GetValueOrDefault(name) + pct;
                }
            }
            catch { }
            finally { proc.Dispose(); }
        }

        _prevProcCpuTicks.Clear();
        foreach (var kv in currentTicks) _prevProcCpuTicks[kv.Key] = kv.Value;

        var topCpu = cpuByName
            .OrderByDescending(x => x.Value)
            .Take(5)
            .Select(x =>
            {
                var p = Math.Clamp(x.Value, 0, 100);
                return new ProcessUsageItem(FormatProcessName(x.Key), p, p >= 10 ? $"{p:0}%" : $"{p:0.0}%");
            })
            .ToArray();

        var totalMem = totalBytes > 0 ? (double)totalBytes : 1.0;
        var topMem = memByName
            .OrderByDescending(x => x.Value)
            .Take(5)
            .Select(x =>
            {
                var p = Math.Clamp(x.Value * 100.0 / totalMem, 0, 100);
                return new ProcessUsageItem(FormatProcessName(x.Key), p, p >= 10 ? $"{p:0}%" : $"{p:0.0}%");
            })
            .ToArray();

        return (topCpu, topMem);
    }

    private static string FormatProcessName(string name) =>
        name.Equals("System", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Memory Compression", StringComparison.OrdinalIgnoreCase)
            ? name
            : $"{name}.exe";

    private static string ReadBattery()
    {
        if (!GetSystemPowerStatus(out var status)) return "Unavailable";
        if ((status.BatteryFlag & 128) != 0 || status.BatteryLifePercent > 100) return "Plugged in (no battery)";
        return status.ACLineStatus == 1 && status.BatteryLifePercent < 100
            ? $"{status.BatteryLifePercent}% - Charging"
            : $"{status.BatteryLifePercent}%";
    }

    private static string ReadDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(root)) return "Unavailable";
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize <= 0) return "Unavailable";
            var usedPct = (int)Math.Round((drive.TotalSize - drive.TotalFreeSpace) * 100.0 / drive.TotalSize);
            return $"{usedPct}% full";
        }
        catch { return "Unavailable"; }
    }
}
