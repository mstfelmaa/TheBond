// TEMPORARY batch-mode helper (CHARACTER ART, corpo/surreal task). Deleted with its .meta after the run.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

public static class CorpoSetup
{
    const string Chr = "Assets/Models/Characters/";
    const string Anim = Chr + "Animated/";
    const string Operative = Anim + "CHR_Anim_Operative.fbx";
    const string Partner = Chr + "CHR_Partner_SurrealCore.fbx";
    const string Lib = Anim + "AnimationLibrary_Unity_Standard.fbx";
    const string AM = Anim + "Materials/";
    const string AT = Anim + "Textures/";
    const string CM = Chr + "Materials/";
    const string CT = Chr + "Textures/";
    const long PrefabSmrFileId = -7210481515279417887;
    static readonly StringBuilder Log = new StringBuilder();
    static int errors;
    static string OutDir => System.Environment.GetEnvironmentVariable("ANIMSETUP_OUT") ?? "Temp/CorpoSetup";
    static string PreviewDir => System.Environment.GetEnvironmentVariable("PREVIEW_OUT") ?? "Temp/CorpoPreviews";
    static void L(string s) { Log.AppendLine(s); Debug.Log("[Corpo] " + s); }
    static void Fail(string s) { errors++; L("FAIL: " + s); }

    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(PreviewDir);
            AssetDatabase.Refresh();
            Textures();
            SetupOperative();
            SetupPartner();
            AssetDatabase.SaveAssets();
            Verify();
        }
        catch (System.Exception e) { Fail(e.ToString()); }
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
        ti.maxTextureSize = max;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.SaveAndReimport();
    }

    static void Textures()
    {
        Tex(AT + "T_Anim_Op_Coat_BaseColor.png", false, true, 2048);
        Tex(AT + "T_Anim_Op_Coat_Normal.png", true, false, 2048);
        Tex(AT + "T_Anim_Op_Coat_MetalSmooth.png", false, false, 1024);
        Tex(AT + "T_Anim_Op_Knit_Normal.png", true, false, 1024);
        Tex(AT + "T_Anim_Op_Leather_Normal.png", true, false, 1024);
        Tex(AT + "T_Anim_Op_Skin_BaseColor.png", false, true, 2048);
        Tex(AT + "T_Anim_Op_Skin_Normal.png", true, false, 2048);
        Tex(AT + "T_Anim_Op_Hair_BaseColor.png", false, true, 1024);
        Tex(AT + "T_Anim_Op_Hair_Normal.png", true, false, 1024);
        Tex(AT + "T_Anim_Op_Eye_BaseColor.png", false, true, 256);
        Tex(CT + "T_Chr_BrushedMetal_Normal.png", true, false, 1024);
    }

    // ------------------------------------------------------------------ materials
    static Texture2D T(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);

    static Material Lit(string path, Color baseCol, float metal, float smooth, Texture2D baseMap = null,
        Texture2D normal = null, float normalScale = 1f, Texture2D metalSmooth = null, Vector2? tiling = null,
        Color? emission = null)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Universal Render Pipeline/Lit");
        m.SetFloat("_Surface", 0); m.SetFloat("_Cull", 2);
        m.SetColor("_BaseColor", baseCol);
        m.SetTexture("_BaseMap", baseMap);
        m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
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

    static void SetupOperative()
    {
        var mats = new Dictionary<string, Material>
        {
            // warm pearl-ivory tailored coat: UVs are in metres, 0.25 m weave tile
            {"OpCoat", Lit(AM + "M_Anim_Op_Coat.mat", Color.white, 0f, 1f, T(AT + "T_Anim_Op_Coat_BaseColor.png"),
                T(AT + "T_Anim_Op_Coat_Normal.png"), 0.6f, T(AT + "T_Anim_Op_Coat_MetalSmooth.png"), new Vector2(4, 4))},
            {"OpUndersuit", Lit(AM + "M_Anim_Op_Undersuit.mat", new Color(0.030f, 0.031f, 0.036f), 0.05f, 0.42f, null,
                T(AT + "T_Anim_Op_Knit_Normal.png"), 0.5f, null, new Vector2(10, 10))},
            {"OpGear", Lit(AM + "M_Anim_Op_Gear.mat", new Color(0.013f, 0.013f, 0.015f), 0.0f, 0.62f, null,
                T(AT + "T_Anim_Op_Leather_Normal.png"), 0.45f, null, new Vector2(8, 8))},
            {"OpTrim", Lit(AM + "M_Anim_Op_SteelTrim.mat", new Color(0.80f, 0.74f, 0.62f), 1f, 0.72f, null,
                T(CT + "T_Chr_BrushedMetal_Normal.png"), 0.35f, null, new Vector2(6, 6))},
            {"OpSkin", Lit(AM + "M_Anim_Op_Skin.mat", Color.white, 0f, 0.38f, T(AT + "T_Anim_Op_Skin_BaseColor.png"),
                T(AT + "T_Anim_Op_Skin_Normal.png"), 1f)},
            {"OpHair", Lit(AM + "M_Anim_Op_Hair.mat", new Color(0.42f, 0.36f, 0.33f), 0f, 0.45f, T(AT + "T_Anim_Op_Hair_BaseColor.png"),
                T(AT + "T_Anim_Op_Hair_Normal.png"), 1f)},
            {"OpEyes", Lit(AM + "M_Anim_Op_Eyes.mat", Color.white, 0f, 0.85f, T(AT + "T_Anim_Op_Eye_BaseColor.png"))},
        };
        AssetDatabase.SaveAssets();

        var mi = (ModelImporter)AssetImporter.GetAtPath(Operative);
        foreach (var old in new[] { "Skin", "Main", "Black", "DarkGreen", "Face", "Hair" })
            mi.RemoveRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), old));
        mi.importAnimation = false;
        mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        mi.globalScale = 1f; mi.useFileScale = true;
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.SaveAndReimport();

        var go = AssetDatabase.LoadAssetAtPath<GameObject>(Operative);
        var skel = go.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
            { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
        var map = new Dictionary<string, string>
        {
            {"Hips","pelvis"},{"Spine","spine_01"},{"Chest","spine_02"},{"UpperChest","spine_03"},{"Neck","neck_01"},{"Head","Head"},
            {"LeftShoulder","clavicle_l"},{"LeftUpperArm","upperarm_l"},{"LeftLowerArm","lowerarm_l"},{"LeftHand","hand_l"},
            {"RightShoulder","clavicle_r"},{"RightUpperArm","upperarm_r"},{"RightLowerArm","lowerarm_r"},{"RightHand","hand_r"},
            {"LeftUpperLeg","thigh_l"},{"LeftLowerLeg","calf_l"},{"LeftFoot","foot_l"},{"LeftToes","ball_l"},
            {"RightUpperLeg","thigh_r"},{"RightLowerLeg","calf_r"},{"RightFoot","foot_r"},{"RightToes","ball_r"},
        };
        foreach (var (side, s) in new[] { ("Left", "l"), ("Right", "r") })
        foreach (var (fin, src) in new[] { ("Thumb", "thumb"), ("Index", "index"), ("Middle", "middle"), ("Ring", "ring"), ("Little", "pinky") })
        {
            map[$"{side}{fin}Proximal"] = $"{src}_01_{s}";
            map[$"{side}{fin}Intermediate"] = $"{src}_02_{s}";
            map[$"{side}{fin}Distal"] = $"{src}_03_{s}";
        }
        var human = map.Select(kv =>
        {
            var hb = new HumanBone { humanName = HumanName(kv.Key), boneName = kv.Value };
            hb.limit.useDefaultValues = true;
            return hb;
        }).ToArray();
        mi = (ModelImporter)AssetImporter.GetAtPath(Operative);
        mi.humanDescription = new HumanDescription
        {
            human = human, skeleton = skel,
            upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
        };
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        foreach (var kv in mats)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();
    }

    static string HumanName(string key)
    {
        foreach (var n in HumanTrait.BoneName) if (n.Replace(" ", "") == key) return n;
        throw new System.Exception("unknown human bone " + key);
    }

    static Color Hdr(float r, float g, float b, float k) => new Color(r * k, g * k, b * k, 1f);

    static void SetupPartner()
    {
        var mats = new Dictionary<string, Material>
        {
            {"SC_Obsidian", Lit(CM + "M_Chr_SurrealCore_Obsidian.mat", new Color(0.018f, 0.019f, 0.022f), 0.15f, 0.88f)},
            {"SC_Platinum", Lit(CM + "M_Chr_SurrealCore_Platinum.mat", new Color(0.86f, 0.80f, 0.68f), 1f, 0.70f, null,
                T(CT + "T_Chr_BrushedMetal_Normal.png"), 0.35f, null, new Vector2(3, 3))},
            {"SC_IceCyan", Lit(CM + "M_Chr_SurrealCore_IceCyan.mat", new Color(0.55f, 0.92f, 1f), 0f, 0.8f,
                emission: Hdr(0.55f, 0.92f, 1f, 4.0f))},
            {"SC_Pearl", Lit(CM + "M_Chr_SurrealCore_Pearl.mat", new Color(1f, 0.95f, 0.88f), 0f, 0.8f,
                emission: Hdr(1f, 0.95f, 0.88f, 3.5f))},
        };
        AssetDatabase.SaveAssets();
        var mi = (ModelImporter)AssetImporter.GetAtPath(Partner);
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        foreach (var kv in mats)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();
    }

    // ------------------------------------------------------------------ verification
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
    static string V(Vector3 v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";

    static bool CheckMaterials(string label, GameObject inst, bool log = true)
    {
        bool ok = true;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                var sh = m ? m.shader.name : "<null>";
                bool good = m && m.shader.isSupported && sh == "Universal Render Pipeline/Lit";
                if (log) L($"  {label} {r.name} material {(m ? m.name : "<null>")} -> {sh}{(good ? "" : "  <-- BAD")}");
                if (!good) ok = false;
            }
        return ok;
    }

    static PlayableGraph SampleAnimator(GameObject inst, AnimationClip clip, float t)
    {
        var anim = inst.GetComponent<Animator>();
        anim.applyRootMotion = false;
        var g = PlayableGraph.Create("verify");
        g.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        var o = AnimationPlayableOutput.Create(g, "o", anim);
        var p = AnimationClipPlayable.Create(g, clip);
        p.SetApplyFootIK(false);
        o.SetSourcePlayable(p);
        if (!AnimationMode.InAnimationMode()) AnimationMode.StartAnimationMode();
        AnimationMode.BeginSampling();
        AnimationMode.SamplePlayableGraph(g, 0, t);
        AnimationMode.EndSampling();
        return g;
    }

    static GameObject floorGo;
    static Light keyLight;

    static void Stage()
    {
        floorGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floorGo.transform.localScale = new Vector3(2, 1, 2);
        var fm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        fm.SetColor("_BaseColor", new Color(0.035f, 0.037f, 0.042f)); fm.SetFloat("_Smoothness", 0.55f);
        floorGo.GetComponent<Renderer>().sharedMaterial = fm;
        var lg = new GameObject("Key"); keyLight = lg.AddComponent<Light>();
        keyLight.type = LightType.Directional; keyLight.intensity = 1.5f; keyLight.shadows = LightShadows.Soft;
        lg.transform.rotation = Quaternion.Euler(50, 150, 0);
        RenderSettings.ambientMode = AmbientMode.Flat;
    }

    static void Mood(Color light, Color ambient, Color bg)
    {
        keyLight.color = light;
        RenderSettings.ambientLight = ambient;
        bgColor = bg;
    }
    static Color bgColor = new Color(0.05f, 0.055f, 0.065f);

    static void Verify()
    {
        Stage();
        Mood(new Color(1f, 0.97f, 0.92f), new Color(0.30f, 0.31f, 0.36f), new Color(0.05f, 0.055f, 0.065f));
        var lib = AssetDatabase.LoadAllAssetsAtPath(Lib).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();

        // ---------- operative
        var opAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Operative);
        var smrAsset = opAsset.GetComponentInChildren<SkinnedMeshRenderer>(true);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(smrAsset, out var g0, out long smrId);
        L($"== CHR_Anim_Operative SMR '{smrAsset.name}' fileID={smrId} (Player.prefab expects {PrefabSmrFileId}) bones={smrAsset.bones.Length} tris={smrAsset.sharedMesh.triangles.Length / 3}");
        if (smrId != PrefabSmrFileId) Fail("operative SkinnedMeshRenderer fileID changed");
        var inst = (GameObject)Object.Instantiate(opAsset);
        var anim = inst.GetComponent<Animator>();
        var av = AssetDatabase.LoadAllAssetsAtPath(Operative).OfType<Avatar>().FirstOrDefault();
        L($"  avatar valid={av && av.isValid} human={av && av.isHuman}");
        if (!(av && av.isValid && av.isHuman)) Fail("operative avatar");
        var rh = anim.GetBoneTransform(HumanBodyBones.RightHand);
        L($"  RightHand={(rh ? rh.name : "<none>")} child0={(rh && rh.childCount > 0 ? rh.GetChild(0).name : "<none>")}");
        if (!rh || rh.childCount == 0) Fail("RightHand bone / grip child");
        var b = MeshBounds(inst);
        L($"  bind min={V(b.min)} max={V(b.max)} height={b.size.y:F3}");
        if (Mathf.Abs(b.min.y) > 0.02f) Fail("feet not at 0");
        if (b.size.y < 1.84f || b.size.y > 1.92f) Fail("height out of range");
        var lx = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.x;
        var rx = anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position.x;
        L($"  faces {(lx < rx ? "+Z" : "-Z")}"); if (lx >= rx) Fail("operative facing");
        if (!CheckMaterials("Operative", inst)) Fail("operative materials");
        foreach (var (cn, t) in new[] { ("Idle", 0.5f), ("Run", 0.2f), ("Pistol_Idle", 0.5f), ("Shoot", 0.15f), ("Hit", 0.15f), ("Death", 2.3f) })
        {
            var clip = lib.FirstOrDefault(c => c.name == cn);
            if (clip == null) { Fail("library clip missing " + cn); continue; }
            var gr = SampleAnimator(inst, clip, t);
            var bb = MeshBounds(inst);
            var lx2 = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.x;
            var rx2 = anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position.x;
            var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot).position.y;
            var rf = anim.GetBoneTransform(HumanBodyBones.RightFoot).position.y;
            L($"  {cn}@{t:F2}s faces {(lx2 < rx2 ? "+Z" : "-Z")} meshMinY={bb.min.y:F3} feetY=({lf:F3},{rf:F3}) max={V(bb.max)}");
            if (lx2 >= rx2 && cn != "Death") Fail($"{cn} facing");
            Render(inst, Path.Combine(OutDir, "op_" + cn + ".png"), CamFront(bb), 1.25f);
            AnimationMode.StopAnimationMode();
            gr.Destroy();
        }
        // previews in Pistol_Idle
        {
            var clip = lib.First(c => c.name == "Pistol_Idle");
            var gr = SampleAnimator(inst, clip, 0.5f);
            var bb = MeshBounds(inst);
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_45deg.png"), Cam45(bb, 2.4f), 1.5f, 1024);
            var face = new Bounds(new Vector3(0, 1.58f, 0), new Vector3(0.5f, 0.6f, 0.5f));
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_closeup.png"),
                (face.center + new Vector3(0.35f, 0.08f, 1.6f), face.center), 0.42f, 1024);
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_front.png"), CamFront(bb), 1.1f, 1024);
            var corridors = new[] {
                ("S1_GoldenAmber", new Color(1f, 0.70f, 0.35f), new Color(0.32f, 0.20f, 0.08f), new Color(0.09f, 0.06f, 0.03f)),
                ("S2_NeonMagenta", new Color(1f, 0.45f, 0.85f), new Color(0.26f, 0.08f, 0.22f), new Color(0.07f, 0.02f, 0.07f)),
                ("S3_RainyTeal", new Color(0.55f, 0.90f, 0.95f), new Color(0.06f, 0.20f, 0.22f), new Color(0.02f, 0.06f, 0.07f)) };
            foreach (var (n, lc, amb, bg) in corridors)
            {
                Mood(lc, amb, bg);
                Render(inst, Path.Combine(PreviewDir, $"CHR_Anim_Operative_Corpo_45deg_{n}.png"), Cam45(bb, 2.4f), 1.5f, 512);
            }
            Mood(new Color(1f, 0.97f, 0.92f), new Color(0.30f, 0.31f, 0.36f), new Color(0.05f, 0.055f, 0.065f));
            AnimationMode.StopAnimationMode();
            gr.Destroy();
        }
        Object.DestroyImmediate(inst);

        // ---------- Player.prefab picks the upgrade up
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab");
        if (player)
        {
            var pi = (GameObject)Object.Instantiate(player);
            var pa = pi.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar && a.avatar.isHuman);
            L($"== Player.prefab humanoid animator={(pa ? pa.name : "<none>")} avatar={(pa ? pa.avatar.name : "-")} valid={(pa && pa.avatar.isValid)} RightHand={(pa && pa.GetBoneTransform(HumanBodyBones.RightHand) ? "ok" : "MISSING")}");
            if (!pa || !pa.GetBoneTransform(HumanBodyBones.RightHand)) Fail("Player prefab RightHand");
            foreach (var mb in pi.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) { Fail("Player prefab has a missing script"); continue; }
                var so = new SerializedObject(mb);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                        Fail($"Player prefab broken reference {mb.GetType().Name}.{it.propertyPath}");
            }
            var hf = pi.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m && m.GetType().Name == "PlayerHitFlash");
            if (hf)
            {
                var rs = new SerializedObject(hf).FindProperty("renderers");
                var names = Enumerable.Range(0, rs.arraySize).Select(i => rs.GetArrayElementAtIndex(i).objectReferenceValue).Select(o => o ? o.name : "<null>").ToList();
                L("  PlayerHitFlash renderers: " + string.Join(", ", names));
                if (names.Contains("<null>")) Fail("PlayerHitFlash renderer lost");
            }
            var mnames = pi.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(r => r.sharedMaterials).Select(m => m ? m.name : "<null>").ToList();
            L("  skinned materials: " + string.Join(", ", mnames));
            foreach (var smr in pi.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var m in smr.sharedMaterials)
                    if (!m || m.shader.name != "Universal Render Pipeline/Lit") Fail("Player prefab character material " + (m ? m.name : "<null>"));
            Object.DestroyImmediate(pi);
        }
        else Fail("Player.prefab not found");

        // ---------- partner
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Partner);
            var pi = (GameObject)Object.Instantiate(asset);
            pi.transform.position = Vector3.zero;
            var expected = new[] { "Core", "Ring_Inner", "Ring_Mid", "Ring_Outer", "Capricorn_Crest", "Orbit_Shards" };
            var kids = Enumerable.Range(0, asset.transform.childCount).Select(i => asset.transform.GetChild(i)).ToList();
            L($"== CHR_Partner_SurrealCore root pos={V(asset.transform.localPosition)} rot={V(asset.transform.localEulerAngles)} scale={V(asset.transform.localScale)} children={string.Join(",", kids.Select(k => k.name))}");
            if (asset.transform.localPosition != Vector3.zero || asset.transform.localRotation != Quaternion.identity || asset.transform.localScale != Vector3.one) Fail("partner root not identity");
            foreach (var n in expected)
            {
                var k = kids.FirstOrDefault(c => c.name == n);
                if (!k) { Fail("partner child missing " + n); continue; }
                var mf = k.GetComponent<MeshFilter>();
                L($"  {n}: pos={V(k.localPosition)} rot={V(k.localEulerAngles)} scale={V(k.localScale)} tris={(mf ? mf.sharedMesh.triangles.Length / 3 : 0)} uv0={(mf && mf.sharedMesh.uv.Length == mf.sharedMesh.vertexCount)}");
                if ((k.localPosition - new Vector3(0, 1.35f, 0)).magnitude > 0.002f) Fail(n + " pivot");
                if (Quaternion.Angle(k.localRotation, Quaternion.identity) > 0.01f) Fail(n + " rotation");
                if ((k.localScale - Vector3.one).magnitude > 0.001f) Fail(n + " scale");
            }
            if (kids.Count != expected.Length) Fail("partner has extra children");
            var bb = MeshBounds(pi);
            L($"  bounds min={V(bb.min)} max={V(bb.max)} size={V(bb.size)} center={V(bb.center)}");
            if (bb.min.y < 0.65f || bb.max.y > 2.10f || bb.size.x > 1.2f || bb.size.z > 1.2f) Fail("partner extents");
            var core = pi.transform.Find("Core").GetComponent<Renderer>().bounds;
            L($"  Core bounds center={V(core.center)} (expected (0, 1.35, 0))");
            if (!CheckMaterials("Partner", pi)) Fail("partner materials");
            exposure = 0.45f; // previews of the HDR core: keep the ice-cyan / pearl hue instead of clipping to white
            Render(pi, Path.Combine(OutDir, "partner_45_near.png"), Cam45(bb, 0.8f), 1.2f, 512);
            Render(pi, Path.Combine(PreviewDir, "CHR_Partner_SurrealCore_45deg.png"), Cam45(bb, 2.2f), 1.2f, 1024);
            Render(pi, Path.Combine(PreviewDir, "CHR_Partner_SurrealCore_closeup.png"),
                (bb.center + new Vector3(0.6f, 0.25f, 2.0f), bb.center), 0.78f, 1024);
            exposure = 1f;
            Object.DestroyImmediate(pi);
        }
        Object.DestroyImmediate(floorGo);
        Object.DestroyImmediate(keyLight.gameObject);

        // ---------- scenes
        foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            var sp = AssetDatabase.GUIDToAssetPath(guid);
            EditorSceneManager.OpenScene(sp, OpenSceneMode.Single);
            int slots = 0, bad = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                {
                    if (r is ParticleSystemRenderer && m == null) continue;
                    slots++;
                    if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader") bad++;
                }
            L($"scene {sp}: {slots} material slots, {bad} missing/pink");
            if (bad > 0) Fail(sp + " has missing materials");
        }
        L(errors == 0 ? "RESULT: OK" : $"RESULT: {errors} failure(s)");
    }

    static float Tone(float x)
    {
        x = Mathf.Max(0f, x) * 1.15f; // ACES fit (Narkowicz), then sRGB encode
        float y = Mathf.Clamp01((x * (2.51f * x + 0.03f)) / (x * (2.43f * x + 0.59f) + 0.14f));
        return Mathf.LinearToGammaSpace(y);
    }

    static (Vector3, Vector3) Cam45(Bounds b, float dist) =>
        (b.center + (Quaternion.Euler(0, 25, 0) * Vector3.forward) * dist * 2.1f + Vector3.up * dist * 2.1f, b.center);
    static (Vector3, Vector3) CamFront(Bounds b) => (b.center + new Vector3(0.9f, 0.3f, 4f), b.center);

    static float exposure = 1f;

    static void Render(GameObject inst, string file, (Vector3 pos, Vector3 target) cam, float orthoSize, int size = 384)
    {
        var proxies = new List<GameObject>();
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var m = new Mesh(); smr.BakeMesh(m, true);
            var p = new GameObject("proxy");
            p.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            p.transform.localScale = smr.transform.lossyScale;
            p.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = p.AddComponent<MeshRenderer>();
            mr.sharedMaterials = smr.sharedMaterials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            smr.enabled = false; proxies.Add(p);
        }
        var camGo = new GameObject("VerifyCam"); var c = camGo.AddComponent<Camera>();
        c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = bgColor;
        c.orthographic = true; c.orthographicSize = orthoSize; c.nearClipPlane = 0.05f; c.farClipPlane = 50f;
        c.allowHDR = true;
        camGo.transform.position = cam.pos;
        camGo.transform.LookAt(cam.target);
        // HDR linear target + filmic tonemap on the CPU, so >1 emission reads as a glow, not clipped colour
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
        c.targetTexture = rt; c.Render();
        RenderTexture.active = rt;
        var hdr = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
        hdr.ReadPixels(new Rect(0, 0, size, size), 0, 0); hdr.Apply();
        var px = hdr.GetPixels();
        var mid = px[(size / 2) * size + size / 2];
        L($"  render {Path.GetFileName(file)} raw centre=({mid.r:F2}, {mid.g:F2}, {mid.b:F2}) exposure={exposure:F2}");
        for (int i = 0; i < px.Length; i++)
        {
            var o = px[i];
            px[i] = new Color(Tone(o.r * exposure), Tone(o.g * exposure), Tone(o.b * exposure), 1f);
        }
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.SetPixels(px); tex.Apply();
        Object.DestroyImmediate(hdr);
        File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null; c.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo);
        foreach (var p in proxies) { Object.DestroyImmediate(p.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(p); }
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.enabled = true;
    }
}
