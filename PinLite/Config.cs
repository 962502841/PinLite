using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PinLite
{
    public class TranslateOptions
    {
        // bing=免费无需注册（默认）；azure=微软正式 API；baidu=百度开放平台；none=关闭翻译
        public string Provider { get; set; } = "bing";
        // azure 填 KEY 1；baidu 填密钥
        public string Key { get; set; } = "";
        // 仅 azure 需要，例如 eastasia
        public string Region { get; set; } = "";
        // 仅 baidu 需要
        public string AppId { get; set; } = "";
        // 目标语言，为空表示自动翻译为简体中文
        public string Target { get; set; } = "";
        // auto=百度 OCR（已配置时优先）+ OCR.space + 本地 Windows OCR 回退；local=仅本地；ocrspace=仅 OCR.space；baidu=仅百度 OCR
        public string OcrProvider { get; set; } = "auto";
        // OCR.space 密钥，留空使用公共测试 key（可填免费申请的个人 key）
        public string OcrSpaceKey { get; set; } = "";
        // 百度智能云 OCR 的 API Key / Secret Key（可选，填写后自动模式优先使用国内百度 OCR）
        public string OcrBaiduApiKey { get; set; } = "";
        public string OcrBaiduSecretKey { get; set; } = "";
    }

    public class AppConfig
    {
        public string Hotkey { get; set; } = "Alt+W";
        // 独立翻译热键：框选后在原位显示译文
        public string TranslateHotkey { get; set; } = "Alt+E";
        // 框选完成后自动把图像写入系统剪贴板
        public bool CopyToClipboard { get; set; } = true;
        // 使用当前用户 Run 注册表项，无需管理员权限
        public bool RunAtStartup { get; set; } = false;
        // 默认不清理；开启后，每次Ctrl拖出前清理超过24小时的临时PNG
        public bool CleanupTempPng { get; set; } = false;
        // false=原位缩放（默认）；true=保持鼠标下的图像点不动
        public bool ZoomAroundCursor { get; set; } = false;
        // 滚轮可放大的最高倍率（百分比），默认 2000%
        public int MaxZoomPercent { get; set; } = 2000;
        // 滚轮每格增加的缩放百分比：0=使用固定倍率档位（默认）；1-100=自定义步进
        public int WheelZoomStepPercent { get; set; } = 0;
        public double PinOpacity { get; set; } = 1.0;
        // 鼠标手势快捷键（修饰键组合 + 滚轮/中键）
        public string OpacityWheelModifier { get; set; } = "Ctrl";
        public string OpacityResetModifier { get; set; } = "Ctrl";
        public int OpacityStepPercent { get; set; } = 10;
        public string RotationWheelModifier { get; set; } = "Shift";
        public string RotationResetModifier { get; set; } = "Shift";
        public int RotationStepDegrees { get; set; } = 15;
        public string MirrorWheelModifier { get; set; } = "Alt";
        public string MirrorResetModifier { get; set; } = "Alt";
        // 贴图外沿阴影/发光
        public bool ShadowEnabled { get; set; } = true;
        public string ShadowColor { get; set; } = "#2096FF";
        public int ShadowRange { get; set; } = 12;
        // OCR 语言标签，空则用系统首选语言
        public string OcrLanguage { get; set; } = "";
        public TranslateOptions Translate { get; set; } = new TranslateOptions();

        [JsonIgnore]
        public static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PinLite");

        [JsonIgnore]
        public static string FilePath => Path.Combine(Dir, "config.json");

        static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static int NormalizeMaxZoom(int value)
        {
            if (value < 100) return 2000;
            return Math.Max(100, Math.Min(8000, value));
        }

        public static int NormalizeWheelZoomStep(int value)
        {
            if (value <= 0) return 0;
            return Math.Max(1, Math.Min(100, value));
        }

        public static int NormalizeOpacityStep(int value)
        {
            if (value <= 0) return 10;
            return Math.Max(1, Math.Min(50, value));
        }

        public static int NormalizeRotationStep(int value)
        {
            if (value <= 0) return 15;
            return Math.Max(1, Math.Min(90, value));
        }

        public static int NormalizeShadowRange(int value)
        {
            if (value <= 0) return 12;
            return Math.Max(1, Math.Min(40, value));
        }

        public static string NormalizeShadowColor(string value, string fallback = "#2096FF")
        {
            return TryNormalizeShadowColor(value, out string hex) ? hex : fallback;
        }

        public static bool TryNormalizeShadowColor(string value, out string hex)
        {
            hex = fallbackHex;
            string s = (value ?? "").Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3)
                s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            if (s.Length != 6) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            hex = "#" + s.ToUpperInvariant();
            return true;
        }

        const string fallbackHex = "#2096FF";

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Opts);
                    if (c != null) { c.Translate ??= new TranslateOptions(); return c; }
                }
            }
            catch { }
            var def = new AppConfig();
            def.Save();
            return def;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts));
            }
            catch { }
        }
    }
}
