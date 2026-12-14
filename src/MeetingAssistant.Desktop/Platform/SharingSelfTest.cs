using System.Runtime.InteropServices;

namespace MeetingAssistant.Desktop.Platform;

/// <summary>
/// Headless runtime check of the macOS screen-share-hide mechanism: create a real NSWindow
/// via the Objective-C runtime and confirm sharingType actually flips to None (0). This is the
/// exact API CaptureProtection uses, and it does NOT need a GPU renderer/display.
/// Run: dotnet run --project src/MeetingAssistant.Desktop -f net10.0 -- --selftest-sharing
/// </summary>
public static class SharingSelfTest
{
    private const string Objc = "/usr/lib/libobjc.dylib";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect { public double X, Y, W, H; }

    [DllImport(AppKit, EntryPoint = "NSApplicationLoad")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool NSApplicationLoad();

    [DllImport(Objc, CharSet = CharSet.Ansi)] private static extern IntPtr objc_getClass(string name);
    [DllImport(Objc, CharSet = CharSet.Ansi)] private static extern IntPtr sel_registerName(string name);

    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr r, IntPtr s);
    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendInit(IntPtr r, IntPtr s, CGRect rect, nuint style, nuint backing,
        [MarshalAs(UnmanagedType.I1)] bool defer);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern void SendSetN(IntPtr r, IntPtr s, nuint v);
    [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern nuint SendGetN(IntPtr r, IntPtr s);

    public static int Run()
    {
        if (!OperatingSystem.IsMacOS()) { Console.WriteLine("Not macOS — skipping."); return 0; }
        try
        {
            NSApplicationLoad();
            var cls = objc_getClass("NSWindow");
            Console.WriteLine($"NSWindow class = 0x{cls:x}");
            if (cls == IntPtr.Zero) { Console.WriteLine("FAIL: AppKit/NSWindow not available."); return 2; }

            var win = SendInit(
                Send(cls, sel_registerName("alloc")),
                sel_registerName("initWithContentRect:styleMask:backing:defer:"),
                new CGRect { X = 0, Y = 0, W = 200, H = 120 },
                style: 0 /*borderless*/, backing: 2 /*buffered*/, defer: true);
            Console.WriteLine($"NSWindow instance = 0x{win:x}");
            if (win == IntPtr.Zero) { Console.WriteLine("FAIL: could not create NSWindow."); return 2; }

            var before = SendGetN(win, sel_registerName("sharingType"));
            SendSetN(win, sel_registerName("setSharingType:"), 0); // NSWindowSharingNone
            var after = SendGetN(win, sel_registerName("sharingType"));
            Console.WriteLine($"sharingType: {before} -> {after}  (0 = None = hidden from screen share)");

            if (after == 0) { Console.WriteLine("OK: screen-share-hide mechanism works at runtime."); return 0; }
            Console.WriteLine("FAIL: sharingType did not change to None.");
            return 2;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL: {ex.Message}");
            return 2;
        }
    }
}
