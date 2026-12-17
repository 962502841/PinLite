using System;
using System.Net;
using System.Net.Http;

namespace PinLite
{
    /// <summary>统一的直连 HTTP 客户端：不读取系统代理，避免代理关闭后残留的 127.0.0.1:7890 导致连接被拒。</summary>
    internal static class NetClient
    {
        public static HttpClient Create(TimeSpan timeout, CookieContainer cookies = null)
        {
            var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = TimeSpan.FromSeconds(4),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            };
            if (cookies != null)
            {
                handler.CookieContainer = cookies;
                handler.UseCookies = true;
            }
            return new HttpClient(handler) { Timeout = timeout };
        }
    }
}