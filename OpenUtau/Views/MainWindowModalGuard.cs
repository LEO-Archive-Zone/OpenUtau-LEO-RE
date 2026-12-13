using System;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Serilog;

namespace OpenUtau.App.Views {
    /// <summary>
    /// A modal dialog turns its owner window off (Win32 EnableWindow) while it is open. If a dialog
    /// goes away without turning the owner back on, the main window stays dead: it can not be
    /// clicked or even closed, and the only way out is the Task Manager. This guard checks every
    /// couple of seconds and turns the main window back on when it is off while no window of this
    /// process that belongs to it is visible (an Avalonia dialog, a message box, the Windows file
    /// picker). It only ever re-enables, and only after the state was seen twice in a row, so it
    /// never interferes with a dialog that is just opening.
    /// </summary>
    public partial class MainWindow {
        const uint GW_OWNER = 4;
        DispatcherTimer? modalGuardTimer;
        int modalGuardStrikes;

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr hwnd, bool enable);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        void StartModalGuard() {
            if (!OperatingSystem.IsWindows()) {
                return;
            }
            modalGuardTimer = new DispatcherTimer(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => CheckModalGuard());
            modalGuardTimer.Start();
            Closed += (_, _) => modalGuardTimer?.Stop();
        }

        void CheckModalGuard() {
            try {
                var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (hwnd == IntPtr.Zero || !IsVisible || IsWindowEnabled(hwnd) || HasVisibleOwnedWindow(hwnd)) {
                    modalGuardStrikes = 0;
                    return;
                }
                if (++modalGuardStrikes < 2) {
                    return;
                }
                modalGuardStrikes = 0;
                Log.Warning("Main window was left disabled with no dialog open. Enabling it again.");
                EnableWindow(hwnd, true);
            } catch (Exception e) {
                Log.Error(e, "Modal guard check failed.");
                modalGuardTimer?.Stop();
            }
        }

        /// <summary>
        /// True if a visible window of this process has the main window somewhere up its owner chain.
        /// </summary>
        static bool HasVisibleOwnedWindow(IntPtr mainHwnd) {
            uint pid = (uint)Environment.ProcessId;
            bool found = false;
            EnumWindows((hwnd, _) => {
                if (hwnd == mainHwnd || !IsWindowVisible(hwnd)) {
                    return true;
                }
                GetWindowThreadProcessId(hwnd, out var windowPid);
                if (windowPid != pid) {
                    return true;
                }
                var owner = GetWindow(hwnd, GW_OWNER);
                for (int depth = 0; owner != IntPtr.Zero && depth < 16; depth++) {
                    if (owner == mainHwnd) {
                        found = true;
                        return false;
                    }
                    owner = GetWindow(owner, GW_OWNER);
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }
}
