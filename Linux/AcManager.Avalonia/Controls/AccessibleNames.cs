using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Screen readers name a button by its content, so “✕”, “↑” or “★” buttons would be read as symbols. When a button
    /// has no name of its own and its content has no letters, its tooltip becomes its accessible name.
    /// </summary>
    public static class AccessibleNames {
        public static void Register() {
            Control.LoadedEvent.AddClassHandler<Button>((button, e) => Apply(button));
            // Inputs without a label of their own: the placeholder (“Filter: name, brand…”) or the tooltip says what they are.
            Control.LoadedEvent.AddClassHandler<TextBox>((box, e) => Fallback(box, box.PlaceholderText));
            Control.LoadedEvent.AddClassHandler<ComboBox>((box, e) => Fallback(box, box.PlaceholderText));
            Control.LoadedEvent.AddClassHandler<Slider>((slider, e) => Fallback(slider, null));
            Control.LoadedEvent.AddClassHandler<NumericUpDown>((box, e) => Fallback(box, box.PlaceholderText));
        }

        private static void Fallback(Control control, string placeholder) {
            if (!string.IsNullOrEmpty(AutomationProperties.GetName(control))) return;
            var name = !string.IsNullOrWhiteSpace(placeholder) && placeholder.Any(char.IsLetter) ? placeholder
                    : ToolTip.GetTip(control) as string;
            if (string.IsNullOrWhiteSpace(name)) return;
            var end = name.IndexOfAny(new[] { '.', '(', ':' });
            AutomationProperties.SetName(control, (end > 0 ? name.Substring(0, end) : name).Trim());
        }

        /// <summary>
        /// Form rows put their label in a separate text block; this names the input itself (or the first input in a row
        /// panel, such as a slider beside its value), so screen readers say what it is.
        /// </summary>
        public static void Label(Control control, string label, string hint = null) {
            if (control == null || string.IsNullOrWhiteSpace(label)) return;
            var target = control;
            if (control is Panel panel) {
                target = panel.GetLogicalDescendants().OfType<Control>().FirstOrDefault(x => x.Focusable && !(x is Panel)) ?? control;
            }
            if (string.IsNullOrEmpty(AutomationProperties.GetName(target))) AutomationProperties.SetName(target, label.TrimEnd(':'));
            if (hint != null && string.IsNullOrEmpty(AutomationProperties.GetHelpText(target))) AutomationProperties.SetHelpText(target, hint);
        }

        private static bool HasLetters(string s) => s != null && s.Any(char.IsLetterOrDigit);

        private static string ContentText(ContentControl control) {
            switch (control.Content) {
                case string s: return s;
                case TextBlock t: return t.Text;
                case null: return null;
                default: return "";
            }
        }

        private static void Apply(Button button) {
            if (!string.IsNullOrEmpty(AutomationProperties.GetName(button))) return;
            if (HasLetters(ContentText(button))) return;
            if (ToolTip.GetTip(button) is string tip && !string.IsNullOrWhiteSpace(tip)) {
                // A long tooltip reads as help; the first sentence makes the name.
                var end = tip.IndexOfAny(new[] { '.', '(', ':' });
                AutomationProperties.SetName(button, (end > 0 ? tip.Substring(0, end) : tip).Trim());
                if (end > 0) AutomationProperties.SetHelpText(button, tip);
            }
        }

        /// <summary>For ACTOOLS_A11Y_DUMP: prints the buttons a screen reader would read without words.</summary>
        public static void Dump(Visual root) {
            var buttons = root.GetVisualDescendants().OfType<Control>()
                    .Where(x => (x is Button || x is ComboBox || x is Slider || x is TextBox || x is NumericUpDown)
                            && x.IsEffectivelyVisible && x.Focusable && x.TemplatedParent == null).ToList();
            var unnamed = 0;
            foreach (var button in buttons) {
                var name = ControlAutomationPeer.CreatePeerForElement(button).GetName();
                if (HasLetters(name)) continue;
                unnamed++;
                Console.Error.WriteLine($"[a11y] {button.GetType().Name} “{name}” content=“{(button as ContentControl == null ? "" : ContentText((ContentControl)button))}”"
                        + $" in {button.GetVisualAncestors().OfType<UserControl>().FirstOrDefault()?.GetType().Name}");
            }
            Console.Error.WriteLine($"[a11y] {buttons.Count} visible inputs, {unnamed} without a readable name");
        }
    }
}
