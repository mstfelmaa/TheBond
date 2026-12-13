using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// The UI typeface: Electrolize (Google Fonts, SIL OFL 1.1, Assets/Resources/Fonts). Glyphs it lacks (for example
    /// the ellipsis in the approved script) come from the importer's fallback font names (Arial, Segoe UI Symbol).
    /// Falls back to Unity's built-in LegacyRuntime font if the asset is missing.
    /// </summary>
    public static class UiFont
    {
        public const string ResourcePath = "Fonts/Electrolize-Regular";
        static Font cached;

        public static Font Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<Font>(ResourcePath);
            if (cached == null) cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return cached;
        }
    }
}
