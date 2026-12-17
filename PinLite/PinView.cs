using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PinLite
{
    /// <summary>普通贴图与翻译贴图共用的定位、缩放、透明度、翻转和旋转操作。</summary>
    internal static class PinView
    {
        public const double ShadowMargin = 14;
        const double MaxWindowExtent = 100000;

        sealed class ViewState
        {
            public double Left, Top;
            public int Width, Height;
            public bool HasBounds;
            // 实际 HWND 固定覆盖整个虚拟屏幕；缩放/拖拽只改内部画布，避免分层窗口改尺寸时闪透明。
            public bool HasActual;
            public int ActualLeft, ActualTop, ActualWidth, ActualHeight;
            public Canvas Host;
            public FrameworkElement Root;
            public FrameworkElement Surface;
        }

        // 每个贴图的逻辑窗口范围（可能远大于屏幕）；实际 HWND 固定铺满屏幕交集，渲染由内部画布裁剪。
        static readonly ConditionalWeakTable<Window, ViewState> States =
            new ConditionalWeakTable<Window, ViewState>();

        static ViewState StateOf(Window window)
        {
            return States.GetValue(window, w => new ViewState());
        }

        public static void AttachViewport(Window window, Canvas host, FrameworkElement root, FrameworkElement surface = null)
        {
            var state = StateOf(window);
            state.Host = host;
            state.Root = root;
            state.Surface = surface;
        }

        static void CenterSurface(ViewState state)
        {
            if (state.Surface == null || !(state.Root is Canvas root)) return;
            double rw = double.IsNaN(root.Width) ? root.ActualWidth : root.Width;
            double rh = double.IsNaN(root.Height) ? root.ActualHeight : root.Height;
            double sw = double.IsNaN(state.Surface.Width) ? state.Surface.ActualWidth : state.Surface.Width;
            double sh = double.IsNaN(state.Surface.Height) ? state.Surface.ActualHeight : state.Surface.Height;
            Canvas.SetLeft(state.Surface, (rw - sw) / 2.0);
            Canvas.SetTop(state.Surface, (rh - sh) / 2.0);
        }

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int nIndex);

        static void GetVirtualScreenPx(out int left, out int top, out int width, out int height)
        {
            left = GetSystemMetrics(76);
            top = GetSystemMetrics(77);
            width = GetSystemMetrics(78);
            height = GetSystemMetrics(79);
            if (width <= 0 || height <= 0)
            {
                left = 0;
                top = 0;
                width = GetSystemMetrics(0);
                height = GetSystemMetrics(1);
            }
        }

        // 固定倍率档位：任何边界之外的滚轮输入都不会修改内部倍率。
        static readonly int[] ZoomPercent =
        {
            10, 20, 25, 33, 50, 67, 75, 90, 100,
            125, 150, 175, 200, 250, 300, 400, 500,
            600, 800, 1000, 1250, 1600, 2000,
            2500, 3000, 4000, 5000, 6000, 8000
        };

        public static int MaxZoomPercent => AppConfig.NormalizeMaxZoom(App.Cfg?.MaxZoomPercent ?? 2000);

        public static double ClampZoom(double zoom)
        {
            return Math.Max(0.1, Math.Min(MaxZoomPercent / 100.0, zoom));
        }

        public static double NextZoom(double current, int direction)
        {
            int max = MaxZoomPercent;
            int percent = (int)Math.Round(current * 100);
            int step = AppConfig.NormalizeWheelZoomStep(App.Cfg?.WheelZoomStepPercent ?? 0);
            if (step > 0)
            {
                if (percent > max) return direction > 0 ? current : max / 100.0;
                if (direction > 0)
                {
                    if (percent >= max) return current;
                    int next = Math.Min(max, Math.Max(percent + step, percent + 1));
                    return next / 100.0;
                }
                if (percent <= 10) return current;
                int down = Math.Max(10, Math.Min(percent - step, percent - 1));
                return down / 100.0;
            }
            if (direction > 0)
            {
                if (percent >= max) return current;
                foreach (int stop in ZoomPercent)
                    if (stop > percent && stop <= max) return stop / 100.0;
                return max / 100.0;
            }
            if (percent > max) return max / 100.0;
            for (int i = ZoomPercent.Length - 1; i >= 0; i--)
                if (ZoomPercent[i] < percent && ZoomPercent[i] <= max) return ZoomPercent[i] / 100.0;
            return current;
        }

        static double DpiScale(IntPtr handle)
        {
            uint dpi = Native.GetDpiForWindow(handle);
            return (dpi == 0 ? 96 : dpi) / 96.0;
        }

        static void RotationTerms(double angle, out double cos, out double sin)
        {
            double radians = angle * Math.PI / 180.0;
            cos = Math.Cos(radians);
            sin = Math.Sin(radians);
            if (Math.Abs(cos) < 0.0000000001) cos = 0;
            if (Math.Abs(sin) < 0.0000000001) sin = 0;
        }

        static void GetWindowSizePx(int rawWidth, int rawHeight, double zoom,
            double angle, double scale, out int width, out int height)
        {
            // 窗口始终使用图片对角线大小的正方形画布：旋转任意角度都不会改变窗口位置和大小，
            // 因此不会出现 Windows 先移动窗口、后提交新内容造成的一帧“抽搐”。
            double imageWidth = rawWidth * zoom;
            double imageHeight = rawHeight * zoom;
            double diagonal = Math.Sqrt(imageWidth * imageWidth + imageHeight * imageHeight);
            int side = (int)Math.Ceiling(diagonal + ShadowMargin * 2 * scale);
            width = side;
            height = side;
        }

        // 逻辑窗口可以远超屏幕；真正交给 Windows 的 HWND 只取它与屏幕的交集，并移动内部画布。
        static void SetBounds(Window window, IntPtr handle, double scale,
            double left, double top, int width, int height, bool show = false)
        {
            var state = StateOf(window);
            state.Left = left;
            state.Top = top;
            state.Width = width;
            state.Height = height;
            state.HasBounds = true;

            GetVirtualScreenPx(out int screenLeft, out int screenTop, out int screenWidth, out int screenHeight);
            int visibleLeft = screenLeft;
            int visibleTop = screenTop;
            int visibleWidth = Math.Max(1, screenWidth);
            int visibleHeight = Math.Max(1, screenHeight);

            LiftWpfSizeLimit(window);
            // 逻辑位置改变时只调整内部画布尺寸和偏移；原生窗口保持铺满屏幕，不再改 Left/Top/Width/Height，
            // 否则 Windows 会先按新窗口矩形显示旧一帧内容，造成缩放时毫秒级透明/跳动。
            if (state.Host != null && state.Root != null)
            {
                state.Root.Width = Math.Max(1, width / scale - ShadowMargin * 2);
                state.Root.Height = Math.Max(1, height / scale - ShadowMargin * 2);
                Canvas.SetLeft(state.Root, (left - visibleLeft) / scale + ShadowMargin);
                Canvas.SetTop(state.Root, (top - visibleTop) / scale + ShadowMargin);
                // 根画布用 Canvas 绝对定位：缩小后根画布小于原图排版尺寸时也不会挤压/裁掉贴图。
                CenterSurface(state);
            }

            bool needActual = !state.HasActual
                || state.ActualLeft != visibleLeft || state.ActualTop != visibleTop
                || state.ActualWidth != visibleWidth || state.ActualHeight != visibleHeight;
            if (needActual)
            {
                state.HasActual = true;
                state.ActualLeft = visibleLeft;
                state.ActualTop = visibleTop;
                state.ActualWidth = visibleWidth;
                state.ActualHeight = visibleHeight;
                window.Left = visibleLeft / scale;
                window.Top = visibleTop / scale;
                window.Width = visibleWidth / scale;
                window.Height = visibleHeight / scale;
                uint flags = Native.SWP_NOACTIVATE | (show ? Native.SWP_SHOWWINDOW : 0);
                Native.SetWindowPos(handle, Native.HWND_TOPMOST, visibleLeft, visibleTop, visibleWidth, visibleHeight, flags);
            }
        }

        public static bool TryGetVirtualRect(Window window, out double left, out double top, out int width, out int height)
        {
            if (States.TryGetValue(window, out var state) && state.HasBounds)
            {
                left = state.Left;
                top = state.Top;
                width = state.Width;
                height = state.Height;
                return true;
            }
            left = top = 0;
            width = height = 0;
            return false;
        }

        public static void SetVirtualPosition(Window window, double left, double top, bool keepReachable = false)
        {
            if (!States.TryGetValue(window, out var state) || !state.HasBounds) return;
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            if (keepReachable)
            {
                GetVirtualScreenPx(out int screenLeft, out int screenTop, out int screenWidth, out int screenHeight);
                const double margin = 24;
                double minVisibleX = Math.Min(margin, state.Width);
                double minVisibleY = Math.Min(margin, state.Height);
                left = Math.Max(screenLeft - state.Width + minVisibleX, Math.Min(screenLeft + screenWidth - minVisibleX, left));
                top = Math.Max(screenTop - state.Height + minVisibleY, Math.Min(screenTop + screenHeight - minVisibleY, top));
            }
            SetBounds(window, handle, DpiScale(handle), left, top, state.Width, state.Height);
        }

        /// <summary>贴图外沿的平滑发光阴影：四边渐变 + 四角径向渐变，颜色和范围可配置，可整体关闭。</summary>
        public sealed class PinGlow
        {
            const double DefaultSpreadDip = 12.0;
            static readonly Color DefaultColor = Color.FromRgb(0x20, 0x96, 0xFF);
            static readonly double[] ProfileOffsets = { 0.0, 0.15, 0.3, 0.45, 0.6, 0.75, 0.88, 1.0 };
            static readonly double[] ProfileAlphas = { 0.0, 0.015, 0.04, 0.085, 0.16, 0.27, 0.42, 0.58 };

            readonly Canvas _layer;
            readonly Rectangle _top, _bottom, _left, _right;
            readonly Rectangle _tl, _tr, _bl, _br;
            readonly System.Collections.Generic.List<GradientBrush> _gradientBrushes = new();
            bool _enabled = true;
            Color _color = DefaultColor;
            double _rangeDip = DefaultSpreadDip;
            double _zoom = 1.0;
            double _widthDip = 1.0, _heightDip = 1.0;

            public PinGlow(Grid surface)
            {
                _enabled = ShadowEnabled;
                _color = ShadowColor;
                _rangeDip = ShadowRange;
                // 8 段发光放在独立 Canvas 上按绝对坐标排版：四边和四角都能完整伸到图片外侧，
                // 不再受 Grid 正方向 margin 挤压。
                _layer = new Canvas
                {
                    IsHitTestVisible = false,
                    ClipToBounds = false,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top
                };
                surface.Children.Add(_layer);
                _top = MakeEdge(true, true);
                _bottom = MakeEdge(true, false);
                _left = MakeEdge(false, true);
                _right = MakeEdge(false, false);
                _tl = MakeCorner(1, 1);
                _tr = MakeCorner(0, 1);
                _bl = MakeCorner(1, 0);
                _br = MakeCorner(0, 0);
                Update(1.0, surface.Width, surface.Height);
            }

            static Rectangle NewRect(Brush fill)
            {
                var rect = new Rectangle
                {
                    Fill = fill,
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = false
                };
                return rect;
            }

            Rectangle MakeEdge(bool vertical, bool increaseAlongPositive)
            {
                var brush = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.RelativeToBoundingBox,
                    StartPoint = new Point(0, 0),
                    EndPoint = vertical ? new Point(0, 1) : new Point(1, 0)
                };
                for (int i = 0; i < ProfileOffsets.Length; i++)
                {
                    int idx = increaseAlongPositive ? i : ProfileOffsets.Length - 1 - i;
                    byte alpha = (byte)Math.Round(255 * ProfileAlphas[idx]);
                    brush.GradientStops.Add(new GradientStop(
                        Color.FromArgb(alpha, _color.R, _color.G, _color.B), ProfileOffsets[i]));
                }
                _gradientBrushes.Add(brush);
                var rect = NewRect(brush);
                _layer.Children.Add(rect);
                return rect;
            }

            Rectangle MakeCorner(double centerX, double centerY)
            {
                // 圆心在图片内角：越靠近内角越浓，向外按圆弧平滑淡出，避免四条直边在角上叠出方块。
                var brush = new RadialGradientBrush
                {
                    MappingMode = BrushMappingMode.RelativeToBoundingBox,
                    Center = new Point(centerX, centerY),
                    GradientOrigin = new Point(centerX, centerY),
                    RadiusX = 1,
                    RadiusY = 1
                };
                for (int i = ProfileOffsets.Length - 1; i >= 0; i--)
                {
                    byte alpha = (byte)Math.Round(255 * ProfileAlphas[i]);
                    brush.GradientStops.Add(new GradientStop(
                        Color.FromArgb(alpha, _color.R, _color.G, _color.B),
                        1.0 - ProfileOffsets[i]));
                }
                _gradientBrushes.Add(brush);
                var rect = NewRect(brush);
                _layer.Children.Add(rect);
                return rect;
            }

            public void ApplyAppearance(bool enabled, Color color, double rangeDip, double zoom, double widthDip, double heightDip)
            {
                _enabled = enabled;
                _color = color;
                _rangeDip = Math.Max(1.0, Math.Min(40.0, rangeDip));
                foreach (var brush in _gradientBrushes)
                {
                    foreach (var stop in brush.GradientStops)
                    {
                        Color old = stop.Color;
                        stop.Color = Color.FromArgb(old.A, _color.R, _color.G, _color.B);
                    }
                }
                Update(zoom, widthDip, heightDip);
            }

            public void Update(double zoom, double widthDip, double heightDip)
            {
                _zoom = Math.Max(0.05, zoom);
                _widthDip = Math.Max(1, widthDip);
                _heightDip = Math.Max(1, heightDip);
                if (!_enabled)
                {
                    _layer.Visibility = Visibility.Collapsed;
                    return;
                }
                _layer.Visibility = Visibility.Visible;
                double spread = _rangeDip / Math.Max(_zoom, 0.05);
                double w = _widthDip;
                double h = _heightDip;
                _layer.Width = w;
                _layer.Height = h;

                Place(_top, 0, -spread, w, spread);
                Place(_bottom, 0, h, w, spread);
                Place(_left, -spread, 0, spread, h);
                Place(_right, w, 0, spread, h);
                Place(_tl, -spread, -spread, spread, spread);
                Place(_tr, w, -spread, spread, spread);
                Place(_bl, -spread, h, spread, spread);
                Place(_br, w, h, spread, spread);
            }

            static void Place(Rectangle rect, double x, double y, double width, double height)
            {
                rect.Width = Math.Max(0.5, width);
                rect.Height = Math.Max(0.5, height);
                Canvas.SetLeft(rect, x);
                Canvas.SetTop(rect, y);
            }
        }

        /// <summary>不用 DropShadowEffect，避免旋转和超大贴图时离屏特效裁掉图片。</summary>
        public static PinGlow CreateGlow(Grid surface)
        {
            return new PinGlow(surface);
        }

        public static bool ShadowEnabled => App.Cfg?.ShadowEnabled ?? true;

        public static double ShadowRange => AppConfig.NormalizeShadowRange((int)Math.Round((double)(App.Cfg?.ShadowRange ?? 12)));

        public static Color ShadowColor => ParseShadowColor(App.Cfg?.ShadowColor, Color.FromRgb(0x20, 0x96, 0xFF));

        public static Color ParseShadowColor(string value, Color fallback)
        {
            if (!AppConfig.TryNormalizeShadowColor(value, out string hex)) return fallback;
            try
            {
                byte r = Convert.ToByte(hex.Substring(1, 2), 16);
                byte g = Convert.ToByte(hex.Substring(3, 2), 16);
                byte b = Convert.ToByte(hex.Substring(5, 2), 16);
                return Color.FromRgb(r, g, b);
            }
            catch { return fallback; }
        }

        public static void RefreshAllShadows()
        {
            var app = Application.Current;
            if (app == null) return;
            foreach (Window w in app.Windows)
            {
                try
                {
                    if (w is PinWindow p) p.RefreshShadow();
                    else if (w is TranslatePinWindow tp) tp.RefreshShadow();
                }
                catch { }
            }
        }

        /// <summary>取消 Windows 按当前显示器计算的默认最大窗口轨迹尺寸。</summary>
        static readonly System.Reflection.FieldInfo TrackMaxWidthField =
            typeof(Window).GetField("_trackMaxWidthDeviceUnits", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo TrackMaxHeightField =
            typeof(Window).GetField("_trackMaxHeightDeviceUnits", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // WPF 在 WM_GETMINMAXINFO 中缓存 Win32 默认轨迹尺寸（约为屏幕大小），排版时会按它钳制内容。
        // 这里放开缓存值，使 WPF 能把超大窗口的整个客户区排版并交给分层窗口绘制。
        static void LiftWpfSizeLimit(Window window)
        {
            try
            {
                TrackMaxWidthField?.SetValue(window, (double)MaxWindowExtent);
                TrackMaxHeightField?.SetValue(window, (double)MaxWindowExtent);
            }
            catch { }
        }

        public static void EnableOversizedWindow(Window window, IntPtr handle)
        {
            var source = HwndSource.FromHwnd(handle);
            if (source != null) source.AddHook(OversizeHook);
            ExcludeFromShellFullscreen(handle);
            LiftWpfSizeLimit(window);
            window.Dispatcher.BeginInvoke(new Action(() => LiftWpfSizeLimit(window)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // 无边框贴图补上工具窗口样式，避免 Windows 把覆盖整屏的贴图当成全屏应用而反复隐藏/弹出任务栏。
        static void ExcludeFromShellFullscreen(IntPtr handle)
        {
            try
            {
                long style = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE);
                Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, style | Native.WS_EX_TOOLWINDOW);
            }
            catch { }
        }

        static IntPtr OversizeHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != Native.WM_GETMINMAXINFO) return IntPtr.Zero;
            var info = Marshal.PtrToStructure<Native.MINMAXINFO>(lParam);
            info.ptMaxTrackSize.X = (int)MaxWindowExtent;
            info.ptMaxTrackSize.Y = (int)MaxWindowExtent;
            info.ptMaxSize.X = (int)MaxWindowExtent;
            info.ptMaxSize.Y = (int)MaxWindowExtent;
            Marshal.StructureToPtr(info, lParam, false);
            handled = true;
            return IntPtr.Zero;
        }

        public static void PlaceAtPhysicalPixels(Window window, IntPtr handle,
            int imageX, int imageY, int rawWidth, int rawHeight, double zoom, double angle = 0)
        {
            double scale = DpiScale(handle);
            GetWindowSizePx(rawWidth, rawHeight, zoom, angle, scale, out int w, out int h);
            // 传入的是未旋转图片左上角；正方形窗口中心始终对准图片中心。
            double centerX = imageX + rawWidth * zoom / 2.0;
            double centerY = imageY + rawHeight * zoom / 2.0;
            double x = centerX - w / 2.0;
            double y = centerY - h / 2.0;

            // WPF 缓存与 Win32 原生窗口必须同步，避免高 DPI 下 Show 时再次跳位。
            SetBounds(window, handle, scale, x, y, w, h, true);
            Log.Write($"Physical pin placement: image={imageX},{imageY} window={x:0.0},{y:0.0} center={centerX:0.0},{centerY:0.0} {w}x{h} dpi={scale} angle={angle}");
        }

        public static (int X, int Y) GetImagePhysicalOrigin(Window window, int rawWidth, int rawHeight, double zoom)
        {
            double left = 0, top = 0;
            int width = 0, height = 0;
            var handle = new WindowInteropHelper(window).Handle;
            if (!TryGetVirtualRect(window, out left, out top, out width, out height) &&
                handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect))
            {
                left = rect.Left;
                top = rect.Top;
                width = rect.Right - rect.Left;
                height = rect.Bottom - rect.Top;
            }
            double centerX = left + width / 2.0;
            double centerY = top + height / 2.0;
            return ((int)Math.Round(centerX - rawWidth * zoom / 2.0),
                    (int)Math.Round(centerY - rawHeight * zoom / 2.0));
        }

        public static void Zoom(Window window, double oldZoom, double newZoom,
            int rawWidth, int rawHeight, bool cursorDriven,
            double flipX = 1, double flipY = 1, double angle = 0)
        {
            if (oldZoom == newZoom) return;
            flipX = flipX < 0 ? -1 : 1;
            flipY = flipY < 0 ? -1 : 1;
            var handle = new WindowInteropHelper(window).Handle;

            // 普通贴图切换成翻译贴图时，句柄尚未创建，只保存尺寸；显示时再精确落窗。
            if (handle == IntPtr.Zero)
            {
                double initialScale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                GetWindowSizePx(rawWidth, rawHeight, newZoom, angle, initialScale,
                    out int initialWidth, out int initialHeight);
                window.Width = initialWidth / initialScale;
                window.Height = initialHeight / initialScale;
                return;
            }
            if (!TryGetVirtualRect(window, out double oldLeft, out double oldTop, out int oldWidth, out int oldHeight))
            {
                if (!Native.GetWindowRect(handle, out var nativeOld)) return;
                oldLeft = nativeOld.Left;
                oldTop = nativeOld.Top;
                oldWidth = nativeOld.Right - nativeOld.Left;
                oldHeight = nativeOld.Bottom - nativeOld.Top;
            }

            double scale = DpiScale(handle);
            GetWindowSizePx(rawWidth, rawHeight, newZoom, angle, scale,
                out int newWidthPx, out int newHeightPx);
            double newLeft = oldLeft;
            double newTop = oldTop;
            double oldCenterX = oldLeft + oldWidth / 2.0;
            double oldCenterY = oldTop + oldHeight / 2.0;

            if (cursorDriven && App.Cfg.ZoomAroundCursor && Native.GetCursorPos(out var cursor))
            {
                RotationTerms(angle, out double cos, out double sin);

                // 鼠标相对旧图像中心的位置，先逆转旋转，再逆转翻转，得到原图归一化坐标。
                double dx = cursor.X - oldCenterX;
                double dy = cursor.Y - oldCenterY;
                double unrotatedX = (dx * cos + dy * sin) / flipX;
                double unrotatedY = (-dx * sin + dy * cos) / flipY;
                double u = unrotatedX / (rawWidth * oldZoom) + 0.5;
                double v = unrotatedY / (rawHeight * oldZoom) + 0.5;
                u = Math.Max(0, Math.Min(1, u));
                v = Math.Max(0, Math.Min(1, v));

                // 对同一个原图点应用新倍率、翻转和旋转，让新窗口中心移动到正确位置。
                double anchorX = (u - 0.5) * rawWidth * newZoom * flipX;
                double anchorY = (v - 0.5) * rawHeight * newZoom * flipY;
                double rotatedX = anchorX * cos - anchorY * sin;
                double rotatedY = anchorX * sin + anchorY * cos;
                double newCenterX = cursor.X - rotatedX;
                double newCenterY = cursor.Y - rotatedY;
                newLeft = newCenterX - newWidthPx / 2.0;
                newTop = newCenterY - newHeightPx / 2.0;
                Log.Write($"Anchor zoom: cursor={cursor.X},{cursor.Y} uv={u:0.0000},{v:0.0000} oldCenter={oldCenterX:0.00},{oldCenterY:0.00} newCenter={newCenterX:0.00},{newCenterY:0.00}");
            }
            else
            {
                // 非鼠标缩放：未旋转贴图保持左上角；旋转贴图保持中心。
                bool rotated = Math.Abs(angle % 360) > 0.0001;
                double newCenterX = rotated ? oldCenterX : oldCenterX - rawWidth * oldZoom / 2.0 + rawWidth * newZoom / 2.0;
                double newCenterY = rotated ? oldCenterY : oldCenterY - rawHeight * oldZoom / 2.0 + rawHeight * newZoom / 2.0;
                newLeft = newCenterX - newWidthPx / 2.0;
                newTop = newCenterY - newHeightPx / 2.0;
            }

            SetBounds(window, handle, scale, newLeft, newTop, newWidthPx, newHeightPx);
        }

        public static void Rotate(Window window, int rawWidth, int rawHeight,
            double zoom, double angle)
        {
            // 窗口采用固定对角正方形画布，旋转只更新 WPF 内容，不再移动或缩放原生窗口。
        }

        public static double ChangeOpacity(Window window, int direction)
        {
            double step = AppConfig.NormalizeOpacityStep(App.Cfg?.OpacityStepPercent ?? 10) / 100.0;
            double value = direction == 0 ? 1.0 : window.Opacity + direction * step;
            window.BeginAnimation(Window.OpacityProperty, null);
            window.Opacity = Math.Max(0.15, Math.Min(1.0, Math.Round(value, 2)));
            if (App.Cfg != null)
            {
                App.Cfg.PinOpacity = window.Opacity;
                App.Cfg.Save();
            }
            Toast.Show($"不透明度：{window.Opacity:P0}", 650);
            return window.Opacity;
        }

        public static void ApplyOpacity(Window window)
        {
            double value = App.Cfg.PinOpacity;
            if (double.IsNaN(value) || double.IsInfinity(value)) value = 1.0;
            window.Opacity = Math.Max(0.15, Math.Min(1.0, value));
        }

        public static void Flip(ScaleTransform transform, bool horizontal)
        {
            if (horizontal) transform.ScaleX *= -1;
            else transform.ScaleY *= -1;
            Toast.Show(horizontal ? "已水平镜像" : "已垂直镜像", 650);
        }

        /// <summary>同时取消水平与垂直镜像，保留缩放、旋转和不透明度。</summary>
        public static void ResetFlip(ScaleTransform transform)
        {
            bool mirrored = transform.ScaleX < 0 || transform.ScaleY < 0;
            transform.ScaleX = Math.Abs(transform.ScaleX);
            transform.ScaleY = Math.Abs(transform.ScaleY);
            Toast.Show(mirrored ? "镜像已恢复" : "镜像已是正常方向", 650);
        }

        /// <summary>
        /// 阻止单按 Alt 后进入窗口菜单模式：否则 Alt+滚轮镜像后松开 Alt，
        /// 窗口会吞掉后续所有滚轮事件（不透明度/旋转/缩放全部失效），直到点击或按 Esc。
        /// 只拦截 Alt 自身的系统键消息，不影响 Alt+F4 等功能键组合。
        /// </summary>
        public static void SuppressAltMenu(IntPtr hwnd)
        {
            const int WM_SYSKEYDOWN = 0x0104;
            const int WM_SYSKEYUP = 0x0105;
            const int WM_SYSCHAR = 0x0106;
            var src = HwndSource.FromHwnd(hwnd);
            if (src == null) return;
            src.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg == WM_SYSKEYDOWN || msg == WM_SYSKEYUP || msg == WM_SYSCHAR)
                {
                    int vk = (int)(wParam.ToInt64() & 0xffff);
                    if (msg == WM_SYSCHAR || vk == 0x12 || vk == 0xA4 || vk == 0xA5)
                    {
                        handled = true;
                        return IntPtr.Zero;
                    }
                }
                return IntPtr.Zero;
            });
        }
    }
}
