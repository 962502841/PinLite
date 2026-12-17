using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using SD = System.Drawing;

namespace PinLite
{
    internal static class ScreenCapture
    {
        /// <summary>抓取整个虚拟桌面（物理像素）。</summary>
        public static (Bitmap bmp, BitmapSource src, SD.Rectangle bounds) CaptureVirtualScreen()
        {
            var b = SystemInformation.VirtualScreen;
            if (b.Width <= 0 || b.Height <= 0) b = new SD.Rectangle(0, 0, 1920, 1080);

            var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(b.Left, b.Top, 0, 0, new SD.Size(b.Width, b.Height), CopyPixelOperation.SourceCopy);
            }
            var src = ToBitmapSource(bmp);
            return (bmp, src, b);
        }

        public static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            var hb = bmp.GetHbitmap();
            try
            {
                var s = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hb, IntPtr.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            finally { DeleteObject(hb); }
        }

        /// <summary>把贴图作为 PNG 文件拖出，拖到桌面、文件夹或支持文件拖放的程序中。</summary>
        public static void BeginDragExport(System.Windows.Window owner, Bitmap bmp)
        {
            if (owner == null || bmp == null) return;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "PinLite", "drag-export");
                Directory.CreateDirectory(dir);
                if (App.Cfg.CleanupTempPng)
                {
                    // 只有用户显式开启才清理；每次Ctrl拖出前检查一次，不运行后台清理任务。
                    foreach (string old in Directory.GetFiles(dir, "*.png"))
                    {
                        try
                        {
                            if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(old)).TotalDays > 1)
                            {
                                File.Delete(old);
                                Log.Write("Expired temp PNG removed: " + old);
                            }
                        }
                        catch { }
                    }
                }

                string path = Path.Combine(dir, "PinLite-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png");
                bmp.Save(path, ImageFormat.Png);
                System.Windows.Input.Mouse.Capture(null);
                var data = new System.Windows.DataObject(System.Windows.DataFormats.FileDrop, new[] { path });
                var effect = System.Windows.DragDrop.DoDragDrop(owner, data, System.Windows.DragDropEffects.Copy);
                Log.Write($"Drag export effect={effect} file={path}");
                if (effect == System.Windows.DragDropEffects.None)
                    Toast.Show("已取消导出；请把 PNG 拖到桌面或文件夹", 1400);
            }
            catch (Exception ex)
            {
                Log.Error("DragExport", ex);
                Toast.Show("导出失败：" + ex.Message);
            }
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
    }
}
