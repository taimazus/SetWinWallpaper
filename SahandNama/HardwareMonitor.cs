using System.Runtime.InteropServices;
using System.IO;
using System.Net.NetworkInformation;

namespace SahandNama;

public sealed class HardwareInfo
{
    public double CpuPercent { get; set; }
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public int RamPercent { get; set; }
    public bool HasBattery { get; set; }
    public int BatteryPercent { get; set; }
    public bool IsCharging { get; set; }
    public TimeSpan? BatteryRemainingTime { get; set; }
    public int ProcessorCount { get; set; } = Environment.ProcessorCount;
    public TimeSpan Uptime { get; set; } = TimeSpan.FromMilliseconds(Environment.TickCount64);
    public bool DiskMetricsAvailable { get; set; }
    public double DiskFreeGb { get; set; }
    public double DiskTotalGb { get; set; }
    public bool NetworkMetricsAvailable { get; set; }
    public bool NetworkSampleReady { get; set; }
    public double NetworkDownloadKilobytesPerSecond { get; set; }
    public double NetworkUploadKilobytesPerSecond { get; set; }

    public string CpuSummary => $"CPU: {Math.Round(CpuPercent)}%";
    public string RamSummary => $"RAM: {RamPercent}% ({RamUsedGb:F1}/{RamTotalGb:F1} GB)";
    public string BatterySummary => HasBattery ? (IsCharging ? $"⚡ {BatteryPercent}%" : $"🔋 {BatteryPercent}%") : "";
    public string FormattedBadge => HasBattery 
        ? $"{CpuSummary}  |  {RamSummary}  |  {BatterySummary}" 
        : $"{CpuSummary}  |  {RamSummary}";
}

public static class HardwareMonitor
{
    public static readonly IReadOnlyList<int> SupportedSampleIntervalsSeconds = [2, 5, 10, 30];

    public static bool IsSupportedSampleIntervalSeconds(int seconds)
        => SupportedSampleIntervalsSeconds.Contains(seconds);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    struct MEMORYSTATUSEX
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

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

    static long prevIdleTime;
    static long prevKernelTime;
    static long prevUserTime;
    static double lastCpuPercent;
    static DateTime lastCpuCheck = DateTime.MinValue;
    static readonly object ExtendedMetricsLock = new();
    static DateTime lastDiskCheck = DateTime.MinValue;
    static bool diskMetricsAvailable;
    static double diskFreeGb;
    static double diskTotalGb;
    static DateTime lastNetworkCheck = DateTime.MinValue;
    static DateTime lastNetworkErrorLog = DateTime.MinValue;
    static double previousNetworkReceivedBytes;
    static double previousNetworkSentBytes;
    static double networkDownloadKilobytesPerSecond;
    static double networkUploadKilobytesPerSecond;
    static bool networkSampleReady;

