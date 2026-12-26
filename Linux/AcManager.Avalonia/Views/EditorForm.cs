using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Data;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// The layout shared by the car and track data editors: labelled rows bound to a CM object (changes go straight to
    /// the object, as in CM), with Save (writes its JSON) and Cancel (reads it back) at the bottom.
    /// </summary>
    internal sealed class EditorForm {
        private readonly Grid _grid = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*"), RowSpacing = 8, ColumnSpacing = 12 };
        private readonly object _source;

        public EditorForm(object source) {
            _source = source;
        }

        public static string[] Distinct(IEnumerable<string> values) {
            return values.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public EditorForm Row(string label, Control control) {
            var row = _grid.RowDefinitions.Count;
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } };
            Grid.SetRow(text, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            Controls.AccessibleNames.Label(control, label);
            _grid.Children.Add(text);
            _grid.Children.Add(control);
            return this;
        }

        public EditorForm Header(string title) {
            var row = _grid.RowDefinitions.Count;
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var text = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
            Grid.SetRow(text, row);
            Grid.SetColumnSpan(text, 2);
            _grid.Children.Add(text);
            return this;
        }

        public EditorForm Text(string label, string path, bool multiline = false, string placeholder = null) {
            var box = new TextBox {
                AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = multiline ? 120 : 0,
                PlaceholderText = placeholder
            };
            box.Bind(TextBox.TextProperty, new Binding(path) { Source = _source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
            return Row(label, box);
        }

        public EditorForm Suggest(string label, string path, string[] values) {
            var box = new AutoCompleteBox { ItemsSource = values, FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0 };
            box.Bind(AutoCompleteBox.TextProperty, new Binding(path) { Source = _source, Mode = BindingMode.TwoWay });
            return Row(label, box);
        }

        public EditorForm Year(AcCommonObject obj) {
            var year = new TextBox { Text = obj.Year?.ToString(), Width = 100, HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = "unknown" };
            year.LostFocus += (s, e) => {
                var value = int.TryParse(year.Text?.Trim(), out var y) && y > 1800 && y < 2200 ? y : (int?)null;
                if (value != obj.Year) obj.Year = value;
                year.Text = obj.Year?.ToString();
            };
            return Row("Year", year);
        }

        public EditorForm Tags(AcJsonObjectNew obj, string placeholder) {
            var tags = new TextBox { Text = string.Join(", ", obj.Tags), PlaceholderText = placeholder };
            tags.LostFocus += (s, e) => {
                var list = (tags.Text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (!list.SequenceEqual(obj.Tags)) obj.Tags = new TagsCollection(list);
            };
            return Row("Tags", tags);
        }

        /// <summary>The finished editor: title, scrolling rows, Cancel and Save.</summary>
        public Control Build(string title, Func<Task> save, Action cancel, Control top = null) {
            var saveButton = new Button { Content = "Save", Classes = { "accent" }, MinWidth = 90 };
            var cancelButton = new Button { Content = "Cancel", MinWidth = 90 };
            saveButton.Click += async (s, e) => {
                // Text boxes write back when they lose focus: move focus away first.
                saveButton.Focus();
                try {
                    await save();
                    MainWindow.Instance?.ShowEditor(null);
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t save changes", ex);
                }
            };
            cancelButton.Click += (s, e) => {
                cancel();
                MainWindow.Instance?.ShowEditor(null);
            };

            var header = new StackPanel { Spacing = 8, Children = {
                new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeight.Light, TextTrimming = TextTrimming.CharacterEllipsis }
            } };
            if (top != null) header.Children.Add(top);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0), Children = { cancelButton, saveButton } };
            var dock = new DockPanel { MinWidth = 640 };
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(buttons, Dock.Bottom);
            dock.Children.Add(header);
            dock.Children.Add(buttons);
            dock.Children.Add(new ScrollViewer { Content = new Border { Padding = new Thickness(0, 0, 16, 0), Child = _grid }, Margin = new Thickness(0, 8, 0, 0) });
            return dock;
        }
    }
}
