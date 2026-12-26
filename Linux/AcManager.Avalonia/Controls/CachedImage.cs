using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Shows an image file, decoded on a background thread at <see cref="DecodeWidth"/> and kept in a small shared
    /// cache (the role BetterImage plays on Windows). Formats Avalonia can’t read (DDS, TGA…) go through Magick.NET.
    /// </summary>
    public class CachedImage : Image {
        public static readonly StyledProperty<string> FilenameProperty =
                AvaloniaProperty.Register<CachedImage, string>(nameof(Filename));

        public static readonly StyledProperty<int> DecodeWidthProperty =
                AvaloniaProperty.Register<CachedImage, int>(nameof(DecodeWidth), -1);

        public string Filename {
            get => GetValue(FilenameProperty);
            set => SetValue(FilenameProperty, value);
        }

        /// <summary>Pixel width to decode at; −1 for full size.</summary>
        public int DecodeWidth {
            get => GetValue(DecodeWidthProperty);
            set => SetValue(DecodeWidthProperty, value);
        }

        private int _loadId;

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == FilenameProperty || change.Property == DecodeWidthProperty) {
                Reload();
            }
        }

        /// <summary>
        /// A missing (or half-written) file is looked for a few more times: content being installed shows up in lists
        /// before its images are there.
        /// </summary>
        private void RetryLater(int id, int attempt) {
            if (attempt >= 5) return;
            DispatcherTimer.RunOnce(() => {
                if (id == _loadId && Source == null && _attached) Reload(attempt + 1);
            }, TimeSpan.FromSeconds(1 << attempt));
        }

        private bool _attached;

        private void Reload(int attempt = 0) {
            var id = Interlocked.Increment(ref _loadId);
            var filename = Filename;
            var width = DecodeWidth;
            if (string.IsNullOrEmpty(filename)) {
                Source = null;
                return;
            }

            if (Cache.TryGet(filename, width, out var cached)) {
                Source = cached;
                return;
            }

            Source = null;
            Task.Run(() => Load(filename, width)).ContinueWith(t => {
                if (t.Result != null) Cache.Add(filename, width, t.Result);
                if (id != _loadId) return;
                Source = t.Result;
                if (t.Result == null) RetryLater(id, attempt);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static Bitmap Load(string filename, int width) {
            try {
                if (!File.Exists(filename)) return null;
                using (var stream = File.OpenRead(filename)) {
                    return width > 0 ? Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.HighQuality) : new Bitmap(stream);
                }
            } catch (Exception) {
                // Not a format Skia reads; let Magick.NET convert it.
                try {
                    var image = FirstFloor.ModernUI.Windows.Controls.BetterImage.LoadBitmapSourceFromFilename(filename, width);
                    if (image.ImageSource is System.Windows.Media.Imaging.EncodedBitmapSource encoded) {
                        using (var stream = encoded.OpenStream()) {
                            return width > 0 ? Bitmap.DecodeToWidth(stream, width, BitmapInterpolationMode.HighQuality) : new Bitmap(stream);
                        }
                    }
                } catch (Exception) {
                    // Broken image
                }
                return null;
            }
        }

        /// <summary>Drops cached images under a folder (after rewriting files there); images on screen from it reload.</summary>
        public static void Forget(string folder) {
            if (string.IsNullOrEmpty(folder)) return;
            Cache.Forget(folder);
            Forgotten?.Invoke(folder);
        }

        private static event Action<string> Forgotten;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
            base.OnAttachedToVisualTree(e);
            Forgotten += OnForgotten;
            _attached = true;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
            Forgotten -= OnForgotten;
            _attached = false;
            base.OnDetachedFromVisualTree(e);
        }

        private void OnForgotten(string folder) {
            if (Filename?.StartsWith(folder, StringComparison.Ordinal) == true) Reload();
        }

        /// <summary>Least-recently-used cache, limited by decoded size.</summary>
        private static class Cache {
            private const long MaxBytes = 192L * 1024 * 1024;
            private static readonly LinkedList<(string Key, Bitmap Bitmap, long Size)> Order = new LinkedList<(string, Bitmap, long)>();
            private static readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bitmap, long Size)>> Items
                    = new Dictionary<string, LinkedListNode<(string, Bitmap, long)>>();
            private static long _total;

            private static string Key(string filename, int width) => width + "|" + filename;

            public static bool TryGet(string filename, int width, out Bitmap bitmap) {
                if (Items.TryGetValue(Key(filename, width), out var node)) {
                    Order.Remove(node);
                    Order.AddFirst(node);
                    bitmap = node.Value.Bitmap;
                    return true;
                }
                bitmap = null;
                return false;
            }

            /// <summary>Drops images under a folder, so files rewritten there (new previews) are read again.</summary>
            public static void Forget(string folder) {
                foreach (var node in Items.Values.Where(x => x.Value.Key.Substring(x.Value.Key.IndexOf('|') + 1)
                        .StartsWith(folder, StringComparison.Ordinal)).ToList()) {
                    Order.Remove(node);
                    Items.Remove(node.Value.Key);
                    _total -= node.Value.Size;
                }
            }

            public static void Add(string filename, int width, Bitmap bitmap) {
                var key = Key(filename, width);
                if (Items.ContainsKey(key)) return;
                var size = (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4;
                Items[key] = Order.AddFirst((key, bitmap, size));
                _total += size;
                while (_total > MaxBytes && Order.Count > 1) {
                    var last = Order.Last;
                    Order.RemoveLast();
                    Items.Remove(last.Value.Key);
                    _total -= last.Value.Size;
                    // Not disposed: an Image elsewhere may still show it; the GC frees it once unused.
                }
            }
        }
    }
}
