using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PinLite
{
    /// <summary>
    /// 百度翻译开放平台。需在 fanyi-api.baidu.com 注册 appid + 密钥。
    /// 免费标准版 QPS=1。目标语言代码：zh / en / jp / kor ...
    /// </summary>
    public class BaiduTranslator : ITranslator
    {
        static readonly HttpClient Http = NetClient.Create(TimeSpan.FromSeconds(12));
        readonly string _appid, _secret;
        public BaiduTranslator(string appid, string secret) { _appid = appid; _secret = secret; }

        public async Task<string> TranslateAsync(string text, string targetLang)
        {
            string to = string.IsNullOrWhiteSpace(targetLang) ? AutoTarget(text) : targetLang;
            to = BaiduCode(to);

            string salt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            string sign = Md5(_appid + text + salt + _secret);

            var form = new Dictionary<string, string>
            {
                ["q"] = text,
                ["from"] = "auto",
                ["to"] = to,
                ["appid"] = _appid,
                ["salt"] = salt,
                ["sign"] = sign
            };
            var resp = await Http.PostAsync("https://fanyi-api.baidu.com/api/trans/vip/translate",
                new FormUrlEncodedContent(form));
            var json = await resp.Content.ReadAsStringAsync();
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("error_code", out var ec))
                    throw new Exception($"百度翻译错误 {ec.GetString()}：{root.GetProperty("error_msg").GetString()}");
                var sb = new StringBuilder();
                foreach (var item in root.GetProperty("trans_result").EnumerateArray())
                    sb.AppendLine(item.GetProperty("dst").GetString());
                return sb.ToString().Trim();
            }
        }

        static string BaiduCode(string target)
        {
            switch ((target ?? "").Trim().ToLowerInvariant())
            {
                case "zh-hans": case "zh-cn": case "zh": return "zh";
                case "zh-hant": case "zh-tw": case "zh-hk": return "cht";
                case "ja": case "jp": return "jp";
                case "ko": case "kor": return "kor";
                case "fr": return "fra";
                case "de": return "de";
                case "es": return "spa";
                case "ru": return "ru";
                case "pt": return "pt";
                case "it": return "it";
                case "ar": return "ara";
                case "th": return "th";
                case "vi": return "vie";
                case "id": return "id";
                case "tr": return "tr";
                case "nl": return "nl";
                case "pl": return "pl";
                case "sv": return "swe";
                case "da": return "dan";
                case "fi": return "fin";
                case "no": case "nb": return "nor";
                case "cs": return "cs";
                case "ro": return "rom";
                case "hu": return "hu";
                case "el": return "el";
                case "he": return "heb";
                case "hi": return "hi";
                case "uk": return "uk";
                case "bg": return "bul";
                default: return target;
            }
        }

        static string AutoTarget(string text)
        {
            foreach (var ch in text)
            {
                if (ch >= 0x4E00 && ch <= 0x9FFF) return "en";
            }
            return "zh";
        }

        static string Md5(string input)
        {
            using (var md5 = MD5.Create())
            {
                var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(32);
                foreach (var b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
