using System;
using System.IO;
using AcManager.Tools.Helpers;
using AcManager.Tools.Miscellaneous;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using ImageMagick;
using JetBrains.Annotations;
using MoonSharp.Interpreter;

namespace AcManager.Tools.Objects {
    // Linux versions of the race-texture helpers that render with WPF on Windows (CarObject.Extra.cs and
    // CarObject.Extra.CmTexturesScript.cs).
    public sealed partial class CarObject {
        /// <summary>Applies a texture effect (“grayscale”, “invert”, “color:#RRGGBB”, “invertKeepColor”) with Magick.NET.</summary>
        [NotNull]
        private byte[] PrepareTexture(string filename, string textureEffect) {
            if (textureEffect == null) return File.ReadAllBytes(filename);

            var s = textureEffect.Split(':');
            using var image = new MagickImage(filename);
            switch (s[0].ToLowerInvariant()) {
                case "grayscale":
                    image.Grayscale();
                    break;
                case "invert":
                    image.Negate(Channels.RGB);
                    break;
                case "color":
                case "colour":
                    // Every pixel becomes the colour; alpha stays (like OverlayColorEffect).
                    var color = s.Length > 1 ? s[1].ToColor() : null;
                    var c = color ?? System.Windows.Media.Colors.White;
                    image.Evaluate(Channels.Red, EvaluateOperator.Set, Quantum.Max * c.R / 255d);
                    image.Evaluate(Channels.Green, EvaluateOperator.Set, Quantum.Max * c.G / 255d);
                    image.Evaluate(Channels.Blue, EvaluateOperator.Set, Quantum.Max * c.B / 255d);
                    break;
                case "invertkeepcolor":
                case "invertkeepcolors":
                case "invertkeepcolour":
                case "invertkeepcolours":
                    // Invert brightness, keep hue: negate, then turn the hue by 180°.
                    image.Negate(Channels.RGB);
                    image.Modulate(new Percentage(100), new Percentage(100), new Percentage(0));
                    break;
                default:
                    return File.ReadAllBytes(filename);
            }
            return image.ToByteArray(MagickFormat.Png32);
        }

        private static bool _scriptRegistered;

        /// <summary>
        /// CM’s textures scripts (ui/cm_textures.lua: a texture with text, images, the weather icon and the track outline,
        /// saved into the skins before a race), drawn with Magick.NET where CM lays out WPF panels. See
        /// <see cref="CmTexturesScriptCanvas"/> for how the layout maps.
        /// </summary>
        private void RunCmTexturesScript(string script, [CanBeNull] ExtraDataProvider data, [NotNull] RaceTexturesContext texturesContext,
                [NotNull] Action<string, byte[]> saveCallback) {
            if (!_scriptRegistered) {
                _scriptRegistered = true;
                UserData.RegisterType<CmTexturesScriptCanvas>();
                UserData.RegisterType<RaceTexturesContext>();
            }

            var state = LuaHelper.GetExtended();
            if (state == null) {
                NonfatalError.NotifyBackground("Can’t run car textures script", "Lua interpreter failed to initialize.");
                return;
            }

            state.Globals[@"Stretch"] = LuaHelper.ToMoonSharp<CmTexturesScriptCanvas.StretchMode>();
            state.Globals[@"HorizontalAlignment"] = LuaHelper.ToMoonSharp<System.Windows.HorizontalAlignment>();
            state.Globals[@"VerticalAlignment"] = LuaHelper.ToMoonSharp<System.Windows.VerticalAlignment>();
            state.Globals[@"OverlayColor"] = new Func<string, string>(c => @"Color:" + c);
            state.Globals[@"Grayscale"] = new Func<string>(() => @"Grayscale");
            state.Globals[@"Invert"] = new Func<string>(() => @"Invert");
            state.Globals[@"InvertKeepColors"] = new Func<string>(() => @"InvertKeepColors");
            state.Globals[@"Texture"] = new Func<Table, CmTexturesScriptCanvas>(v =>
                    new CmTexturesScriptCanvas(v ?? new Table(state), data, texturesContext, saveCallback));
            state.Globals[@"NoTexture"] = new Action<string>(v => saveCallback(v, null));
            state.Globals[@"input"] = texturesContext;
            state.DoString(script);
        }
    }
}
