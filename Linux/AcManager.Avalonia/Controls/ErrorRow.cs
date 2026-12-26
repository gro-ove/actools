using System;
using System.Linq;
using System.Threading;
using AcManager.Tools.AcErrors;
using AcManager.Tools.AcErrors.Solutions;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// One content error (CM’s AcError) with a “Fix” menu of CM’s own solutions for it (SolutionsFactory: restore a
    /// damaged JSON file, find a renamed file, set a name from the ID…). Solutions are listed when the menu opens.
    /// </summary>
    public sealed class ErrorRow : UserControl {
        private readonly TextBlock _text = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _fix = new Button { Content = "Fix…", Padding = new global::Avalonia.Thickness(8, 1), VerticalAlignment = VerticalAlignment.Center };

        public ErrorRow() {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Platform.Appearance.Bind(_text, TextBlock.ForegroundProperty, "SystemAccentColor");
            grid.Children.Add(_text);
            Grid.SetColumn(_fix, 1);
            _fix.Margin = new global::Avalonia.Thickness(10, 2, 0, 2);
            grid.Children.Add(_fix);
            Content = grid;
            _fix.Click += (s, e) => ShowSolutions();
            DataContextChanged += (s, e) => _text.Text = DataContext is IAcError error ? "⚠ " + error.Message : null;
        }

        private async void ShowSolutions() {
            if (!(DataContext is AcError error)) return;
            var menu = new MenuFlyout();
            try {
                var solutions = (await error.GetSolutionsAsync())?.Where(x => x != null).ToList();
                if (solutions == null || solutions.Count == 0) {
                    menu.Items.Add(new MenuItem { Header = "No automatic fix for this one", IsEnabled = false });
                } else {
                    foreach (var solution in solutions) {
                        var item = new MenuItem { Header = solution.Name };
                        if (!string.IsNullOrWhiteSpace(solution.Description)) ToolTip.SetTip(item, solution.Description);
                        item.Click += (s, e) => Run(solution, error);
                        menu.Items.Add(item);
                    }
                }
            } catch (Exception e) {
                NonfatalError.Notify("Can’t find fixes", e);
                return;
            }
            menu.ShowAt(_fix);
        }

        /// <summary>For ACTOOLS_FIX_TEST: prints the solutions and runs one of them (only with a test AC folder).</summary>
        public async System.Threading.Tasks.Task TestAsync(int? runIndex) {
            if (!(DataContext is AcError error)) return;
            var solutions = (await error.GetSolutionsAsync())?.Where(x => x != null).ToList() ?? new System.Collections.Generic.List<ISolution>();
            Console.Error.WriteLine($"[fix-test] {error.Type}: {error.Message}");
            for (var i = 0; i < solutions.Count; i++) Console.Error.WriteLine($"[fix-test]   {i}: {solutions[i].Name}");
            if (runIndex is int index && index < solutions.Count) {
                try {
                    await solutions[index].Run(error, null, CancellationToken.None);
                } catch (SolvingException e) when (e.IsCancelled) {
                    Console.Error.WriteLine("[fix-test] left to the user (an editor was opened, or cancelled)");
                }
                Console.Error.WriteLine($"[fix-test] ran {index}; errors left: {error.Target.Errors.Count}");
                await System.Threading.Tasks.Task.Delay(2000);
                Console.Error.WriteLine($"[fix-test] 2 s later, errors left: {error.Target.Errors.Count}");
            }
        }

        private async void Run(ISolution solution, AcError error) {
            _fix.IsEnabled = false;
            try {
                await solution.Run(error, null, CancellationToken.None);
            } catch (SolvingException e) when (e.IsCancelled) {
                // Cancelled by the user.
            } catch (Exception e) {
                NonfatalError.Notify("Can’t fix the problem", e);
            } finally {
                _fix.IsEnabled = true;
            }
        }
    }
}
