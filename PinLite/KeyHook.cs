using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace PinLite
{
    /// <summary>
    /// 低级键盘钩子：仅在贴图/框选窗口处于前台时接管快捷键，
    /// 在输入法之前拦截，避免中文 IME 弹出候选框。其它窗口完全不受影响。
    /// </summary>
    internal static class KeyHook
    {
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x0100;
        const int WM_SYSKEYDOWN = 0x0104;

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        static HookProc _proc;
        static IntPtr _hook;

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        public static void Install()
        {
            if (_hook != IntPtr.Zero) return;
            _proc = Callback;
            using (var p = Process.GetCurrentProcess())
            using (var m = p.MainModule)
            {
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(m.ModuleName), 0);
            }
            Log.Write($"KeyHook installed={_hook != IntPtr.Zero}");
        }

        public static void Uninstall()
        {
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
        }

        static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                try
                {
                    int vk = Marshal.ReadInt32(lParam);
                    if (Handle(vk)) return (IntPtr)1; // 吞掉
                }
                catch { }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        static bool Handle(int vk)
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid != Process.GetCurrentProcess().Id) return false;

            var app = Application.Current;
            if (app == null) return false;

            Window target = null;
            foreach (Window w in app.Windows)
            {
                if (new WindowInteropHelper(w).Handle == fg) { target = w; break; }
            }
            if (target == null) return false;

            var key = KeyInterop.KeyFromVirtualKey(vk);
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            if (target is PinWindow pin)
            {
                switch (key)
                {
                    case Key.T:
                        app.Dispatcher.InvokeAsync(() => pin.ToggleTranslate());
                        return true;
                    case Key.Escape:
                    case Key.Delete:
                        app.Dispatcher.InvokeAsync(() => pin.Close());
                        return true;
                    case Key.C when ctrl:
                        app.Dispatcher.InvokeAsync(() => pin.CopyImage());
                        return true;
                    case Key.OemPlus:
                    case Key.Add:
                        app.Dispatcher.InvokeAsync(() => pin.ZoomStep(1));
                        return true;
                    case Key.OemMinus:
                    case Key.Subtract:
                        app.Dispatcher.InvokeAsync(() => pin.ZoomStep(-1));
                        return true;
                    case Key.D0:
                    case Key.NumPad0:
                        app.Dispatcher.InvokeAsync(() => { if (shift) pin.ResetRotation(); else pin.ResetZoom(); });
                        return true;
                    case Key.R:
                        app.Dispatcher.InvokeAsync(() => pin.RotateStep(shift ? -1 : 1));
                        return true;
                    case Key.H:
                        app.Dispatcher.InvokeAsync(() => pin.Flip(true));
                        return true;
                    case Key.V:
                        app.Dispatcher.InvokeAsync(() => pin.Flip(false));
                        return true;
                }
            }
            else if (target is TranslatePinWindow tp)
            {
                switch (key)
                {
                    case Key.T:
                    case Key.Space:
                    case Key.Escape:
                    case Key.Delete:
                    case Key.OemPlus:
                    case Key.Add:
                    case Key.OemMinus:
                    case Key.Subtract:
                    case Key.D0:
                    case Key.NumPad0:
                    case Key.R:
                    case Key.H:
                    case Key.V:
                        app.Dispatcher.InvokeAsync(() => tp.HandleKey(key, ctrl, shift));
                        return true;
                    case Key.C when ctrl:
                        app.Dispatcher.InvokeAsync(() => tp.HandleKey(key, ctrl, shift));
                        return true;
                }
            }
            else if (target is OverlayWindow ov)
            {
                if (key == Key.Escape)
                {
                    app.Dispatcher.InvokeAsync(() => ov.HideOverlay());
                    return true;
                }
                if (key == Key.Enter || key == Key.Return)
                {
                    app.Dispatcher.InvokeAsync(async () => await ov.CommitAsync());
                    return true;
                }
            }
            return false;
        }
    }
}
