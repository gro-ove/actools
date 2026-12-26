// XAML-related attributes and base types that non-visual classes are decorated with. They do nothing on Linux.
namespace System.Windows.Markup {
    public abstract class MarkupExtension {
        public abstract object ProvideValue(IServiceProvider serviceProvider);
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public sealed class ContentPropertyAttribute : Attribute {
        public ContentPropertyAttribute() { }

        public ContentPropertyAttribute(string name) {
            Name = name;
        }

        public string Name { get; }
    }

    public interface IAddChild {
        void AddChild(object value);
        void AddText(string text);
    }
}

namespace System.Windows.Controls {
    /// <summary>Marks a separator in a list of options; the Linux UI draws it.</summary>
    public class Separator { }
}
