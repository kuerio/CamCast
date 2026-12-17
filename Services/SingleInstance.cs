using System.Runtime.InteropServices;
using System.Text;

namespace CamCast.Services;

/// <summary>
/// Stellt sicher, dass pro Windows-Sitzung nur eine CamCast-GUI-Instanz läuft.
/// Ein zweiter Start aktiviert die bereits laufende Instanz (best effort) und
/// beendet sich, statt eine zweite Aufnahme / einen zweiten NDI-Sender zu starten.
/// Headless-Diagnose-Modi (--list-sources, --probe) sind ausgenommen.
/// </summary>
internal static class SingleInstance
{
    // Sitzunglokaler Name (kein "Global\"-Präfix) → eine Instanz pro Sitzung/Benutzer.
    private const string MutexName = "CamCast.SingleInstance";

    // Statische Referenz: hält den Mutex für die gesamte Prozesslebensdauer offen.
    // Würde das Objekt verworfen, schloss der Finalizer den Handle und löste den
    // Mutex – eine zweite Instanz könnte starten, obwohl noch eine läuft.
    private static Mutex? _mutex;

    /// <summary>
    /// Versucht, die einzige Instanz zu werden. Liefert true, wenn dieser Prozess
    /// die erste Instanz ist; false, wenn bereits eine Instanz läuft.
    /// </summary>
    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        return createdNew;
    }

    /// <summary>
    /// Best effort: sucht das Hauptfenster einer laufenden Instanz und holt es in
    /// den Vordergrund (stellt es wieder her, falls minimiert/versteckt). Wirft nie.
    /// </summary>
    public static void ActivateExistingInstance()
    {
        try
        {
            IntPtr found = IntPtr.Zero;

            EnumWindows((hWnd, _) =>
            {
                if (GetWindowTextLength(hWnd) <= 0)
                    return true; // weiter zählen

                var sb = new StringBuilder(256);
                GetWindowText(hWnd, sb, sb.Capacity);

                if (sb.ToString().StartsWith("CamCast", StringComparison.OrdinalIgnoreCase))
                {
                    found = hWnd;
                    return false; // Enumeration beenden
                }
                return true;
            }, IntPtr.Zero);

            if (found == IntPtr.Zero)
                return;

            ShowWindow(found, SW_RESTORE);
            SetForegroundWindow(found);
            FlashTaskbarButton(found);
        }
        catch
        {
            // Best effort – Aktivierung darf nie zum Absturz führen.
        }
    }

    // ---- Win32 ----------------------------------------------------------------

    private const int SW_RESTORE = 9;
    private const uint FLASHW_ALL = 0x00000003;        // Titel + Taskbar-Button blinken
    private const uint FLASHW_TIMERNOFG = 0x0000000C;  // bis zum Vordergrund blinken

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    private static void FlashTaskbarButton(IntPtr hWnd)
    {
        var info = new FLASHWINFO
        {
            cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
            hWnd = hWnd,
            dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG,
            uCount = 0,
            dwTimeout = 0
        };
        FlashWindowEx(ref info);
    }
}
