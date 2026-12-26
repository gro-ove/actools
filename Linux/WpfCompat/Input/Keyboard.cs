namespace System.Windows.Input {
    /// <summary>Linux stand-in for WPF’s Keyboard: the UI reports held modifier keys through <see cref="ModifiersProvider"/>.</summary>
    public static class Keyboard {
        public static Func<ModifierKeys> ModifiersProvider { get; set; }

        public static ModifierKeys Modifiers => ModifiersProvider?.Invoke() ?? ModifierKeys.None;
    }
}
