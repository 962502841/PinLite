using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace PinLite
{
    /// <summary>OCR.space 云端多语言 OCR（language=auto），支持日/韩/俄/拉丁等主流文字。</summary>
    internal static class OcrSpace
    {
        const string Endpoint = "https://api.ocr.space/parse/image";
        public const int Engine = 2;

        static readonly HttpClient Http = NetClient.Create(TimeSpan.FromSeconds(20));

        static string KeyOf(string key)
        {
            return string.IsNullOrWhiteSpace(key) ? "helloworld" : key.Trim();
        }

        public static byte[] EncodePng(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        public static Task<OcrOutput> RecognizeAsync(Bitmap bmp, string key)
        {
            if (bmp == null) return Task.FromResult(new OcrOutput());
            byte[] png = EncodePng(bmp);
            return RecognizePngAsync(png, bmp.Width, bmp.Height, key);
        }

        public static async Task<OcrOutput> RecognizePngAsync(byte[] png, int width, int height, string key)
        {
            if (png == null || png.Length == 0) return new OcrOutput();
            Exception last = null;
            // 公共测试 key 被限流时直接失败交给本地/其他 OCR，避免连续重试把翻译拖到十几秒；个人 key 才重试。
            bool sharedKey = string.IsNullOrWhiteSpace(key) || string.Equals(key.Trim(), "helloworld", StringComparison.OrdinalIgnoreCase);
            int maxAttempts = sharedKey ? 1 : 3;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                using (var form = new MultipartFormDataContent())
                {
                    var file = new ByteArrayContent(png);
                    file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                    form.Add(file, "file", "image.png");
                    form.Add(new StringContent("auto"), "language");
                    form.Add(new StringContent("true"), "isOverlayRequired");
                    form.Add(new StringContent(Engine.ToString()), "OCREngine");
                    form.Add(new StringContent("true"), "scale");

                    using (var req = new HttpRequestMessage(HttpMethod.Post, Endpoint))
                    {
                        req.Headers.TryAddWithoutValidation("apikey", KeyOf(key));
                        req.Content = form;
                        using (var resp = await Http.SendAsync(req).ConfigureAwait(false))
                        {
                            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (resp.IsSuccessStatusCode)
                            {
                                var output = Parse(body, width, height);
                                Log.Write($"OCR.space lines={output.Lines.Count} text={Trim(output.Text, 400)}");
                                return output;
                            }
                            last = new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {Trim(body, 160)}");
                            if ((int)resp.StatusCode == 429 && attempt < maxAttempts - 1)
                            {
                                int wait = ParseRetryAfter(body, 4);
                                Log.Write($"OCR.space 429, retry after {wait}s");
                                await Task.Delay(TimeSpan.FromSeconds(wait)).ConfigureAwait(false);
                                continue;
                            }
                            break;
                        }
                    }
                }
            }
            throw last ?? new InvalidOperationException("OCR.space failed");
        }

        static int ParseRetryAfter(string body, int fallback)
        {
            try
            {
                using (var doc = JsonDocument.Parse(body))
                {
                    if (doc.RootElement.TryGetProperty("retryAfter", out var r) && r.TryGetInt32(out int sec))
                        return Math.Max(1, Math.Min(8, sec));
                }
            }
            catch { }
            return fallback;
        }

        static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        static OcrOutput Parse(string json, int imgW, int imgH)
        {
            var output = new OcrOutput();
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("IsErroredOnProcessing", out var errEl) && errEl.ValueKind == JsonValueKind.True)
                {
                    string msg = root.TryGetProperty("ErrorMessage", out var em) ? em.ToString() : "OCR error";
                    throw new InvalidOperationException(msg);
                }
                if (!root.TryGetProperty("ParsedResults", out var parsed) || parsed.ValueKind != JsonValueKind.Array)
                    return output;

                var lines = new List<OcrLineInfo>();
                foreach (var item in parsed.EnumerateArray())
                {
                    if (item.TryGetProperty("TextOverlay", out var overlay) && overlay.ValueKind == JsonValueKind.Object &&
                        overlay.TryGetProperty("Lines", out var linesEl) && linesEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var line in linesEl.EnumerateArray())
                        {
                            string text = Ocr.CleanText(line.TryGetProperty("LineText", out var lt) ? (lt.GetString() ?? "") : "");
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
                            bool hasWords = line.TryGetProperty("Words", out var words) && words.ValueKind == JsonValueKind.Array;
                            if (hasWords)
                            {
                                foreach (var w in words.EnumerateArray())
                                {
                                    float wx = GetFloat(w, "Left", 0);
                                    float wy = GetFloat(w, "Top", 0);
                                    float ww = GetFloat(w, "Width", 0);
                                    float wh = GetFloat(w, "Height", 0);
                                    if (ww <= 0 || wh <= 0) continue;
                                    left = Math.Min(left, wx);
                                    top = Math.Min(top, wy);
                                    right = Math.Max(right, wx + ww);
                                    bottom = Math.Max(bottom, wy + wh);
                                }
                            }
                            if (right <= left || bottom <= top)
                            {
                                float minTop = GetFloat(line, "MinTop", 0);
                                float maxH = GetFloat(line, "MaxHeight", Math.Max(12, imgH / Math.Max(1, linesEl.GetArrayLength())));
                                left = 0;
                                top = minTop > 0 ? minTop : Math.Max(0, maxH * 0.1f);
                                right = imgW;
                                bottom = Math.Min(imgH, top + maxH);
                            }
                            lines.Add(new OcrLineInfo
                            {
                                Text = text,
                                Bounds = new RectangleF(left, top, right - left, bottom - top)
                            });
                        }
                    }
                    else
                    {
                        // 没有坐标信息时按行返回，后续按全文行均匀分布。
                        string parsedText = item.TryGetProperty("ParsedText", out var pt) ? (pt.GetString() ?? "") : "";
                        var rawLines = parsedText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = 0; i < rawLines.Length; i++)
                        {
                            string text = Ocr.CleanText(rawLines[i]);
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            float h = imgH / (float)Math.Max(1, rawLines.Length);
                            lines.Add(new OcrLineInfo
                            {
                                Text = text,
                                Bounds = new RectangleF(0, i * h, imgW, h)
                            });
                        }
                    }
                }
                lines.Sort((a, b) => a.Bounds.Top.CompareTo(b.Bounds.Top));
                output.Lines.AddRange(lines);
                output.Text = string.Join("\r\n", lines.Select(l => l.Text));
            }
            return output;
        }

        static float GetFloat(JsonElement el, string name, float fallback)
        {
            if (!el.TryGetProperty(name, out var v)) return fallback;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out float f)) return f;
            if (v.ValueKind == JsonValueKind.String && float.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float parsed)) return parsed;
            return fallback;
        }
    }
}