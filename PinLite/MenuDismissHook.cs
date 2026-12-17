using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PinLite
{
    /// <summary>
    /// 右键菜单打开期间临时安装低级鼠标钩子：在菜单外按下任意鼠标键
    /// （包括其他程序窗口、桌面、任务栏和托盘里的其他图标）时关闭菜单。
    /// 菜单关闭后立即卸载钩子，菜单未打开时不介入全局鼠标事件。
    /// </summary>
    internal static class MenuDismissHook
    {
        const int WH_MOUSE_LL = 14;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_RBUTTONDOWN = 0x0202;
        const int WM_MBUTTONDOWN = 0x0204;
        const int WM_XBUTTONDOWN = 0x0205;

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string moduleName);

        static HookProc _proc;
        static IntPtr _hook;
        static ContextMenu _menu;

        public static void Install(ContextMenu menu)
        {
            if (menu == null) return;
            _menu = menu;
            if (_hook != IntPtr.Zero) return;
            _proc = Callback;
            IntPtr module = IntPtr.Zero;
            try
            {
                using (var p = System.Diagnostics.Process.GetCurrentProcess())
                using (var m = p.MainModule)
                    module = GetModuleHandle(m.ModuleName);
            }
            catch { }
            if (module == IntPtr.Zero) module = GetModuleHandle(null);
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, module, 0);
            Log.Write($"MenuDismissHook installed={_hook != IntPtr.Zero}");
        }

        public static void Uninstall(ContextMenu menu)
        {
            if (menu == null || !ReferenceEquals(_menu, menu)) return;
            _menu = null;
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        static bool IsButtonDown(int msg)
        {
            return msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN ||
                   msg == WM_MBUTTONDOWN || msg == WM_XBUTTONDOWN;
        }

        static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var menu = _menu;
                if (menu != null && IsButtonDown(wParam.ToInt32()))
                {
                    try
                    {
                        var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                        if (!IsInside(menu, info.pt.X, info.pt.Y))
                        {
                            menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                            {
                                try { if (menu.IsOpen) menu.IsOpen = false; } catch { }
                            }));
                        }
                    }
                    catch { }
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        static bool IsInside(ContextMenu menu, int x, int y)
        {
            try
            {
                if (PresentationSource.FromVisual(menu) is HwndSource src && src.Handle != IntPtr.Zero)
                {
                    if (GetWindowRect(src.Handle, out RECT r))
                        return x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
                }
            }
            catch { }
            return false;
        }
    }
}