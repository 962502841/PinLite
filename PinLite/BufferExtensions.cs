using System;
using System.Runtime.InteropServices;

namespace PinLite
{
    // byte[] <-> IBuffer 转换，供 WinRT OCR 使用
    internal static class BufferExtensions
    {
        public static Windows.Storage.Streams.IBuffer AsBuffer(this byte[] bytes)
        {
            var writer = new Windows.Storage.Streams.DataWriter();
            writer.WriteBytes(bytes);
            return writer.DetachBuffer();
        }
    }
}
