using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using Microsoft.Win32.SafeHandles;

namespace ControlDeck.Monitoring;

internal sealed record HardwareStatus(int? Cpu = null, int? Gpu = null, int? Ram = null,
    double? RamGiB = null, int? GpuCelsius = null, double? UsedGiB = null,
    long? DownloadBps = null, long? UploadBps = null, long? UptimeMinutes = null);

internal sealed class HardwareMonitor : IDisposable
{
    private readonly GpuCounter gpu = new();
    private readonly GpuTemperature gpuTemperature = new();
    private (ulong Total, ulong Idle)? lastCpu;

    private Dictionary<string, (long Received, long Sent)> previous = new();
    private long sampledAt;

    private (long? Down, long? Up) NetworkRates()
    {
        var now = Environment.TickCount64;
        var elapsed = now - sampledAt;
        var current = new Dictionary<string, (long Received, long Sent)>();
        long down = 0, up = 0;
        var measured = false;
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211))
                    continue;
                var stats = adapter.GetIPStatistics();
                var received = stats.BytesReceived;
                var sent = stats.BytesSent;
                current[adapter.Id] = (received, sent);
                if (!previous.TryGetValue(adapter.Id, out var last) || received < last.Received || sent < last.Sent)
                    continue;
                down += received - last.Received;
                up += sent - last.Sent;
                measured = true;
            }
        }
        catch (NetworkInformationException) { return (null, null); }
        previous = current;
        sampledAt = now;
        return measured && elapsed > 0 ? (down * 1000 / elapsed, up * 1000 / elapsed) : (null, null);
    }

    public HardwareStatus Sample()
    {
        int? cpu = null;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var total = kernel.Value + user.Value;
            if (lastCpu is { } last && total > last.Total)
                cpu = Percentage(100.0 - 100.0 * (idle.Value - last.Idle) / (total - last.Total));
            lastCpu = (total, idle.Value);
        }
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        var hasMemory = GlobalMemoryStatusEx(ref memory);
        var rates = NetworkRates();
        return new(cpu, gpu.Sample(), hasMemory ? (int)memory.Load : null,
            hasMemory ? Math.Round(memory.Total / Math.Pow(1024, 3), 1) : null, gpuTemperature.Sample(),
            hasMemory ? Math.Round((memory.Total - memory.Available) / Math.Pow(1024, 3), 1) : null,
            rates.Down, rates.Up, Environment.TickCount64 / 60000);
    }

    private static int Percentage(double value) => (int)Math.Round(Math.Clamp(value, 0, 100));

    public void Dispose()
    {
        gpu.Dispose();
        gpuTemperature.Dispose();
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, ExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low, High;
        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    private sealed class GpuCounter : IDisposable
    {
        private readonly QueryHandle query;
        private readonly IntPtr counter;
        private readonly bool available;
        private bool collected;

        public GpuCounter()
        {
            available = PdhOpenQuery(null, IntPtr.Zero, out query) == 0 &&
                PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) == 0;
        }

        public int? Sample()
        {
            if (!available || PdhCollectQueryData(query) != 0) return null;
            if (!collected)
            {
                collected = true;
                return null;
            }
            const uint formatDouble = 0x200;
            uint size = 0;
            if (PdhGetFormattedCounterArray(counter, formatDouble, ref size, out _, IntPtr.Zero) != 0x800007D2 ||
                size == 0 || size > 8 * 1024 * 1024)
                return null;

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, formatDouble, ref size, out var count, buffer) != 0)
                    return null;
                var engines = new Dictionary<string, double>();
                var itemSize = Marshal.SizeOf<CounterItem>();
                for (var index = 0; index < count; index++)
                {
                    var item = Marshal.PtrToStructure<CounterItem>(IntPtr.Add(buffer, index * itemSize));
                    if (item.Status > 1 || !double.IsFinite(item.Value)) continue;
                    var name = Marshal.PtrToStringUni(item.Name) ?? "";
                    var start = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                    if (start < 0) continue;
                    var engine = name[start..].Split('#')[0];
                    engines[engine] = engines.GetValueOrDefault(engine) + item.Value;
                }
                return engines.Count == 0 ? null : Percentage(engines.Values.Max());
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public void Dispose() => query.Dispose();

        [StructLayout(LayoutKind.Sequential)]
        private struct CounterItem { public IntPtr Name; public uint Status; public double Value; }

        private sealed class QueryHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
        {
            protected override bool ReleaseHandle() => PdhCloseQuery(handle) == 0;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string? source, IntPtr user, out QueryHandle query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounter(QueryHandle query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(QueryHandle query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);
    }
}
