using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using AcManager.Tools.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AcTools.Utils.Helpers;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s batch actions for a content list: shown once several items are selected (Ctrl/Shift-click, Ctrl+A).
    /// Pick an action, set its options (built from the action’s own properties, which CM saves itself), apply.
    /// </summary>
    public sealed class BatchBar : Border {
        private readonly ListBox _list;
        private readonly Func<object, object> _wrap;
        private readonly IReadOnlyList<BatchAction> _actions;
        private readonly TextBlock _header = new TextBlock { FontWeight = global::Avalonia.Media.FontWeight.SemiBold };
        private readonly ComboBox _actionsBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TextBlock _description = new TextBlock { TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, FontSize = 12 };
        private readonly StackPanel _params = new StackPanel { Spacing = 6 };
        private readonly Button _apply = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        private readonly ProgressBar _progress = new ProgressBar { IsVisible = false, Minimum = 0, Maximum = 1 };
        private bool _busy;

        /// <param name="wrap">Turns a list item into what CM’s batch actions expect (the manager’s AcItemWrapper).</param>
        public BatchBar(ListBox list, IReadOnlyList<BatchAction> actions, Func<object, object> wrap) {
            _list = list;
            _actions = actions;
            _wrap = wrap;
            list.SelectionMode = SelectionMode.Multiple;
            list.SelectionChanged += (s, e) => Update();

            Classes.Add("panel");
            Padding = new Thickness(12);
            Margin = new Thickness(0, 8, 0, 0);
            IsVisible = false;
            _description.Classes.Add("dim");
            _apply.Classes.Add("accent");
            _apply.Click += async (s, e) => await ApplyAsync();
            _actionsBox.SelectionChanged += (s, e) => ShowParams();
            _actionsBox.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<ActionItem>((x, _) =>
                    new TextBlock { Text = x == null ? "" : $"{x.Action.DisplayName} ({x.Count})" });

            var clear = new Button { Content = "Clear selection", HorizontalAlignment = HorizontalAlignment.Right };
            clear.Click += (s, e) => _list.SelectedItems?.Clear();
            var top = new DockPanel();
            DockPanel.SetDock(clear, Dock.Right);
            top.Children.Add(clear);
            top.Children.Add(_header);
            _header.VerticalAlignment = VerticalAlignment.Center;

            Child = new StackPanel {
                Spacing = 8,
                Children = { top, _actionsBox, _description, _params, _progress, _apply }
            };
        }

        private sealed class ActionItem {
            public BatchAction Action;
            public int Count;
        }

        private IList SelectedWrappers => (_list.SelectedItems?.Cast<object>() ?? Enumerable.Empty<object>())
                .Select(_wrap).Where(x => x != null).ToList();

        private void Update() {
            if (_busy) return;
            var count = _list.SelectedItems?.Count ?? 0;
            IsVisible = count > 1;
            if (!IsVisible) return;

            _header.Text = $"{count} selected";
            var wrappers = SelectedWrappers;
            var previous = (_actionsBox.SelectedItem as ActionItem)?.Action;
            var items = _actions.Select(x => new ActionItem { Action = x, Count = x.OnSelectionChanged(wrappers) })
                    .Where(x => x.Count > 0).ToList();
            _actionsBox.ItemsSource = items;
            _actionsBox.SelectedItem = items.FirstOrDefault(x => x.Action == previous) ?? items.FirstOrDefault();
        }

        private void ShowParams() {
            _params.Children.Clear();
            var action = (_actionsBox.SelectedItem as ActionItem)?.Action;
            _apply.IsEnabled = action != null;
            if (action == null) return;

            action.OnActionSelected();
            _description.Text = action.Description;
            _apply.Content = action.DisplayApply ?? "Apply";

            // CM’s WPF templates bind to the action’s own properties; build plain editors for the same properties.
            for (var type = action.GetType(); type != null && type != typeof(BatchAction); type = type.BaseType) {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)) {
                    var editor = CreateEditor(action, property);
                    if (editor != null) _params.Children.Add(editor);
                }
            }
        }

        private static string Label(string name) {
            var s = Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        private static Control CreateEditor(BatchAction action, PropertyInfo property) {
            var type = property.PropertyType;
            if (property.GetIndexParameters().Length > 0) return null;

            // Lists of strings (tags): edited as comma-separated text.
            if (typeof(IList<string>).IsAssignableFrom(type) && property.CanRead) {
                var list = (IList<string>)property.GetValue(action);
                if (list == null) return null;
                var box = new TextBox { PlaceholderText = Label(property.Name) + ", separated by commas", Text = string.Join(", ", list) };
                box.LostFocus += (s, e) => {
                    list.Clear();
                    foreach (var item in (box.Text ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct()) list.Add(item);
                };
                return Labelled(property.Name, box);
            }

            if (!property.CanWrite || property.SetMethod?.IsPublic != true || !property.CanRead) return null;
            var binding = new Binding(property.Name) { Source = action, Mode = BindingMode.TwoWay };

            if (type == typeof(bool)) {
                var check = new CheckBox { Content = Label(property.Name) };
                check.Bind(ToggleButton.IsCheckedProperty, binding);
                return check;
            }

            // A string with a “<Name>Options” list next to it: a choice.
            var options = action.GetType().GetProperty(property.Name + "Options")?.GetValue(action) as IEnumerable<string>;
            if (type == typeof(string) && options != null) {
                var combo = new ComboBox { ItemsSource = options.ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
                combo.Bind(SelectingItemsControl.SelectedItemProperty, binding);
                return Labelled(property.Name, combo);
            }

            if (type == typeof(string)) {
                var box = new TextBox();
                box.Bind(TextBox.TextProperty, binding);
                return Labelled(property.Name, box);
            }

            if (type == typeof(double) || type == typeof(int)) {
                var number = new NumericUpDown { FormatString = type == typeof(int) ? "0" : "0.##", Increment = type == typeof(int) ? 1 : 0.5m };
                number.Bind(NumericUpDown.ValueProperty, new Binding(property.Name) {
                    Source = action, Mode = BindingMode.TwoWay,
                    Converter = new global::Avalonia.Data.Converters.FuncValueConverter<object, decimal?>(x => x == null ? (decimal?)null : Convert.ToDecimal(x)),
                });
                number.ValueChanged += (s, e) => {
                    if (e.NewValue is decimal d) property.SetValue(action, type == typeof(int) ? (object)(int)d : (double)d);
                };
                return Labelled(property.Name, number);
            }

            return null;
        }

        private static Control Labelled(string name, Control editor) {
            var label = new TextBlock { Text = Label(name), FontSize = 12 };
            label.Classes.Add("dim");
            return new StackPanel { Spacing = 2, Children = { label, editor } };
        }

        /// <summary>For the screenshot checks: pick an action by its ID (a class name, like “BatchAction_Disable”) and apply it.</summary>
        public System.Threading.Tasks.Task ApplyByIdAsync(string id) {
            var item = (_actionsBox.ItemsSource as IEnumerable<ActionItem>)?.FirstOrDefault(x => x.Action.Id == id || x.Action.DisplayName == id);
            if (item == null) return System.Threading.Tasks.Task.CompletedTask;
            _actionsBox.SelectedItem = item;
            return ApplyAsync();
        }

        private async System.Threading.Tasks.Task ApplyAsync() {
            var action = (_actionsBox.SelectedItem as ActionItem)?.Action;
            if (action == null || _busy) return;
            var wrappers = SelectedWrappers;
            var selectedIds = (_list.SelectedItems?.OfType<AcManager.Tools.AcObjectsNew.AcObjectNew>() ?? Enumerable.Empty<AcManager.Tools.AcObjectsNew.AcObjectNew>())
                    .Select(x => x.Id).ToList();

            _busy = true;
            _apply.IsEnabled = false;
            _progress.IsVisible = !action.InternalWaitingDialog;
            _progress.IsIndeterminate = true;
            try {
                var progress = new Progress<AsyncProgressEntry>(p => Dispatcher.UIThread.Post(() => {
                    _progress.IsIndeterminate = p.IsIndeterminate;
                    _progress.Value = p.Progress ?? 0d;
                }));
                await action.ApplyAsync(wrappers, progress, CancellationToken.None);
                // CM’s actions change the objects and leave saving to the user (or the prompt on closing); Apply here
                // saves the items it changed right away.
                var changed = wrappers.OfType<AcManager.Tools.AcManagersNew.AcItemWrapper>().Select(x => x.Value)
                        .OfType<AcManager.Tools.AcObjectsNew.AcCommonObject>().Where(x => x.Changed).ToList();
                foreach (var obj in changed) {
                    await obj.SaveAsync();
                }
                Logging.Write($"{action.Id}: {wrappers.Count} item(s), {changed.Count} saved");
            } catch (Exception e) when (!e.IsCancelled()) {
                NonfatalError.Notify($"Can’t {action.DisplayName.ToLowerInvariant()}", e);
            } finally {
                // Enabling or disabling replaces the objects: once the list has caught up, select the same IDs again.
                await System.Threading.Tasks.Task.Delay(300);
                var selected = _list.SelectedItems;
                if (selected != null && selected.Count < selectedIds.Count && _list.ItemsSource is IEnumerable items) {
                    foreach (var item in items.OfType<AcManager.Tools.AcObjectsNew.AcObjectNew>().Where(x => selectedIds.Contains(x.Id)).ToList()) {
                        if (!selected.Contains(item)) selected.Add(item);
                    }
                }

                _busy = false;
                _progress.IsVisible = false;
                _apply.IsEnabled = true;
                Update();
            }
        }
    
        /// <summary>The remembered item is often far down the list: show it once the list is laid out.</summary>
        public static void ScrollSelectionIntoView(ListBox list) {
            void Scroll() {
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            }
            list.AttachedToVisualTree += (s, e) => Dispatcher.UIThread.Post(Scroll, DispatcherPriority.Background);
            Dispatcher.UIThread.Post(Scroll, DispatcherPriority.Background);
        }
    
        /// <summary>Right-click menu on list items: CM’s own commands for the item under the pointer.</summary>
        public static void AddItemMenu(ListBox list) {
            list.ContextRequested += (sender, e) => {
                var item = (e.Source as Control)?.DataContext;
                if (!(item is AcManager.Tools.AcObjectsNew.AcCommonObject obj)) return;
                if (list.SelectedItems?.Count <= 1) list.SelectedItem = item;

                MenuItem Item(string header, System.Action action, bool enabled = true) {
                    var menuItem = new MenuItem { Header = header, IsEnabled = enabled };
                    menuItem.Click += (s, a) => action();
                    return menuItem;
                }

                void Copy(string text) {
                    var clipboard = TopLevel.GetTopLevel(list)?.Clipboard;
                    if (clipboard != null && text != null) global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text).Ignore();
                }

                var menu = new ContextMenu {
                    Items = {
                        Item("Open folder", () => obj.ViewInExplorerCommand.Execute(null)),
                        new Separator(),
                        Item("Copy ID", () => Copy(obj.Id)),
                        Item("Copy name", () => Copy(obj.DisplayName)),
                        Item("Copy path", () => Copy(obj.Location)),
                        new Separator(),
                        Item(obj.Enabled ? "Disable" : "Enable", () => obj.ToggleCommand.Execute(null), obj.ToggleCommand.CanExecute(null)),
                        Item("Reload", () => obj.ReloadCommand.Execute(null)),
                        new Separator(),
                        Item("Change ID…", async () => {
                            var id = await FirstFloor.ModernUI.Dialogs.Prompt.ShowAsync("New ID (the folder’s name):", "Change ID", obj.Id,
                                    required: true, maxLength: 200);
                            if (!string.IsNullOrWhiteSpace(id) && id != obj.Id) await obj.RenameAsync(id);
                        }, obj.Enabled),
                        Item("Clone…", async () => {
                            var id = await FirstFloor.ModernUI.Dialogs.Prompt.ShowAsync("ID of the copy (the new folder’s name):", "Clone", obj.Id + "_copy",
                                    required: true, maxLength: 200);
                            if (!string.IsNullOrWhiteSpace(id) && id != obj.Id) await obj.CloneAsync(id);
                        }),
                        Item("Move to trash", async () => {
                            if (AcManager.Tools.Helpers.SettingsHolder.Content.DeleteConfirmation
                                    && FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage($"Move {obj.DisplayName} to the trash?", "Are you sure?",
                                            System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
                            var location = obj.Location;
                            try {
                                await obj.FileAcManager.DeleteAsync(obj.Id);
                                if (AcTools.Utils.FileUtils.Exists(location)) {
                                    FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t move to trash", "Its file system may have no trash (a tmpfs, for example).");
                                }
                            } catch (System.Exception ex) {
                                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t move to trash", ex);
                            }
                        }),
                    }
                };
                menu.Open(e.Source as Control ?? list);
                e.Handled = true;
            };
        }
    }
}
