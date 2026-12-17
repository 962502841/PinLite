using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PinLite
{
    internal static class TrayIcon
    {
        public static Icon Build()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                var appIcon = Icon.ExtractAssociatedIcon(exe);
                if (appIcon != null) return appIcon;
            }
            catch { }

            // 无法读取内嵌图标时才使用代码绘制备用图标。
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var bg = new SolidBrush(Color.FromArgb(0, 150, 220)))
                using (var path = RoundedRect(new Rectangle(1, 1, 30, 30), 8))
                    g.FillPath(bg, path);
                using (var pen = new Pen(Color.White, 2.4f))
                {
                    // 图钉样式：方框 + 中心点
                    g.DrawRectangle(pen, 9, 9, 14, 14);
                    using (var b = new SolidBrush(Color.White))
                        g.FillEllipse(b, 14, 14, 4, 4);
                }
            }
            var h = bmp.GetHicon();
            var icon = (Icon)Icon.FromHandle(h).Clone();
            DestroyIcon(h);
            bmp.Dispose();
            return icon;
        }

        static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d,  d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);
    }
}
