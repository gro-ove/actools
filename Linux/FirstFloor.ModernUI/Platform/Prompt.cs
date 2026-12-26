using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FirstFloor.ModernUI.Platform;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Dialogs {
    /// <summary>Everything Prompt.Show() was asked for, handed to the UI host as one object.</summary>
    public sealed class PromptRequest {
        public string Description { get; set; }
        public string Title { get; set; }
        public string DefaultValue { get; set; } = "";
        public string Placeholder { get; set; }
        public string ToolTip { get; set; }
        public bool Multiline { get; set; }
        public bool PasswordMode { get; set; }
        public bool Required { get; set; }
        public int MaxLength { get; set; } = -1;
        public IReadOnlyList<string> Suggestions { get; set; }
        public bool SuggestionsFixed { get; set; }
        public string Comment { get; set; }
        public Func<string, Task<IEnumerable<string>>> SuggestionsCallback { get; set; }

        /// <summary>Returns an error message for an invalid value, or null if it’s fine.</summary>
        public Func<string, Task<string>> VerificationCallback { get; set; }

        public bool SuggestionsAsList { get; set; }
        public object ExtraContent { get; set; }
    }

    // Linux version of Dialogs/Prompt.xaml.cs: same Show()/ShowAsync() signatures, shown through UiHost.
    public static class Prompt {
        private static PromptRequest Create(string description, string title, string defaultValue, string placeholder, string toolTip,
                bool multiline, bool passwordMode, bool required, int maxLength, IEnumerable<string> suggestions, bool suggestionsFixed,
                string comment, Func<string, Task<IEnumerable<string>>> suggestionsCallback, Func<string, Task<string>> verificationCallback,
                bool suggestionsAsList, object extraContent) {
            if (passwordMode && suggestions != null) throw new ArgumentException(@"Can’t have suggestions with password mode");
            if (passwordMode && multiline) throw new ArgumentException(@"Can’t use multiline input area with password mode");
            if (suggestions != null && multiline) throw new ArgumentException(@"Can’t use multiline input area with suggestions");
            return new PromptRequest {
                Description = description,
                Title = title,
                DefaultValue = defaultValue ?? "",
                Placeholder = placeholder,
                ToolTip = toolTip,
                Multiline = multiline,
                PasswordMode = passwordMode,
                Required = required,
                MaxLength = maxLength,
                Suggestions = suggestions?.ToList(),
                SuggestionsFixed = suggestionsFixed,
                Comment = comment,
                SuggestionsCallback = suggestionsCallback,
                VerificationCallback = verificationCallback,
                SuggestionsAsList = suggestionsAsList,
                ExtraContent = extraContent
            };
        }

        private static string Trim(string result, int maxLength) {
            return maxLength != -1 && result?.Length > maxLength ? result.Substring(0, maxLength) : result;
        }

        [CanBeNull]
        public static string Show(string description, string title, string defaultValue = "", string placeholder = null, string toolTip = null,
                bool multiline = false, bool passwordMode = false, bool required = false, int maxLength = -1, IEnumerable<string> suggestions = null,
                bool suggestionsFixed = false, string comment = null,
                Func<string, Task<IEnumerable<string>>> suggestionsCallback = null, Func<string, Task<string>> verificationCallback = null,
                bool suggestionsAsList = false, object extraContent = null) {
            var request = Create(description, title, defaultValue, placeholder, toolTip, multiline, passwordMode, required, maxLength, suggestions,
                    suggestionsFixed, comment, suggestionsCallback, verificationCallback, suggestionsAsList, extraContent);
            var result = ActionExtension.InvokeInMainThread(() => UiHost.Current.ShowPromptAsync(request, CancellationToken.None))
                    .GetAwaiter().GetResult();
            return Trim(result, maxLength);
        }

        [ItemCanBeNull]
        public static async Task<string> ShowAsync(string description, string title, string defaultValue = "", string placeholder = null, string toolTip = null,
                bool multiline = false, bool passwordMode = false, bool required = false, int maxLength = -1, IEnumerable<string> suggestions = null,
                bool suggestionsFixed = false, string comment = null,
                Func<string, Task<IEnumerable<string>>> suggestionsCallback = null, Func<string, Task<string>> verificationCallback = null,
                bool suggestionsAsList = false, CancellationToken cancellation = default, object extraContent = null) {
            var request = Create(description, title, defaultValue, placeholder, toolTip, multiline, passwordMode, required, maxLength, suggestions,
                    suggestionsFixed, comment, suggestionsCallback, verificationCallback, suggestionsAsList, extraContent);
            try {
                var result = await await ActionExtension.InvokeInMainThreadAsync<Task<string>>(() => UiHost.Current.ShowPromptAsync(request, cancellation));
                return Trim(result, maxLength);
            } catch (Exception e) when (e.IsCanceled()) {
                return null;
            }
        }
    }
}
