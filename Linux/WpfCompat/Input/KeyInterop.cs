using System.Collections.Generic;
using Forms = System.Windows.Forms;

namespace System.Windows.Input {
    /// <summary>Converts between WPF keys and Windows virtual-key codes (what AC’s controls.ini stores).</summary>
    public static class KeyInterop {
        private static readonly Dictionary<Key, int> ToVirtual = new Dictionary<Key, int>();
        private static readonly Dictionary<int, Key> FromVirtual = new Dictionary<int, Key>();

        static KeyInterop() {
            // Most names are the same in both enums; these differ.
            var renamed = new Dictionary<Key, Forms.Keys> {
                [Key.Return] = Forms.Keys.Return,
                [Key.Capital] = Forms.Keys.Capital,
                [Key.Prior] = Forms.Keys.Prior,
                [Key.Next] = Forms.Keys.Next,
                [Key.LeftShift] = Forms.Keys.LShiftKey,
                [Key.RightShift] = Forms.Keys.RShiftKey,
                [Key.LeftCtrl] = Forms.Keys.LControlKey,
                [Key.RightCtrl] = Forms.Keys.RControlKey,
                [Key.LeftAlt] = Forms.Keys.LMenu,
                [Key.RightAlt] = Forms.Keys.RMenu,
                [Key.LWin] = Forms.Keys.LWin,
                [Key.RWin] = Forms.Keys.RWin,
                [Key.Back] = Forms.Keys.Back,
                [Key.Oem1] = Forms.Keys.Oem1,
                [Key.OemPlus] = Forms.Keys.Oemplus,
                [Key.OemComma] = Forms.Keys.Oemcomma,
                [Key.OemMinus] = Forms.Keys.OemMinus,
                [Key.OemPeriod] = Forms.Keys.OemPeriod,
                [Key.Oem2] = Forms.Keys.Oem2,
                [Key.Oem3] = Forms.Keys.Oem3,
                [Key.Oem4] = Forms.Keys.Oem4,
                [Key.Oem5] = Forms.Keys.Oem5,
                [Key.Oem6] = Forms.Keys.Oem6,
                [Key.Oem7] = Forms.Keys.Oem7,
                [Key.Oem102] = Forms.Keys.Oem102,
            };

            foreach (Key key in Enum.GetValues(typeof(Key))) {
                if (ToVirtual.ContainsKey(key)) continue;
                int vk;
                if (renamed.TryGetValue(key, out var formsKey)) {
                    vk = (int)formsKey;
                } else if (Enum.TryParse(key.ToString(), out Forms.Keys parsed)) {
                    vk = (int)parsed;
                } else {
                    continue;
                }
                vk &= 0xFFFF;
                if (vk == 0) continue;
                ToVirtual[key] = vk;
                if (!FromVirtual.ContainsKey(vk)) FromVirtual[vk] = key;
            }
        }

        public static int VirtualKeyFromKey(Key key) => ToVirtual.TryGetValue(key, out var vk) ? vk : 0;

        public static Key KeyFromVirtualKey(int virtualKey) => FromVirtual.TryGetValue(virtualKey, out var key) ? key : Key.None;
    }
}
