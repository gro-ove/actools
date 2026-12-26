using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;

namespace FirstFloor.ModernUI.Windows.Controls {
    /// <summary>
    /// Linux version of BbCodeBlock (Windows/Controls/BbCodeBlock.cs). Here it is a plain data object — BbCode text plus
    /// a few display hints — that the Linux UI renders. The static helpers (encoding, link commands) behave the same.
    /// </summary>
    [Localizable(false)]
    public class BbCodeBlock {
        public enum AllowBbCodes {
            None,
            Limited,
            All
        }

        public string Text { get; set; }
        public string Placeholder { get; set; }
        public double FontSize { get; set; } = double.NaN;
        public FontWeight FontWeight { get; set; } = FontWeights.Normal;
        public VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Stretch;
        public HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Stretch;
        public TextWrapping TextWrapping { get; set; } = TextWrapping.Wrap;
        public EmojiSupport Mode { get; set; }
        public bool HighlightUrls { get; set; } = true;
        public bool AllowImages { get; set; } = true;
        public double MaxWidth { get; set; } = double.PositiveInfinity;

        public override string ToString() => Text ?? "";

        /// <summary>Links registered with <see cref="AddLinkCommand"/> run their command; other links open normally.</summary>
        public static readonly Dictionary<Uri, ICommand> LinkCommands = new Dictionary<Uri, ICommand>();

        public static ICommand LinkCommand { get; } = new AsyncCommand<string>(async p => {
            var uri = new Uri(p, UriKind.RelativeOrAbsolute);
            if (LinkCommands.TryGetValue(uri, out var command)) {
                await ExecuteCommandAsync(command, null);
                return;
            }

            if (uri.IsAbsoluteUri) {
                var original = uri.AbsoluteUri;
                var index = original.IndexOf('?');
                if (index != -1) {
                    var subUri = new Uri(original.Substring(0, index), UriKind.Absolute);
                    if (LinkCommands.TryGetValue(subUri, out command)) {
                        await ExecuteCommandAsync(command, uri.GetQueryParam("param"));
                        return;
                    }
                }
            }

            UiHost.Current.NavigateLink(uri);

            Task ExecuteCommandAsync(ICommand c, string param) {
                if (!c.CanExecute(param)) return Task.Delay(0);
                if (c is AsyncCommand asyncCommand) return asyncCommand.ExecuteAsync();
                if (c is AsyncCommand<string> asyncCommandT) return asyncCommandT.ExecuteAsync(param);
                c.Execute(param);
                return Task.Delay(0);
            }
        });

        public static string OptionEmojiCacheDirectory;
        public static string OptionImageCacheDirectory;
        public static Func<string, bool> OptionVerifyLocalImage;
        public static ICommand OptionFileNavigateCommand;

        public static string Encode(string value) {
            return value?.Replace("[", "\\[");
        }

        public static string Decode(string value) {
            return value?.Replace("\\[", "[");
        }

        public static string EncodeAttribute(string value) {
            return value == null ? null : "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        public static void AddLinkCommand(Uri key, ICommand value) {
            LinkCommands[key] = value;
        }
    }
}
