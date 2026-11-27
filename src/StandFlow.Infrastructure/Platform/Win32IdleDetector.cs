using System.Runtime.InteropServices;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

public sealed class Win32IdleDetector : IIdleDetector
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    public DateTimeOffset GetLastInputUtc()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        var now = DateTimeOffset.UtcNow;
        if (!GetLastInputInfo(ref info)) return now;
        return IdleMath.ToUtc(info.dwTime, unchecked((uint)Environment.TickCount), now);
    }
}
