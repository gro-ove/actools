using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.AcSettings;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s quick switches: a few AC settings at hand from any page (hide arms, virtual mirror, exposure, FOV…). The same
    /// switch ids and list as CM (SettingsHolder.Drive.QuickSwitchesList), so the choice is shared with CM on Windows.
    /// </summary>
    public sealed class QuickSwitches : Button {
        public sealed class Switch {
            public string Id, Name;
            public Func<object> Source;
            public string Path;
            public int Minimum, Maximum, Step;
            public string Units;
            public bool IsSlider => Maximum > Minimum;
        }

        /// <summary>CM’s widgets that have something to switch on Linux (RHM and preset lists are left out).</summary>
        public static readonly IReadOnlyList<Switch> All = new[] {
            Toggle("WidgetHideDriveArms", "Hide driver’s arms", () => AcSettingsHolder.Video, nameof(VideoSettings.HideArms)),
            Toggle("WidgetHideSteeringWheel", "Hide steering wheel", () => AcSettingsHolder.Video, nameof(VideoSettings.HideSteeringWheel)),
            Toggle("WidgetHideDriver", "Hide driver", () => AcSettingsHolder.System, nameof(SystemSettings.HideDriver)),
            Toggle("WidgetLockSteeringWheel", "Lock steering wheel", () => AcSettingsHolder.Video, nameof(VideoSettings.LockSteeringWheel)),
            Toggle("WidgetLockOnboardCamera", "Lock onboard camera to horizon", () => AcSettingsHolder.CameraOnboard, nameof(CameraOnboardSettings.WorldAligned)),
            Toggle("WidgetVirtualMirror", "Virtual mirror", () => AcSettingsHolder.Gameplay, nameof(GameplaySettings.DisplayMirror)),
            Toggle("WidgetDriverNames", "Driver names", () => AcSettingsHolder.Gameplay, nameof(GameplaySettings.DisplayDriverNames)),
            Toggle("WidgetLeaderboard", "Leaderboard", () => AcSettingsHolder.Gameplay, nameof(GameplaySettings.DisplayLeaderboard)),
            Toggle("WidgetDamage", "Damage display", () => AcSettingsHolder.Gameplay, nameof(GameplaySettings.DisplayDamage)),
            Toggle("WidgetProximityIndicator", "Proximity indicator", () => AcSettingsHolder.ProximityIndicator, nameof(ProximityIndicatorSettings.IsEnabled)),
            Toggle("WidgetFullscreen", "Fullscreen", () => AcSettingsHolder.Video, nameof(VideoSettings.Fullscreen)),
            Toggle("WidgetDeveloperApps", "Developer apps", () => AcSettingsHolder.System, nameof(SystemSettings.DeveloperApps)),
            Toggle("WidgetFreeCamera", "Free camera", () => AcSettingsHolder.System, nameof(SystemSettings.AllowFreeCamera)),
            Toggle("WidgetDifferentPlayerNameOnline", "Different name online", () => SettingsHolder.Drive, nameof(SettingsHolder.DriveSettings.DifferentPlayerNameOnline)),
            Toggle("WidgetPpFilters", "Post-processing", () => AcSettingsHolder.Video, nameof(VideoSettings.PostProcessing)),
            new Switch { Id = "WidgetExposure", Name = "Exposure", Source = () => AcSettingsHolder.Exposure, Path = nameof(ExposureSettings.Value),
                Minimum = 0, Maximum = 200, Step = 5, Units = "%" },
            new Switch { Id = "WidgetFieldOfView", Name = "Field of view", Source = () => AcSettingsHolder.CameraOnboard,
                Path = nameof(CameraOnboardSettings.FieldOfView), Minimum = 20, Maximum = 92, Step = 1, Units = "°" },
        };

        private static Switch Toggle(string id, string name, Func<object> source, string path) {
            return new Switch { Id = id, Name = name, Source = source, Path = path };
        }

        protected override Type StyleKeyOverride => typeof(Button);

        public QuickSwitches() {
            Content = "Switches";
            ToolTip.SetTip(this, "Quick switches: AC settings at hand (choose them in settings → content manager)");
            var flyout = new Flyout { Placement = global::Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight };
            flyout.Opening += (s, e) => flyout.Content = Build();
            Flyout = flyout;
            IsVisible = SettingsHolder.Drive.QuickSwitches;
            SettingsHolder.Drive.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(SettingsHolder.DriveSettings.QuickSwitches)) IsVisible = SettingsHolder.Drive.QuickSwitches;
            };
        }

        public static IEnumerable<Switch> Chosen => SettingsHolder.Drive.QuickSwitchesList.Select(x => All.FirstOrDefault(y => y.Id == x)).Where(x => x != null);

        /// <summary>For screenshots.</summary>
        public void Open() => Flyout?.ShowAt(this);

        private static Control Build() {
            var panel = new StackPanel { Spacing = 8, Width = 300 };
            var chosen = Chosen.ToList();
            if (chosen.Count == 0) {
                panel.Children.Add(new TextBlock { Text = "No switches chosen: pick some in settings → content manager.", TextWrapping = TextWrapping.Wrap, Classes = { "dim" } });
            }
            foreach (var item in chosen) {
                var source = item.Source();
                if (item.IsSlider) {
                    var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, [!TextBlock.TextProperty] = new Binding(item.Path) {
                        Source = source, StringFormat = "{0}" + item.Units } };
                    var slider = new Slider {
                        Minimum = item.Minimum, Maximum = item.Maximum, SmallChange = item.Step, TickFrequency = item.Step, IsSnapToTickEnabled = true,
                        [!RangeBase.ValueProperty] = new Binding(item.Path) { Source = source, Mode = BindingMode.TwoWay }
                    };
                    global::Avalonia.Automation.AutomationProperties.SetName(slider, item.Name);
                    var head = new DockPanel();
                    DockPanel.SetDock(value, Dock.Right);
                    head.Children.Add(value);
                    head.Children.Add(new TextBlock { Text = item.Name });
                    panel.Children.Add(new StackPanel { Children = { head, slider } });
                } else {
                    var toggle = new ToggleSwitch {
                        OnContent = null, OffContent = null,
                        [!ToggleButton.IsCheckedProperty] = new Binding(item.Path) { Source = source, Mode = BindingMode.TwoWay }
                    };
                    global::Avalonia.Automation.AutomationProperties.SetName(toggle, item.Name);
                    var row = new DockPanel();
                    DockPanel.SetDock(toggle, Dock.Right);
                    row.Children.Add(toggle);
                    row.Children.Add(new TextBlock { Text = item.Name, VerticalAlignment = VerticalAlignment.Center });
                    panel.Children.Add(row);
                }
            }
            return panel;
        }

        /// <summary>The settings rows: which switches the button shows (CM’s list, in CM’s order).</summary>
        public static Control Chooser() {
            var panel = new WrapPanel { MaxWidth = 640 };
            foreach (var item in All) {
                var box = new CheckBox { Content = item.Name, Margin = new Thickness(0, 0, 16, 4), IsChecked = SettingsHolder.Drive.QuickSwitchesList.Contains(item.Id) };
                box.IsCheckedChanged += (s, e) => {
                    var list = SettingsHolder.Drive.QuickSwitchesList.Where(x => x != item.Id).ToList();
                    if (box.IsChecked == true) list.Add(item.Id);
                    SettingsHolder.Drive.QuickSwitchesList = list.ToArray();
                };
                panel.Children.Add(box);
            }
            return panel;
        }
    }
}
