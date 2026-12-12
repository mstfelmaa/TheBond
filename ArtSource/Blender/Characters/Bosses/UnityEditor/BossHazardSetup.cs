// TEMPORARY batch-mode helper (3D ART, bosses & hazards task). Copy into Assets/Models/Characters/Bosses/Editor/,
// run  Unity -batchmode -projectPath . -executeMethod BossHazardSetup.Run  and delete the copy (+ .meta) afterwards.
// Sets texture import types, builds the URP Lit materials, remaps the FBX material slots, verifies every model
// (identity root, child names/transforms, size, facing, UVs, URP materials) and renders the previews.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BossHazardSetup
{
    const string B = "Assets/Models/Characters/Bosses/";
    const string BM = B + "Materials/";
    const string BT = B + "Textures/";
    const string H = "Assets/Models/Environment/Hazards/";
    const string HM = H + "Materials/";
    const string HT = H + "Textures/";
    const string Operative = "Assets/Models/Characters/Animated/CHR_Anim_Operative.fbx";
    static readonly StringBuilder Log = new StringBuilder();
    static int errors;
    static string OutDir => System.Environment.GetEnvironmentVariable("BH_OUT") ?? "Temp/BossHazard";
    static string BossPrev => System.Environment.GetEnvironmentVariable("BH_BOSS_PREV") ?? "Temp/BossHazard/boss";
    static string HazPrev => System.Environment.GetEnvironmentVariable("BH_HAZ_PREV") ?? "Temp/BossHazard/haz";
    static void L(string s) { Log.AppendLine(s); Debug.Log("[BossHazard] " + s); }
    static void Fail(string s) { errors++; L("FAIL: " + s); }

    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(OutDir); Directory.CreateDirectory(BossPrev); Directory.CreateDirectory(HazPrev);
            AssetDatabase.Refresh();
            Directory.CreateDirectory(BM); Directory.CreateDirectory(HM);
            AssetDatabase.Refresh();
            Textures();
            var mats = Materials();
            AssetDatabase.SaveAssets();
            Models(mats);
            AssetDatabase.SaveAssets();
            Verify();
        }
        catch (System.Exception e) { Fail(e.ToString()); }
        L(errors == 0 ? "RESULT: PASS" : $"RESULT: {errors} FAILURES");
        File.WriteAllText(Path.Combine(OutDir, "report.txt"), Log.ToString());
        EditorApplication.Exit(errors == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------ textures
    static void Tex(string path, bool normal, bool srgb, int max)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti == null) { Fail("missing texture " + path); return; }
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !normal && srgb;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.maxTextureSize = max;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.SaveAndReimport();
    }
    static void Textures()
    {
        foreach (var (dir, names) in new[] {
            (BT, new[] { "T_Boss_Carapace", "T_Boss_Mech", "T_Boss_Replica_Coat", "T_Boss_Replica_Gear" }),
            (HT, new[] { "T_Haz_Concrete", "T_Haz_Steel", "T_Haz_Chevron" }) })
            foreach (var n in names)
            {
                foreach (var (suffix, normal, srgb) in new[] { ("_BaseColor", false, true), ("_Normal", true, false), ("_MetalSmooth", false, false) })
                {
                    var p = dir + n + suffix + ".png";
                    if (File.Exists(p)) Tex(p, normal, srgb, 2048);
                }
            }
    }

    // ------------------------------------------------------------------ materials
    static Texture2D T(string p)
    {
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        if (t == null) Fail("texture not loaded " + p);
        return t;
    }
    static Color Hdr(float r, float g, float b, float k) => new Color(r * k, g * k, b * k, 1f);
    static Material Lit(string path, Color baseCol, float metal, float smooth, Texture2D baseMap = null,
        Texture2D normal = null, float normalScale = 1f, Texture2D metalSmooth = null, float tiling = 1f, Color? emission = null)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetFloat("_Surface", 0); m.SetFloat("_Cull", 2);
        m.SetColor("_BaseColor", baseCol);
        m.SetTexture("_BaseMap", baseMap);
        m.SetTextureScale("_BaseMap", Vector2.one * tiling);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        m.SetTexture("_BumpMap", normal);
        m.SetFloat("_BumpScale", normalScale);
        if (normal) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", metalSmooth);
        if (metalSmooth) m.EnableKeyword("_METALLICSPECGLOSSMAP"); else m.DisableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_SmoothnessTextureChannel", 0);
        m.SetTexture("_EmissionMap", null);
        if (emission.HasValue)
        {
            m.SetColor("_EmissionColor", emission.Value);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
        EditorUtility.SetDirty(m);
        return m;
    }
    static Dictionary<string, Material> Materials()
    {
        var d = new Dictionary<string, Material>
        {
            {"Boss_Carapace", Lit(BM + "M_Boss_Carapace.mat", Color.white, 1f, 1f, T(BT + "T_Boss_Carapace_BaseColor.png"),
                T(BT + "T_Boss_Carapace_Normal.png"), 1f, T(BT + "T_Boss_Carapace_MetalSmooth.png"))},
            {"Boss_MechJoint", Lit(BM + "M_Boss_MechJoint.mat", new Color(0.035f, 0.036f, 0.041f), 0.65f, 0.48f, null,
                T(BT + "T_Boss_Mech_Normal.png"), 0.8f, null, 2f)},
            {"Boss_Fang", Lit(BM + "M_Boss_Fang.mat", new Color(0.62f, 0.6f, 0.56f), 1f, 0.72f)},
            {"Boss_Debris", Lit(BM + "M_Boss_Debris.mat", new Color(0.78f, 0.66f, 0.5f), 0f, 1f, T(HT + "T_Haz_Concrete_BaseColor.png"),
                T(HT + "T_Haz_Concrete_Normal.png"), 1f, T(HT + "T_Haz_Concrete_MetalSmooth.png"))},
            {"Boss_CoreAmber", Lit(BM + "M_Boss_CoreAmber.mat", new Color(1f, 0.45f, 0.08f), 0f, 0.7f, emission: Hdr(1f, 0.36f, 0.04f, 2.2f))},
            {"Boss_OpticCrimson", Lit(BM + "M_Boss_OpticCrimson.mat", new Color(1f, 0.06f, 0.04f), 0f, 0.85f, emission: Hdr(1f, 0.035f, 0.025f, 2.6f))},
            {"Haz_Concrete", Lit(HM + "M_Haz_Concrete.mat", Color.white, 1f, 1f, T(HT + "T_Haz_Concrete_BaseColor.png"),
                T(HT + "T_Haz_Concrete_Normal.png"), 1f, T(HT + "T_Haz_Concrete_MetalSmooth.png"))},
            {"Haz_Steel", Lit(HM + "M_Haz_Steel.mat", Color.white, 1f, 1f, T(HT + "T_Haz_Steel_BaseColor.png"),
                T(HT + "T_Haz_Steel_Normal.png"), 1f, T(HT + "T_Haz_Steel_MetalSmooth.png"), 2f)},
            {"Haz_Chevron", Lit(HM + "M_Haz_Chevron.mat", Color.white, 1f, 1f, T(HT + "T_Haz_Chevron_BaseColor.png"),
                T(HT + "T_Haz_Chevron_Normal.png"), 1f, T(HT + "T_Haz_Chevron_MetalSmooth.png"))},
            {"Haz_Rubber", Lit(HM + "M_Haz_Rubber.mat", new Color(0.025f, 0.025f, 0.027f), 0f, 0.3f)},
            {"Haz_AmberGlow", Lit(HM + "M_Haz_AmberGlow.mat", new Color(1f, 0.5f, 0.08f), 0f, 0.7f, emission: Hdr(1f, 0.4f, 0.05f, 2.2f))},
            {"Haz_LaserRed", Lit(HM + "M_Haz_LaserRed.mat", new Color(1f, 0.08f, 0.05f), 0f, 0.9f, emission: Hdr(1f, 0.05f, 0.03f, 3.2f))},
        };
        // Dark Mirror replica set for CHR_Anim_Operative's slots (swapped at runtime/prefab level by Integration/Combat)
        Lit(BM + "M_Boss_Replica_Coat.mat", Color.white, 1f, 1f, T(BT + "T_Boss_Replica_Coat_BaseColor.png"),
            T(BT + "T_Boss_Replica_Coat_Normal.png"), 0.6f, T(BT + "T_Boss_Replica_Coat_MetalSmooth.png"), 4f);
        Lit(BM + "M_Boss_Replica_Gear.mat", Color.white, 0.25f, 0.62f, T(BT + "T_Boss_Replica_Gear_BaseColor.png"),
            T(BT + "T_Boss_Replica_Gear_Normal.png"), 0.5f, null, 8f);
        Lit(BM + "M_Boss_Replica_Accent.mat", new Color(0.85f, 0.1f, 0.04f), 0.8f, 0.75f, emission: Hdr(1f, 0.14f, 0.03f, 1.6f));
        return d;
    }

    static readonly string[] BossModels = { "CHR_Boss_SandWorm", "CHR_Boss_CyberSpider" };
    static readonly string[] HazModels = { "ENV_LaserEmitter_1x2", "ENV_DestructibleBarricade_4x2", "ENV_SlidingBarrier_4x2" };
    static string ModelPath(string n) => (n.StartsWith("CHR_") ? B : H) + n + ".fbx";

    static void Models(Dictionary<string, Material> mats)
    {
        foreach (var n in BossModels.Concat(HazModels))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath(n));
            if (mi == null) { Fail("missing model " + n); continue; }
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
            mi.globalScale = 1f; mi.useFileScale = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var kv in mats)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            mi.SaveAndReimport();
        }
    }

    // ------------------------------------------------------------------ verification
    static string V(Vector3 v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";
    static Bounds MeshBounds(GameObject root)
    {
        bool any = false; var b = new Bounds();
        void Add(Vector3 w) { if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w); }
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var m = new Mesh(); smr.BakeMesh(m, true);
            foreach (var v in m.vertices) Add(smr.transform.localToWorldMatrix.MultiplyPoint3x4(v));
            Object.DestroyImmediate(m);
        }
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            foreach (var v in mf.sharedMesh.vertices) Add(mf.transform.localToWorldMatrix.MultiplyPoint3x4(v));
        return b;
    }
    static Vector3 SubmeshCenter(GameObject root, string matName)
    {
        var pts = new List<Vector3>();
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
        {
            var mesh = mr.GetComponent<MeshFilter>().sharedMesh; var vs = mesh.vertices;
            for (int s = 0; s < mesh.subMeshCount && s < mr.sharedMaterials.Length; s++)
                if (mr.sharedMaterials[s] && mr.sharedMaterials[s].name == matName)
                    foreach (var i in mesh.GetTriangles(s)) pts.Add(mr.transform.TransformPoint(vs[i]));
        }
        return pts.Count == 0 ? new Vector3(float.NaN, 0, 0) : pts.Aggregate(Vector3.zero, (a, p) => a + p) / pts.Count;
    }

    struct Spec { public string name; public Vector3 size; public string[] children; public System.Func<GameObject, (bool, string)> facing; }

    static void Verify()
    {
        var specs = new[]
        {
            new Spec { name = "CHR_Boss_SandWorm", size = new Vector3(float.NaN, 2.8f, 4.5f), children = new[] { "BodySegments", "Head", "Head/Jaws" },
                facing = g => { var j = g.transform.Find("Head/Jaws").position; return (j.z > 1f, "Jaws at " + V(j)); } },
            new Spec { name = "CHR_Boss_CyberSpider", size = new Vector3(2.6f, 1.6f, float.NaN),
                children = new[] { "Torso", "Leg_L1", "Leg_L2", "Leg_L3", "Leg_R1", "Leg_R2", "Leg_R3" },
                facing = g => { var o = SubmeshCenter(g, "M_Boss_OpticCrimson"); var l1 = g.transform.Find("Leg_L1").localPosition;
                    var lens = SubmeshCenter(g.transform.Find("Torso").gameObject, "M_Boss_OpticCrimson");
                    return (l1.x < 0 && l1.z > 0, $"Leg_L1 at {V(l1)} (left = -X, front = +Z)"); } },
            new Spec { name = "ENV_LaserEmitter_1x2", size = new Vector3(1f, 2.2f, 1f), children = new[] { "Base", "Head" },
                facing = g => { var c = SubmeshCenter(g, "M_Haz_LaserRed"); return (c.z > 0.35f, "lens centre " + V(c)); } },
            new Spec { name = "ENV_DestructibleBarricade_4x2", size = new Vector3(4f, 1.8f, 0.92f),
                children = new[] { "Chunk_L", "Chunk_M", "Chunk_R", "WeakPoints" },
                facing = g => { var l = g.transform.Find("Chunk_L").localPosition; return (l.x < 0, "Chunk_L at " + V(l)); } },
            new Spec { name = "ENV_SlidingBarrier_4x2", size = new Vector3(4f, 2.1f, 0.8f), children = new[] { "Rail", "Gate" },
                facing = g => { var gt = g.transform.Find("Gate").localPosition; return (Mathf.Abs(gt.y - 0.18f) < 0.01f, "Gate pivot " + V(gt)); } },
        };
        Stage();
        foreach (var sp in specs)
        {
            var path = ModelPath(sp.name);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) { Fail("cannot load " + path); continue; }
            var g = (GameObject)Object.Instantiate(asset);
            g.name = sp.name;
            L($"== {sp.name}  guid={AssetDatabase.AssetPathToGUID(path)}");
            var rt = asset.transform;
            bool rootId = rt.localPosition == Vector3.zero && rt.localRotation == Quaternion.identity && rt.localScale == Vector3.one;
            L($"  root transform identity={rootId}"); if (!rootId) Fail(sp.name + " root transform not identity");
            foreach (var c in sp.children)
            {
                var t = g.transform.Find(c);
                if (!t) { Fail($"{sp.name} missing child {c}"); continue; }
                bool clean = Quaternion.Angle(t.localRotation, Quaternion.identity) < 0.01f && (t.localScale - Vector3.one).magnitude < 1e-4f;
                L($"  child {c} pos={V(t.localPosition)} rotIdentity/scale1={clean}");
                if (!clean) Fail($"{sp.name}/{c} has rotation or scale");
            }
            int tris = 0;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                tris += m.triangles.Length / 3;
                bool uv = m.uv != null && m.uv.Length == m.vertexCount && m.vertexCount > 0;
                bool nt = m.normals.Length == m.vertexCount && m.tangents.Length == m.vertexCount;
                L($"  mesh {mf.name}: verts={m.vertexCount} tris={m.triangles.Length / 3} submeshes={m.subMeshCount} uv0={uv} normals+tangents={nt}");
                if (!uv) Fail($"{sp.name}/{mf.name} has no UVs");
            }
            L($"  total tris={tris}");
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    var sh = m ? m.shader.name : "<null>";
                    bool good = m && m.shader.isSupported && sh == "Universal Render Pipeline/Lit" && AssetDatabase.GetAssetPath(m).EndsWith(".mat");
                    L($"  {r.name} -> {(m ? m.name : "<null>")} [{sh}] {(good ? "" : "<-- BAD")}");
                    if (!good) Fail($"{sp.name} material {(m ? m.name : "<null>")}");
                }
            var b = MeshBounds(g);
            L($"  bounds min={V(b.min)} max={V(b.max)} size={V(b.size)} centreXZ=({b.center.x:F3}, {b.center.z:F3})");
            if (b.min.y < -0.005f || b.min.y > 0.02f) Fail(sp.name + " not standing on y=0");
            for (int a = 0; a < 3; a++)
                if (!float.IsNaN(sp.size[a]) && Mathf.Abs(b.size[a] - sp.size[a]) > 0.08f) Fail($"{sp.name} size axis {a} = {b.size[a]:F3}, expected ~{sp.size[a]}");
            var (ok, msg) = sp.facing(g);
            L($"  orientation check: {msg} -> {(ok ? "ok" : "WRONG")}"); if (!ok) Fail(sp.name + " orientation");
            var dir = sp.name.StartsWith("CHR_") ? BossPrev : HazPrev;
            float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
            Render(g, Path.Combine(dir, sp.name + "_45deg.png"), Cam45(b), big * 0.62f, 1024);
            Render(g, Path.Combine(dir, sp.name + "_front.png"), (b.center + new Vector3(0.9f, 0.4f, 6f), b.center), big * 0.6f, 768);
            Render(g, Path.Combine(dir, sp.name + "_side.png"), (b.center + new Vector3(-6f, 0.5f, 0f), b.center), big * 0.6f, 768);
            Object.DestroyImmediate(g);
        }
        Replica();
    }

    static void Replica()
    {
        var swap = new Dictionary<string, string>
        {
            {"M_Anim_Op_Coat", "M_Boss_Replica_Coat"}, {"M_Anim_Op_Gear", "M_Boss_Replica_Gear"},
            {"M_Anim_Op_Undersuit", "M_Boss_Replica_Gear"}, {"M_Anim_Op_SteelTrim", "M_Boss_Replica_Accent"},
        };
        var op = AssetDatabase.LoadAssetAtPath<GameObject>(Operative);
        if (!op) { Fail("operative not found"); return; }
        var orig = (GameObject)Object.Instantiate(op);
        var rep = (GameObject)Object.Instantiate(op);
        orig.transform.position = new Vector3(-0.55f, 0, 0);
        rep.transform.position = new Vector3(0.55f, 0, 0);
        int swapped = 0;
        foreach (var r in rep.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            L("  operative slots: " + string.Join(", ", ms.Select(m => m ? m.name : "<null>")));
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] && swap.TryGetValue(ms[i].name, out var t))
                {
                    var nm = AssetDatabase.LoadAssetAtPath<Material>(BM + t + ".mat");
                    if (!nm || nm.shader.name != "Universal Render Pipeline/Lit" || !nm.shader.isSupported) Fail("replica material " + t);
                    ms[i] = nm; swapped++;
                }
            r.sharedMaterials = ms;
        }
        L($"== Replica: swapped {swapped} slots on an instance of CHR_Anim_Operative (asset untouched)");
        if (swapped < 3) Fail("replica swap found too few operative slots");
        var both = new GameObject("pair"); orig.transform.parent = both.transform; rep.transform.parent = both.transform;
        var b = MeshBounds(both);
        Render(both, Path.Combine(BossPrev, "BossReplica_vs_Operative_front.png"), (b.center + new Vector3(0.6f, 0.3f, 5f), b.center), 1.15f, 1024);
        Render(both, Path.Combine(BossPrev, "BossReplica_vs_Operative_45deg.png"), Cam45(b), 1.3f, 1024);
        Object.DestroyImmediate(both);
    }

    // ------------------------------------------------------------------ rendering
    static GameObject floorGo; static Light keyLight;
    static Color bgColor = new Color(0.05f, 0.055f, 0.065f);
    static void Stage()
    {
        floorGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floorGo.transform.localScale = new Vector3(3, 1, 3);
        var fm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        fm.SetColor("_BaseColor", new Color(0.035f, 0.037f, 0.042f)); fm.SetFloat("_Smoothness", 0.55f);
        floorGo.GetComponent<Renderer>().sharedMaterial = fm;
        var lg = new GameObject("Key"); keyLight = lg.AddComponent<Light>();
        keyLight.type = LightType.Directional; keyLight.intensity = 1.6f; keyLight.shadows = LightShadows.Soft;
        keyLight.color = new Color(1f, 0.97f, 0.92f);
        lg.transform.rotation = Quaternion.Euler(50, 150, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.32f, 0.33f, 0.38f);
    }
    static float Tone(float x)
    {
        x = Mathf.Max(0f, x) * 1.15f;
        float y = Mathf.Clamp01((x * (2.51f * x + 0.03f)) / (x * (2.43f * x + 0.59f) + 0.14f));
        return Mathf.LinearToGammaSpace(y);
    }
    static (Vector3, Vector3) Cam45(Bounds b) =>
        (b.center + (Quaternion.Euler(0, 25, 0) * Vector3.forward) * 8f + Vector3.up * 8f, b.center);
    static void Render(GameObject inst, string file, (Vector3 pos, Vector3 target) cam, float orthoSize, int size)
    {
        var proxies = new List<GameObject>();
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var m = new Mesh(); smr.BakeMesh(m, true);
            var p = new GameObject("proxy");
            p.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            p.AddComponent<MeshFilter>().sharedMesh = m;
            p.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            smr.enabled = false; proxies.Add(p);
        }
        var camGo = new GameObject("VerifyCam"); var c = camGo.AddComponent<Camera>();
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = bgColor;
        c.orthographic = true; c.orthographicSize = orthoSize; c.nearClipPlane = 0.05f; c.farClipPlane = 60f; c.allowHDR = true;
        camGo.transform.position = cam.pos; camGo.transform.LookAt(cam.target);
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
        c.targetTexture = rt; c.Render();
        RenderTexture.active = rt;
        var hdr = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
        hdr.ReadPixels(new Rect(0, 0, size, size), 0, 0); hdr.Apply();
        var px = hdr.GetPixels();
        for (int i = 0; i < px.Length; i++) { var o = px[i]; px[i] = new Color(Tone(o.r), Tone(o.g), Tone(o.b), 1f); }
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null; c.targetTexture = null;
        Object.DestroyImmediate(hdr); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo);
        foreach (var p in proxies) { Object.DestroyImmediate(p.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(p); }
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.enabled = true;
        L("  render " + Path.GetFileName(file));
    }
}
