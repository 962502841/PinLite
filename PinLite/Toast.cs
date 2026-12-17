using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PinLite
{
    /// <summary>轻量提示条：短时间连续调用时复用同一个窗口并重置计时，避免滚轮/旋转时反复创建窗口造成卡顿。</summary>
    public class Toast : Window
    {
        static Toast _current;
        static DispatcherTimer _timer;
        static int _generation;

        readonly TextBlock _text;

        public Toast()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            Focusable = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            _text = new TextBlock
            {
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 520
            };
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 40, 40, 40)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 9, 14, 9),
                Child = _text
            };
            Closed += (s, e) =>
            {
                if (ReferenceEquals(_current, this))
                {
                    _current = null;
                    _timer?.Stop();
                    _timer = null;
                }
            };
        }

        public static void Show(string text, int ms = 2200)
        {
            var app = Application.Current;
            if (app == null) return;
            app.Dispatcher.InvokeAsync(() => ShowCore(text ?? "", ms));
        }

        static void ShowCore(string text, int ms)
        {
            if (_current == null) _current = new Toast();
            var toast = _current;
            int generation = ++_generation;

            toast._text.Text = text;
            toast.BeginAnimation(OpacityProperty, null);
            toast.Opacity = 1;
            if (!toast.IsVisible) toast.Show();
            else toast.UpdateLayout();
            toast.UpdateLayout();
            var wa = SystemParameters.WorkArea;
            toast.Left = wa.Left + (wa.Width - toast.ActualWidth) / 2;
            toast.Top = wa.Top + wa.Height - toast.ActualHeight - 90;

            _timer?.Stop();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(120, ms)) };
            _timer.Tick += (s, e) =>
            {
                _timer?.Stop();
                if (generation != _generation || !ReferenceEquals(_current, toast)) return;
                try
                {
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(150));
                    fade.Completed += (s2, e2) =>
                    {
                        if (generation == _generation && ReferenceEquals(_current, toast))
                        {
                            try { toast.Close(); } catch { }
                        }
                    };
                    toast.BeginAnimation(OpacityProperty, fade);
                }
                catch
                {
                    try { toast.Close(); } catch { }
                }
            };
            _timer.Start();
        }
    }
}