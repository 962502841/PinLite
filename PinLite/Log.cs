using System;
using System.IO;

namespace PinLite
{
    internal static class Log
    {
        static readonly object _lock = new object();
        public static string Path => System.IO.Path.Combine(AppConfig.Dir, "debug.log");

        public static void Write(string msg)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(AppConfig.Dir);
                    File.AppendAllText(Path, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\r\n");
                }
            }
            catch { }
        }

        public static void Error(string where, Exception ex)
        {
            Write($"ERROR {where}: {ex.GetType().Name}: {ex.Message}\r\n{ex.StackTrace}");
        }
    }
}
