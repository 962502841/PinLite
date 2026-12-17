using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WF = System.Windows.Forms;

namespace PinLite
{
    /// <summary>
    /// 框选遮罩窗口。整个程序生命周期只创建一次，
    /// 热键触发时换背景图并 Show，不销毁、不新建，保证低延迟。
    /// </summary>
    public class OverlayWindow : Window
    {
        public static OverlayWindow Instance { get; private set; }
        public static void EnsureCreated()
        {
            if (Instance == null) { Instance = new OverlayWindow(); }
        }

        System.Windows.Controls.Image _bg;
        Canvas _canvas;
        System.Windows.Shapes.Rectangle _selRect;
        TextBlock _sizeText;
        Border _sizeBadge;
        TextBlock _hint;
        FrameworkElement _toolbarHost;
        readonly System.Windows.Shapes.Rectangle[] _shades = new System.Windows.Shapes.Rectangle[4];
        System.Windows.Media.Brush _shadeBrush;

        System.Drawing.Bitmap _raw;
        System.Drawing.Rectangle _bounds;

        bool _dragging;
        System.Windows.Point _start;
        System.Windows.Point _cur;
        bool _busy;
        bool _translateMode;

        public OverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            Background = System.Windows.Media.Brushes.Black;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            Focusable = true;
            Cursor = Cursors.Cross;

            var grid = new Grid();
            _bg = new System.Windows.Controls.Image { Stretch = Stretch.Fill };
            grid.Children.Add(_bg);

            _canvas = new Canvas();
            grid.Children.Add(_canvas);

