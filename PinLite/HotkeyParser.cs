using System;
using System.Windows.Forms;
using WPFInput = System.Windows.Input;

namespace PinLite
{
    /// <summary>滚轮/中键手势使用的修饰键组合（Ctrl / Shift / Alt 及其组合）。</summary>
    public static class MouseModifier
    {
        public static readonly string[] Choices =
        {
            "Ctrl", "Shift", "Alt", "Ctrl+Shift", "Ctrl+Alt", "Shift+Alt", "Ctrl+Shift+Alt"
        };

        const WPFInput.ModifierKeys Mask =
            WPFInput.ModifierKeys.Control | WPFInput.ModifierKeys.Shift | WPFInput.ModifierKeys.Alt;

        public static WPFInput.ModifierKeys Parse(string text)
        {
            WPFInput.ModifierKeys mods = WPFInput.ModifierKeys.None;
            if (string.IsNullOrWhiteSpace(text)) return mods;
            foreach (var raw in text.Split('+'))
            {
                switch (raw.Trim().ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= WPFInput.ModifierKeys.Control; break;
                    case "shift": mods |= WPFInput.ModifierKeys.Shift; break;
                    case "alt": mods |= WPFInput.ModifierKeys.Alt; break;
                }
            }
            return mods;
        }

        public static string Normalize(string text, string fallback)
        {
            var mods = Parse(text);
            if (mods == WPFInput.ModifierKeys.None) return fallback;
            string s = "";
            if ((mods & WPFInput.ModifierKeys.Control) != 0) s += "Ctrl+";
            if ((mods & WPFInput.ModifierKeys.Shift) != 0) s += "Shift+";
            if ((mods & WPFInput.ModifierKeys.Alt) != 0) s += "Alt+";
            return s.TrimEnd('+');
        }

        public static bool Matches(string spec, WPFInput.ModifierKeys current)
        {
            return (current & Mask) == Parse(spec);
        }
    }

    public static class HotkeyParser
    {
        public static bool TryParse(string text, out uint modifiers, out uint vk)
        {
            modifiers = 0;
            vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            foreach (var raw in text.Split('+'))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                switch (p.ToLowerInvariant())
                {
                    case "ctrl": case "control": modifiers |= Native.MOD_CONTROL; continue;
                    case "alt": modifiers |= Native.MOD_ALT; continue;
                    case "shift": modifiers |= Native.MOD_SHIFT; continue;
                    case "win": case "windows": modifiers |= Native.MOD_WIN; continue;
                }
                Keys k;
                if (p.Length == 1 && char.IsLetterOrDigit(p[0]))
                    k = (Keys)char.ToUpperInvariant(p[0]);
                else
                {
                    try { k = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch { return false; }
                }
                vk = (uint)k;
            }
            return vk != 0;
        }
    }
}
