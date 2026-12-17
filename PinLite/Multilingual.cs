using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PinLite
{
    /// <summary>多语言文本判定与行内翻译：支持中日韩、拉丁语系、西里尔字母等主流语言。</summary>
    internal static class Multilingual
    {
        enum CharKind
        {
            Neutral, Han, Kana, Hangul, Latin, Cyrillic, Greek,
            Arabic, Hebrew, Thai, Devanagari, OtherLetter
        }

        static readonly HashSet<string> KeepLatinWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Microsoft", "Office", "GitHub", "ClipboardX", "PixPin", "PIN", "PinLite"
        };

        static readonly HashSet<string> LatinTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "en", "fr", "de", "es", "pt", "it", "nl", "sv", "da", "no", "nb", "fi", "pl", "cs", "sk",
            "hu", "ro", "tr", "vi", "id", "ms", "hr", "sl", "et", "lv", "lt", "sq", "ca", "ga", "mt"
        };

        public static string ResolveTarget(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return "zh-Hans";
            string lower = s.ToLowerInvariant().Replace('_', '-');
            switch (lower)
            {
                case "zh": case "zh-cn": case "zh-hans": case "zh-hans-cn": case "chs":
                case "chinese": case "中文": case "简体中文": case "汉语": case "简体":
                    return "zh-Hans";
                case "zh-tw": case "zh-hk": case "zh-hant": case "zh-hant-tw": case "cht":
                case "繁体中文": case "繁體中文":
                    return "zh-Hant";
                case "en": case "en-us": case "en-gb": case "english": case "英语": case "英文":
                    return "en";
                case "ja": case "jp": case "ja-jp": case "japanese": case "日语": case "日文": case "日本語":
                    return "ja";
                case "ko": case "kr": case "ko-kr": case "korean": case "韩语": case "韩文": case "한국어":
                    return "ko";
                case "fr": case "fra": case "french": case "法语": case "法文": return "fr";
                case "de": case "german": case "德语": case "德文": return "de";
                case "es": case "spa": case "spanish": case "西班牙语": return "es";
                case "ru": case "rus": case "russian": case "俄语": case "俄文": return "ru";
                case "pt": case "portuguese": case "葡萄牙语": return "pt";
                case "it": case "italian": case "意大利语": return "it";
                case "ar": case "arabic": case "阿拉伯语": return "ar";
                case "th": case "thai": case "泰语": return "th";
                case "vi": case "vietnamese": case "越南语": return "vi";
                case "id": case "indonesian": case "印尼语": return "id";
                case "tr": case "turkish": case "土耳其语": return "tr";
                default: return s;
            }
        }

        public static bool IsChinese(string target)
        {
            return target != null && target.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }

        static CharKind KindOf(char c)
        {
            if (c >= '\u4E00' && c <= '\u9FFF' || c >= '\u3400' && c <= '\u4DBF' || c >= '\uF900' && c <= '\uFAFF')
                return CharKind.Han;
            if (c >= '\u3040' && c <= '\u30FF' || c >= '\u31F0' && c <= '\u31FF' || c >= '\uFF66' && c <= '\uFF9D')
                return CharKind.Kana;
            if (c >= '\uAC00' && c <= '\uD7AF' || c >= '\u1100' && c <= '\u11FF' || c >= '\u3130' && c <= '\u318F')
                return CharKind.Hangul;
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                (c >= '\u00C0' && c <= '\u024F') || (c >= '\u1E00' && c <= '\u1EFF'))
                return CharKind.Latin;
            if (c >= '\u0400' && c <= '\u04FF') return CharKind.Cyrillic;
            if (c >= '\u0370' && c <= '\u03FF') return CharKind.Greek;
            if (c >= '\u0600' && c <= '\u06FF') return CharKind.Arabic;
            if (c >= '\u0590' && c <= '\u05FF') return CharKind.Hebrew;
            if (c >= '\u0E00' && c <= '\u0E7F') return CharKind.Thai;
            if (c >= '\u0900' && c <= '\u097F') return CharKind.Devanagari;
            if (char.IsLetter(c)) return CharKind.OtherLetter;
            return CharKind.Neutral;
        }

        static bool IsLetterKind(CharKind kind)
        {
            return kind != CharKind.Neutral;
        }

        static bool IsLatinTarget(string target)
        {
            return LatinTargets.Contains(target ?? "");
        }

        public static bool NeedsTranslation(string text, string target)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            target = ResolveTarget(target);
            bool anyLetter = false;
            bool hasKana = false, hasHangul = false, hasLatin = false;
            bool hasNonLatin = false, hasNonHan = false, hasCyrillic = false, hasGreek = false;
            bool hasArabic = false, hasHebrew = false, hasThai = false, hasDevanagari = false;
            foreach (char c in text)
            {
                var k = KindOf(c);
                if (!IsLetterKind(k)) continue;
                anyLetter = true;
                switch (k)
                {
                    case CharKind.Han: hasNonLatin = true; break;
                    case CharKind.Kana: hasKana = true; hasNonLatin = true; hasNonHan = true; break;
                    case CharKind.Hangul: hasHangul = true; hasNonLatin = true; hasNonHan = true; break;
                    case CharKind.Latin: hasLatin = true; hasNonHan = true; break;
                    default:
                        hasNonLatin = true; hasNonHan = true;
                        if (k == CharKind.Cyrillic) hasCyrillic = true;
                        else if (k == CharKind.Greek) hasGreek = true;
                        else if (k == CharKind.Arabic) hasArabic = true;
                        else if (k == CharKind.Hebrew) hasHebrew = true;
                        else if (k == CharKind.Thai) hasThai = true;
                        else if (k == CharKind.Devanagari) hasDevanagari = true;
                        break;
                }
            }
            if (!anyLetter) return false;
            if (IsChinese(target)) return hasNonHan;

            switch (target.ToLowerInvariant())
            {
                case "ja": return !hasKana;
                case "ko": return !hasHangul;
                case "ru": case "uk": case "bg": case "be": return !hasCyrillic;
                case "el": return !hasGreek;
                case "ar": return !hasArabic;
                case "he": return !hasHebrew;
                case "th": return !hasThai;
                case "hi": return !hasDevanagari;
            }
            if (IsLatinTarget(target)) return hasNonLatin;
            return !(hasLatin && !hasNonLatin);
        }

        static string WrapOriginalSpace(string original, string translated)
        {
            if (string.IsNullOrWhiteSpace(translated)) return original;
            int lead = 0;
            while (lead < original.Length && char.IsWhiteSpace(original[lead])) lead++;
            int trail = original.Length;
            while (trail > lead && char.IsWhiteSpace(original[trail - 1])) trail--;
            return original.Substring(0, lead) + translated.Trim() + original.Substring(trail);
        }

        public static async Task<string> TranslateLineAsync(ITranslator tr, string text, string target)
        {
            if (tr == null || string.IsNullOrWhiteSpace(text)) return text;
            target = ResolveTarget(target);
            string trimmed = text.Trim();
            if (trimmed.Length == 0 || !NeedsTranslation(trimmed, target)) return text;

            if (IsChinese(target))
            {
                bool hasKana = false, hasHangul = false;
                bool hasHan = false, hasForeign = false;
                foreach (char c in trimmed)
                {
                    var k = KindOf(c);
                    if (k == CharKind.Kana) { hasKana = true; hasForeign = true; }
                    else if (k == CharKind.Hangul) { hasHangul = true; hasForeign = true; }
                    else if (k == CharKind.Han) hasHan = true;
                    else if (IsLetterKind(k)) hasForeign = true;
                }
                if (hasKana || hasHangul)
                {
                    // 日文（汉字+假名）或韩文整行翻译，避免把句子拆散。
                    string translated = (await tr.TranslateAsync(trimmed, target)).Trim();
                    return WrapOriginalSpace(text, await CleanLeftoverLatinAsync(tr, translated));
                }
                if (hasHan && hasForeign)
                    return await TranslateMixedHanLineAsync(tr, text, target);
                string result = (await tr.TranslateAsync(trimmed, target)).Trim();
                return WrapOriginalSpace(text, await CleanLeftoverLatinAsync(tr, result));
            }

            string res = (await tr.TranslateAsync(trimmed, target)).Trim();
            return WrapOriginalSpace(text, res);
        }

        static int CountLetters(string s)
        {
            int n = 0;
            foreach (char c in s) if (char.IsLetter(c)) n++;
            return n;
        }

        static bool IsOnlyKeepLatin(string s)
        {
            var matches = Regex.Matches(s, @"[A-Za-z][A-Za-z0-9]*");
            if (matches.Count == 0) return false;
            foreach (Match m in matches)
            {
                if (KeepLatinWords.Contains(m.Value)) continue;
                // 一两个字母的缩写/变量名不单独拿去翻译。
                if (m.Value.Length <= 2) continue;
                return false;
            }
            return true;
        }

        static async Task<string> TranslateMixedHanLineAsync(ITranslator tr, string text, string target)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                var k = KindOf(c);
                if (k == CharKind.Han)
                {
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (IsLetterKind(k))
                {
                    int start = i;
                    int lastLetter = i;
                    int j = i;
                    while (j < text.Length)
                    {
                        var kj = KindOf(text[j]);
                        if (kj == CharKind.Han) break;
                        if (IsLetterKind(kj)) lastLetter = j;
                        j++;
                    }
                    string segment = text.Substring(start, lastLetter - start + 1);
                    string trailing = text.Substring(lastLetter + 1, j - lastLetter - 1);
                    string translated = segment;
                    if (CountLetters(segment) >= 2 && !IsOnlyKeepLatin(segment))
                    {
                        try
                        {
                            string t = (await tr.TranslateAsync(segment, target)).Trim();
                            if (!string.IsNullOrWhiteSpace(t))
                                translated = await CleanLeftoverLatinAsync(tr, t);
                        }
                        catch { translated = segment; }
                    }
                    sb.Append(translated);
                    sb.Append(trailing);
                    i = j;
                    continue;
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        static async Task<string> CleanLeftoverLatinAsync(ITranslator tr, string text)
        {
            if (string.IsNullOrEmpty(text) || !Regex.IsMatch(text, "[A-Za-z]")) return text;
            // 邮箱、网址不逐词翻译。
            if (text.Contains("@") || text.Contains("http", StringComparison.OrdinalIgnoreCase)) return text;
            var matches = Regex.Matches(text, @"[A-Za-z][A-Za-z0-9]*(?:[ \t]+[A-Za-z][A-Za-z0-9]*)*");
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                var match = matches[i];
                if (match.Length > 80) continue;
                string replacement = await TranslateLatinPhraseAsync(tr, match.Value);
                if (!string.IsNullOrWhiteSpace(replacement) && replacement != match.Value)
                    text = text.Substring(0, match.Index) + replacement + text.Substring(match.Index + match.Length);
            }
            return text;
        }

        static async Task<string> TranslateLatinPhraseAsync(ITranslator tr, string phrase)
        {
            if (KeepLatinWords.Contains(phrase)) return phrase;
            if (phrase.Length <= 3 && phrase == phrase.ToUpperInvariant()) return phrase;
            if (phrase.Length <= 2) return phrase;
            string direct = await TryTranslateLatinAsync(tr, phrase);
            if (!string.IsNullOrWhiteSpace(direct) && !string.Equals(direct, phrase, StringComparison.Ordinal)) return direct;
            if (!phrase.Contains(" ")) return phrase;

            // 品牌词组整体被保留时，只继续译普通单词，例如 Windows Hello -> Windows 你好。
            var words = phrase.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 6) return phrase;
            for (int i = 0; i < words.Length; i++)
            {
                if (KeepLatinWords.Contains(words[i])) continue;
                if (words[i].Length <= 3 && words[i] == words[i].ToUpperInvariant()) continue;
                words[i] = await TryTranslateLatinAsync(tr, words[i]);
            }
            return string.Join(" ", words);
        }

        static async Task<string> TryTranslateLatinAsync(ITranslator tr, string text)
        {
            try { return (await tr.TranslateAsync(text, "zh-Hans")).Trim(); }
            catch { return text; }
        }
    }
}