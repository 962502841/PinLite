using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PinLite
{
    /// <summary>
    /// 必应翻译网页接口，无需注册、无需 key，国内可直连。
    /// 与 Azure 同一翻译引擎。token 有效期约 1 小时，自动缓存与刷新。
    /// </summary>
    public class BingTranslator : ITranslator
    {
        const string Page = "https://cn.bing.com/translator";
        static readonly CookieContainer Cookies = new CookieContainer();
        static readonly HttpClient Http = NetClient.Create(TimeSpan.FromSeconds(12), Cookies);
        static readonly SemaphoreSlim TokenLock = new SemaphoreSlim(1, 1);

        string _ig, _iid, _key, _token;
        DateTime _fetchedAt = DateTime.MinValue;

        bool HasValidToken => !string.IsNullOrEmpty(_token) && (DateTime.UtcNow - _fetchedAt).TotalMinutes < 55;

        async Task EnsureToken(bool force = false)
        {
            if (!force && HasValidToken) return;
            await TokenLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!force && HasValidToken) return;
                var html = await Http.GetStringAsync(Page).ConfigureAwait(false);
                _ig = Regex.Match(html, "IG:\"([A-F0-9]+)\"").Groups[1].Value;
                var m = Regex.Match(html, "params_AbusePreventionHelper\\s*=\\s*\\[(\\d+),\"([^\"]+)\",(\\d+)\\]");
                _key = m.Groups[1].Value;
                _token = m.Groups[2].Value;
                _iid = Regex.Match(html, "data-iid=\"([^\"]+)\"").Groups[1].Value;
                if (string.IsNullOrEmpty(_ig) || string.IsNullOrEmpty(_token) || string.IsNullOrEmpty(_iid))
                    throw new Exception("必应页面参数解析失败");
                _fetchedAt = DateTime.UtcNow;
            }
            finally { TokenLock.Release(); }
        }

        /// <summary>在 OCR 进行时提前预热 token，省去翻译阶段的首次页面请求等待。</summary>
        public async Task WarmupAsync()
        {
            try { await EnsureToken().ConfigureAwait(false); }
            catch (Exception ex) { Log.Write("Bing warmup failed: " + ex.Message); }
        }

        public async Task<string> TranslateAsync(string text, string targetLang)
        {
            string to = string.IsNullOrWhiteSpace(targetLang) ? AutoTarget(text) : targetLang;
            if (string.IsNullOrWhiteSpace(to)) to = "zh-Hans";

            Exception lastError = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    await EnsureToken(force: attempt > 0).ConfigureAwait(false);
                    var url = $"https://cn.bing.com/ttranslatev3?isVertical=1&IG={_ig}&IID={_iid}.1";
                    var form = new Dictionary<string, string>
                    {
                        ["fromLang"] = "auto-detect",
                        ["to"] = to,
                        ["text"] = text,
                        ["token"] = _token,
                        ["key"] = _key
                    };
                    using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                    {
                        req.Headers.Referrer = new Uri(Page);
                        req.Content = new FormUrlEncodedContent(form);
                        var resp = await Http.SendAsync(req).ConfigureAwait(false);
                        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (resp.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(json))
                        {
                            using (var doc = JsonDocument.Parse(json))
                            {
                                var sb = new StringBuilder();
                                foreach (var item in doc.RootElement.EnumerateArray())
                                {
                                    if (!item.TryGetProperty("translations", out var trs)) continue;
                                    foreach (var t in trs.EnumerateArray())
                                    {
                                        if (t.TryGetProperty("text", out var tx)) sb.AppendLine(tx.GetString());
                                    }
                                }
                                var result = sb.ToString().Trim();
                                if (result.Length > 0) return result;
                            }
                        }
                        // 空响应或失败则刷新 token 重试一次
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
                {
                    lastError = ex;
                    if (attempt == 0)
                    {
                        try { await EnsureToken(force: true).ConfigureAwait(false); } catch { }
                    }
                }
            }
            if (lastError != null)
                throw new Exception("翻译服务连接失败，请检查网络后重试");
            throw new Exception("必应翻译无响应，请检查网络");
        }

        internal static string AutoTarget(string text)
        {
            foreach (var ch in text)
            {
                if (ch >= 0x4E00 && ch <= 0x9FFF) return "en";
            }
            return "zh-Hans";
        }
    }
}