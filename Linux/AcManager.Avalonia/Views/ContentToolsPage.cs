using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Avalonia.Controls;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcTools.DataFile;
using AcTools.ExtraKn5Utils.Helpers;
using AcTools.Kn5File;
using AcTools.KsAnimFile;
using AcTools.Numerics;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Content → tools, as CM’s content tools page: the car analyzer for every car, the KsAnim switch generator and the
    /// tree and UV2 model converters (CM’s code from AcTools.ExtraKn5Utils; conversions are watched and redone when
    /// the source changes, as in CM).
    /// </summary>
    public static class ContentToolsPage {
        private sealed class Tool {
            public string Name, Description;
            public Func<Control> Create;
            public override string ToString() => Name;
        }

        public static Control Create() => Create(null);

        public static Control Create(string initial) {
            var tools = new List<Tool> {
                new Tool {
                    Name = "Car analyzer",
                    Description = "Checks every car for common issues (as Analyze in the cars list, for all of them)",
                    Create = CarAnalyzerTool
                },
                new Tool {
                    Name = "KsAnim switch generator",
                    Description = "Generates a .ksanim for a wing to show or hide geometry from the car setup menu",
                    Create = KsAnimSwitchTool
                },
                new Tool {
                    Name = "CSP track patches optimizer",
                    Description = "Takes duplicate textures out of models CSP configs insert into tracks",
                    Create = CspTrackPatchesTool
                },
                new Tool {
                    Name = "Tree model converter",
                    Description = "Converts an FBX with tree LODs into CSP’s tree model",
                    Create = TreeConverterTool
                },
                new Tool {
                    Name = "UV2 model converter",
                    Description = "Makes a UV2 patch for a KN5 from its FBX",
                    Create = Uv2ConverterTool
                },
            };

            var host = new ContentControl();
            var list = new ListBox { Width = 240, ItemsSource = tools };
            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<Tool>((t, _) => t == null ? new TextBlock() : new StackPanel {
                Margin = new Thickness(0, 2),
                Children = {
                    new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = t.Description, FontSize = 11, Opacity = 0.65, TextWrapping = TextWrapping.Wrap }
                }
            });
            var created = new Dictionary<Tool, Control>();
            list.SelectionChanged += (s, e) => {
                if (list.SelectedItem is Tool tool) {
                    if (!created.TryGetValue(tool, out var control)) created[tool] = control = tool.Create();
                    host.Content = control;
                }
            };
            list.SelectedItem = tools.FirstOrDefault(x => string.Equals(x.Name, initial, StringComparison.OrdinalIgnoreCase)) ?? tools[0];

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,16,*") };
            grid.Children.Add(list);
            Grid.SetColumn(host, 2);
            grid.Children.Add(host);
            return grid;
        }

        private static TextBlock Text(string text, double opacity = 1d) {
            return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity };
        }

        private static TextBlock Heading(string text) {
            return new TextBlock { Text = text, FontSize = 20, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        }

        #region Car analyzer
        private static Control CarAnalyzerTool() {
            var models = new CheckBox { Content = "Check models too (slower)", IsChecked = false };
            var start = new Button { Content = "Analyze all cars" };
            var host = new ContentControl();
            start.Click += async (s, e) => {
                start.IsEnabled = false;
                try {
                    await CarsManager.Instance.EnsureLoadedAsync();
                    var cars = CarsManager.Instance.Enabled.ToList();
                    host.Content = new CarAnalyzerView(cars, models.IsChecked == true, false, () => host.Content = null);
                } finally {
                    start.IsEnabled = true;
                }
            };
            var panel = new DockPanel();
            var top = new StackPanel {
                Spacing = 8, Margin = new Thickness(0, 0, 0, 12),
                Children = {
                    Heading("Car analyzer"),
                    Text("Goes through every enabled car and lists the issues CM knows how to spot, with fixes where CM has them. Only cars with issues are listed.", 0.8),
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { start, models } }
                }
            };
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);
            panel.Children.Add(host);
            return panel;
        }
        #endregion

        #region CSP track patches optimizer
        /// <summary>For tests: scan, then optimize all if set to “all”.</summary>
        internal static string TestCspOptimizer;

        private static Control CspTrackPatchesTool() {
            var scan = new Button { Content = "Find models to optimize" };
            var optimizeAll = new Button { Content = "Optimize all", IsVisible = false };
            var status = new TextBlock { Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
            var rows = new StackPanel { Spacing = 8 };
            var found = new List<ContentTools.CspTrackPatchesOptimizerModel.Kn5ToOptimize>();

            Control Row(ContentTools.CspTrackPatchesOptimizerModel.Kn5ToOptimize entry) {
                var button = new Button { Content = entry.Optimized ? "Optimized" : "Optimize", IsEnabled = !entry.Optimized };
                button.Click += async (s, e) => {
                    button.IsEnabled = false;
                    await entry.OptimizeAsync();
                    button.Content = "Optimized";
                };
                var root = AcRootDirectory.Instance.Value ?? "";
                var text = new StackPanel {
                    Children = {
                        new TextBlock { Text = FileUtils.GetRelativePath(entry.Kn5, root), TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = $"Unnecessary textures to remove: {entry.TexturesToRemove.JoinToString("; ")}", FontSize = 11, Opacity = 0.65, TextWrapping = TextWrapping.Wrap }
                    }
                };
                var dock = new DockPanel { Tag = entry };
                DockPanel.SetDock(button, Dock.Right);
                dock.Children.Add(button);
                dock.Children.Add(text);
                return dock;
            }

            async Task ScanAsync() {
                scan.IsEnabled = false;
                status.Text = "Collecting configs…";
                rows.Children.Clear();
                try {
                    found = await ContentTools.CspTrackPatchesOptimizerModel.FindAsync(new Progress<AsyncProgressEntry>(p => status.Text = p.Message));
                    foreach (var entry in found) rows.Children.Add(Row(entry));
                    status.Text = found.Count == 0 ? "Nothing to optimize." : found.Count == 1 ? "1 model to optimize" : $"{found.Count} models to optimize";
                    Console.WriteLine($"[csp-optimizer] {status.Text}: {found.Select(x => $"{Path.GetFileName(x.Kn5)} ({x.TexturesToRemove.Count})").JoinToString(", ")}");
                    optimizeAll.IsVisible = found.Count > 0;
                } catch (Exception e) {
                    status.Text = "Failed: " + e.Message;
                } finally {
                    scan.IsEnabled = true;
                }
            }

            async Task OptimizeAllAsync() {
                optimizeAll.IsEnabled = false;
                var list = found.Where(x => !x.Optimized).ToList();
                for (var i = 0; i < list.Count; i++) {
                    status.Text = $"Optimizing {Path.GetFileName(list[i].Kn5)} ({i + 1} of {list.Count})…";
                    await list[i].OptimizeAsync();
                }
                status.Text = "Done.";
                Console.WriteLine($"[csp-optimizer] optimized {list.Count}");
                rows.Children.Clear();
                foreach (var entry in found) rows.Children.Add(Row(entry));
                optimizeAll.IsEnabled = true;
            }

            scan.Click += async (s, e) => await ScanAsync();
            optimizeAll.Click += async (s, e) => await OptimizeAllAsync();
            if (TestCspOptimizer != null) {
                Dispatcher.UIThread.Post(async () => {
                    await ScanAsync();
                    if (TestCspOptimizer == "all") await OptimizeAllAsync();
                });
            }

            return new ScrollViewer {
                Content = new StackPanel {
                    Spacing = 10,
                    Children = {
                        Heading("CSP track patches optimizer"),
                        Text("Models CSP’s configs insert into tracks and Kunos cars (lights, glass…) often carry copies of textures the original "
                                + "model already has. This removes those copies from the inserted models, making them load faster and use less "
                                + "memory. CSP’s files change, so CSP’s next data update may bring the full ones back. CM on Windows also "
                                + "re-encodes the remaining textures to BC7 with a Windows plugin; that part isn’t done here.", 0.8),
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { scan, optimizeAll } },
                        status, rows
                    }
                }
            };
        }
        #endregion

        #region KsAnim switch generator (CM’s KsAnimSwitchGenerator)
        private sealed class SwitchFrame {
            public readonly ObservableCollection<string> Nodes = new ObservableCollection<string>();
        }

        /// <summary>For tests: model to load and node names per frame (“a,b;c”), then the .ksanim to save.</summary>
        internal static string TestKsAnim;

        private static Control KsAnimSwitchTool() {
            string modelFilename = null;
            var nodeNames = new List<string>();
            var frames = new ObservableCollection<SwitchFrame> { new SwitchFrame(), new SwitchFrame() };

            var select = new Button { Content = "Select main car model" };
            var framesPanel = new StackPanel { Spacing = 8 };
            var config = new TextBox { AcceptsReturn = true, IsReadOnly = true, FontFamily = new FontFamily("monospace"), MinHeight = 100 };
            var save = new Button { Content = "Save .ksanim", IsEnabled = false };
            var add = new Button { Content = "Add a frame" };
            var body = new StackPanel { Spacing = 8, IsVisible = false };

            void UpdateConfig() {
                config.Text = "[WING_BASED_SWITCH_...]\nWING = \n" + frames.Select((x, i) => new { x, i })
                        .Where(x => x.x.Nodes.Count > 0)
                        .Select(x => $"POINT_{x.i} = {x.i / (frames.Count - 1d)}\nPOINT_{x.i}_NODES = {x.x.Nodes.JoinToString(", ")}")
                        .JoinToString("\n");
                save.IsEnabled = frames.Count >= 2 && modelFilename != null;
            }

            void Rebuild() {
                framesPanel.Children.Clear();
                for (var i = 0; i < frames.Count; i++) {
                    var frame = frames[i];
                    var chips = new WrapPanel();
                    foreach (var node in frame.Nodes) {
                        var remove = new Button { Content = "×", Padding = new Thickness(4, 0), Margin = new Thickness(4, 0, 0, 0) };
                        remove.Click += (s, e) => {
                            frame.Nodes.Remove(node);
                            Rebuild();
                        };
                        chips.Children.Add(new Border {
                            Background = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), CornerRadius = new CornerRadius(3),
                            Padding = new Thickness(6, 2), Margin = new Thickness(0, 0, 6, 6),
                            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = node, VerticalAlignment = VerticalAlignment.Center }, remove } }
                        });
                    }
                    var entry = new AutoCompleteBox { ItemsSource = nodeNames, Width = 260, Watermark = "Node to show in this frame", FilterMode = AutoCompleteFilterMode.ContainsOrdinal };
                    void AddNode() {
                        var name = entry.Text?.Trim();
                        if (string.IsNullOrEmpty(name) || frame.Nodes.Contains(name)) return;
                        frame.Nodes.Add(name);
                        Rebuild();
                    }
                    entry.KeyDown += (s, e) => {
                        if (e.Key == global::Avalonia.Input.Key.Enter) AddNode();
                    };
                    var addNode = new Button { Content = "Add" };
                    addNode.Click += (s, e) => AddNode();
                    var removeFrame = new Button { Content = "Remove" };
                    removeFrame.Click += (s, e) => {
                        frames.Remove(frame);
                        Rebuild();
                    };
                    var header = new DockPanel { Children = { new TextBlock { Text = $"Frame {i + 1}", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } } };
                    DockPanel.SetDock(removeFrame, Dock.Right);
                    header.Children.Insert(0, removeFrame);
                    framesPanel.Children.Add(new Border {
                        BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)), BorderThickness = new Thickness(1), Padding = new Thickness(8),
                        Child = new StackPanel {
                            Spacing = 6,
                            Children = { header, chips, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { entry, addNode } } }
                        }
                    });
                }
                UpdateConfig();
            }

            void LoadModel(string filename) {
                modelFilename = filename;
                select.Content = new TextBlock { Text = $"Selected model: {Path.GetFileName(filename)}" }; // a TextBlock: “_” isn’t an access key
                body.IsVisible = true;
                Task.Run(() => {
                    try {
                        var nodes = Kn5.FromFile(filename).Nodes.Where(x => x.NodeClass == Kn5NodeClass.Base)
                                .Select(x => x.Name).Distinct().Where(x => !x.StartsWith("FBX:")).ToList();
                        Console.WriteLine($"[ksanim] {nodes.Count} nodes: {nodes.Take(12).JoinToString(", ")}");
                        Dispatcher.UIThread.Post(() => {
                            nodeNames.Clear();
                            nodeNames.AddRange(nodes);
                            Rebuild();
                        });
                    } catch (Exception e) {
                        NonfatalError.Notify("Failed to collect node names", e);
                    }
                });
                Rebuild();
            }

            void Save(string output) {
                try {
                    var targetKn5 = Kn5.FromFile(modelFilename);
                    var frameHide = Mat4x4.CreateScale(float.Epsilon, float.Epsilon, float.Epsilon);
                    Mat4x4 FrameShow(string name) {
                        return (targetKn5.Nodes.FirstOrDefault(n => n.Name == name && n.NodeClass == Kn5NodeClass.Base)
                                ?? throw new Exception($"No node named “{name}”")).Transform;
                    }
                    var list = frames.ToList();
                    KsAnim.FromEntries(list.SelectMany(x => x.Nodes).Select(x => new KsAnimEntryV1 {
                        NodeName = x,
                        Matrices = Enumerable.Range(0, list.Count * 3 - 2).Select(
                                i => (i + 1) / 3 == list.FindIndex(y => y.Nodes.Contains(x)) ? FrameShow(x) : frameHide).ToArray()
                    })).Save(output);
                    MainWindow.Instance?.Notify("Animation saved", output, global::Avalonia.Controls.Notifications.NotificationType.Success);
                    Console.WriteLine($"[ksanim] saved {output}");
                } catch (Exception e) {
                    NonfatalError.Notify("Can’t generate animation", e);
                }
            }

            select.Click += (s, e) => {
                var input = FileRelatedDialogs.Open(new OpenDialogParams {
                    DirectorySaveKey = "ksanimkn5",
                    Filters = { DialogFilterPiece.Kn5Files, DialogFilterPiece.AllFiles },
                    Title = "Select main car KN5"
                });
                if (input != null) LoadModel(input);
            };
            add.Click += (s, e) => {
                frames.Add(new SwitchFrame());
                Rebuild();
            };
            save.Click += (s, e) => {
                if (modelFilename == null) return;
                var stored = CacheStorage.Get<string>($"ksanimkn5.{modelFilename}");
                var output = FileRelatedDialogs.Save(new SaveDialogParams {
                    InitialDirectory = Path.Combine(Path.GetDirectoryName(modelFilename) ?? string.Empty, "animations"),
                    RestoreDirectory = string.IsNullOrEmpty(stored),
                    Filters = { new DialogFilterPiece("Animations", "*.ksanim"), DialogFilterPiece.AllFiles },
                    Title = "Select destination file",
                    DefaultFileName = string.IsNullOrEmpty(stored) ? "switch.ksanim" : Path.GetFileName(stored),
                    OverwritePrompt = false
                });
                if (output == null) return;
                CacheStorage.Set($"ksanimkn5.{modelFilename}", output);
                Save(output);
            };

            body.Children.Add(framesPanel);
            body.Children.Add(add);
            body.Children.Add(new TextBlock { Text = "Suggested CSP config (car’s ext_config.ini)", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.8 });
            body.Children.Add(config);
            body.Children.Add(save);

            var root = new StackPanel {
                Spacing = 8,
                Children = {
                    Heading("KsAnim switch generator"),
                    Text("Generate .ksanim to use for a wing for hiding or showing geometry configurable in car setup menu. This tool will "
                            + "generate an efficient animation forcing CSP to hide hidden geometry completely. Each frame lists the nodes shown "
                            + "in that position; the rest are hidden.", 0.8),
                    select, body
                }
            };

            if (TestKsAnim != null) {
                // model|frames|output, frames as “a,b;c”
                var parts = TestKsAnim.Split('|');
                LoadModel(parts[0]);
                frames.Clear();
                foreach (var f in parts[1].Split(';')) {
                    var frame = new SwitchFrame();
                    foreach (var n in f.Split(',').Where(x => x.Length > 0)) frame.Nodes.Add(n);
                    frames.Add(frame);
                }
                Rebuild();
                if (parts.Length > 2) Save(parts[2]);
            }
            return new ScrollViewer { Content = root };
        }
        #endregion

        #region Tree and UV2 converters (CM’s TreeModelConverter, Uv2ModelConverter)
        private sealed class WatchedConversion : IDisposable {
            public string Origin, Destination;
            public string TreeParams; // tree converter only
            public Func<WatchedConversion, Task> Run;
            public Action<string> Status;
            private readonly List<IDisposable> _watchers = new List<IDisposable>();
            private bool _running;

            public void Watch(string filename) {
                _watchers.Add(SimpleDirectoryWatcher.WatchFile(filename, async () => {
                    await Task.Delay(TimeSpan.FromSeconds(5d));
                    await Dispatcher.UIThread.InvokeAsync(RefreshAsync);
                }));
            }

            public async Task RefreshAsync() {
                if (_running) return;
                _running = true;
                Status("Converting…");
                try {
                    await Run(this);
                    Status($"Converted at {DateTime.Now:T}");
                } catch (Exception e) {
                    Status("Error: " + e.Message);
                } finally {
                    _running = false;
                }
            }

            public void Dispose() {
                foreach (var w in _watchers) w.Dispose();
                _watchers.Clear();
            }
        }

        private const string DefaultTreeParams = @"[BASIC]
