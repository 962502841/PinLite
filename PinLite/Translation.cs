using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PinLite
{
    public interface ITranslator
    {
        Task<string> TranslateAsync(string text, string targetLang);
    }

    /// <summary>Azure Translator（Microsoft Translator）。需要 key + region。</summary>
    public class AzureTranslator : ITranslator
    {
        static readonly HttpClient Http = NetClient.Create(TimeSpan.FromSeconds(12));
        readonly string _key, _region;
        public AzureTranslator(string key, string region) { _key = key; _region = region; }

        public async Task<string> TranslateAsync(string text, string targetLang)
        {
            string to = string.IsNullOrWhiteSpace(targetLang) ? AutoTarget(text) : targetLang;
            var url = $"https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to={Uri.EscapeDataString(to)}";
            var body = JsonSerializer.Serialize(new[] { new { Text = text } });
            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Add("Ocp-Apim-Subscription-Key", _key);
                if (!string.IsNullOrWhiteSpace(_region)) req.Headers.Add("Ocp-Apim-Subscription-Region", _region);
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                var resp = await Http.SendAsync(req);
                var json = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode) throw new Exception($"翻译接口返回 {(int)resp.StatusCode}");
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
                    return sb.ToString().Trim();
                }
            }
        }

        static string AutoTarget(string text)
        {
            // 含中文则译英，否则译中
            foreach (var ch in text)
            {
                if (ch >= 0x4E00 && ch <= 0x9FFF) return "en";
            }
            return "zh-Hans";
        }
    }

    /// <summary>占位：自定义 provider。在 TranslationService 里注册即可。</summary>
    public class CustomTranslator : ITranslator
    {
        readonly Func<string, string, Task<string>> _fn;
        public CustomTranslator(Func<string, string, Task<string>> fn) { _fn = fn; }
        public Task<string> TranslateAsync(string text, string targetLang) => _fn(text, targetLang);
    }

    public static class TranslationService
    {
        static readonly object BingLock = new object();
        static BingTranslator _bing;

        static BingTranslator SharedBing()
        {
            lock (BingLock)
            {
                if (_bing == null) _bing = new BingTranslator();
                return _bing;
            }
        }

        public static ITranslator Create()
        {
            var t = App.Cfg.Translate ?? new TranslateOptions();
            string provider = (t.Provider ?? "").Trim().ToLowerInvariant();
            bool hasKey = !string.IsNullOrWhiteSpace(t.Key);

            // 没填 key 时一律走免费必应，保证开箱即用；复用同一实例以缓存 token
            if (!hasKey && provider != "none")
                return SharedBing();

            switch (provider)
            {
                case "azure":
                case "microsoft":
                    return hasKey ? new AzureTranslator(t.Key, t.Region) : null;
                case "baidu":
                    return hasKey && !string.IsNullOrWhiteSpace(t.AppId)
                        ? new BaiduTranslator(t.AppId, t.Key) : null;
                case "bing":
                    return SharedBing();
                case "none":
                    return null;
                default:
                    return SharedBing();
            }
        }
    }
}
