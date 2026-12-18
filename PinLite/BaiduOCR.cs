using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PinLite
{
    /// <summary>百度智能云通用文字识别（国内节点，language_type=auto_detect 支持中英日韩俄等主流文字）。</summary>
    internal static class BaiduOcr
    {
        const string TokenUrl = "https://aip.baidubce.com/oauth/2.0/token";
        const string OcrUrl = "https://aip.baidubce.com/rest/2.0/ocr/v1/general_basic";

        static readonly HttpClient Http = NetClient.Create(TimeSpan.FromSeconds(15));
        static readonly SemaphoreSlim TokenLock = new SemaphoreSlim(1, 1);
        static string _tokenCache;
        static DateTime _tokenExpiry = DateTime.MinValue;
        static string _tokenCredentials;

        public static bool IsConfigured(string apiKey, string secretKey)
        {
            return !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(secretKey);
        }

        public static Task<OcrOutput> RecognizeAsync(Bitmap bmp, string apiKey, string secretKey)
        {
            if (bmp == null) return Task.FromResult(new OcrOutput());
            byte[] png = OcrSpace.EncodePng(bmp);
            return RecognizePngAsync(png, bmp.Width, bmp.Height, apiKey, secretKey);
        }

        public static async Task<OcrOutput> RecognizePngAsync(byte[] png, int width, int height, string apiKey, string secretKey)
        {
            if (png == null || png.Length == 0) return new OcrOutput();
            if (!IsConfigured(apiKey, secretKey)) throw new InvalidOperationException("未配置百度 OCR API Key / Secret Key");

            string token = await GetTokenAsync(apiKey, secretKey).ConfigureAwait(false);
            using (var form = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("image", Convert.ToBase64String(png)),
                new KeyValuePair<string, string>("language_type", "auto_detect"),
                new KeyValuePair<string, string>("detect_direction", "true")
            }))
            using (var req = new HttpRequestMessage(HttpMethod.Post, OcrUrl + "?access_token=" + Uri.EscapeDataString(token)))
            {
                req.Content = form;
                using (var resp = await Http.SendAsync(req).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                        throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {Trim(body, 160)}");
                    var output = Parse(body);
                    Log.Write($"BaiduOCR lines={output.Lines.Count} text={Trim(output.Text, 400)}");
                    return output;
                }
            }
        }

        static async Task<string> GetTokenAsync(string apiKey, string secretKey)
        {
            string credentials = (apiKey ?? "").Trim() + "\n" + (secretKey ?? "").Trim();
            if (_tokenCache != null && _tokenCredentials == credentials && DateTime.UtcNow < _tokenExpiry)
                return _tokenCache;

            await TokenLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_tokenCache != null && _tokenCredentials == credentials && DateTime.UtcNow < _tokenExpiry)
                    return _tokenCache;

                string url = TokenUrl
                    + "?grant_type=client_credentials"
                    + "&client_id=" + Uri.EscapeDataString((apiKey ?? "").Trim())
                    + "&client_secret=" + Uri.EscapeDataString((secretKey ?? "").Trim());
                using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    req.Content = new StringContent("", Encoding.UTF8, "application/json");
                    using (var resp = await Http.SendAsync(req).ConfigureAwait(false))
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                            throw new InvalidOperationException($"百度 OCR 获取 token 失败 HTTP {(int)resp.StatusCode}: {Trim(body, 160)}");
                        using (var doc = JsonDocument.Parse(body))
                        {
                            var root = doc.RootElement;
                            if (!root.TryGetProperty("access_token", out var tokenEl) || tokenEl.ValueKind != JsonValueKind.String)
                            {
                                string err = root.TryGetProperty("error_description", out var desc) ? desc.GetString() : Trim(body, 160);
                                throw new InvalidOperationException("百度 OCR 获取 token 失败：" + (err ?? "unknown"));
                            }
                            int expiresIn = root.TryGetProperty("expires_in", out var expEl) && expEl.TryGetInt32(out int sec) && sec > 0
                                ? sec : 2592000;
                            _tokenCache = tokenEl.GetString();
                            _tokenCredentials = credentials;
                            // 提前 5 分钟过期，避免临界时刻用到失效 token。
                            _tokenExpiry = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 300));
                            return _tokenCache;
                        }
                    }
                }
            }
            finally
            {
                TokenLock.Release();
            }
        }

        static OcrOutput Parse(string json)
        {
            var output = new OcrOutput();
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("error_code", out var errEl) && errEl.TryGetInt32(out int code) && code != 0)
                {
                    string msg = root.TryGetProperty("error_msg", out var msgEl) ? (msgEl.GetString() ?? "") : "OCR error";
                    throw new InvalidOperationException($"百度 OCR 错误 {code}: {msg}");
                }
                if (!root.TryGetProperty("words_result", out var words) || words.ValueKind != JsonValueKind.Array)
                    return output;

                var lines = new List<OcrLineInfo>();
                foreach (var item in words.EnumerateArray())
                {
                    string text = Ocr.CleanText(item.TryGetProperty("words", out var wEl) ? (wEl.GetString() ?? "") : "");
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    RectangleF rect = new RectangleF(0, 0, 0, 0);
                    if (item.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Object)
                    {
                        float left = GetFloat(loc, "left");
                        float top = GetFloat(loc, "top");
                        float w = GetFloat(loc, "width");
                        float h = GetFloat(loc, "height");
                        rect = new RectangleF(left, top, w, h);
                    }
                    lines.Add(new OcrLineInfo { Text = text, Bounds = rect });
                }
                output.Lines.AddRange(lines);
                output.Text = string.Join("\r\n", lines.Select(l => l.Text));
            }
            return output;
        }

        static float GetFloat(JsonElement el, string name)
        {
            if (!el.TryGetProperty(name, out var v)) return 0;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out float f)) return f;
            if (v.ValueKind == JsonValueKind.String && float.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                return parsed;
            return 0;
        }

        static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }
    }
}