using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Pure profile recommendation. The host enables polling and owns all hardware I/O.
// Only the pending process ID, slot numbers and monotonic times survive a tick.
public sealed class ForegroundRules
{
    const int StableMs = 2400, MaxGapMs = 1950, CooldownMs = 5000;
    uint candidatePid;
    int candidateSlot, awaitingSlot;
    long since, previous, nextAllowed;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint which);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", ExactSpelling = true)] static extern int GetWindowLongW(IntPtr h, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetClassNameW(IntPtr h, StringBuilder name, int capacity);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref uint length);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    static readonly HashSet<string> IgnoreClass = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "#32768", "#32770", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "TaskListThumbnailWnd", "DV2ControlHost",
        "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "TaskSwitcherWnd",
        "Shell_InputSwitchTopLevelWindow", "OperationStatusWindow", "Windows.UI.Input.InputSite.WindowClass"
    };
    static readonly HashSet<string> IgnoreExe = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "StartMenuExperienceHost.exe", "ShellExperienceHost.exe", "ShellHost.exe", "SearchHost.exe",
        "SearchApp.exe", "SearchUI.exe", "TextInputHost.exe", "LockApp.exe", "LogonUI.exe",
        "Widgets.exe", "WidgetService.exe", "GameBar.exe", "GameBarFTServer.exe", "GameBarPresenceWriter.exe",
        "ScreenClippingHost.exe", "SnippingTool.exe", "NotificationUxBroker.exe", "CredentialUIBroker.exe",
        "consent.exe", "sihost.exe", "ctfmon.exe", "taskhostw.exe", "TabTip.exe", "osk.exe",
        "NVIDIA Overlay.exe", "DiscordHookHelper.exe", "GameOverlayUI.exe", "DriverCore.exe"
    };

    static string ReadForeground(IntPtr owner, out uint pid)
    {
        pid = 0;
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == owner || IsIconic(hwnd) || !IsWindowVisible(hwnd)) return null;
        if (GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == 0 || pid == GetCurrentProcessId()) return null;
        IntPtr root = GetAncestor(hwnd, 3); // GA_ROOTOWNER includes dialog owner chains.
        if (root == IntPtr.Zero || root == owner) return null;
        uint rootPid;
        if (GetWindowThreadProcessId(root, out rootPid) == 0 || rootPid == GetCurrentProcessId()) return null;

        var buffer = new StringBuilder(256);
        if (GetClassNameW(hwnd, buffer, buffer.Capacity) == 0) return null;
        string cls = buffer.ToString();
        if (IgnoreClass.Contains(cls)) return null;
        // The desktop itself is a legitimate fallback, unlike taskbar menus.
        if (cls != "Progman" && cls != "WorkerW" &&
            (GetWindowLongW(hwnd, -20) & 0x08000080) != 0) return null; // NOACTIVATE or TOOLWINDOW
        IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return null;
        try
        {
            buffer.Capacity = 2048;
            uint size = (uint)buffer.Capacity;
            if (!QueryFullProcessImageNameW(process, 0, buffer, ref size)) return null;
            uint check;
            if (GetForegroundWindow() != hwnd || GetWindowThreadProcessId(hwnd, out check) == 0 || check != pid)
                return null;
            string path = buffer.ToString();
            return path.Substring(path.LastIndexOf('\\') + 1);
        }
        finally { CloseHandle(process); }
    }

    internal static int Target(string[][] apps, int fallback, string exe)
    {
        if (apps == null || apps.Length != 3 || fallback < 1 || fallback > 3 ||
            String.IsNullOrWhiteSpace(exe) || IgnoreExe.Contains(exe)) return 0;
        for (int i = 0; i < apps.Length; i++)
        {
            if (apps[i] == null) continue;
            foreach (string rule in apps[i])
            {
                if (String.IsNullOrWhiteSpace(rule)) continue;
                string clean = rule.Trim();
                if (!clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) clean += ".exe";
                if (String.Equals(exe, clean, StringComparison.OrdinalIgnoreCase)) return i + 1;
            }
        }
        return fallback;
    }

    void ClearCandidate()
    {
        candidatePid = 0;
        candidateSlot = 0;
        since = previous = 0;
    }
    public void Reset()
    {
        ClearCandidate();
        awaitingSlot = 0;
        nextAllowed = 0;
    }

    internal int Observe(uint pid, int desired, int active, long ms)
    {
        if (active == awaitingSlot) awaitingSlot = 0;
        if (pid == 0 || desired < 1 || desired > 3 || active < 1 || active > 3 || desired == active)
        {
            ClearCandidate();
            return 0;
        }
        // A suspended process or blocked UI thread cannot establish uninterrupted focus.
        if (pid != candidatePid || desired != candidateSlot || ms < previous || ms - previous > MaxGapMs)
        {
            candidatePid = pid;
            candidateSlot = desired;
            since = ms;
        }
        previous = ms;
        if (ms - since < StableMs || ms < nextAllowed || awaitingSlot == desired) return 0;
        nextAllowed = ms + CooldownMs;
        awaitingSlot = desired; // No repeated request while waiting for hardware readback.
        ClearCandidate();
        return desired;
    }

    public int Tick(string[][] apps, int fallback, int active, IntPtr owner)
    {
        uint pid;
        string exe = ReadForeground(owner, out pid);
        int target = Target(apps, fallback, exe);
        return Observe(pid, target, active, (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)));
    }
}
