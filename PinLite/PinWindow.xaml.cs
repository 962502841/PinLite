using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace PinLite
{
    /// <summary>贴图窗口：无边框、置顶、滚轮缩放、拖动移动、双击关闭。</summary>
    public class PinWindow : Window
    {
        readonly Bitmap _raw;
        readonly System.Windows.Controls.Image _image;
        readonly Canvas _root;
        readonly Grid _surface;
        readonly ScaleTransform _flip;
        readonly RotateTransform _rotation;
        readonly PinView.PinGlow _glowLayers;
        readonly Border _edgeBorder;

        double _zoom = 1.0;
        double _rotationAngle;
        const double ShadowMargin = 14;
        readonly int _physX, _physY;
        bool _dragging;
        double _dragOffsetX, _dragOffsetY;
        DispatcherTimer _rotateQualityTimer;
        bool? _tempShadowEnabled; // 右键菜单临时开关：不写入配置，仅当前贴图有效
        bool EffectiveShadowEnabled => _tempShadowEnabled ?? PinView.ShadowEnabled;

        public PinWindow(Bitmap bmp, int physicalX, int physicalY)
        {
            _raw = bmp;
            _physX = physicalX;
            _physY = physicalY;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            MaxWidth = 100000;
            MaxHeight = 100000;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            Focusable = true;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = false;
            SnapsToDevicePixels = false;

            var dpi = VisualTreeHelper.GetDpi(this);
            Width = bmp.Width / dpi.DpiScaleX + ShadowMargin * 2;
            Height = bmp.Height / dpi.DpiScaleY + ShadowMargin * 2;
            Left = physicalX / dpi.DpiScaleX - ShadowMargin;
            Top = physicalY / dpi.DpiScaleY - ShadowMargin;

            _image = new System.Windows.Controls.Image
            {
                Source = ScreenCapture.ToBitmapSource(bmp),
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = false
            };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);

            // 图片与描边分层：边框不能挤占图片布局，否则125% DPI下会发生非整数缩放。
            var imageLayer = new Grid { ClipToBounds = false };
            imageLayer.Children.Add(_image);
            _edgeBorder = new Border
            {
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x76, 0xAD, 0xFB)),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = false,
                IsHitTestVisible = false,
                Visibility = PinView.ShadowEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            imageLayer.Children.Add(_edgeBorder);
            var chrome = new Border
            {
                BorderThickness = new Thickness(0),
                Child = imageLayer,
                ClipToBounds = false
            };

            _surface = new Grid
            {
                Width = bmp.Width / dpi.DpiScaleX,
                Height = bmp.Height / dpi.DpiScaleY,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = false,
                SnapsToDevicePixels = false
            };
            _flip = new ScaleTransform(1, 1);
            _rotation = new RotateTransform(0);
            var transforms = new TransformGroup();
            transforms.Children.Add(_flip);
            transforms.Children.Add(_rotation);
            // RenderTransform 不触发布局重算；固定全屏画布内部旋转/缩放只重绘，交互明显更跟手。
            _surface.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            _surface.RenderTransform = transforms;
            // 纯矢量分层发光，不使用会裁切图片的离屏阴影特效。
            _glowLayers = PinView.CreateGlow(_surface);
            _surface.Children.Add(chrome);
            _root = new Canvas
            {
                ClipToBounds = false,
                SnapsToDevicePixels = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            _root.Children.Add(_surface);
            var host = new Canvas
            {
                ClipToBounds = true,
                Background = null,
                UseLayoutRounding = false,
                SnapsToDevicePixels = false
            };
            host.Children.Add(_root);
            Content = host;
            PinView.AttachViewport(this, host, _root, _surface);

            PreviewMouseLeftButtonDown += OnDragStart;
            PreviewMouseDown += OnMiddleClickReset;
            MouseWheel += OnWheel;
            MouseDoubleClick += (s, e) => Close();
            PreviewKeyDown += OnKey;
            Loaded += (s, e) =>
            {
                PinView.ApplyOpacity(this);
                Log.Write($"Pin loaded: L={Left} T={Top} W={Width} H={Height} dpi={VisualTreeHelper.GetDpi(this).DpiScaleX} visible={IsVisible}");
                var fade = new DoubleAnimation(0, Opacity, TimeSpan.FromMilliseconds(140));
                BeginAnimation(OpacityProperty, fade);
            };
            ContentRendered += (s, e) =>
            {
                Activate();
                Focus();
                Keyboard.Focus(this);
                Log.Write($"Pin activated={IsActive} focused={IsKeyboardFocused}");
            };
            MouseRightButtonUp += OnContextMenu;
            SourceInitialized += (s, e) =>
            {
                var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                Native.ImmAssociateContext(h, IntPtr.Zero);
                PinView.SuppressAltMenu(h);
                PinView.EnableOversizedWindow(this, h);
                UpdateSurfaceSize();
                PinView.PlaceAtPhysicalPixels(this, h, _physX, _physY, _raw.Width, _raw.Height, _zoom, _rotationAngle);
            };
            Closed += (s, e) =>
            {
                try { _raw.Dispose(); } catch { }
            };
        }

        void UpdateSurfaceSize()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            // 布局始终保持原图大小；缩放由 RenderTransform 完成，避免巨大布局画布被裁剪。
            _surface.Width = _raw.Width / dpi.DpiScaleX;
            _surface.Height = _raw.Height / dpi.DpiScaleY;
            _flip.ScaleX = (_flip.ScaleX < 0 ? -1 : 1) * _zoom;
            _flip.ScaleY = (_flip.ScaleY < 0 ? -1 : 1) * _zoom;
            _glowLayers.Update(_zoom, _surface.Width, _surface.Height);
        }

        void OnDragStart(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            e.Handled = true;
            if (e.ClickCount >= 2) { Close(); return; }
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                ScreenCapture.BeginDragExport(this, _raw);
                return;
            }
            BeginDrag();
        }

        void BeginDrag()
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero || !Native.GetCursorPos(out var cursor) ||
                !PinView.TryGetVirtualRect(this, out double virtualLeft, out double virtualTop, out _, out _)) return;
            _dragOffsetX = cursor.X - virtualLeft;
            _dragOffsetY = cursor.Y - virtualTop;
            _dragging = true;
            CaptureMouse();
            PreviewMouseMove += OnDragMove;
            PreviewMouseLeftButtonUp += OnDragEnd;
            LostMouseCapture += OnLostMouseCapture;
        }

        void OnDragMove(object s, MouseEventArgs e)
        {
            if (!_dragging) return;
            if ((Mouse.LeftButton & MouseButtonState.Pressed) == 0) { EndDrag(); return; }
            if (!Native.GetCursorPos(out var p)) return;
            PinView.SetVirtualPosition(this, p.X - _dragOffsetX, p.Y - _dragOffsetY, true);
        }

        void OnDragEnd(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) EndDrag();
        }

        void OnLostMouseCapture(object s, MouseEventArgs e)
        {
            if (_dragging) EndDrag(false);
        }

        void EndDrag(bool releaseCapture = true)
        {
            if (!_dragging) return;
            _dragging = false;
            PreviewMouseMove -= OnDragMove;
            PreviewMouseLeftButtonUp -= OnDragEnd;
            LostMouseCapture -= OnLostMouseCapture;
            if (releaseCapture && IsMouseCaptured) ReleaseMouseCapture();
            LostMouseCapture -= OnLostMouseCapture;
            if (PinView.TryGetVirtualRect(this, out double vl, out double vt, out _, out _))
                Log.Write($"Pin drag end virtual={vl:0.0},{vt:0.0}");
        }

        bool IsOver(FrameworkElement el, MouseEventArgs e)
        {
            var p = e.GetPosition(el);
            return p.X >= 0 && p.Y >= 0 && p.X <= el.ActualWidth && p.Y <= el.ActualHeight;
        }

        void OnWheel(object s, MouseWheelEventArgs e)
        {
            if (e.Delta == 0) return;
            int direction = e.Delta > 0 ? 1 : -1;
            var mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);
            if (MouseModifier.Matches(App.Cfg.OpacityWheelModifier, mods))
                AdjustOpacity(direction);
            else if (MouseModifier.Matches(App.Cfg.RotationWheelModifier, mods))
                RotateStep(direction);
            else if (MouseModifier.Matches(App.Cfg.MirrorWheelModifier, mods))
                Flip(direction > 0); // 向上滚：水平镜像；向下滚：垂直镜像
            else
                ChangeZoom(direction, true);
            e.Handled = true;
        }

        void OnMiddleClickReset(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            var mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);
            if (MouseModifier.Matches(App.Cfg.OpacityResetModifier, mods))
            {
                AdjustOpacity(0);
                e.Handled = true;
            }
            else if (MouseModifier.Matches(App.Cfg.RotationResetModifier, mods))
            {
                ResetRotation();
                e.Handled = true;
            }
            else if (MouseModifier.Matches(App.Cfg.MirrorResetModifier ?? "Alt", mods))
            {
                ResetMirror();
                e.Handled = true;
            }
        }

        void ChangeZoom(int direction, bool cursorDriven)
        {
            double oldZoom = _zoom;
            double newZoom = PinView.NextZoom(oldZoom, direction);
            if (Math.Abs(oldZoom - newZoom) < 0.000001) return;
            _zoom = newZoom;
            ApplyZoom(oldZoom, cursorDriven);
        }

        void ApplyBitmapScalingMode()
        {
            RenderOptions.SetBitmapScalingMode(_image,
                _zoom >= 2.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }

        void BeginRotateInteraction()
        {
            // 旋转过程中用线性采样降低每帧重采样开销，停手后再恢复静态清晰度。
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
            if (_rotateQualityTimer == null)
            {
                _rotateQualityTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
                _rotateQualityTimer.Tick += (s, e) =>
                {
                    _rotateQualityTimer.Stop();
                    ApplyBitmapScalingMode();
                };
            }
            _rotateQualityTimer.Stop();
            _rotateQualityTimer.Start();
        }

        void ApplyZoom(double oldZoom, bool cursorDriven)
        {
            // 布局不放大，仅通过显示变换缩放；高倍率使用直接采样，避免离屏高质量缩放缺块。
            ApplyBitmapScalingMode();
            UpdateSurfaceSize();
            PinView.Zoom(this, oldZoom, _zoom, _raw.Width, _raw.Height, cursorDriven,
                _flip.ScaleX, _flip.ScaleY, _rotationAngle);
            Dispatcher.BeginInvoke(new Action(LogRenderMetrics), System.Windows.Threading.DispatcherPriority.Render);
            PinView.TryGetVirtualRect(this, out double vl, out double vt, out int vw, out int vh);
            Log.Write($"Pin zoom={_zoom:0.00} size={Width:0.0}x{Height:0.0} virt={vw}x{vh}@{vl:0.0},{vt:0.0} cursor={cursorDriven && App.Cfg.ZoomAroundCursor} angle={_rotationAngle}");
            Toast.Show($"缩放：{_zoom:P0}", 500);
        }

        void LogRenderMetrics()
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            string native = Native.GetWindowRect(handle, out var rect)
                ? $"{rect.Right - rect.Left}x{rect.Bottom - rect.Top}" : "unavailable";
            PinView.TryGetVirtualRect(this, out double vl, out double vt, out int vw, out int vh);
            Log.Write($"Render metrics zoom={_zoom:0.00} window={ActualWidth:0.0}x{ActualHeight:0.0} native={native} virt={vw}x{vh} root={_root.ActualWidth:0.0}x{_root.ActualHeight:0.0} surface={_surface.ActualWidth:0.0}x{_surface.ActualHeight:0.0}");
        }

        public void ZoomStep(int dir) { ChangeZoom(dir, false); }

        public void ResetZoom()
        {
            double oldZoom = _zoom;
            _zoom = 1.0;
            ApplyZoom(oldZoom, false);
        }

        public void AdjustOpacity(int direction) { PinView.ChangeOpacity(this, direction); }

        public void Flip(bool horizontal) { PinView.Flip(_flip, horizontal); }

        public void ResetMirror() { PinView.ResetFlip(_flip); }

        public void RefreshShadow()
        {
            bool enabled = EffectiveShadowEnabled;
            if (_edgeBorder != null)
                _edgeBorder.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            _glowLayers.ApplyAppearance(enabled, PinView.ShadowColor, PinView.ShadowRange,
                _zoom, _surface.Width, _surface.Height);
        }

        /// <summary>右键菜单临时开关阴影：只影响当前贴图，不写入配置，关闭贴图或重启后恢复。</summary>
        public void SetShadowTemporary(bool enabled)
        {
            _tempShadowEnabled = enabled;
            RefreshShadow();
            Toast.Show(enabled ? "阴影：显示（临时）" : "阴影：隐藏（临时）", 800);
            Log.Write($"Pin temporary shadow={(enabled ? "on" : "off")}");
        }

        public void RotateStep(int direction)
        {
            double step = AppConfig.NormalizeRotationStep(App.Cfg?.RotationStepDegrees ?? 15);
            SetRotation(_rotationAngle + direction * step);
        }

        public void ResetRotation()
        {
            SetRotation(0);
        }

        void SetRotation(double angle)
        {
            _rotationAngle = (angle % 360 + 360) % 360;
            _rotation.Angle = _rotationAngle;
            BeginRotateInteraction();
            PinView.TryGetVirtualRect(this, out _, out _, out int vw, out int vh);
            Log.Write($"Pin rotate={_rotationAngle:0.##} zoom={_zoom:0.00} size={vw}x{vh}");
            Toast.Show($"旋转：{_rotationAngle:0.#}°", 500);
        }

        public void CopyImage()
        {
            try { WF.Clipboard.SetImage(_raw); Toast.Show("已复制图像"); }
            catch (Exception ex) { Toast.Show("复制失败：" + ex.Message); }
        }

        void OnContextMenu(object s, MouseButtonEventArgs e)
        {
            Activate();
            var m = UiTheme.CreateContextMenu();
            UiTheme.AddItem(m, "复制图像", () => { try { WF.Clipboard.SetImage(_raw); Toast.Show("已复制图像"); } catch { } });
            UiTheme.AddItem(m, "贴图翻译", ToggleTranslate);
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "还原 100%", ResetZoom);
            UiTheme.AddItem(m, "放大一档", () => ChangeZoom(1, false));
            UiTheme.AddItem(m, "缩小一档", () => ChangeZoom(-1, false));
            UiTheme.AddToggle(m, "跟随鼠标缩放", () => App.Cfg.ZoomAroundCursor, v =>
            {
                App.Cfg.ZoomAroundCursor = v;
                App.Cfg.Save();
                Toast.Show(v ? "缩放：跟随鼠标位置" : "缩放：原位模式", 700);
            });
            UiTheme.AddToggle(m, "显示阴影", () => EffectiveShadowEnabled, SetShadowTemporary);
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "水平镜像", () => Flip(true));
            UiTheme.AddItem(m, "垂直镜像", () => Flip(false));
            UiTheme.AddItem(m, "镜像复位", ResetMirror);
            double rotateStep = AppConfig.NormalizeRotationStep(App.Cfg?.RotationStepDegrees ?? 15);
            UiTheme.AddItem(m, $"顺时针旋转 {rotateStep:0.#}°", () => RotateStep(1));
            UiTheme.AddItem(m, $"逆时针旋转 {rotateStep:0.#}°", () => RotateStep(-1));
            UiTheme.AddItem(m, "旋转复位", ResetRotation);
            UiTheme.AddSeparator(m);
            UiTheme.AddItem(m, "设置中心", () => (Application.Current as App)?.OpenSettings());
            UiTheme.AddItem(m, "关闭贴图", Close, danger: true);
            m.PlacementTarget = this;
            m.IsOpen = true;
            e.Handled = true;
        }

        void OnKey(object s, KeyEventArgs e)
        {
            // 中文输入法下字母键会以 ImeProcessed 形式到达，真实键在 ImeProcessedKey
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            switch (key)
            {
                case Key.Escape:
                case Key.Delete:
                    Close();
                    break;
                case Key.T:
                    ToggleTranslate();
                    break;
                case Key.C when (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control:
                    try { WF.Clipboard.SetImage(_raw); Toast.Show("已复制图像"); } catch { }
                    break;
                case Key.OemPlus:
                case Key.Add:
                    OnWheel(null, new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120));
                    break;
                case Key.OemMinus:
                case Key.Subtract:
                    OnWheel(null, new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120));
                    break;
                case Key.R:
                    RotateStep((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? -1 : 1);
                    break;
                case Key.H:
                    Flip(true);
                    break;
                case Key.V:
                    Flip(false);
                    break;
                case Key.D0:
                case Key.NumPad0:
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) ResetRotation();
                    else ResetZoom();
                    break;
            }
        }

        public void ToggleTranslate()
        {
            // 统一改为原位翻译：同一位置换成翻译贴图，不另开浮窗
            try
            {
                var bmp = (Bitmap)_raw.Clone();
                var origin = PinView.GetImagePhysicalOrigin(this, _raw.Width, _raw.Height, _zoom);
                var tp = new TranslatePinWindow(bmp, origin.X, origin.Y);
                tp.ImportViewState(_zoom, _flip.ScaleX, _flip.ScaleY, Opacity, _rotationAngle, _tempShadowEnabled);
                tp.Show();
                Close();
            }
            catch (Exception ex) { Log.Error("Pin.ToggleTranslate", ex); }
        }

        }
}
