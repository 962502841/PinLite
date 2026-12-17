using System.Windows.Controls;
using System.Windows.Input;
using WF = System.Windows.Forms;

namespace PinLite
{
    /// <summary>按下组合键即录入的热键输入框。</summary>
    public class HotkeyBox : TextBox
    {
        public HotkeyBox()
        {
            IsReadOnly = true;
            Cursor = Cursors.Hand;
            ToolTip = "点击后按下想要的组合键，Backspace 清空";
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.ImeProcessed) key = e.ImeProcessedKey;

            if (key == Key.Back || key == Key.Delete) { Text = ""; return; }

            if (key == Key.LeftCtrl || key == Key.RightCtrl ||
                key == Key.LeftShift || key == Key.RightShift ||
                key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LWin || key == Key.RWin) return;

            var mods = "";
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) mods += "Ctrl+";
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt) mods += "Alt+";
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) mods += "Shift+";
            if ((Keyboard.Modifiers & ModifierKeys.Windows) == ModifierKeys.Windows) mods += "Win+";

            int vk = KeyInterop.VirtualKeyFromKey(key);
            string name = ((WF.Keys)vk).ToString();
            Text = mods + name;
        }
    }
}
