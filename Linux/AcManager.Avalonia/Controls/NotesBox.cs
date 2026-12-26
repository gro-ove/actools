using AcManager.Tools.AcObjectsNew;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s personal notes on a car, track and so on (AcObjectNew.Notes, kept in CM’s Progress/Notes.data, as on Windows).
    /// Uses the object as its DataContext; saved when the box loses focus.
    /// </summary>
    public sealed class NotesBox : StackPanel {
        public NotesBox() {
            Spacing = 4;
            MaxWidth = 900;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            var box = new TextBox {
                AcceptsReturn = true, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MinHeight = 34,
                HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Your notes (kept in CM only)"
            };
            box.Bind(TextBox.TextProperty, new Binding(nameof(AcObjectNew.Notes)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
            Children.Add(new TextBlock { Text = "Notes", Classes = { "dim" }, FontSize = 12 });
            Children.Add(box);
        }
    }
}
