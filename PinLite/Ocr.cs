using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace PinLite
{
    public sealed class OcrLineInfo
    {
        public string Text { get; set; } = "";
        /// <summary>文字行在原始截图中的物理像素区域。</summary>
        public RectangleF Bounds { get; set; }
    }

    public sealed class OcrOutput
    {
        public string Text { get; set; } = "";
        public List<OcrLineInfo> Lines { get; } = new List<OcrLineInfo>();
    }

    public static class Ocr
    {
        static OcrEngine _engine;
        static bool _tried;
        static List<OcrEngine> _engines = new();
        static bool _enginesTried;

        static OcrEngine Engine
        {
            get
            {
                if (_tried) return _engine;
                _tried = true;
                try
                {
                    Language lang = null;
                    var want = App.Cfg.OcrLanguage;
                    if (!string.IsNullOrWhiteSpace(want))
                    {
                        try { lang = new Language(want); } catch { }
                    }
                    if (lang != null && OcrEngine.IsLanguageSupported(lang))
                        _engine = OcrEngine.TryCreateFromLanguage(lang);
                    if (_engine == null)
                        _engine = OcrEngine.TryCreateFromUserProfileLanguages();
                }
                catch { }
                return _engine;
            }
        }

        static List<OcrEngine> Engines
        {
            get
            {
                if (_enginesTried) return _engines;
                _enginesTried = true;
                try
                {
                    foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
                    {
                        try
                        {
                            var e = OcrEngine.TryCreateFromLanguage(lang);
                            if (e != null) _engines.Add(e);
                        }
                        catch { }
                    }
                    _engines = _engines
                        .OrderByDescending(e => e.RecognizerLanguage.LanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (_engines.Count == 0 && Engine != null) _engines.Add(Engine);
                }
                catch { }
                return _engines;
            }
        }

        public static bool Available => Engines.Count > 0;

        public static IReadOnlyList<string> SupportedLanguages
        {
            get { try { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList(); } catch { return new List<string>(); } }
        }

        public static async Task<string> RecognizeAsync(Bitmap bmp)
        {
            var output = await RecognizeDetailedAsync(bmp);
            return output.Text;
        }

        /// <summary>最近一次识别实际使用的来源：cloud / cloud+local / local。</summary>
        public static string LastProvider { get; private set; } = "local";

        /// <summary>OCR 并保留每一行的位置，供原位译文覆盖使用。auto 模式使用云端多语言 OCR 优先 + 本地缺行回填。</summary>
        public static async Task<OcrOutput> RecognizeDetailedAsync(Bitmap bmp)
        {
            if (bmp == null) return new OcrOutput();
            string mode = (App.Cfg?.Translate?.OcrProvider ?? "auto").Trim().ToLowerInvariant();
            if (mode == "local")
            {
                LastProvider = "local";
                return await RecognizeLocalAsync(bmp);
            }

            string spaceKey = App.Cfg?.Translate?.OcrSpaceKey;
            string baiduKey = App.Cfg?.Translate?.OcrBaiduApiKey;
            string baiduSecret = App.Cfg?.Translate?.OcrBaiduSecretKey;
            bool baiduReady = BaiduOcr.IsConfigured(baiduKey, baiduSecret);
            Log.Write($"OCR cloud start mode={mode} baidu={(baiduReady ? "configured" : "off")} img={bmp.Width}x{bmp.Height} engine={OcrSpace.Engine}");

            // Bitmap 不是线程安全的：先同步编码 PNG，再让云端识别和本地 OCR 并行跑。
            byte[] png = OcrSpace.EncodePng(bmp);
            int bw = bmp.Width, bh = bmp.Height;
            var localTask = RecognizeLocalAsync(bmp);

            OcrOutput cloud = null;
            string cloudName = null;
            Func<Bitmap, Task<OcrOutput>> cloudRecognizer = null;

            async Task<bool> TryCloud(string name, Func<Task<OcrOutput>> recognize, Func<Bitmap, Task<OcrOutput>> cropRecognize)
            {
                try
                {
                    var result = await recognize().ConfigureAwait(false);
                    if (result != null && result.Lines.Count > 0)
                    {
                        cloud = result;
                        cloudName = name;
                        cloudRecognizer = cropRecognize;
                        return true;
                    }
                    Log.Write($"OCR {name} empty");
                }
                catch (Exception ex)
                {
                    Log.Write($"OCR {name} failed: {ex.Message}");
                }
                return false;
            }

            if (mode == "baidu")
            {
                if (baiduReady)
                    await TryCloud("Baidu", () => BaiduOcr.RecognizePngAsync(png, bw, bh, baiduKey, baiduSecret),
                        b => BaiduOcr.RecognizeAsync(b, baiduKey, baiduSecret));
                else
                    Log.Write("OCR baidu selected but API Key / Secret Key not configured");
            }
            else if (mode == "ocrspace")
            {
                await TryCloud("OCR.space", () => OcrSpace.RecognizePngAsync(png, bw, bh, spaceKey),
                    b => OcrSpace.RecognizeAsync(b, spaceKey));
            }
            else
            {
                // 自动：已配置百度 OCR 时优先走国内百度，失败或结果为空再退到 OCR.space。
                if (baiduReady)
                    await TryCloud("Baidu", () => BaiduOcr.RecognizePngAsync(png, bw, bh, baiduKey, baiduSecret),
                        b => BaiduOcr.RecognizeAsync(b, baiduKey, baiduSecret));
                if (cloud == null)
                    await TryCloud("OCR.space", () => OcrSpace.RecognizePngAsync(png, bw, bh, spaceKey),
                        b => OcrSpace.RecognizeAsync(b, spaceKey));
            }

            var local = await localTask;
            if (cloud != null && cloud.Lines.Count > 0)
            {
                int filled = 0;
                if (cloudRecognizer != null)
                {
                    try { filled = await FillMissingLinesAsync(bmp, cloud, local, cloudRecognizer); }
                    catch (Exception ex) { Log.Write("OCR cloud fill failed: " + ex.Message); }
                }
                RebuildText(cloud);
                LastProvider = filled > 0 ? cloudName + "+local" : cloudName;
                Log.Write($"OCR hybrid done provider={LastProvider} lines={cloud.Lines.Count} filled={filled} text={cloud.Text}");
                return cloud;
            }

            LastProvider = "local";
            Log.Write("OCR hybrid fallback=local");
            return local;
        }

        static OcrOutput EmptyOutput() => new OcrOutput();

        static bool SameRow(OcrLineInfo a, RectangleF b)
        {
            float yOverlap = Math.Min(a.Bounds.Bottom, b.Bottom) - Math.Max(a.Bounds.Top, b.Top);
            float xOverlap = Math.Min(a.Bounds.Right, b.Right) - Math.Max(a.Bounds.Left, b.Left);
            if (yOverlap <= 0 || xOverlap <= 0) return false;
            float minH = Math.Min(a.Bounds.Height, b.Height);
            float minW = Math.Min(a.Bounds.Width, b.Width);
            return yOverlap >= minH * 0.45f && xOverlap >= minW * 0.25f;
        }

        static async Task<int> FillMissingLinesAsync(Bitmap bmp, OcrOutput cloud, OcrOutput local, Func<Bitmap, Task<OcrOutput>> recognize)
        {
            if (local == null || local.Lines.Count == 0) return 0;
            // 云端整图偶尔漏掉小字号/特殊文字行：用本地 OCR 找到未覆盖的行，裁剪后单独云端识别补回。
            var missing = local.Lines.Where(l =>
                !string.IsNullOrWhiteSpace(l.Text) &&
                Regex.IsMatch(l.Text, @"[\p{L}\p{N}]") &&
                l.Bounds.Width > 4 && l.Bounds.Height > 4 &&
                !cloud.Lines.Any(c => SameRow(l, c.Bounds))).OrderBy(l => l.Bounds.Top).ToList();
            if (missing.Count == 0) return 0;
            int added = 0;
            int maxFill = Math.Min(missing.Count, 8);
            for (int i = 0; i < maxFill; i++)
            {
                var line = missing[i];
                float padX = Math.Max(12f, line.Bounds.Height * 0.6f);
                float padY = Math.Max(8f, line.Bounds.Height * 0.45f);
                int x = Math.Max(0, (int)Math.Floor(line.Bounds.Left - padX));
                int y = Math.Max(0, (int)Math.Floor(line.Bounds.Top - padY));
                int w = Math.Min(bmp.Width - x, (int)Math.Ceiling(line.Bounds.Width + padX * 2));
                int h = Math.Min(bmp.Height - y, (int)Math.Ceiling(line.Bounds.Height + padY * 2));
                if (w < 16 || h < 12) continue;
                using (var crop = new Bitmap(w, h))
                {
                    using (var g = Graphics.FromImage(crop))
                        g.DrawImage(bmp, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
                    var sub = await recognize(crop);
                    if (sub == null) continue;
                    foreach (var sl in sub.Lines)
                    {
                        string text = CleanText(sl.Text);
                        if (string.IsNullOrWhiteSpace(text) || !Regex.IsMatch(text, @"[\p{L}\p{N}]")) continue;
                        var bounds = new RectangleF(sl.Bounds.X + x, sl.Bounds.Y + y, sl.Bounds.Width, sl.Bounds.Height);
                        var probe = new OcrLineInfo { Text = text, Bounds = bounds };
                        if (cloud.Lines.Any(c => SameRow(probe, c.Bounds)))
                        {
                            // 若该行云端已有但文本更差（本地给的区域对应到已有行），不做覆盖，避免打乱整图识别。
                            continue;
                        }
                        cloud.Lines.Add(probe);
                        added++;
                        Log.Write($"OCR cloud fill +{text}");
                    }
                }
            }
            if (added > 0)
                cloud.Lines.Sort((a, b) => a.Bounds.Top.CompareTo(b.Bounds.Top));
            return added;
        }

        static void RebuildText(OcrOutput output)
        {
            if (output.Lines.Count > 0)
                output.Text = string.Join("\r\n", output.Lines.Select(l => l.Text));
        }

        public static async Task<OcrOutput> RecognizeLocalAsync(Bitmap bmp)
        {
            var engines = Engines;
            Log.Write($"OCR engines={engines.Count} [{string.Join(",", engines.Select(e => e.RecognizerLanguage.LanguageTag))}] img={(bmp == null ? "null" : bmp.Width + "x" + bmp.Height)}");
            if (engines.Count == 0 || bmp == null) return new OcrOutput();

            int maxDim = Math.Max(bmp.Width, bmp.Height);
            Bitmap work = bmp;
            bool disposeWork = false;
            if (maxDim > 2600)
            {
                double k = 2600.0 / maxDim;
                work = new Bitmap(bmp, (int)(bmp.Width * k), (int)(bmp.Height * k));
                disposeWork = true;
            }
            // Windows OCR 对单行小字经常返回 0 行，先放大再识别。
            if (work.Height < 150)
            {
                double s = Math.Min(4.0, 200.0 / Math.Max(1, work.Height));
                if (s > 1.2)
                {
                    var big = new Bitmap((int)(work.Width * s), (int)(work.Height * s));
                    using (var g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(work, 0, 0, big.Width, big.Height);
                    }
                    if (disposeWork) work.Dispose();
                    work = big;
                    disposeWork = true;
                }
            }
            else if (maxDim < 1300)
            {
                // 大图里的小字同样需要放大：例如设置页面、聊天窗口中的 12–16px 文本。
                double s = Math.Min(2.0, 2600.0 / maxDim);
                if (s > 1.2)
                {
                    var big = new Bitmap((int)(work.Width * s), (int)(work.Height * s));
                    using (var g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(work, 0, 0, big.Width, big.Height);
                    }
                    if (disposeWork) work.Dispose();
                    work = big;
                    disposeWork = true;
                }
            }

            try
            {
                using (var ms = new MemoryStream())
                {
                    work.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    using (var ras = new InMemoryRandomAccessStream())
                    {
                        await ras.WriteAsync(ms.ToArray().AsBuffer());
                        ras.Seek(0);
                        var dec = await BitmapDecoder.CreateAsync(ras);
                        using (var sb = await dec.GetSoftwareBitmapAsync())
                        {
                            OcrOutput best = null;
                            bool bestChinese = true;
                            double bestScore = double.MinValue;
                            var candidates = new List<Tuple<OcrOutput, bool>>();
                            double scaleX = work.Width / (double)bmp.Width;
                            double scaleY = work.Height / (double)bmp.Height;
                            foreach (var eng in engines)
                            {
                                try
                                {
                                    var result = await eng.RecognizeAsync(sb);
                                    var candidate = BuildOutput(result, scaleX, scaleY);
                                    bool zh = eng.RecognizerLanguage.LanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                                    double score = ScoreText(candidate.Text, zh);
                                    Log.Write($"OCR [{eng.RecognizerLanguage.LanguageTag}] lines={candidate.Lines.Count} score={(string.IsNullOrWhiteSpace(candidate.Text) ? "empty" : score.ToString("F1"))} text={candidate.Text}");
                                    if (score > bestScore) { best = candidate; bestChinese = zh; bestScore = score; }
                                    candidates.Add(Tuple.Create(candidate, zh));
                                }
                                catch (Exception ex) { Log.Write("OCR one engine: " + ex.Message); }
                            }
                            if (best != null) MergeBetterLines(best, bestChinese, candidates);
                            return best ?? new OcrOutput();
                        }
                    }
                }
            }
            finally
            {
                if (disposeWork) work.Dispose();
            }
        }

        static OcrOutput BuildOutput(Windows.Media.Ocr.OcrResult result, double scaleX, double scaleY)
        {
            var output = new OcrOutput { Text = CleanText(result?.Text ?? "") };
            if (result == null) return output;
            foreach (var line in result.Lines)
            {
                string text = CleanText(line.Text ?? string.Join(" ", line.Words.Select(w => w.Text)));
                if (string.IsNullOrWhiteSpace(text) || line.Words.Count == 0) continue;
                float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
                foreach (var word in line.Words)
                {
                    var r = word.BoundingRect;
                    left = Math.Min(left, (float)r.X);
                    top = Math.Min(top, (float)r.Y);
                    right = Math.Max(right, (float)(r.X + r.Width));
                    bottom = Math.Max(bottom, (float)(r.Y + r.Height));
                }
                if (right <= left || bottom <= top) continue;
                output.Lines.Add(new OcrLineInfo
                {
                    Text = text,
                    Bounds = new RectangleF(
                        (float)(left / scaleX), (float)(top / scaleY),
                        (float)((right - left) / scaleX), (float)((bottom - top) / scaleY))
                });
            }
            return output;
        }

        static void MergeBetterLines(OcrOutput primary, bool primaryChinese, List<Tuple<OcrOutput, bool>> candidates)
        {
            foreach (var line in primary.Lines)
            {
                // 含中文的行保留中文引擎结果，避免英文引擎把中文标签整行弄丢。
                if (Regex.IsMatch(line.Text, "[\u4e00-\u9fff]")) continue;
                double currentScore = ScoreText(line.Text, primaryChinese);
                foreach (var candidate in candidates)
                {
                    if (ReferenceEquals(candidate.Item1, primary)) continue;
                    foreach (var other in candidate.Item1.Lines)
                    {
                        float yOverlap = Math.Min(line.Bounds.Bottom, other.Bounds.Bottom) - Math.Max(line.Bounds.Top, other.Bounds.Top);
                        float xOverlap = Math.Min(line.Bounds.Right, other.Bounds.Right) - Math.Max(line.Bounds.Left, other.Bounds.Left);
                        if (yOverlap < Math.Min(line.Bounds.Height, other.Bounds.Height) * 0.35f || xOverlap <= 0) continue;
                        double score = ScoreText(other.Text, candidate.Item2);
                        if (score > currentScore + 1.0)
                        {
                            Log.Write($"OCR line corrected: {line.Text}  =>  {other.Text}");
                            line.Text = other.Text;
                            line.Bounds = RectangleF.Union(line.Bounds, other.Bounds);
                            currentScore = score;
                        }
                    }
                }
            }
            if (primary.Lines.Count > 0)
                primary.Text = string.Join("\r\n", primary.Lines.Select(l => l.Text));
        }

        internal static string CleanText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            text = text.Replace("\u00A0", " ").Trim();
            text = Regex.Replace(text, @"(?<=[\u4e00-\u9fff])[ \t]+(?=[\u4e00-\u9fff])", "");
            text = Regex.Replace(text, @"^[刂丨丿丶](?=\s*[A-Za-z0-9])", "");
            // “面部刂 (Windows Hello)”这类部首伪字符，正常中文极少这样使用。
            text = Regex.Replace(text, @"(?<=[\u4e00-\u9fff])[刂丨丿丶](?=\s*[(（A-Za-z0-9])", "");
            return text.Trim();
        }

        static double ScoreText(string text, bool chineseEngine)
        {
            if (string.IsNullOrWhiteSpace(text)) return double.MinValue;
            int cjk = 0, latinOrDigit = 0, suspicious = 0;
            foreach (char c in text)
            {
                if (c >= '\u4e00' && c <= '\u9fff') cjk++;
                else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) latinOrDigit++;
                if (c == '\uFFFD' || c == '<' || c == '>' || c == '|' || c == '~') suspicious += 2;
            }
            double score = latinOrDigit + cjk * 5.0 - suspicious * 2.0;
            // 孤立小写字母通常是 OCR 把单词拆错，例如“()i n dows”。
            foreach (var raw in Regex.Split(text, @"\s+"))
            {
                string token = raw.Trim('(', ')', '[', ']', '{', '}', ',', '.', ';', ':', '\'', '"');
                if (token.Length == 1 && token[0] >= 'a' && token[0] <= 'z' && token != "a") score -= 2.5;
            }
            if (chineseEngine) score += cjk > 0 ? 8.0 : 0.2;
            return score;
        }
    }
}
