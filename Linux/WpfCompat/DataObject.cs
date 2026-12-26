namespace System.Windows {
    /// <summary>Linux stand-in for WPF’s IDataObject (drag-and-drop and clipboard payloads).</summary>
    public interface IDataObject {
        object GetData(string format);
        object GetData(Type format);
        object GetData(string format, bool autoConvert);
        bool GetDataPresent(string format);
        bool GetDataPresent(Type format);
        string[] GetFormats();
        void SetData(string format, object data);
        void SetData(object data);
    }

    public class DataObject : IDataObject {
        private readonly Collections.Generic.Dictionary<string, object> _data = new Collections.Generic.Dictionary<string, object>();

        public DataObject() { }

        public DataObject(string format, object data) {
            SetData(format, data);
        }

        public object GetData(string format) => _data.TryGetValue(format, out var v) ? v : null;
        public object GetData(Type format) => GetData(format.FullName);
        public object GetData(string format, bool autoConvert) => GetData(format);
        public bool GetDataPresent(string format) => _data.ContainsKey(format);
        public bool GetDataPresent(Type format) => GetDataPresent(format.FullName);
        public string[] GetFormats() => new Collections.Generic.List<string>(_data.Keys).ToArray();
        public void SetData(string format, object data) => _data[format] = data;
        public void SetData(object data) => SetData(data.GetType().FullName, data);
    }

    public static class DataFormats {
        public const string FileDrop = "FileDrop";
        public const string Text = "Text";
        public const string UnicodeText = "UnicodeText";
        public const string Html = "HTML Format";
    }
}
