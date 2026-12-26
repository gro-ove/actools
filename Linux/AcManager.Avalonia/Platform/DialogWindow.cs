using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Platform;

namespace AcManager.Avalonia.Platform {
    /// <summary>A simple modal dialog: text, optional extra content, and buttons.</summary>
    public class DialogWindow : Window {
        private readonly StackPanel _buttons;
        private readonly StackPanel _body;

        public DialogWindow(string title, string text, double maxWidth = 560) {
            Title = string.IsNullOrEmpty(title) ? "Content Manager" : BbCodeText.Strip(title);
            SizeToContent = SizeToContent.WidthAndHeight;
            MinWidth = 320;
            MaxWidth = maxWidth;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            _body = new StackPanel { Spacing = 12 };
            if (!string.IsNullOrEmpty(title)) {
                _body.Children.Add(new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeight.SemiBold });
            }
            if (!string.IsNullOrEmpty(text)) {
                _body.Children.Add(new SelectableTextBlock { Text = BbCodeText.Strip(text), TextWrapping = TextWrapping.Wrap });
            }

            _buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            Content = new DockPanel {
                Margin = new Thickness(20),
                Children = {
                    new Border { [DockPanel.DockProperty] = Dock.Bottom, Margin = new Thickness(0, 16, 0, 0), Child = _buttons },
                    new ScrollViewer { MaxHeight = 480, Content = _body }
                }
            };
        }

        public void AddContent(Control control) => _body.Children.Add(control);

        public Button AddButton(string label, Action onClick, bool isDefault = false, bool isCancel = false) {
            var button = new Button { Content = BbCodeText.Strip(label), IsDefault = isDefault, IsCancel = isCancel, MinWidth = 80 };
            if (isDefault) button.Classes.Add("accent");
            button.Click += (s, e) => onClick();
            _buttons.Children.Add(button);
            return button;
        }

        /// <summary>
        /// Shows the dialog and waits for it without returning to the caller: CM’s code expects message boxes to block.
        /// Runs a nested frame of the UI loop meanwhile, like WPF’s ShowDialog().
        /// </summary>
        public void ShowModalBlocking(Window owner) {
            var task = owner != null && owner.IsVisible ? ShowDialog(owner) : ShowStandalone();
            if (task.IsCompleted) return;
            using var done = new CancellationTokenSource();
            task.ContinueWith(_ => done.Cancel(), TaskScheduler.Default);
            Dispatcher.UIThread.MainLoop(done.Token);
        }

        private Task ShowStandalone() {
            var tcs = new TaskCompletionSource<bool>();
            Closed += (s, e) => tcs.TrySetResult(true);
            Show();
            return tcs.Task;
        }
    }
}
