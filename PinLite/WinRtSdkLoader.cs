using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace PinLite
{
    /// <summary>
    /// Windows OCR 的 WinRT 投影程序集（Microsoft.Windows.SDK.NET.dll + WinRT.Runtime.dll）
    /// 未压缩时约 25 MB，是框架依赖单文件版里最大的部分。这里把它们压缩后作为嵌入资源保存，
    /// 第一次用到 Windows.* 类型时再从内存加载，发布出的单文件 exe 只有约 7 MB。
    /// </summary>
    internal static class WinRtSdkLoader
    {
        const string ResourceName = "PinLite.winrt-sdk.bin";
        const string SdkAssembly = "Microsoft.Windows.SDK.NET";
        const string RuntimeAssembly = "WinRT.Runtime";

        static readonly object _gate = new object();
        static readonly Dictionary<string, Assembly> _loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        static bool _registered;

        [ModuleInitializer]
        internal static void Init()
        {
            Register();
        }

        internal static void Register()
        {
            lock (_gate)
            {
                if (_registered) return;
                _registered = true;
            }
            AssemblyLoadContext.Default.Resolving += Resolve;
        }

        static Assembly Resolve(AssemblyLoadContext context, AssemblyName name)
        {
            string simple = name?.Name;
            if (simple != SdkAssembly && simple != RuntimeAssembly) return null;

            lock (_gate)
            {
                if (_loaded.TryGetValue(simple, out var cached)) return cached;
                try
                {
                    using (var resource = typeof(WinRtSdkLoader).Assembly.GetManifestResourceStream(ResourceName))
                    {
                        if (resource == null)
                        {
                            Log.Write("WinRtSdkLoader: embedded resource missing");
                            return null;
                        }
                        using (var archive = new ZipArchive(resource, ZipArchiveMode.Read, leaveOpen: false))
                        {
                            var entry = archive.GetEntry(simple + ".dll");
                            if (entry == null)
                            {
                                Log.Write("WinRtSdkLoader: entry missing " + simple);
                                return null;
                            }
                            using (var entryStream = entry.Open())
                            using (var buffer = new MemoryStream((int)entry.Length))
                            {
                                entryStream.CopyTo(buffer);
                                buffer.Position = 0;
                                var assembly = context.LoadFromStream(buffer);
                                _loaded[simple] = assembly;
                                return assembly;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("WinRtSdkLoader.Resolve " + simple, ex);
                    return null;
                }
            }
        }
    }
}