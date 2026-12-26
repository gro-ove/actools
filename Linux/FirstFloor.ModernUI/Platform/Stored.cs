using FirstFloor.ModernUI.Serialization;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Helpers {
    /// <summary>
    /// Linux version of Stored (Helpers/Stored.cs) without the WPF binding part: the static helpers for values kept
    /// in ValuesStorage.
    /// </summary>
    public static class Stored {
        [NotNull]
        public static StoredValue Get(string key, object defaultValue = null) {
            return StoredValue.Create(key, defaultValue);
        }

        [NotNull]
        public static StoredValue<T> Get<T>(string key, T defaultValue = default) {
            return StoredValue.Create(key, defaultValue).GetStrict(defaultValue);
        }

        [CanBeNull]
        public static string GetValue(string key, object defaultValue = null) {
            return StoredValue.Create(key, defaultValue).Value;
        }

        public static T GetValue<T>(string key, T defaultValue = default) {
            return StoredValue.Create(key, defaultValue).Value.As(defaultValue);
        }

        public static void SetValue(string key, string value) {
            StoredValue.Create(key, null).Value = value;
        }
    }
}
