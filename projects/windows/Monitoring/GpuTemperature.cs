using System.IO;
using System.Runtime.InteropServices;

namespace ControlDeck.Monitoring;

internal sealed class GpuTemperature : IDisposable
{
    private readonly IntPtr library;
    private readonly GetTemperature? read;
    private readonly Status? shutdown;
    private readonly List<IntPtr> devices = [];

    public GpuTemperature()
    {
        var locations = new[]
        {
            Path.Combine(Environment.SystemDirectory, "nvml.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")
        };
        foreach (var path in locations)
        {
            if (NativeLibrary.TryLoad(path, out library)) break;
        }
        if (library == IntPtr.Zero) return;

        if (Get<Status>("nvmlInit_v2") is not { } initialize ||
            Get<Status>("nvmlShutdown") is not { } dispose ||
            Get<GetCount>("nvmlDeviceGetCount_v2") is not { } count ||
            Get<GetDevice>("nvmlDeviceGetHandleByIndex_v2") is not { } device ||
            Get<GetTemperature>("nvmlDeviceGetTemperature") is not { } temperature ||
            initialize() != 0)
            return;

        shutdown = dispose;
        read = temperature;
        if (count(out var total) == 0)
            for (uint index = 0; index < total; index++)
                if (device(index, out var handle) == 0) devices.Add(handle);
    }

    public int? Sample()
    {
        int? max = null;
        if (read is null) return max;
        foreach (var device in devices)
            if (read(device, 0, out var degrees) == 0 && degrees is > 0 and < 150)
                max = Math.Max(max ?? 0, (int)degrees);
        return max;
    }

    private T? Get<T>(string name) where T : Delegate => NativeLibrary.TryGetExport(library, name, out var address)
        ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;

    public void Dispose()
    {
        shutdown?.Invoke();
        if (library != IntPtr.Zero) NativeLibrary.Free(library);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Status();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetCount(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetDevice(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetTemperature(IntPtr device, uint sensor, out uint degrees);
}
