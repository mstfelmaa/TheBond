using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class CardArtImport
{
    public static void Run()
    {
        var sb = new StringBuilder(); int fails = 0, warns = 0;
        Application.logMessageReceived += (m, st, t) => { if (t == LogType.Warning && m.Contains("CardArt")) { warns++; sb.AppendLine("WARN " + m); } };
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/UI/CardArt" }))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 1024;
            ti.alphaIsTransparency = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            var spr = AssetDatabase.LoadAssetAtPath<Sprite>(p);
            bool ok = tex && spr && tex.width == 512 && tex.height == 768 && ti.textureType == TextureImporterType.Sprite && !ti.mipmapEnabled && ti.maxTextureSize == 1024 && ti.filterMode == FilterMode.Bilinear && ti.spriteImportMode == SpriteImportMode.Single;
            if (!ok) fails++;
            sb.AppendLine($"{(ok ? "OK  " : "FAIL")} {p} {tex?.width}x{tex?.height} sprite={(spr ? spr.rect.ToString() : "none")} guid={guid}");
        }
        sb.AppendLine($"RESULT fails={fails} warnings={warns}");
        File.WriteAllText(System.Environment.GetEnvironmentVariable("CARDS_OUT") ?? "Temp/cards.txt", sb.ToString());
        EditorApplication.Exit(fails == 0 ? 0 : 1);
    }
}
