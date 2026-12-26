using System.Drawing;
using System.Windows.Media;
using JetBrains.Annotations;

namespace AcManager.Tools.Helpers {
    /// <summary>
    /// Linux version of IconManager (Helpers/IconManager.cs, which reads Windows shell icons). No icon is returned here;
    /// the Linux UI picks one from the icon theme by the file’s extension.
    /// </summary>
    public static class IconManager {
        [CanBeNull]
        public static ImageSource FindIconForFilename(string fileName, bool large) => null;

        [CanBeNull]
        public static ImageSource ToImageSource(this Icon icon) => null;
    }
}
