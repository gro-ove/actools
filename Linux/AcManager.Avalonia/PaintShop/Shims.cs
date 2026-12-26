// Stand-ins for the few DirectX-side types that CM’s paint shop code (AcManager/PaintShop and AcTools.Render’s paint shop
// models, linked unchanged) names. Values match the originals, so rules parse the same.

using System;

namespace SlimDX.DirectWrite {
    public enum FontWeight {
        Thin = 100, ExtraLight = 200, UltraLight = 200, Light = 300, Normal = 400, Regular = 400, Medium = 500, DemiBold = 600,
        SemiBold = 600, Bold = 700, ExtraBold = 800, UltraBold = 800, Black = 900, Heavy = 900, ExtraBlack = 950, UltraBlack = 950
    }

    public enum FontStyle {
        Normal = 0, Oblique = 1, Italic = 2
    }

    public enum FontStretch {
        Undefined = 0, UltraCondensed = 1, ExtraCondensed = 2, Condensed = 3, SemiCondensed = 4, Normal = 5, Medium = 5,
        SemiExpanded = 6, Expanded = 7, ExtraExpanded = 8, UltraExpanded = 9
    }
}

namespace AcTools.Render.Base.Sprites {
    [Flags]
    public enum TextAlignment {
        Top = 1, VerticalCenter = 2, Bottom = 4, Left = 8, HorizontalCenter = 16, Right = 32
    }
}

namespace AcTools.Render.Base {
    /// <summary>CM’s items pause the renderer while they change it (PaintableItem.UpdateOverride).</summary>
    public abstract class BaseRenderer {
        public bool IsPaused { get; set; }
    }
}
