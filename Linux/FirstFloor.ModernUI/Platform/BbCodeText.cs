using System.Text.RegularExpressions;

namespace FirstFloor.ModernUI.Platform {
    public static class BbCodeText {
        private static readonly Regex Tags = new Regex(
                @"\[/?(?:b|i|u|s|mono|url(?:=[^\]]*)?|img(?:=[^\]]*)?|ico(?:=[^\]]*)?|color(?:=[^\]]*)?|size(?:=[^\]]*)?)\]",
                RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>BbCode as plain text (tags removed, “\[” unescaped).</summary>
        public static string Strip(string text) {
            return Tags.Replace(text ?? "", "").Replace("\\[", "[");
        }
    }
}
