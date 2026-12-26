using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.Controls;
using AcManager.Tools.Helpers.AcSettings;
using AcManager.Tools.Helpers.AcSettingsControls;
using AcManager.Tools.Helpers.DirectInput;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// AC’s controls (controls.ini), on CM’s own ControlsSettings: input method, detected wheels and pedals, axis and
    /// button bindings with live values, and force feedback. Bindings are assigned the way CM does it: click Assign,
    /// then move the axis or press the button.
    /// </summary>
    public static class ControlsPage {
        private static readonly IValueConverter InputText = new FuncValueConverter<object, string>(x => x switch {
            IDirectInputProvider d when d is IInputProvider i => $"{d.Device?.DisplayName} · {i.DisplayName}",
            IInputProvider i => i.DisplayName,
            _ => "not set"
        });

        private static readonly IValueConverter AssignText = new FuncValueConverter<bool, string>(x => x ? "Move or press…" : "Assign");

        private static Binding Bind(object source, string path, BindingMode mode = BindingMode.OneWay, IValueConverter converter = null) {
            return new Binding(path) { Source = source, Mode = mode, Converter = converter };
        }

        /// <summary>While shown, the main window passes key presses on, for assigning keyboard bindings.</summary>
        public static bool IsShown { get; private set; }

        /// <summary>A key pressed in the app: assigned if a keyboard binding is waiting for one.</summary>
        public static bool OnKeyDown(global::Avalonia.Input.Key key) {
            if (!IsShown || !(AcSettingsHolder.Controls.GetWaiting() is KeyboardButtonEntry)) return false;
            return System.Enum.TryParse<System.Windows.Input.Key>(key.ToString(), out var wpfKey) && AcSettingsHolder.Controls.AssignKey(wpfKey);
        }

        /// <summary>
        /// AC’s controls presets, as CM lists them: AC’s own (cfg/controllers/presets) and saved setups
        /// (cfg/controllers/savedsetups). Picking one loads it into controls.ini (CM keeps a backup); “Save as…” saves the
        /// current controls as a saved setup.
        /// </summary>
        private static Control Presets(ControlsSettings controls) {
            string Label(string file) {
                var builtIn = System.IO.Path.GetDirectoryName(file)?.EndsWith(ControlsSettings.SubBuiltInPresets) == true;
                return System.IO.Path.GetFileNameWithoutExtension(file) + (builtIn ? " (AC)" : "");
            }

            System.Collections.Generic.List<string> List() {
                var files = new System.Collections.Generic.List<string>();
                foreach (var sub in new[] { ControlsSettings.SubUserPresets, ControlsSettings.SubBuiltInPresets }) {
                    var dir = System.IO.Path.Combine(ControlsSettings.PresetsDirectory, sub);
                    if (System.IO.Directory.Exists(dir)) {
                        files.AddRange(System.IO.Directory.GetFiles(dir, "*" + ControlsSettings.PresetExtension).OrderBy(x => x));
                    }
                }
                return files;
            }

            var current = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            current.Classes.Add("dim");
            void ShowCurrent() => current.Text = controls.CurrentPresetName == null ? "not from a preset"
                    : controls.CurrentPresetName + (controls.CurrentPresetChanged ? " (changed)" : "");

            var combo = new ComboBox {
                MinWidth = 260, PlaceholderText = "Load a preset",
                ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<string>((x, _) => new TextBlock { Text = x == null ? "" : Label(x) })
            };
            global::Avalonia.Automation.AutomationProperties.SetName(combo, "Controls preset");
            var filling = false;
            void Fill() {
                filling = true;
                combo.ItemsSource = List();
                combo.SelectedItem = null;
                filling = false;
            }
            combo.DropDownOpened += (s, e) => Fill();
            combo.SelectionChanged += (s, e) => {
                if (filling || !(combo.SelectedItem is string file)) return;
                Load(controls, file);
                ShowCurrent();
            };

            var save = new Button { Content = "Save as…" };
            save.Click += async (s, e) => {
                var name = await FirstFloor.ModernUI.Dialogs.Prompt.ShowAsync("Name for the saved setup:", "Save controls",
                        controls.CurrentPresetName == null ? "" : System.IO.Path.GetFileName(controls.CurrentPresetName), "like: G29, Gamepad");
                if (string.IsNullOrWhiteSpace(name)) return;
                Save(controls, name);
                ShowCurrent();
            };
            controls.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(controls.CurrentPresetName) || e.PropertyName == nameof(controls.CurrentPresetChanged)) ShowCurrent();
            };
            Fill();
            ShowCurrent();

            // Tests (sandbox prefix only): ACTOOLS_CONTROLS_PRESET_LOAD=<file name>, ACTOOLS_CONTROLS_PRESET_SAVE=<name>.
            var testLoad = System.Environment.GetEnvironmentVariable("ACTOOLS_CONTROLS_PRESET_LOAD");
            if (!string.IsNullOrEmpty(testLoad)) {
                var file = List().FirstOrDefault(x => System.IO.Path.GetFileNameWithoutExtension(x) == testLoad);
                System.Console.Error.WriteLine($"[controls-preset] load {testLoad}: {file != null}");
                if (file != null) Load(controls, file);
                ShowCurrent();
            }
            var testSave = System.Environment.GetEnvironmentVariable("ACTOOLS_CONTROLS_PRESET_SAVE");
            if (!string.IsNullOrEmpty(testSave)) {
                Save(controls, testSave);
                ShowCurrent();
                System.Console.Error.WriteLine($"[controls-preset] saved {testSave}: {controls.CurrentPresetName}");
            }

            return new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { combo, save, current }
            };
        }

        private static void Load(ControlsSettings controls, string file) {
            try {
                controls.LoadPreset(file, true);
            } catch (System.Exception e) {
                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t load the preset", e);
            }
        }

        private static void Save(ControlsSettings controls, string name) {
            try {
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
                System.IO.Directory.CreateDirectory(ControlsSettings.UserPresetsDirectory);
                controls.SavePreset(System.IO.Path.Combine(ControlsSettings.UserPresetsDirectory, name.Trim() + ControlsSettings.PresetExtension));
            } catch (System.Exception e) {
                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t save the preset", e);
            }
        }

        public static Control Create() {
            var controls = AcSettingsHolder.Controls;
            var form = new SettingsForm()
                    .Section("Input", "Saved in AC’s controls.ini. Controllers are read through evdev and numbered the way AC sees them under Proton.")
                    .Combo("Input method", controls, nameof(controls.InputMethods), nameof(controls.InputMethod))
                    .Custom("Preset", Presets(controls))
                    .Custom("Controllers", Devices(controls))

                    .Section("Wheel and pedals", "Click Assign, then turn the wheel or press the pedal.")
                    .Custom(controls.SteerAxleEntry.DisplayName, AxleRow(controls, controls.SteerAxleEntry))
                    .Slider("Degrees of rotation", controls.SteerAxleEntry, nameof(WheelAxleEntry.DegreesOfRotation), 40, 1080, 10, "0", "°")
                    .Slider("Steering filter", controls.SteerAxleEntry, nameof(WheelAxleEntry.Filter), 0, 100, 1, "0", "%")
                    .Slider("Speed sensitivity", controls.SteerAxleEntry, nameof(WheelAxleEntry.SpeedSensitivity), 0, 100, 1, "0", "%");
            foreach (var entry in controls.WheelAxleEntries.Where(x => x != controls.SteerAxleEntry)) {
                form.Custom(entry.DisplayName, AxleRow(controls, entry));
            }

            AddButtons(form, controls, "Gears", controls.WheelGearsButtonEntries);
            AddButtons(form, controls, "Car", controls.WheelCarButtonEntries);
            AddButtons(form, controls, "View", controls.WheelViewButtonEntries);
            AddButtons(form, controls, "Brake balance", controls.WheelCarBrakeButtonEntries);
            AddButtons(form, controls, "Turbo", controls.WheelCarTurboButtonEntries);
            AddButtons(form, controls, "Traction control", controls.WheelCarTractionControlButtonEntries);
            AddButtons(form, controls, "ABS", controls.WheelCarAbsButtonEntries);
            AddButtons(form, controls, "Engine brake", controls.WheelCarEngineBrakeButtonEntries);
            AddButtons(form, controls, "MGU-K", controls.WheelCarMgukButtonEntries);

            // H-shifter: a separate device (or the wheel’s own) with a button per gear.
            var shifterDevice = new ComboBox { ItemsSource = controls.Devices, MinWidth = 260, PlaceholderText = "Found from the gear buttons" };
            shifterDevice.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<DirectInputDevice>((x, _) => new TextBlock { Text = x?.DisplayName });
            shifterDevice.Bind(global::Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty,
                    Bind(controls, nameof(controls.WheelHShifterDevice), BindingMode.TwoWay));
            shifterDevice.Bind(global::Avalonia.Input.InputElement.IsEnabledProperty, Bind(controls, nameof(controls.WheelUseHShifter)));
            form.Section("H-shifter", "Click Assign, then put the shifter in that gear.")
                .Toggle("Use an H-shifter", controls, nameof(controls.WheelUseHShifter))
                .Custom("Shifter device", shifterDevice);
            foreach (var entry in controls.WheelHShifterButtonEntries) {
                form.Custom(entry.DisplayName, EntryRow(controls, (null, entry)));
            }

            form.Section("Force feedback")
                .Slider("Gain", controls, nameof(controls.WheelFfbGain), 0, 200, 1, "0", "%")
                .Slider("Filter", controls, nameof(controls.WheelFfbFilter), 0, 99, 1, "0", "%")
                .Slider("Minimum force", controls, nameof(controls.WheelFfbMinForce), 0, 30, 1, "0", "%")
                .Slider("Kerb effects", controls, nameof(controls.WheelFfbKerbEffect), 0, 150, 1, "0", "%")
                .Slider("Road effects", controls, nameof(controls.WheelFfbRoadEffect), 0, 150, 1, "0", "%")
                .Slider("Slip effects", controls, nameof(controls.WheelFfbSlipEffect), 0, 150, 1, "0", "%")
                .Slider("ABS effects", controls, nameof(controls.WheelFfbAbsEffect), 0, 150, 1, "0", "%")
                .Toggle("Invert force feedback", controls, nameof(controls.WheelFfbInvert))
                .Toggle("Enhanced understeer effect", controls, nameof(controls.WheelFfbEnhancedUndersteer))
                .Slider("Centre boost", controls, nameof(controls.WheelFfbWheelCenterBoostGain), 0, 100, 1, "0", "%")
                .Slider("Centre boost range", controls, nameof(controls.WheelFfbWheelCenterBoostRange), 0, 20, 0.5, "0.0", "°")
                .Slider("Skip steps", controls, nameof(controls.WheelFfbSkipSteps), 0, 5, 1, "0", null)
                .Note("Skip steps lowers how often force feedback updates: may help with slow wheel drivers.");

            form.Section("Steering")
                .Toggle("Steering scale automatically", controls, nameof(controls.WheelSteerScaleAutoAdjust))
                .Slider("Steering scale", controls, nameof(controls.WheelSteerScale), 0.1, 2, 0.01, "0%", null)
                .Slider("Button debouncing", controls, nameof(controls.DebouncingInterval), 0, 500, 5, "0", " ms")
                .Toggle("Use the keyboard too", controls, nameof(controls.CombineWithKeyboardInput));

            // Gamepad (AC’s XInput mode; Proton exposes SDL gamepads as XInput devices).
            var stick = new ComboBox { ItemsSource = AcManager.Tools.Helpers.AcSettings.ControlsSettings.ControllerSticks, MinWidth = 200 };
            stick.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<AcManager.Tools.Helpers.SettingEntry>((x, _) => new TextBlock { Text = x?.DisplayName });
            stick.Bind(global::Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty, new global::Avalonia.Data.Binding(nameof(controls.ControllerSteeringStick)) {
                Source = controls, Mode = global::Avalonia.Data.BindingMode.TwoWay
            });
            form.Section("Gamepad", "Used when the input method is a gamepad.")
                .Custom("Steering stick", stick)
                .Slider("Steering speed", controls, nameof(controls.ControllerSteeringSpeed), 0.01, 1, 0.01, "0%", null)
                .Slider("Steering gamma", controls, nameof(controls.ControllerSteeringGamma), 1, 4, 0.05, "0.00", null)
                .Slider("Steering filter", controls, nameof(controls.ControllerSteeringFilter), 0, 1, 0.01, "0%", null)
                .Slider("Speed sensitivity", controls, nameof(controls.ControllerSpeedSensitivity), 0, 1, 0.01, "0%", null)
                .Slider("Dead zone", controls, nameof(controls.ControllerSteeringDeadzone), 0, 0.45, 0.01, "0%", null)
                .Slider("Rumble", controls, nameof(controls.ControllerRumbleIntensity), 0, 1, 0.01, "0%", null);

            // Gamepad buttons: a controller button and a keyboard key each, as CM’s gamepad page.
            foreach (var group in new[] {
                ("Gamepad: car", controls.ControllerCarButtonEntries), ("Gamepad: car, more", controls.ControllerCarExtraButtonEntries),
                ("Gamepad: brake balance", controls.ControllerCarBrakeButtonEntries), ("Gamepad: turbo", controls.ControllerCarTurboButtonEntries),
                ("Gamepad: traction control", controls.ControllerCarTractionControlButtonEntries), ("Gamepad: ABS", controls.ControllerCarAbsButtonEntries),
                ("Gamepad: engine brake", controls.ControllerCarEngineBrakeButtonEntries), ("Gamepad: MGU-K", controls.ControllerCarMgukButtonEntries),
                ("Gamepad: view", controls.ControllerViewButtonEntries)
            }) {
                form.Section(group.Item1, group.Item1 == "Gamepad: car" ? "Controller button, and a keyboard key." : null);
                foreach (var entry in group.Item2) {
                    form.Custom(entry.ControllerButton.DisplayName, EntryRow(controls, (null, entry.ControllerButton), ("key", entry.KeyboardButton)));
                }
            }

            form.Section("Keyboard and mouse", "Used when the input method is the keyboard.")
                .Slider("Steering speed", controls, nameof(controls.KeyboardSteeringSpeed), 0.4, 3, 0.05, "0%", null)
                .Slider("Opposite lock speed", controls, nameof(controls.KeyboardOppositeLockSpeed), 1, 5, 0.05, "0%", null)
                .Slider("Return rate", controls, nameof(controls.KeyboardReturnRate), 1, 5, 0.05, "0%", null)
                .Toggle("Steer with the mouse", controls, nameof(controls.KeyboardMouseSteering))
                .Toggle("Mouse buttons for throttle and brake", controls, nameof(controls.KeyboardMouseButtons), null, controls, nameof(controls.KeyboardMouseSteering))
                .Slider("Mouse steering speed", controls, nameof(controls.KeyboardMouseSteeringSpeed), 0.01, 1, 0.01, "0%", null, controls, nameof(controls.KeyboardMouseSteering));

            form.Section("System buttons")
                .Toggle("Delay some system commands", controls, nameof(controls.DelaySpecificSystemCommands), "Hold the button a moment for commands like going back to the pits")
                .Toggle("Show the delays", controls, nameof(controls.ShowSystemDelays))
                .Toggle("Ignore the POV switch in the pits", controls, nameof(controls.SystemIgnorePovInPits));
            // AC’s system commands: a wheel button (with an optional modifier button) and a keyboard shortcut.
            foreach (var group in new[] {
                ("System: race", controls.SystemRaceButtonEntries), ("System: car", controls.SystemCarButtonEntries),
                ("System: interface", controls.SystemUiButtonEntries), ("System: replays", controls.SystemReplayButtonEntries),
                ("System: online", controls.SystemOnlineButtonEntries)
            }) {
                form.Section(group.Item1, group.Item1 == "System: race" ? "Wheel button, a modifier button held with it, and a keyboard shortcut." : null);
                foreach (var entry in group.Item2) {
                    var parts = new List<(string, IEntry)> { (null, entry.WheelButton), ("with", entry.WheelButtonModifier) };
                    if (entry.SystemButton != null) parts.Add((entry.DisplayModifiers?.TrimEnd('+') ?? "key", entry.SystemButton));
                    form.Custom(entry.WheelButton.DisplayName, EntryRow(controls, parts.ToArray()));
                }
            }

            // Custom Shaders Patch’s own commands (its keys in AC’s controls.ini; only used with CSP).
            foreach (var section in controls.CustomButtonEntrySections) {
                form.Section("CSP: " + section.DisplayName, section == controls.CustomButtonEntrySections.FirstOrDefault()
                        ? "Custom Shaders Patch’s commands: a wheel button (and modifier), and a keyboard shortcut." : null);
                foreach (var entry in section.Entries) {
                    var parts = new List<(string, IEntry)> { (null, entry.WheelButton) };
                    if (entry.WheelButtonModifier != null) parts.Add(("with", entry.WheelButtonModifier));
                    if (entry.Button != null) parts.Add(("key", entry.Button));
                    form.Custom(entry.WheelButton.DisplayName, EntryRow(controls, parts.ToArray()));
                }
            }

            // Fanatec wheels’ display (AC’s system/cfg/fanatec.ini).
            var fanatec = AcManager.Tools.Helpers.AcSettings.AcSettingsHolder.Fanatec;
            form.Section("Fanatec", "The wheel’s display (AC’s fanatec.ini). Logitech’s wheel range needs Logitech’s Windows SDK: use a Linux tool such as Oversteer.")
                .Toggle("Show the gear on the wheel", fanatec, nameof(fanatec.Enabled))
                .Slider("Show the gear for", fanatec, nameof(fanatec.GearMaxTime), 0, 5, 0.1, "0.0", " s", fanatec, nameof(fanatec.Enabled))
                .Toggle("Show the next gear", fanatec, nameof(fanatec.ShowNextGear), null, fanatec, nameof(fanatec.Enabled))
                .Toggle("Per-car settings (CM)", fanatec, nameof(fanatec.AllowToOverridePerCar), "Cars can set their own display options in CM")
                .Toggle("Guess per car", fanatec, nameof(fanatec.GuessPerCar), null, fanatec, nameof(fanatec.AllowToOverridePerCar));

            // AC’s ff_post_process.ini: reshapes the force feedback curve (gamma, or a LUT file from AC’s cfg folder).
            var post = AcManager.Tools.Helpers.AcSettings.AcSettingsHolder.FfPostProcess;
            form.Section("Force feedback post-processing", "Stored in AC’s ff_post_process.ini.")
                .Toggle("Enabled", post, nameof(post.Enabled))
                .Combo("Type", post, nameof(post.Types), nameof(post.Type), null, post, nameof(post.Enabled))
                .Slider("Gamma", post, nameof(post.Gamma), 0.1, 3, 0.01, "0.00", null, post, nameof(post.Enabled))
                .Combo("LUT file", post, nameof(post.LutNames), nameof(post.LutName), "Files from AC’s cfg folder (.lut)", post, nameof(post.Enabled), null);

            // CM reads devices and live values only while someone is looking.
            form.AttachedToVisualTree += (s, e) => {
                controls.Used++;
                IsShown = true;
                if (int.TryParse(System.Environment.GetEnvironmentVariable("ACTOOLS_INPUT_MONITOR"), out var seconds)) Monitor(controls, seconds);
            };
            form.DetachedFromVisualTree += (s, e) => {
                IsShown = false;
                controls.StopWaiting();
                controls.Used--;
            };
            return form;
        }

        /// <summary>
        /// Test aid (ACTOOLS_INPUT_MONITOR=seconds): logs the controllers found, then what moves — raw axes and buttons,
        /// and the assigned steering/pedals as AC would read them — so a wheel can be checked without AC.
        /// </summary>
        private static async void Monitor(ControlsSettings controls, int seconds) {
            await System.Threading.Tasks.Task.Delay(2500);
            foreach (var d in controls.Devices) {
                System.Console.WriteLine($"[input] device: {d.DisplayName} — {d.Axis?.Length ?? 0} axes, {d.Buttons?.Length ?? 0} buttons");
            }
            if (controls.Devices.Count == 0) System.Console.WriteLine("[input] no devices");
            foreach (var entry in controls.WheelAxleEntries) {
                System.Console.WriteLine($"[input] {entry.DisplayName}: {entry.Input?.Device?.DisplayName ?? "-"} · {entry.Input?.DisplayName ?? "not set"}");
            }
            var axes = new Dictionary<DirectInputAxle, double>();
            var pressed = new HashSet<DirectInputButton>();
            var end = System.DateTime.Now.AddSeconds(seconds);
            while (System.DateTime.Now < end) {
                foreach (var d in controls.Devices) {
                    foreach (var a in d.Axis ?? new DirectInputAxle[0]) {
                        if (!axes.TryGetValue(a, out var last)) {
                            axes[a] = a.Value;
                        } else if (System.Math.Abs(a.Value - last) > 0.05) {
                            axes[a] = a.Value;
                            System.Console.WriteLine($"[input] axis {a.DisplayName}: {a.Value:0.00}");
                        }
                    }
                    foreach (var b in d.Buttons ?? new DirectInputButton[0]) {
                        if (b.Value && pressed.Add(b)) System.Console.WriteLine($"[input] button down: {b.DisplayName}");
                        else if (!b.Value) pressed.Remove(b);
                    }
                }
                System.Console.WriteLine("[input] assigned: " + string.Join(", ", controls.WheelAxleEntries.Select(x => $"{x.DisplayName} {x.Value:0.00}")));
                await System.Threading.Tasks.Task.Delay(500);
            }
            System.Console.WriteLine("[input] done");
        }

        private static Control Devices(ControlsSettings controls) {
            var list = new ItemsControl { ItemsSource = controls.Devices };
            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<DirectInputDevice>((device, _) => new TextBlock {
                Text = device == null ? "" : $"{device.DisplayName} — {device.VisibleAxis?.Count ?? 0} axes, {device.VisibleButtons?.Count ?? 0} buttons",
                Margin = new Thickness(0, 2)
            });
            var empty = new TextBlock {
                Text = "No game controllers found. Plug one in; CM checks every few seconds.", Opacity = 0.65, TextWrapping = TextWrapping.Wrap
            };
            empty.Bind(Visual.IsVisibleProperty, Bind(controls.Devices, "Count", converter: new FuncValueConverter<int, bool>(x => x == 0)));
            return new StackPanel { Children = { list, empty } };
        }

        private static Control AxleRow(ControlsSettings controls, WheelAxleEntry entry) {
            var text = new TextBlock { Width = 260, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Bind(TextBlock.TextProperty, Bind(entry, nameof(entry.Input), converter: InputText));
            var bar = new ProgressBar { Minimum = 0, Maximum = 1, Width = 160, Height = 8, VerticalAlignment = VerticalAlignment.Center };
            bar.Bind(RangeBaseValue, Bind(entry, nameof(entry.Value)));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { text, bar } };
            AddAssignButtons(row, controls, entry);
            if (entry.RangeMode) {
                var invert = new CheckBox { Content = "Invert", VerticalAlignment = VerticalAlignment.Center };
                invert.Bind(global::Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty, Bind(entry, nameof(entry.Invert), BindingMode.TwoWay));
                row.Children.Add(invert);
            }
            return row;
        }

        private static readonly AvaloniaProperty RangeBaseValue = global::Avalonia.Controls.Primitives.RangeBase.ValueProperty;

        private static void AddButtons(SettingsForm form, ControlsSettings controls, string title, IEnumerable<WheelButtonCombined> entries) {
            form.Section(title, title == "Gears" ? "Wheel or controller button, and a keyboard key." : null);
            foreach (var combined in entries) {
                var entry = combined.WheelButton;
                var text = new TextBlock { Width = 230, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                text.Bind(TextBlock.TextProperty, Bind(entry, nameof(entry.Input), converter: InputText));
                var pressed = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center,
                    Background = Platform.Appearance.AccentBrush };
                pressed.Bind(Visual.IsVisibleProperty, new Binding("Input.Value") {
                    Source = entry, Converter = new FuncValueConverter<object, bool>(x => x is true), FallbackValue = false, TargetNullValue = false
                });
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { text, new Panel { Width = 10, Children = { pressed } } } };
                AddAssignButtons(row, controls, entry);
                if (combined.KeyboardButton != null) {
                    var key = new TextBlock { Width = 120, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis };
                    key.Bind(TextBlock.TextProperty, Bind(combined.KeyboardButton, "Input", converter: InputText));
                    row.Children.Add(key);
                    AddAssignButtons(row, controls, combined.KeyboardButton);
                }
                form.Custom(entry.DisplayName, row);
            }
        }

        /// <summary>A row of inputs: each with its current binding, Assign and Clear (and a short caption before it).</summary>
        private static Control EntryRow(ControlsSettings controls, params (string Caption, IEntry Entry)[] entries) {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (caption, entry) in entries) {
                if (entry == null) continue;
                if (caption != null) {
                    row.Children.Add(new TextBlock { Text = caption, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
                }
                var compact = entries.Any(x => x.Caption == "with"); // system and CSP rows: three inputs
                var text = new TextBlock { Width = caption == null ? (compact ? 170 : 200) : (compact ? 110 : 140), VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis };
                text.Bind(TextBlock.TextProperty, Bind(entry, "Input", converter: InputText));
                ToolTip.SetTip(text, new Binding("Text") { Source = text });
                row.Children.Add(text);
                AddAssignButtons(row, controls, entry, compact ? 76 : 120);
            }
            return row;
        }

        private static void AddAssignButtons(StackPanel row, ControlsSettings controls, IEntry entry, double assignWidth = 120) {
            var assign = new Button { MinWidth = assignWidth, Command = controls.ToggleWaitingCommand, CommandParameter = entry };
            assign.Bind(ContentControl.ContentProperty, Bind(entry, nameof(IEntry.IsWaiting), converter: AssignText));
            var clear = new Button { Content = "Clear" };
            clear.Click += (s, e) => entry.Clear();
            row.Children.Add(assign);
            row.Children.Add(clear);
        }
    }
}
