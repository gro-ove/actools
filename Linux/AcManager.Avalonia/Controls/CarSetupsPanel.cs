using System;
using System.Linq;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// A car’s saved setups (AC’s Documents/Assetto Corsa/setups/&lt;car&gt;/&lt;track&gt;, CM’s CarSetupsManager), grouped by
    /// track (“generic” ones apply to any track), with open folder and delete (to the bin). Uses the car as DataContext.
    /// </summary>
    public sealed class CarSetupsPanel : Expander {
        private CarObject _car, _watched;
        private readonly TextBlock _header = new TextBlock { Text = "Setups", FontWeight = FontWeight.SemiBold };

        // Uses Expander’s theme (a subclass gets no template otherwise).
        protected override Type StyleKeyOverride => typeof(Expander);

        public CarSetupsPanel() {
            HorizontalAlignment = HorizontalAlignment.Stretch;
            MaxWidth = 900;
            Header = _header;
            IsVisible = false;
            DataContextChanged += (s, e) => Load();
            Expanded += (s, e) => Fill();
            IsExpanded = Environment.GetEnvironmentVariable("ACTOOLS_SETUPS_EXPAND") == "1"; // screenshots
        }

        private async void Load() {
            _car = DataContext as CarObject;
            Content = null;
            IsVisible = false;
            var car = _car;
            if (car == null) return;
            try {
                await car.SetupsManager.EnsureLoadedAsync();
            } catch (Exception e) {
                Logging.Warning(e);
                return;
            }
            if (car != _car) return;
            if (_watched != car) {
                // A setup deleted (or added by AC) refreshes the list.
                _watched = car;
                car.SetupsManager.WrappersList.CollectionChanged += (s, e) => {
                    if (_car == car) Dispatcher.UIThread.Post(Load);
                };
            }
            var count = car.SetupsManager.Loaded.Count();
            _header.Text = count == 0 ? "No saved setups" : count == 1 ? "1 saved setup" : $"{count} saved setups";
            IsVisible = true; // “New from defaults” works without any saved setup
            if (IsExpanded) Fill();
        }

        private void Fill() {
            var car = _car;
            if (car == null) return;
            var panel = new StackPanel { Spacing = 2 };
            var create = new Button { Content = "New from defaults…", Padding = new Thickness(8, 2) };
            ToolTip.SetTip(create, "A new setup with every value at the car’s default, then opens it in the editor");
            create.Click += async (s, e) => {
                var name = await FirstFloor.ModernUI.Dialogs.Prompt.ShowAsync("Name for the new setup (any track; the editor can move it to a track):",
                        "New setup", "default", "Setup name");
                if (!string.IsNullOrWhiteSpace(name)) await CreateAsync(car, name);
            };
            var compare = new Button { Content = "Compare…", Padding = new Thickness(8, 2), IsEnabled = car.SetupsManager.Loaded.Count() > 1 };
            ToolTip.SetTip(compare, "Two setups side by side, differences highlighted");
            compare.Click += (s, e) => {
                var list = car.SetupsManager.Loaded.ToList();
                Compare(list[0], list[1]);
            };
            panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { create, compare } });
            foreach (var group in car.SetupsManager.Loaded.GroupBy(x => x.TrackId)
                    .OrderBy(x => x.Key == null ? 0 : 1).ThenBy(x => x.First().Track?.DisplayName ?? x.Key, StringComparer.CurrentCultureIgnoreCase)) {
                var first = group.First();
                panel.Children.Add(new TextBlock {
                    Text = group.Key == null ? "Any track (generic)" : first.Track?.DisplayName ?? group.Key + " (track missing)",
                    FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2)
                });
                foreach (var setup in group.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)) {
                    panel.Children.Add(Row(setup));
                }
            }
            Content = panel;

            // Tests (test AC folder and prefix only): ACTOOLS_SETUP_EDIT=<setup name> opens the editor;
            // ACTOOLS_SETUP_EDIT_SET="KEY=value;…" sets shown values and saves.
            // ACTOOLS_SETUP_NEW=<name> creates one from defaults; ACTOOLS_SETUP_COMPARE="a|b" compares two.
            var newName = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_NEW");
            if (!string.IsNullOrEmpty(newName) && !_testDone) {
                _testDone = true;
                CreateAsync(car, newName).ContinueWith(t => Console.Error.WriteLine($"[setup-new] {(t.Result != null ? "created, editor open" : "failed")}"),
                        System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }
            var comparePair = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_COMPARE")?.Split('|');
            if (comparePair?.Length == 2 && !_testDone) {
                _testDone = true;
                var a = car.SetupsManager.Loaded.FirstOrDefault(x => x.Name == comparePair[0] || x.DisplayName == comparePair[0]);
                var b = car.SetupsManager.Loaded.FirstOrDefault(x => x.Name == comparePair[1] || x.DisplayName == comparePair[1]);
                if (a == null || b == null) {
                    Console.Error.WriteLine("[setup-compare] setup not found");
                    return;
                }
                var view = Compare(a, b);
                Console.Error.WriteLine($"[setup-compare] shown {view.Counts.Shown}, different {view.Counts.Different}");
                return;
            }
            var test = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_EDIT");
            if (!string.IsNullOrEmpty(test) && !_testDone) {
                _testDone = true;
                var setup = car.SetupsManager.Loaded.FirstOrDefault(x => x.DisplayName == test || x.Name == test);
                if (setup == null) {
                    Console.Error.WriteLine($"[setup-edit] no setup “{test}”");
                    return;
                }
                var editor = Edit(setup);
                var set = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_EDIT_SET");
                foreach (var pair in (set ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                    var kv = pair.Split('=');
                    var entry = editor.Entry(kv[0]);
                    if (entry == null) {
                        Console.Error.WriteLine($"[setup-edit] no item {kv[0]}");
                        continue;
                    }
                    entry.Value = double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture);
                    Console.Error.WriteLine($"[setup-edit] {kv[0]} shown {entry.Value} → saved {CarSetupEditorModelSaved(entry)}");
                }
                var rename = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_EDIT_RENAME"); // "name" or "name@trackid"
                if (!string.IsNullOrEmpty(rename)) {
                    var parts = rename.Split('@');
                    editor.ApplyNameAndTrack(parts[0], parts.Length > 1 ? (parts[1] == "" ? null : parts[1]) : setup.TrackId);
                    set = set ?? "";
                }
                if (set != null && Environment.GetEnvironmentVariable("ACTOOLS_SETUP_EDIT_CANCEL") == "1") {
                    editor.Cancel();
                    Console.Error.WriteLine($"[setup-edit] cancelled; changed: {setup.Changed}, "
                            + $"values: {string.Join(", ", setup.Values.Select(x => $"{x.Key}={x.Value}"))}");
                } else if (set != null) {
                    editor.Model.SaveAsync().ContinueWith(t => Console.Error.WriteLine($"[setup-edit] saved: {t.Exception?.Message ?? "ok"}"));
                }
            }
        }

        /// <summary>Writes a setup with the car’s defaults (generic folder) and opens it in the editor.</summary>
        private async System.Threading.Tasks.Task<CarSetupEditor> CreateAsync(CarObject car, string name) {
            name = new string(name.Trim().Select(x => System.IO.Path.GetInvalidFileNameChars().Contains(x) ? '_' : x).ToArray());
            var filename = System.IO.Path.Combine(AcTools.Utils.AcPaths.GetCarSetupsDirectory(car.Id), "generic", name + ".ini");
            var problem = ViewModels.CarSetupEditorModel.WriteDefaults(car, filename);
            if (problem != null) {
                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t create the setup", problem);
                return null;
            }
            // CM’s watcher picks the file up; it doesn’t when the car had no setups folder yet, so rescan after a moment.
            for (var i = 0; i < 40; i++) {
                if (i == 10) await car.SetupsManager.RescanAsync();
                var setup = car.SetupsManager.Loaded.FirstOrDefault(x => AcTools.Utils.FileUtils.ArePathsEqual(x.Location, filename));
                if (setup != null) return Edit(setup);
                await System.Threading.Tasks.Task.Delay(100);
            }
            FirstFloor.ModernUI.Helpers.NonfatalError.Notify("The setup was created but isn’t listed yet", filename);
            return null;
        }

        private CarSetupCompare Compare(CarSetupObject a, CarSetupObject b) {
            var view = new CarSetupCompare(_car, a, b, () => Views.MainWindow.Instance?.ShowEditor(null));
            Views.MainWindow.Instance?.ShowEditor(view);
            return view;
        }

        private static double CarSetupEditorModelSaved(CarSetupEntry entry) => ViewModels.CarSetupEditorModel.ToSaved(entry, entry.Value);

        private bool _testDone;

        private CarSetupEditor Edit(CarSetupObject setup) {
            var editor = new CarSetupEditor(_car, setup, () => Views.MainWindow.Instance?.ShowEditor(null));
            Views.MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }

        private Control Row(CarSetupObject setup) {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto,Auto") };
            grid.Children.Add(new TextBlock {
                Text = setup.DisplayName + (setup.Tyres.HasValue ? $"  · tyres {setup.Tyres + 1}" : ""),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            });
            var folder = new Button { Content = "Show", Padding = new Thickness(8, 2), Command = setup.ViewInExplorerCommand };
            var delete = new Button { Content = "Delete", Padding = new Thickness(8, 2), Margin = new Thickness(6, 0, 0, 0), Command = setup.DeleteCommand };
            ToolTip.SetTip(delete, "Moves the setup file to the bin");
            // CM’s “drive with this setup”: Quick Drive with the car, the setup’s track (if it has one) and the setup.
            var drive = new Button { Content = "Drive", Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 0) };
            drive.Click += (s, e) => {
                if (_car?.Enabled == true) Views.MainWindow.Instance?.Drive(_car, null, setup.Track, setup);
            };
            var edit = new Button { Content = "Edit", Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(edit, "Change the setup’s values");
            edit.Click += (s, e) => Edit(setup);
            // As CM: shared with the car and track in its metadata, so it lands in the right folder when opened.
            var share = new Button { Content = "Share", Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(share, "Upload the setup to CM’s sharing service and get a link");
            share.Click += async (s, e) => {
                if (_car == null) return;
                try {
                    var data = AcManager.Tools.Miscellaneous.SharingHelper.SetMetadata(AcManager.Tools.Miscellaneous.SharedEntryType.CarSetup,
                            AcTools.Utils.FileUtils.ReadAllText(setup.Location), new AcManager.Tools.Miscellaneous.SharedMetadata {
                                ["car"] = _car.Id,
                                ["track"] = setup.TrackId
                            });
                    var target = setup.Track == null ? _car.Name : $"{_car.Name} ({setup.Track.Name})";
                    await Platform.LinuxSharing.ShareAsync(AcManager.Tools.Miscellaneous.SharedEntryType.CarSetup, setup.Name, target, data);
                } catch (Exception ex) {
                    FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t share setup", ex);
                }
            };
            Grid.SetColumn(edit, 1);
            Grid.SetColumn(drive, 2);
            Grid.SetColumn(share, 3);
            Grid.SetColumn(folder, 4);
            Grid.SetColumn(delete, 5);
            grid.Children.Add(share);
            grid.Children.Add(edit);
            grid.Children.Add(drive);
            grid.Children.Add(folder);
            grid.Children.Add(delete);
            return grid;
        }
    }
}
