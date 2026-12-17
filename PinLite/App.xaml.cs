using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;

namespace PinLite
{
    public partial class App : System.Windows.Application
    {
        public static AppConfig Cfg;
        const int HOTKEY_ID = 0x5011;
        const int TRANSLATE_HOTKEY_ID = 0x5012;
        // 不透明度/旋转不再占用全局键盘热键：改为贴图上的修饰键+滚轮鼠标手势（可自定义）

        Mutex _mutex;
        NotifyIcon _tray;
        Window _hiddenHost;
        HwndSource _src;
        SettingsWindow _settings;

        [STAThread]
        public static void Main(string[] args)
        {
            StartupArgs = args;
            if (args != null && args.Length >= 2 && args[0] == "--ocr")
            {
                Cfg = AppConfig.Load();
                try
                {
                    using (var probe = new System.Drawing.Bitmap(args[1]))
                    {
                        string text = System.Threading.Tasks.Task.Run(async () => await Ocr.RecognizeAsync(probe)).GetAwaiter().GetResult();
                        System.IO.File.WriteAllText(System.IO.Path.Combine(AppConfig.Dir, "ocr-test.txt"), text, new System.Text.UTF8Encoding(false));
                    }
                }
                catch (Exception ex)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppConfig.Dir, "ocr-error.txt"), ex.ToString(), new System.Text.UTF8Encoding(false));
                }
                return;
            }
            var app = new App();
            app.Run();
        }

        public static string[] StartupArgs;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 图片预览是独立的诊断/查看模式：不占用单实例、托盘或全局热键。
            bool imagePreview = StartupArgs != null && StartupArgs.Length >= 2 &&
                (StartupArgs[0] == "--pin-image" || StartupArgs[0] == "--translate-image");
            DispatcherUnhandledException += (s, ex) =>
            {
                Log.Error("Dispatcher", ex.Exception);
                ex.Handled = true;
                if (!imagePreview) Toast.Show("内部错误：" + ex.Exception.Message);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
            {
                if (ex.ExceptionObject is Exception e2) Log.Error("AppDomain", e2);
            };
            if (imagePreview)
            {
                Cfg = AppConfig.Load();
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppConfig.Dir, "render-test.pid"), Environment.ProcessId.ToString());
                ShutdownMode = ShutdownMode.OnLastWindowClose;
                var image = new System.Drawing.Bitmap(StartupArgs[1]);
                Window preview = StartupArgs[0] == "--translate-image"
                    ? new TranslatePinWindow(image, 100, 100)
                    : new PinWindow(image, 100, 100);
                preview.Title = "PinLite 渲染测试";
                preview.Show();
                return;
            }

            _mutex = new Mutex(true, "PinLite.SingleInstance", out bool created);
            if (!created)
            {
                System.Windows.MessageBox.Show("PinLite 已在运行。");
                Shutdown();
                return;
            }

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Cfg = AppConfig.Load();
            try { StartupManager.Apply(Cfg.RunAtStartup); }
            catch (Exception ex) { Log.Error("Startup", ex); }

            // 隐藏的宿主窗口，用于接收 WM_HOTKEY，不占用可见资源
            _hiddenHost = new Window { Width = 0, Height = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Opacity = 0 };
            _hiddenHost.Show();
            _hiddenHost.Hide();

            var helper = new WindowInteropHelper(_hiddenHost);
            var handle = helper.EnsureHandle();
            _src = HwndSource.FromHwnd(handle);
            _src.AddHook(WndProc);

            // 预热遮罩窗口：热键按下时不必再创建窗口
            OverlayWindow.EnsureCreated();

            RegisterHotkeys(handle);
            KeyHook.Install();
            InitTray();

            if (StartupArgs != null && StartupArgs.Length > 0 && StartupArgs[0] == "--settings")
                OpenSettings();
            if (StartupArgs != null && StartupArgs.Length >= 2 && StartupArgs[0] == "--pin-image")
            {
                Log.Write("Pin image arg=" + StartupArgs[1]);
                var image = new System.Drawing.Bitmap(StartupArgs[1]);
                var preview = new PinWindow(image, 100, 100);
                preview.Show();
            }
            if (StartupArgs != null && StartupArgs.Length >= 2 && StartupArgs[0] == "--translate-image")
            {
                Log.Write("Translate image arg=" + StartupArgs[1]);
                var image = new System.Drawing.Bitmap(StartupArgs[1]);
                var preview = new TranslatePinWindow(image, 100, 100);
                preview.Show();
            }
        }

        void RegisterHotkeys(IntPtr handle)
        {
            RegisterOne(handle, HOTKEY_ID, Cfg.Hotkey, "Ctrl+Shift+A", "截图贴图");
            RegisterOne(handle, TRANSLATE_HOTKEY_ID, Cfg.TranslateHotkey, "Ctrl+Shift+F", "截图翻译");
        }

        void RegisterOne(IntPtr handle, int id, string hotkey, string fallback, string name)
        {
            if (!HotkeyParser.TryParse(hotkey, out uint mod, out uint vk))
            {
                Toast.Show($"{name}快捷键格式无效：{hotkey}，已回退到 {fallback}");
                hotkey = fallback;
                HotkeyParser.TryParse(hotkey, out mod, out vk);
            }
            if (!Native.RegisterHotKey(handle, id, mod | Native.MOD_NOREPEAT, vk))
            {
                Toast.Show($"{name}快捷键 {hotkey} 注册失败，可能被其他程序占用");
            }
        }

        void UnregisterHotkeys()
        {
            try
            {
                var handle = new WindowInteropHelper(_hiddenHost).Handle;
                Native.UnregisterHotKey(handle, HOTKEY_ID);
                Native.UnregisterHotKey(handle, TRANSLATE_HOTKEY_ID);
            }
            catch { }
        }

        public void ReloadConfig()
        {
            UnregisterHotkeys();
            Cfg = AppConfig.Load();
            RegisterHotkeys(new WindowInteropHelper(_hiddenHost).Handle);
            PinView.RefreshAllShadows();
            _tray.Text = $"PinLite  {Cfg.Hotkey} 截图 / {Cfg.TranslateHotkey} 翻译";
            Toast.Show("配置已生效");
        }

        public void OpenSettings()
        {
            if (_settings == null || !_settings.IsLoaded)
            {
                _settings = new SettingsWindow();
                _settings.Closed += (s, e) => _settings = null;
                _settings.Show();
            }
            else
            {
                _settings.Activate();
            }
        }

        void InitTray()
        {
            _tray = new NotifyIcon
            {
                Text = $"PinLite  {Cfg.Hotkey} 截图 / {Cfg.TranslateHotkey} 翻译",
                Icon = TrayIcon.Build(),
                Visible = true
            };
            _tray.MouseUp += OnTrayMouseUp;
            _tray.DoubleClick += (s, e) => TriggerCapture(false);
            _tray.ShowBalloonTip(1600, "PinLite",
                $"{Cfg.Hotkey} 框选贴图\n{Cfg.TranslateHotkey} 框选并原位翻译成中文", ToolTipIcon.Info);
        }

        void OnTrayMouseUp(object sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (e.Button != System.Windows.Forms.MouseButtons.Right) return;
            ShowTrayMenu();
        }

        void ShowTrayMenu()
        {
            var m = UiTheme.CreateContextMenu();
            UiTheme.AddItem(m, "截图贴图", () => TriggerCapture(false));
            UiTheme.AddItem(m, "截图翻译", () => TriggerCapture(true));
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "设置中心", () => OpenSettings());
            UiTheme.AddToggle(m, "开机启动", () => Cfg.RunAtStartup, v =>
            {
                try
                {
                    StartupManager.Apply(v);
                    Cfg.RunAtStartup = v;
                    Cfg.Save();
                    Toast.Show(v ? "已开启开机启动" : "已关闭开机启动", 800);
                }
                catch (Exception ex)
                {
                    Toast.Show("开机启动设置失败：" + ex.Message);
                }
            });
            UiTheme.AddToggle(m, "跟随鼠标缩放", () => Cfg.ZoomAroundCursor, v =>
            {
                Cfg.ZoomAroundCursor = v;
                Cfg.Save();
                Toast.Show(v ? "缩放：跟随鼠标位置" : "缩放：原位模式", 700);
            });
            UiTheme.AddToggle(m, "自动复制到剪贴板", () => Cfg.CopyToClipboard, v =>
            {
                Cfg.CopyToClipboard = v;
                Cfg.Save();
                Toast.Show(v ? "已开启自动复制" : "已关闭自动复制", 700);
            });
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "打开配置文件", () =>
            {
                Cfg.Save();
                try { System.Diagnostics.Process.Start("notepad.exe", AppConfig.FilePath); } catch { }
            });
            UiTheme.AddItem(m, "重新加载配置", () => ReloadConfig());
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "退出程序", () => ExitApp(), danger: true);
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            m.IsOpen = true;
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_ID) { handled = true; TriggerCapture(false); }
                else if (id == TRANSLATE_HOTKEY_ID) { handled = true; TriggerCapture(true); }
            }
            return IntPtr.Zero;
        }

        void TriggerCapture(bool translateMode)
        {
            Dispatcher.InvokeAsync(async () =>
            {
                OverlayWindow.EnsureCreated();
                await OverlayWindow.Instance.BeginCaptureAsync(translateMode);
            });
        }

        void ExitApp()
        {
            UnregisterHotkeys();
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { OverlayWindow.Instance?.Close(); } catch { }
            foreach (Window w in Windows)
            {
                if (w is PinWindow || w is TranslatePinWindow) { try { w.Close(); } catch { } }
            }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { KeyHook.Uninstall(); } catch { }
            try { _src?.RemoveHook(WndProc); } catch { }
            base.OnExit(e);
        }
    }
}
