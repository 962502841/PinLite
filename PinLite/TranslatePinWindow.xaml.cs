using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace PinLite
{
    /// <summary>
    /// 原位翻译贴图：始终显示原截图，只在被翻译的文字行上覆盖译文。
    /// 背景、图标、未翻译文字和窗口大小均不改变。
    /// </summary>
    public class TranslatePinWindow : Window
    {
        sealed class TranslatedLine
        {
            public OcrLineInfo Source;
            public string Text = "";
            public bool Changed;
            public string Error;
        }

        readonly SD.Bitmap _raw;
        readonly System.Windows.Controls.Image _imgView;
        readonly Canvas _overlay;
        readonly ScaleTransform _overlayScale;
        readonly ScaleTransform _flip;
        readonly RotateTransform _rotation;
        readonly PinView.PinGlow _glowLayers;
        readonly Border _edgeBorder;
        readonly Canvas _root;
        readonly Grid _surface;
        const double ShadowMargin = 14;
        readonly List<TranslatedLine> _lines = new List<TranslatedLine>();

        string _ocr = "";
        string _translated = "";
        double _zoom = 1.0;
        double _rotationAngle;
        bool _showTranslation;
        bool _viewStateImported;
        readonly int _physX, _physY;
        bool _dragging;
        double _dragOffsetX, _dragOffsetY;
        DispatcherTimer _rotateQualityTimer;
        bool? _tempShadowEnabled; // 右键菜单临时开关：不写入配置，仅当前贴图有效
        bool EffectiveShadowEnabled => _tempShadowEnabled ?? PinView.ShadowEnabled;

        public TranslatePinWindow(SD.Bitmap bmp, int physicalX, int physicalY)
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

            _imgView = new System.Windows.Controls.Image
            {
                Source = ScreenCapture.ToBitmapSource(bmp),
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = false
            };
            RenderOptions.SetBitmapScalingMode(_imgView, BitmapScalingMode.NearestNeighbor);
            _overlayScale = new ScaleTransform(1, 1);
            _overlay = new Canvas
            {
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
                Width = bmp.Width / dpi.DpiScaleX,
                Height = bmp.Height / dpi.DpiScaleY,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _overlayScale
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
            // RenderTransform 不触发排版重算，旋转/缩放只重绘，避免滚轮旋转时出现拖尾感。
            _surface.RenderTransformOrigin = new Point(0.5, 0.5);
            _surface.RenderTransform = transforms;
            _root = new Canvas
            {
                ClipToBounds = false,
                SnapsToDevicePixels = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            var imageLayer = new Grid { ClipToBounds = false };
            imageLayer.Children.Add(_imgView);
            _edgeBorder = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x76, 0xAD, 0xFB)),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = false,
                IsHitTestVisible = false,
                Visibility = PinView.ShadowEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            imageLayer.Children.Add(_edgeBorder);
            _glowLayers = PinView.CreateGlow(_surface);
            _surface.Children.Add(new Border
            {
                BorderThickness = new Thickness(0),
                Child = imageLayer,
                ClipToBounds = false
            });
            _surface.Children.Add(_overlay);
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
            MouseRightButtonUp += OnMenu;
            SourceInitialized += (s, e) =>
            {
                var hh = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                Native.ImmAssociateContext(hh, IntPtr.Zero);
                PinView.SuppressAltMenu(hh);
                PinView.EnableOversizedWindow(this, hh);
                UpdateSurfaceSize();
                PinView.PlaceAtPhysicalPixels(this, hh, _physX, _physY, _raw.Width, _raw.Height, _zoom, _rotationAngle);
            };
            Loaded += (s, e) =>
            {
                if (!_viewStateImported) PinView.ApplyOpacity(this);
                BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, Opacity, TimeSpan.FromMilliseconds(140)));
            };
            ContentRendered += (s, e) => { Activate(); Focus(); Keyboard.Focus(this); };
            Closed += (s, e) =>
            {
                try { _imgView.Source = null; } catch { }
                try { _raw.Dispose(); } catch { }
            };

            _ = RunAsync();
        }

        void UpdateSurfaceSize()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _surface.Width = _raw.Width / dpi.DpiScaleX;
            _surface.Height = _raw.Height / dpi.DpiScaleY;
            _flip.ScaleX = (_flip.ScaleX < 0 ? -1 : 1) * _zoom;
            _flip.ScaleY = (_flip.ScaleY < 0 ? -1 : 1) * _zoom;
            _glowLayers.Update(_zoom, _surface.Width, _surface.Height);
        }

        async Task RunAsync()
        {
            var tr = TranslationService.Create();
            if (tr is BingTranslator bing) _ = bing.WarmupAsync(); // 与 OCR 并行预热必应 token
            Toast.Show("识别翻译中…", 1000);
            OcrOutput output;
            try
            {
                // 后台 OCR 必须使用独立副本：原 _raw 同时在 UI 线程用于绘制/取像素/拖出，
                // 直接跨线程共用 GDI+ Bitmap 会抛 "Object is currently in use elsewhere"。
                using (var ocrCopy = new SD.Bitmap(_raw))
                {
                    output = await Task.Run(async () => await Ocr.RecognizeDetailedAsync(ocrCopy));
                }
            }
            catch (Exception ex)
            {
                Log.Error("TranslatePin.OCR", ex);
                Toast.Show("OCR 失败：" + ex.Message, 1800);
                return;
            }

            _ocr = output.Text;
            Log.Write($"TranslatePin OCR len={_ocr.Length} text={_ocr}");
            if (string.IsNullOrWhiteSpace(_ocr))
            {
                Toast.Show("未识别到文字", 1500);
                return;
            }

            var sourceLines = output.Lines.Count > 0
                ? output.Lines
                : new List<OcrLineInfo>
                {
                    new OcrLineInfo { Text = _ocr, Bounds = new SD.RectangleF(0, 0, _raw.Width, _raw.Height) }
                };
            string target = Multilingual.ResolveTarget(App.Cfg.Translate.Target);
            // 不再只匹配英文：日文假名、韩文、西里尔字母、拉丁字母等所有非目标语言行都会翻译。
            var workLines = sourceLines.Where(l => Multilingual.NeedsTranslation(l.Text, target)).ToList();
            if (workLines.Count == 0)
            {
                Toast.Show(target.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "没有需要翻译的外语" : "没有需要翻译的内容", 1400);
                return;
            }

            if (tr == null)
            {
                Toast.Show("翻译已关闭", 1400);
                return;
            }

            Log.Write($"TranslatePin target={target} lines={workLines.Count} providers={Ocr.LastProvider}");
            using (var gate = new System.Threading.SemaphoreSlim(8))
            {
                var tasks = workLines.Select(async line =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        var item = new TranslatedLine { Source = line, Text = line.Text };
                        try
                        {
                            string translated = (await Multilingual.TranslateLineAsync(tr, line.Text, target)).Trim();
                            item.Text = string.IsNullOrWhiteSpace(translated) ? line.Text : translated;
                            item.Changed = !string.IsNullOrWhiteSpace(item.Text) &&
                                !string.Equals(item.Text.Trim(), line.Text.Trim(), StringComparison.Ordinal);
                        }
                        catch (Exception ex)
                        {
                            item.Error = ex.Message;
                            Log.Error("TranslatePin.Line", ex);
                        }
                        return item;
                    }
                    finally { gate.Release(); }
                }).ToArray();

                var translated = await Task.WhenAll(tasks);
                _lines.AddRange(translated);
            }
            _translated = string.Join("\r\n", _lines.Select(l => l.Text));
            Log.Write($"TranslatePin lines={_lines.Count} changed={_lines.Count(l => l.Changed)} text={_translated}");

            if (!_lines.Any(l => l.Changed))
            {
                string error = _lines.FirstOrDefault(l => !string.IsNullOrEmpty(l.Error))?.Error;
                Toast.Show(error != null ? "翻译失败：" + error : "内容已是目标语言或无需翻译", 1600);
                return;
            }

            _showTranslation = true;
            BuildOverlays();
            _overlay.Visibility = Visibility.Visible;
        }

        void BuildOverlays()
        {
            _overlay.Children.Clear();
            var dpi = VisualTreeHelper.GetDpi(this);
            foreach (var line in _lines.Where(l => l.Changed))
            {
                SD.RectangleF r = line.Source.Bounds;
                if (r.Width < 2 || r.Height < 2) continue;

                // 仅比 OCR 文字行稍大，避免残留原文边缘，不覆盖其它内容。
                float px = Math.Max(0, r.X - 2);
                float py = Math.Max(0, r.Y - 1);
                float right = Math.Min(_raw.Width, r.Right + 2);
                float bottom = Math.Min(_raw.Height, r.Bottom + 1);
                double x = px / dpi.DpiScaleX;
                double y = py / dpi.DpiScaleY;
                double w = Math.Max(2, (right - px) / dpi.DpiScaleX);
                double h = Math.Max(2, (bottom - py) / dpi.DpiScaleY);

                Color bg = SampleBackground(r);
                Color fg = bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 145
                    ? Colors.Black : Colors.White;
                var text = new TextBlock
                {
                    Text = line.Text,
                    Foreground = new SolidColorBrush(fg),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = Math.Max(7, Math.Min(48, h * 0.82)),
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var view = new Viewbox
                {
                    Width = w,
                    Height = h,
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Child = text
                };
                var cover = new Border
                {
                    Width = w,
                    Height = h,
                    Background = new SolidColorBrush(bg),
                    Child = view,
                    SnapsToDevicePixels = false
                };
                Canvas.SetLeft(cover, x);
                Canvas.SetTop(cover, y);
                _overlay.Children.Add(cover);
            }
        }

        Color SampleBackground(SD.RectangleF r)
        {
            var samples = new List<SD.Color>();
            int stepX = Math.Max(2, (int)r.Width / 24);
            int stepY = Math.Max(2, (int)r.Height / 8);
            int top = (int)r.Y - 2;
            int bottom = (int)r.Bottom + 1;
            int left = (int)r.X - 2;
            int right = (int)r.Right + 1;

            Action<int, int> add = (x, y) =>
            {
                if (x >= 0 && y >= 0 && x < _raw.Width && y < _raw.Height)
                {
                    try { samples.Add(_raw.GetPixel(x, y)); } catch { }
                }
            };
            for (int x = (int)r.X; x <= (int)r.Right; x += stepX) { add(x, top); add(x, bottom); }
            for (int y = (int)r.Y; y <= (int)r.Bottom; y += stepY) { add(left, y); add(right, y); }
            if (samples.Count == 0)
            {
                add((int)r.X, (int)r.Y);
                add(Math.Min(_raw.Width - 1, (int)r.Right), Math.Min(_raw.Height - 1, (int)r.Bottom));
            }
            if (samples.Count == 0) return Colors.White;

            // 取出现最多的量化颜色，减少邻近文字或图标对平均色的影响。
            var dominant = samples.GroupBy(c => ((c.R / 16) << 8) | ((c.G / 16) << 4) | (c.B / 16))
                .OrderByDescending(g => g.Count()).First();
            int count = dominant.Count();
            return Color.FromRgb(
                (byte)(dominant.Sum(c => c.R) / count),
                (byte)(dominant.Sum(c => c.G) / count),
                (byte)(dominant.Sum(c => c.B) / count));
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
                Log.Write($"TranslatePin drag end virtual={vl:0.0},{vt:0.0}");
        }

        void Toggle()
        {
            if (!_lines.Any(l => l.Changed)) return;
            _showTranslation = !_showTranslation;
            _overlay.Visibility = _showTranslation ? Visibility.Visible : Visibility.Collapsed;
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
                Flip(direction > 0);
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
            RenderOptions.SetBitmapScalingMode(_imgView,
                _zoom >= 2.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }

        void BeginRotateInteraction()
        {
            RenderOptions.SetBitmapScalingMode(_imgView, BitmapScalingMode.Linear);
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
            // 图片和译文统一由 _surface 缩放，Canvas 不再二次缩放。
            ApplyBitmapScalingMode();
            UpdateSurfaceSize();
            PinView.Zoom(this, oldZoom, _zoom, _raw.Width, _raw.Height, cursorDriven,
                _flip.ScaleX, _flip.ScaleY, _rotationAngle);
            PinView.TryGetVirtualRect(this, out double vl, out double vt, out int vw, out int vh);
            Log.Write($"TranslatePin zoom={_zoom:0.00} size={Width:0.0}x{Height:0.0} virt={vw}x{vh}@{vl:0.0},{vt:0.0} cursor={cursorDriven && App.Cfg.ZoomAroundCursor} angle={_rotationAngle}");
            Toast.Show($"缩放：{_zoom:P0}", 500);
        }

        public void ZoomStep(int dir) { ChangeZoom(dir, false); }

        public void ResetZoom()
        {
            double oldZoom = _zoom;
            _zoom = 1.0;
            ApplyZoom(oldZoom, false);
        }

        public void ImportViewState(double zoom, double flipX, double flipY, double opacity, double rotationAngle = 0, bool? shadowOverride = null)
        {
            _viewStateImported = true;
            _flip.ScaleX = flipX;
            _flip.ScaleY = flipY;
            _rotationAngle = (rotationAngle % 360 + 360) % 360;
            _rotation.Angle = _rotationAngle;
            Opacity = Math.Max(0.15, Math.Min(1.0, opacity));
            double oldZoom = _zoom;
            _zoom = PinView.ClampZoom(zoom);
            ApplyZoom(oldZoom, false);
            if (shadowOverride.HasValue)
            {
                _tempShadowEnabled = shadowOverride;
                RefreshShadow();
            }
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
            Log.Write($"TranslatePin temporary shadow={(enabled ? "on" : "off")}");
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
            Log.Write($"TranslatePin rotate={_rotationAngle:0.##} zoom={_zoom:0.00} size={vw}x{vh}");
            Toast.Show($"旋转：{_rotationAngle:0.#}°", 500);
        }

        public void HandleKey(Key key, bool ctrl, bool shift = false)
        {
            switch (key)
            {
                case Key.Escape:
                case Key.Delete:
                    Close();
                    break;
                case Key.T:
                case Key.Space:
                    Toggle();
                    break;
                case Key.C when ctrl:
                    CopyText();
                    break;
                case Key.Add:
                case Key.OemPlus:
                    ZoomStep(1);
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    ZoomStep(-1);
                    break;
                case Key.R:
                    RotateStep(shift ? -1 : 1);
                    break;
                case Key.H:
                    Flip(true);
                    break;
                case Key.V:
                    Flip(false);
                    break;
                case Key.D0:
                case Key.NumPad0:
                    if (shift) ResetRotation();
                    else ResetZoom();
                    break;
            }
        }

        void CopyText()
        {
            try
            {
                string t = _showTranslation && !string.IsNullOrWhiteSpace(_translated) ? _translated : _ocr;
                if (!string.IsNullOrWhiteSpace(t)) { WF.Clipboard.SetText(t); Toast.Show("已复制文本"); }
            }
            catch { }
        }

        void OnMenu(object s, MouseButtonEventArgs e)
        {
            Activate();
            var m = UiTheme.CreateContextMenu();
            UiTheme.AddItem(m, "复制译文/原文", CopyText);
            UiTheme.AddItem(m, "切换原图/译文", Toggle);
            UiTheme.AddItem(m, "复制图像", () => { try { WF.Clipboard.SetImage(_raw); Toast.Show("已复制图像"); } catch { } });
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
            UiTheme.AddItem(m, "关闭", Close, danger: true);
            m.PlacementTarget = this;
            m.IsOpen = true;
            e.Handled = true;
        }
    }
}