CACHE_RESOLUTION=256,512
VERTICAL_OFFSET=0

[SHADING]
SPECULAR=1.0
SUBSCATTERING=1.0
REFLECTIVITY=1.0
BRIGHTNESS=1.0
USE_AO_CHANNEL=0

[NORMALS]
BOOST=0.9
SPHERE=1.0

[LEAVES]
MULT=20.0
OFFSET=0.0

[FAKE_SHADOW]
SIZE=1.0
OPACITY=1.0";

        /// <summary>For tests: “origin|destination” converted once, the result printed.</summary>
        internal static string TestTree, TestUv2;

        private static Control TreeConverterTool() {
            var entries = new StackPanel { Spacing = 10 };
            var convert = new Button { Content = "Convert tree model" };

            void Add(string input, string output) {
                // As CM: tree parameters come back from an earlier conversion’s tree.ini, if there is one.
                var treeParams = DefaultTreeParams;
                try {
                    if (File.Exists(output)) {
                        using (var zip = ZipFile.OpenRead(output)) {
                            var manifest = zip.GetEntry("tree.ini")?.Open().ReadAsStringAndDispose();
                            if (manifest != null) {
                                var cfg = IniFile.Parse(manifest);
                                foreach (var s in cfg.Keys.ApartFrom("SHADING", "NORMALS", "LEAVES", "FAKE_SHADOW").ToList()) cfg.Remove(s);
                                treeParams = cfg.ToString();
                            }
                        }
                    }
                } catch (Exception e) {
                    Logging.Warning($"Failed to restore tree config: {e}");
                }

                var entry = new WatchedConversion {
                    Origin = input, Destination = output, TreeParams = treeParams,
                    Run = c => Task.Run(() => AcTreeModelConverter.Convert(c.Origin, c.Destination, c.TreeParams))
                };
                var paramsBox = new TextBox { Text = treeParams, AcceptsReturn = true, FontFamily = new FontFamily("monospace"), MinHeight = 120 };
                paramsBox.TextChanged += (s, e) => entry.TreeParams = paramsBox.Text;
                entries.Children.Add(Card(entry, () => entries.Children.Remove(entries.Children.FirstOrDefault(x => x.Tag == entry)), paramsBox));
                entry.Watch(input);
                entry.RefreshAsync().Ignore();
            }

            convert.Click += (s, e) => {
                var input = FileRelatedDialogs.Open(new OpenDialogParams {
                    DirectorySaveKey = "treemodelorigin",
                    Filters = { DialogFilterPiece.FbxFiles, DialogFilterPiece.AllFiles },
                    Title = "Select FBX with tree meshes (mesh per LOD)"
                });
                if (input == null) return;
                var stored = CacheStorage.Get<string>($"treeoutput.{input}");
                var output = FileRelatedDialogs.Save(new SaveDialogParams {
                    DirectorySaveKey = "treemodeloutput",
                    InitialDirectory = string.IsNullOrEmpty(stored) ? null : Path.GetDirectoryName(stored),
                    RestoreDirectory = string.IsNullOrEmpty(stored),
                    Filters = { new DialogFilterPiece("Converted models", "*.bin"), DialogFilterPiece.AllFiles },
                    Title = "Select destination for converted model",
                    DefaultFileName = string.IsNullOrEmpty(stored) ? Path.GetFileNameWithoutExtension(input) + ".bin" : Path.GetFileName(stored)
                });
                if (output == null) return;
                CacheStorage.Set($"treeoutput.{input}", output);
                Add(input, output);
            };

            if (TestTree != null) {
                var p = TestTree.Split('|');
                Add(p[0], p[1]);
            }

            return ConverterLayout("Tree model converter",
                    "Save different LOD meshes in an FBX file and select it here. Make sure pivots for each mesh are in the middle of their "
                            + "trunks, at the lowest point. Also, make sure to assign diffuse and normal textures to trees (use multi-material if "
                            + "you need two materials or more). The model is converted again whenever the FBX changes.",
                    convert, entries);
        }

        private static Control Uv2ConverterTool() {
            var entries = new StackPanel { Spacing = 10 };
            var convert = new Button { Content = "Select FBX and KN5" };

            void Add(string input, string kn5) {
                var entry = new WatchedConversion {
                    Origin = input, Destination = FileUtils.ReplaceExtension(kn5, ".uv2"),
                    Run = c => Task.Run(() => AcUv2ModelConverter.Convert(c.Origin, c.Destination))
                };
                entries.Children.Add(Card(entry, () => entries.Children.Remove(entries.Children.FirstOrDefault(x => x.Tag == entry)), null));
                entry.Watch(input);
                entry.Watch(kn5);
                entry.RefreshAsync().Ignore();
            }

            convert.Click += (s, e) => {
                var input = FileRelatedDialogs.Open(new OpenDialogParams {
                    DirectorySaveKey = "uv2modelorigin",
                    Filters = { DialogFilterPiece.FbxFiles, DialogFilterPiece.AllFiles },
                    Title = "Select FBX with UV2"
                });
                if (input == null) return;
                var stored = CacheStorage.Get<string>($"uv2output.{input}");
                var output = FileRelatedDialogs.Save(new SaveDialogParams {
                    DirectorySaveKey = "uv2modeloutput",
                    InitialDirectory = string.IsNullOrEmpty(stored) ? null : Path.GetDirectoryName(stored),
                    RestoreDirectory = string.IsNullOrEmpty(stored),
                    Filters = { new DialogFilterPiece("Converted models", "*.kn5"), DialogFilterPiece.AllFiles },
                    Title = "Select converted model",
                    DefaultFileName = string.IsNullOrEmpty(stored) ? Path.GetFileNameWithoutExtension(input) + ".kn5" : Path.GetFileName(stored),
                    OverwritePrompt = false
                });
                if (output == null) return;
                CacheStorage.Set($"uv2output.{input}", output);
                Add(input, output);
            };

            if (TestUv2 != null) {
                var p = TestUv2.Split('|');
                Add(p[0], p[1]);
            }

            return ConverterLayout("UV2 model converter",
                    "Convert FBX to KN5 the usual way (with ksEditor) and then select FBX and KN5 files here and UV2 patch will be automatically "
                            + "generated and saved next to KN5 files with “.uv2” extension. If your original FBX file has meshes with more than two UV "
                            + "sets, multiple UV2 patches will be generated: you can move them in skin folder (make sure to change extension to regular "
                            + "“.uv2”) and thus use alternative UV2 mapping for a certain skin.\n\nWith UV2 patch you can use sticker layers for CSP "
                            + "materials such as car paint, keeping main diffuse texture with AO smaller and getting better quality and performance overall.",
                    convert, entries);
        }

        private static Control Card(WatchedConversion entry, Action forget, Control extra) {
            var status = new TextBlock { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
            entry.Status = text => Dispatcher.UIThread.Post(() => {
                status.Text = text;
                Console.WriteLine($"[convert] {Path.GetFileName(entry.Destination)}: {text}");
            });
            var refresh = new Button { Content = "Refresh" };
            refresh.Click += (s, e) => entry.RefreshAsync().Ignore();
            var forgetButton = new Button { Content = "Forget" };
            global::Avalonia.Controls.ToolTip.SetTip(forgetButton, "Remove this model from the list of tracked conversions");
            forgetButton.Click += (s, e) => {
                entry.Dispose();
                forget();
            };
            var stack = new StackPanel {
                Spacing = 4,
                Children = {
                    new TextBlock { Text = "Origin: " + entry.Origin, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = "Destination: " + entry.Destination, TextWrapping = TextWrapping.Wrap },
                    status,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { refresh, forgetButton } }
                }
            };
            if (extra != null) stack.Children.Add(extra);
            return new Border {
                Tag = entry, BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)), BorderThickness = new Thickness(1),
                Padding = new Thickness(10), Child = stack
            };
        }

        private static Control ConverterLayout(string title, string description, Button convert, Control entries) {
            return new ScrollViewer {
                Content = new StackPanel {
                    Spacing = 10,
                    Children = { Heading(title), Text(description, 0.8), convert, entries }
                }
            };
        }
        #endregion
    }
}