            // 四块暗色遮罩围出选区，选区内部镂空显示原始亮度
            _shadeBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 0, 0, 0));
            for (int i = 0; i < 4; i++)
            {
                _shades[i] = new System.Windows.Shapes.Rectangle { Fill = _shadeBrush };
                _canvas.Children.Add(_shades[i]);
            }

            _selRect = new System.Windows.Shapes.Rectangle
            {
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 174, 239)),
                StrokeThickness = 1.2,
                Visibility = Visibility.Collapsed
            };
            _canvas.Children.Add(_selRect);

            _sizeBadge = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 30, 30, 30)),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                Visibility = Visibility.Collapsed
            };
            _sizeText = new TextBlock { Foreground = System.Windows.Media.Brushes.White, FontSize = 12 };
            _sizeBadge.Child = _sizeText;
            _canvas.Children.Add(_sizeBadge);

            _hint = new TextBlock
            {
                Text = "拖动框选，松手即贴图    右键 / Esc 取消",
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 255, 255, 255)),
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Canvas.SetTop(_hint, 40);
            Canvas.SetLeft(_hint, 40);
            grid.Children.Add(_hint);

            _toolbarHost = BuildToolbar();
            _toolbarHost.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_toolbarHost);

            Content = grid;

            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            PreviewMouseRightButtonDown += OnRightDown;
            PreviewKeyDown += OnKey;
            LostFocus += (s, e) => { /* 保持顶层，不因失焦消失 */ };
            Deactivated += (s, e) => { if (IsVisible) Activate(); };
            Closed += (s, e) => { Instance = null; };
        }

        FrameworkElement BuildToolbar()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var borderHost = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(235, 35, 35, 35)),
                CornerRadius = new CornerRadius(4),
                Child = sp,
                Padding = new Thickness(4)
            };
            sp.Children.Add(MakeButton("✓  贴图", (s, e) => { var _ = CommitAsync(); }));
            sp.Children.Add(MakeButton("复制", (s, e) =>
            {
                var bmp = Crop();
                if (bmp != null)
                {
                    try { WF.Clipboard.SetImage(bmp); } catch { }
                    Toast.Show("已复制到剪贴板");
                }
            }));
            sp.Children.Add(MakeButton("取消", (s, e) => HideOverlay()));
            var host = new ContentControl { Content = borderHost };
            host.Loaded += (s, e) => PositionToolbar();
            return host;
        }

        static Button MakeButton(string text, RoutedEventHandler click)
        {
            var b = new Button
            {
                Content = text,
                Margin = new Thickness(3, 0, 3, 0),
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 12,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0, 0, 0, 0)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            b.Click += click;
            return b;
        }

        public async Task BeginCaptureAsync(bool translateMode = false)
        {
            _translateMode = translateMode;
            UpdateModeHint();
            // 框选界面仍显示时，Alt+W/E只切换松手后的动作。
            // 重新抓屏会把当前暗色遮罩抓进去，连续切换就会越来越黑。
            if (_busy || IsVisible)
            {
                Log.Write($"Capture mode switched without recapture: translate={_translateMode}");
                return;
            }

            _busy = true;
            try
            {
                // 抓屏放在线程池，避免阻塞 UI；耗时约 30ms
                var (bmp, src, bounds) = await Task.Run(() => ScreenCapture.CaptureVirtualScreen());
                _raw?.Dispose();
                _raw = bmp;
                _bounds = bounds;

                var dpi = VisualTreeHelper.GetDpi(this);
                Left = bounds.Left / dpi.DpiScaleX;
                Top = bounds.Top / dpi.DpiScaleY;
                Width = bounds.Width / dpi.DpiScaleX;
                Height = bounds.Height / dpi.DpiScaleY;

                _bg.Source = src;
                ResetSelection();
                _hint.Visibility = Visibility.Visible;
                Show();
                PlaceOverlayAtPhysicalPixels();
                Activate();
                Focus();
                Keyboard.Focus(this);
            }
            catch (Exception ex)
            {
                Toast.Show("截图失败：" + ex.Message);
            }
            finally { _busy = false; }
        }

        void PlaceOverlayAtPhysicalPixels()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero || _bounds.Width <= 0 || _bounds.Height <= 0) return;
            uint dpiValue = Native.GetDpiForWindow(handle);
            double scale = (dpiValue == 0 ? 96 : dpiValue) / 96.0;
            Left = _bounds.Left / scale;
            Top = _bounds.Top / scale;
            Width = _bounds.Width / scale;
            Height = _bounds.Height / scale;
            Native.SetWindowPos(handle, Native.HWND_TOPMOST,
                _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, Native.SWP_NOACTIVATE);
        }

        void UpdateModeHint()
        {
            if (_hint == null) return;
            _hint.Text = _translateMode
                ? "拖动框选，松手即翻译贴图    Alt+W 切换普通贴图    右键 / Esc 取消"
                : "拖动框选，松手即普通贴图    Alt+E 切换翻译贴图    右键 / Esc 取消";
        }

        void ResetSelection()
        {
            _dragging = false;
            _selRect.Visibility = Visibility.Collapsed;
            _sizeBadge.Visibility = Visibility.Collapsed;
            _toolbarHost.Visibility = Visibility.Collapsed;
            FullShade();
        }

        void OnDown(object s, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(_canvas);
            if (p.Y < 0 || p.Y > _canvas.ActualHeight) return;
            // 点在工具栏上不开始框选
            if (_toolbarHost.Visibility == Visibility.Visible && IsOver(_toolbarHost, e)) return;
            _dragging = true;
            _start = p;
            _cur = p;
            _toolbarHost.Visibility = Visibility.Collapsed;
            _hint.Visibility = Visibility.Collapsed;
            _selRect.Visibility = Visibility.Visible;
            _sizeBadge.Visibility = Visibility.Visible;
            CaptureMouse();
            DrawSelection();
        }

        bool IsOver(FrameworkElement el, MouseEventArgs e)
        {
            var p = e.GetPosition(el);
            return p.X >= 0 && p.Y >= 0 && p.X <= el.ActualWidth && p.Y <= el.ActualHeight;
        }

        void OnMove(object s, MouseEventArgs e)
        {
            if (!_dragging) return;
            _cur = e.GetPosition(_canvas);
            DrawSelection();
        }

        void OnRightDown(object s, MouseButtonEventArgs e)
        {
            // 框选过程中右键随时取消，不贴图、不翻译、不写剪贴板。
            if (_dragging)
            {
                _dragging = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            HideOverlay();
            e.Handled = true;
        }

        async void OnUp(object s, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            ReleaseMouseCapture();
            _cur = e.GetPosition(_canvas);
            var r = SelRect();
            if (r.Width < 4 || r.Height < 4)
            {
                ResetSelection();
                _hint.Visibility = Visibility.Visible;
                return;
            }
            // 松手直接贴图，不再点按钮或按 Enter
            await CommitAsync();
        }

        void DrawSelection()
        {
            var r = SelRect();
            _selRect.Width = r.Width;
            _selRect.Height = r.Height;
            Canvas.SetLeft(_selRect, r.X);
            Canvas.SetTop(_selRect, r.Y);
            UpdateShades(r);
            var dpi = VisualTreeHelper.GetDpi(this);
            _sizeText.Text = $"{(int)Math.Round(r.Width * dpi.DpiScaleX)} × {(int)Math.Round(r.Height * dpi.DpiScaleY)}";
            Canvas.SetLeft(_sizeBadge, r.X);
            Canvas.SetTop(_sizeBadge, Math.Max(0, r.Y - 26));
        }

        void UpdateShades(Rect r)
        {
            double W = ActualWidth, H = ActualHeight;
            // 上、下、左、右四块
            SetShade(0, 0, 0, W, Math.Max(0, r.Y));
            SetShade(1, 0, r.Y + r.Height, W, Math.Max(0, H - r.Y - r.Height));
            SetShade(2, 0, r.Y, Math.Max(0, r.X), r.Height);
            SetShade(3, r.X + r.Width, r.Y, Math.Max(0, W - r.X - r.Width), r.Height);
        }

        void SetShade(int i, double x, double y, double w, double h)
        {
            var s = _shades[i];
            s.Width = Math.Max(0, w);
            s.Height = Math.Max(0, h);
            Canvas.SetLeft(s, x);
            Canvas.SetTop(s, y);
        }

        void FullShade()
        {
            SetShade(0, 0, 0, ActualWidth, ActualHeight);
            for (int i = 1; i < 4; i++) { _shades[i].Width = 0; _shades[i].Height = 0; }
        }

        Rect SelRect()
        {
            double x = Math.Min(_start.X, _cur.X);
            double y = Math.Min(_start.Y, _cur.Y);
            double w = Math.Abs(_cur.X - _start.X);
            double h = Math.Abs(_cur.Y - _start.Y);
            // 保留WPF逻辑坐标的小数，直到映射为物理像素时再统一取整。
            return new Rect(x, y, w, h);
        }

        void PositionToolbar()
        {
            _toolbarHost.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _toolbarHost.DesiredSize.Width;
            double h = _toolbarHost.DesiredSize.Height;
            var r = SelRect();
            double x = r.X + r.Width - w;
            if (x < 4) x = 4;
            if (x + w > _canvas.ActualWidth - 4) x = Math.Max(4, _canvas.ActualWidth - w - 4);
            double y = r.Y + r.Height + 8;
            if (y + h > _canvas.ActualHeight - 4) y = r.Y - h - 8;
            if (y < 4) y = 4;
            Canvas.SetLeft(_toolbarHost, x);
            Canvas.SetTop(_toolbarHost, y);
        }

        async void OnKey(object s, KeyEventArgs e)
        {
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key == Key.Escape) { HideOverlay(); e.Handled = true; }
            else if (key == Key.Enter)
            {
                var r = SelRect();
                if (r.Width >= 4 && r.Height >= 4) { await CommitAsync(); }
                e.Handled = true;
            }
        }

        System.Drawing.Rectangle PhysicalSel()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var r = SelRect();
            // 分别取整左右、上下边缘，避免先截断宽度和高度造成选区少一行/列像素。
            int left = _bounds.Left + (int)Math.Round(r.Left * dpi.DpiScaleX);
            int top = _bounds.Top + (int)Math.Round(r.Top * dpi.DpiScaleY);
            int right = _bounds.Left + (int)Math.Round(r.Right * dpi.DpiScaleX);
            int bottom = _bounds.Top + (int)Math.Round(r.Bottom * dpi.DpiScaleY);
            return new System.Drawing.Rectangle(left, top,
                Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        System.Drawing.Bitmap Crop()
        {
            if (_raw == null) return null;
            var pr = PhysicalSel();
            pr.Intersect(_bounds);
            if (pr.Width < 2 || pr.Height < 2) return null;
            return _raw.Clone(pr, _raw.PixelFormat);
        }

        public async Task CommitAsync()
        {
            var bmp = Crop();
            if (bmp == null) return;
            var pr = PhysicalSel();

            if (App.Cfg.CopyToClipboard)
            {
                try { WF.Clipboard.SetImage(bmp); }
                catch (Exception ex) { Toast.Show("剪贴板写入失败：" + ex.Message); }
            }

            HideOverlay();
            Log.Write($"Commit pin at {pr.Left},{pr.Top} size {bmp.Width}x{bmp.Height} translate={_translateMode}");
            if (_translateMode)
            {
                var tp = new TranslatePinWindow(bmp, pr.Left, pr.Top);
                tp.Show();
            }
            else
            {
                var pin = new PinWindow(bmp, pr.Left, pr.Top);
                pin.Show();
            }
            Log.Write("Pin shown");
            await Task.CompletedTask;
        }

        public void HideOverlay()
        {
            ResetSelection();
            Hide();
        }
    }
}