    public static HardwareInfo GetCurrentStatus(bool includeDisk = true, bool includeNetwork = true)
    {
        var info = new HardwareInfo();
        info.ProcessorCount = Environment.ProcessorCount;
        info.Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

        // 1. RAM Usage
        try
        {
            var memStatus = new MEMORYSTATUSEX();
            memStatus.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref memStatus))
            {
                var totalGb = memStatus.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                var availGb = memStatus.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                info.RamTotalGb = totalGb;
                info.RamUsedGb = Math.Max(0, totalGb - availGb);
                info.RamPercent = (int)memStatus.dwMemoryLoad;
            }
        }
        catch (Exception ex)
        {
            Store.Log("HardwareMonitor RAM error: " + ex.Message);
        }

        // 2. CPU Usage
        try
        {
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                if (prevKernelTime > 0 && (DateTime.UtcNow - lastCpuCheck).TotalMilliseconds > 400)
                {
                    var idleDelta = idle - prevIdleTime;
                    var kernelDelta = kernel - prevKernelTime;
                    var userDelta = user - prevUserTime;
                    var totalDelta = kernelDelta + userDelta;

                    if (totalDelta > 0)
                    {
                        var cpu = (1.0 - ((double)idleDelta / totalDelta)) * 100.0;
                        lastCpuPercent = Math.Clamp(cpu, 0.0, 100.0);
                    }
                    lastCpuCheck = DateTime.UtcNow;
                }

                prevIdleTime = idle;
                prevKernelTime = kernel;
                prevUserTime = user;
                info.CpuPercent = lastCpuPercent;
            }
        }
        catch (Exception ex)
        {
            Store.Log("HardwareMonitor CPU error: " + ex.Message);
        }

        // 3. Battery / Power Status
        try
        {
            if (GetSystemPowerStatus(out var powerStatus))
            {
                if (powerStatus.BatteryLifePercent != 255 && powerStatus.BatteryFlag != 128)
                {
                    info.HasBattery = true;
                    info.BatteryPercent = Math.Clamp((int)powerStatus.BatteryLifePercent, 0, 100);
                    info.IsCharging = powerStatus.ACLineStatus == 1;
                    if (!info.IsCharging && powerStatus.BatteryLifeTime != uint.MaxValue)
                        info.BatteryRemainingTime = TimeSpan.FromSeconds(powerStatus.BatteryLifeTime);
                }
            }
        }
        catch (Exception ex)
        {
            Store.Log("HardwareMonitor Battery error: " + ex.Message);
        }

        UpdateExtendedMetrics(info, includeDisk, includeNetwork);
        return info;
    }

    static void UpdateExtendedMetrics(HardwareInfo info, bool includeDisk, bool includeNetwork)
    {
        lock (ExtendedMetricsLock)
        {
            var now = DateTime.UtcNow;
            if (includeDisk && now - lastDiskCheck >= TimeSpan.FromMinutes(1))
            {
                lastDiskCheck = now;
                try
                {
                    var driveRoot = Path.GetPathRoot(Environment.SystemDirectory)
                        ?? throw new InvalidOperationException("The Windows system drive could not be resolved.");
                    var drive = new DriveInfo(driveRoot);
                    if (!drive.IsReady) throw new IOException("The Windows system drive is not ready.");
                    diskFreeGb = drive.AvailableFreeSpace / (1024d * 1024d * 1024d);
                    diskTotalGb = drive.TotalSize / (1024d * 1024d * 1024d);
                    diskMetricsAvailable = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    diskMetricsAvailable = false;
                    Store.Log("HardwareMonitor disk error: " + ex.Message);
                }
            }

            if (includeDisk)
            {
                info.DiskMetricsAvailable = diskMetricsAvailable;
                info.DiskFreeGb = diskFreeGb;
                info.DiskTotalGb = diskTotalGb;
            }

            if (!includeNetwork)
            {
                lastNetworkCheck = DateTime.MinValue;
                networkSampleReady = false;
                networkDownloadKilobytesPerSecond = 0;
                networkUploadKilobytesPerSecond = 0;
                return;
            }
            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(networkInterface =>
                        networkInterface.OperationalStatus == OperationalStatus.Up &&
                        networkInterface.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel));
                var receivedBytes = 0d;
                var sentBytes = 0d;
                foreach (var networkInterface in interfaces)
                {
                    var statistics = networkInterface.GetIPStatistics();
                    receivedBytes += statistics.BytesReceived;
                    sentBytes += statistics.BytesSent;
                }

                if (lastNetworkCheck != DateTime.MinValue)
                {
                    var elapsedSeconds = (now - lastNetworkCheck).TotalSeconds;
                    if (elapsedSeconds > 0)
                    {
                        networkDownloadKilobytesPerSecond = Math.Max(0, receivedBytes - previousNetworkReceivedBytes) / elapsedSeconds / 1024d;
                        networkUploadKilobytesPerSecond = Math.Max(0, sentBytes - previousNetworkSentBytes) / elapsedSeconds / 1024d;
                        networkSampleReady = true;
                    }
                }

                previousNetworkReceivedBytes = receivedBytes;
                previousNetworkSentBytes = sentBytes;
                lastNetworkCheck = now;
                info.NetworkMetricsAvailable = true;
            }
            catch (NetworkInformationException ex)
            {
                if (now - lastNetworkErrorLog >= TimeSpan.FromMinutes(1))
                {
                    Store.Log("HardwareMonitor network error: " + ex.Message);
                    lastNetworkErrorLog = now;
                }
                info.NetworkMetricsAvailable = false;
            }

            info.NetworkSampleReady = networkSampleReady;
            info.NetworkDownloadKilobytesPerSecond = networkDownloadKilobytesPerSecond;
            info.NetworkUploadKilobytesPerSecond = networkUploadKilobytesPerSecond;
        }
    }
}
