using System;
using System.Collections.Generic;
using System.Windows;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Dialogs {
    // Linux version of Dialogs/MessageDialog.cs: same public API, shown through UiHost instead of a ModernDialog.

    public class MessageDialogButton {
        public static readonly MessageDialogButton OK = new MessageDialogButton(MessageBoxButton.OK);
        public static readonly MessageDialogButton OKCancel = new MessageDialogButton(MessageBoxButton.OKCancel);
        public static readonly MessageDialogButton YesNoCancel = new MessageDialogButton(MessageBoxButton.YesNoCancel);
        public static readonly MessageDialogButton YesNo = new MessageDialogButton(MessageBoxButton.YesNo);

        private readonly MessageBoxButton? _type;
        private readonly MessageBoxResult _uacButton;

        public MessageDialogButton(MessageBoxButton type, MessageBoxResult uacButton = MessageBoxResult.None) {
            _type = type;
            _uacButton = uacButton;
        }

        public MessageDialogButton() { }

        private Dictionary<MessageBoxResult, string> _customButtons;

        public string this[MessageBoxResult key] {
            get => _customButtons.TryGetValue(key, out var v) ? v : null;
            set {
                if (_customButtons == null) {
                    _customButtons = new Dictionary<MessageBoxResult, string>();
                }
                _customButtons[key] = value;
            }
        }

        public static implicit operator MessageDialogButton(MessageBoxButton a) {
            return new MessageDialogButton(a);
        }

        /// <summary>Same buttons, in the same order, as the Windows version puts in the dialog.</summary>
        public IReadOnlyList<MessageDialogChoice> GetChoices() {
            var result = new List<MessageDialogChoice>();
            if (_customButtons != null) {
                foreach (var button in _customButtons) {
                    result.Add(new MessageDialogChoice(button.Key, button.Value, button.Key == MessageBoxResult.Cancel,
                            _uacButton != MessageBoxResult.None && button.Key == _uacButton));
                }
            }

            void Standard(MessageBoxResult key, string label) {
                if (_customButtons?.ContainsKey(key) != true) {
                    result.Add(new MessageDialogChoice(key, label, key == MessageBoxResult.Cancel || key == MessageBoxResult.No && _type == MessageBoxButton.YesNo,
                            _uacButton == key));
                }
            }

            switch (_type) {
                case MessageBoxButton.OK:
                    Standard(MessageBoxResult.OK, UiStrings.Ok);
                    break;
                case MessageBoxButton.OKCancel:
                    Standard(MessageBoxResult.OK, UiStrings.Ok);
                    Standard(MessageBoxResult.Cancel, UiStrings.Cancel);
                    break;
                case MessageBoxButton.YesNo:
                    Standard(MessageBoxResult.Yes, UiStrings.Yes);
                    Standard(MessageBoxResult.No, UiStrings.No);
                    break;
                case MessageBoxButton.YesNoCancel:
                    Standard(MessageBoxResult.Yes, UiStrings.Yes);
                    Standard(MessageBoxResult.No, UiStrings.No);
                    Standard(MessageBoxResult.Cancel, UiStrings.Cancel);
                    break;
                case null:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
            return result;
        }
    }

    public static class MessageDialog {
        private static MessageBoxResult ShowMessageInner(string text, string title, MessageDialogButton button,
                ShowMessageCallbacks doNotAskAgainLoadSave, Window owner = null) {
            var value = doNotAskAgainLoadSave?.Item1?.Invoke();
            if (value != null) return value.Value;

            var doNotAskAgain = doNotAskAgainLoadSave == null ? null : new DoNotAskAgain(button == MessageDialogButton.OK
                    ? UiStrings.MessageDialog_DontShowAgain : UiStrings.MessageDialog_DontAskAgain);
            var result = ActionExtension.InvokeInMainThread(() => UiHost.Current.ShowMessage(text ?? "", title, button.GetChoices(), doNotAskAgain));

            if (doNotAskAgain != null) {
                doNotAskAgainLoadSave.Item2.Invoke(doNotAskAgain.Checked ? result : (MessageBoxResult?)null);
            }

            return result;
        }

        public class ShowMessageCallbacks : Tuple<Func<MessageBoxResult?>, Action<MessageBoxResult?>> {
            public ShowMessageCallbacks(Func<MessageBoxResult?> load, Action<MessageBoxResult?> save) : base(load, save) { }
        }

        public static MessageBoxResult Show(string text, string title, MessageDialogButton button,
                ShowMessageCallbacks doNotAskAgainLoadSave, Window owner = null) {
            return ShowMessageInner(text, title, button, doNotAskAgainLoadSave, owner);
        }

        public static MessageBoxResult Show(string text, string title, MessageDialogButton button, Window owner = null) {
            return ShowMessageInner(text, title, button, null, owner);
        }

        public static MessageBoxResult Show(string text, string title, MessageDialogButton button, [NotNull] string doNotAskAgainKey, Window owner = null) {
            var key = $@"__doNotAskAgain:{doNotAskAgainKey}";
            return Show(text, title, button,
                    new ShowMessageCallbacks(() => ValuesStorage.Get<MessageBoxResult?>(key), k => {
                        if (!k.HasValue || k == MessageBoxResult.Cancel || k == MessageBoxResult.No) {
                            ValuesStorage.Remove(key);
                        } else {
                            ValuesStorage.Set(key, k.Value);
                        }
                    }), owner);
        }

        public static MessageBoxResult Show(string text) {
            return Show(text, "", MessageDialogButton.OK);
        }
    }
}
