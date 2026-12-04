using System.ComponentModel;
using System.Runtime.InteropServices;

namespace CloudflareOne_Fluent.Services;

internal sealed class BackgroundResourcePolicy
{
    private bool _background;
    private bool _ecoQos;

    public void Apply(bool enabled)
    {
        var process = new nint(-1);
        if (_background != enabled)
        {
            if (!SetPriorityClass(process, enabled ? 0x00100000u : 0x00200000u))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            _background = enabled;
        }
        if (_ecoQos == enabled) return;
        var power = new PowerThrottlingState { Version = 1, ControlMask = 1, StateMask = enabled ? 1u : 0u };
        if (!SetProcessInformation(process, 4, ref power, (uint)Marshal.SizeOf<PowerThrottlingState>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        _ecoQos = enabled;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState { public uint Version, ControlMask, StateMask; }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetPriorityClass(nint process, uint priorityClass);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(nint process, int informationClass, ref PowerThrottlingState information, uint size);
}
