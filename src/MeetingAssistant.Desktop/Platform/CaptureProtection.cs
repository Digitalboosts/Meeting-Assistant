using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

namespace MeetingAssistant.Desktop.Platform;

/// <summary>Hides a window from screen capture / screen sharing where the OS supports it.</summary>
public static class CaptureProtection
{
    // ---- Windows ----
    private const uint WDA_NONE = 0x0;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11; // Win10 2004+: visible locally, excluded from capture

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    // ---- macOS (Objective-C runtime) ----
    private const string Objc = "/usr/lib/libobjc.dylib";
    private const nuint NSWindowSharingNone = 0;      // excluded from screen sharing/recording
    private const nuint NSWindowSharingReadOnly = 1;  // default

    [DllImport(Objc, CharSet = CharSet.Ansi)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    private static extern void MsgSend_Void_NUInt(IntPtr receiver, IntPtr selector, nuint arg);

    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    private static extern nuint MsgSend_Ret_NUInt(IntPtr receiver, IntPtr selector);

    /// <summary>Returns true if the window is now excluded from capture.</summary>
    public static bool TryExcludeFromCapture(Window window)
    {
        if (OperatingSystem.IsWindows()) return TryWindows(window, WDA_EXCLUDEFROMCAPTURE);
        if (OperatingSystem.IsMacOS()) return TryMac(window, NSWindowSharingNone);
        return false;
    }

    public static void Clear(Window window)
    {
        if (OperatingSystem.IsWindows()) TryWindows(window, WDA_NONE);
        else if (OperatingSystem.IsMacOS()) TryMac(window, NSWindowSharingReadOnly);
    }

    private static bool TryWindows(Window window, uint affinity)
    {
        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return false;
        try { return SetWindowDisplayAffinity(handle, affinity); }
        catch { return false; }
    }

    private static bool TryMac(Window window, nuint sharingType)
    {
        if (window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle mac) return false;
        var nsWindow = mac.NSWindow;
        if (nsWindow == IntPtr.Zero) return false;
        try
        {
            MsgSend_Void_NUInt(nsWindow, sel_registerName("setSharingType:"), sharingType);
            return MsgSend_Ret_NUInt(nsWindow, sel_registerName("sharingType")) == sharingType;
        }
        catch { return false; }
    }
}
