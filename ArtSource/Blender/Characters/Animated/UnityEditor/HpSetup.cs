// TEMPORARY batch-mode helper (CHARACTER ART, high-poly pass). Copied to
// Assets/Models/Characters/Editor/ for one run, then deleted with its .meta.
//   Unity -batchmode -projectPath <repo> -executeMethod HpSetup.Run -logFile <log>
// Env: HP_OUT (report + check renders), PREVIEW_OUT (README previews).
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

public static class HpSetup
{
    const string Chr = "Assets/Models/Characters/";
    const string Anim = Chr + "Animated/";
    const string Operative = Anim + "CHR_Anim_Operative.fbx";
    const string Digital = Chr + "CHR_EnemyDigital.fbx";
    const string Fast = Chr + "CHR_EnemyDigital_Fast.fbx";
    const string Lib = Anim + "AnimationLibrary_Unity_Standard.fbx";
    const string AM = Anim + "Materials/";
    const string AT = Anim + "Textures/";
    const string CM = Chr + "Materials/";
    const string CT = Chr + "Textures/";
    const long PrefabSmrFileId = -7210481515279417887;
    static readonly StringBuilder Log = new StringBuilder();
    static int errors;
    static string OutDir => System.Environment.GetEnvironmentVariable("HP_OUT") ?? "Temp/HpSetup";
    static string PreviewDir => System.Environment.GetEnvironmentVariable("PREVIEW_OUT") ?? "Temp/HpPreviews";
    static void L(string s) { Log.AppendLine(s); Debug.Log("[HP] " + s); }
    static void Fail(string s) { errors++; L("FAIL: " + s); }

    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(PreviewDir);
            AssetDatabase.Refresh();
            Textures();
            Materials();
            AssetDatabase.SaveAssets();
            Verify();
        }
        catch (System.Exception e) { Fail(e.ToString()); }
        File.WriteAllText(Path.Combine(OutDir, "report.txt"), Log.ToString());
        EditorApplication.Exit(errors == 0 ? 0 : 1);
    }

    // ------------------------------------------------------------------ textures + materials
    static void Tex(string path, bool normal, bool srgb, int max)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti == null) { Fail("missing texture " + path); return; }
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !normal && srgb;
        ti.maxTextureSize = max;
        var ps = ti.GetPlatformTextureSettings("Standalone");
        if (ps.overridden) { ps.maxTextureSize = max; ti.SetPlatformTextureSettings(ps); }
        var dp = ti.GetDefaultPlatformTextureSettings();
        dp.maxTextureSize = max; ti.SetPlatformTextureSettings(dp);
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.SaveAndReimport();
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        L($"texture {Path.GetFileName(path)} {t.width}x{t.height} normal={normal} sRGB={ti.sRGBTexture} max={ti.maxTextureSize}");
        if (t.width != 2048) Fail(path + " is not 2048");
    }

    static void Textures()
    {
        Tex(AT + "T_Anim_Op_Coat_MetalSmooth.png", false, false, 2048);
        Tex(AT + "T_Anim_Op_Knit_Normal.png", true, false, 2048);
        Tex(AT + "T_Anim_Op_Leather_Normal.png", true, false, 2048);
        Tex(AT + "T_Anim_Op_Leather_MetalSmooth.png", false, false, 2048);
        Tex(AT + "T_Anim_Op_Platinum_Normal.png", true, false, 2048);
        Tex(CT + "T_Chr_DigitalFast_Shell_Normal.png", true, false, 2048);
    }

    static Texture2D T(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);

    static void Materials()
    {
        var gear = AssetDatabase.LoadAssetAtPath<Material>(AM + "M_Anim_Op_Gear.mat");
        gear.SetTexture("_MetallicGlossMap", T(AT + "T_Anim_Op_Leather_MetalSmooth.png"));
        gear.SetTextureScale("_BaseMap", new Vector2(8, 8));
        gear.EnableKeyword("_METALLICSPECGLOSSMAP");
        gear.SetFloat("_SmoothnessTextureChannel", 0);
        gear.SetFloat("_Smoothness", 0.8f); // smoothness = 0.8 x map alpha (0.24-0.44): satin leather, no plastic glare
        gear.SetFloat("_BumpScale", 0.6f);
        EditorUtility.SetDirty(gear);

        var trim = AssetDatabase.LoadAssetAtPath<Material>(AM + "M_Anim_Op_SteelTrim.mat");
        trim.SetTexture("_BumpMap", T(AT + "T_Anim_Op_Platinum_Normal.png"));
        trim.EnableKeyword("_NORMALMAP");
        trim.SetFloat("_BumpScale", 0.4f);
        EditorUtility.SetDirty(trim);

        var shell = AssetDatabase.LoadAssetAtPath<Material>(CM + "M_Chr_DigitalFast_Shell.mat");
        shell.SetTexture("_BumpMap", T(CT + "T_Chr_DigitalFast_Shell_Normal.png"));
        shell.EnableKeyword("_NORMALMAP");
        shell.SetFloat("_BumpScale", 1f);
        EditorUtility.SetDirty(shell);
        L("materials: M_Anim_Op_Gear (+leather smoothness map), M_Anim_Op_SteelTrim (platinum normal), M_Chr_DigitalFast_Shell (facet normal)");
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
            if (mf.sharedMesh) foreach (var v in mf.sharedMesh.vertices) Add(mf.transform.localToWorldMatrix.MultiplyPoint3x4(v));
        return b;
    }
    static string V(Vector3 v) => $"({v.x:F3}, {v.y:F3}, {v.z:F3})";

    static bool Good(Material m) => m && m.shader && m.shader.isSupported && m.shader.name != "Hidden/InternalErrorShader";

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
    static Color bgColor = new Color(0.05f, 0.055f, 0.065f);
    static float exposure = 1f;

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
        Mood(new Color(1f, 0.97f, 0.92f), new Color(0.30f, 0.31f, 0.36f), new Color(0.05f, 0.055f, 0.065f));
    }

    static void Mood(Color light, Color ambient, Color bg) { keyLight.color = light; RenderSettings.ambientLight = ambient; bgColor = bg; }

    static void Verify()
    {
        Stage();
        var lib = AssetDatabase.LoadAllAssetsAtPath(Lib).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();

        // ---------- operative
        var opAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Operative);
        var smrAsset = opAsset.GetComponentInChildren<SkinnedMeshRenderer>(true);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(smrAsset, out var g0, out long smrId);
        L($"== CHR_Anim_Operative SMR '{smrAsset.name}' fileID={smrId} (Player.prefab expects {PrefabSmrFileId}) bones={smrAsset.bones.Length} tris={smrAsset.sharedMesh.triangles.Length / 3} submeshes={smrAsset.sharedMesh.subMeshCount}");
        if (smrId != PrefabSmrFileId) Fail("operative SkinnedMeshRenderer fileID changed");
        if (smrAsset.name != "CHR_Anim_Operative_Mesh") Fail("operative mesh name");
        var inst = (GameObject)Object.Instantiate(opAsset);
        var anim = inst.GetComponent<Animator>();
        var av = AssetDatabase.LoadAllAssetsAtPath(Operative).OfType<Avatar>().FirstOrDefault();
        L($"  avatar valid={av && av.isValid} human={av && av.isHuman}");
        if (!(av && av.isValid && av.isHuman)) Fail("operative avatar");
        var rh = anim.GetBoneTransform(HumanBodyBones.RightHand);
        L($"  RightHand={(rh ? rh.name : "<none>")} child0={(rh && rh.childCount > 0 ? rh.GetChild(0).name : "<none>")}");
        if (!rh || rh.name != "hand_r" || rh.childCount == 0 || rh.GetChild(0).name != "index_01_r") Fail("RightHand bone / grip child");
        var b = MeshBounds(inst);
        L($"  bind min={V(b.min)} max={V(b.max)} height={b.size.y:F3}");
        if (Mathf.Abs(b.min.y) > 0.02f) Fail("feet not at 0");
        if (b.size.y < 1.84f || b.size.y > 1.92f) Fail("height out of range");
        var lx = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.x;
        var rx = anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position.x;
        L($"  faces {(lx < rx ? "+Z" : "-Z")}"); if (lx >= rx) Fail("operative facing");
        foreach (var m in inst.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials))
        {
            L($"  material {(m ? m.name : "<null>")} -> {(m ? m.shader.name : "-")}");
            if (!Good(m)) Fail("operative material");
        }
        foreach (var (cn, t) in new[] { ("Idle", 0.5f), ("Run", 0.2f), ("Walk", 0.3f), ("Sprint", 0.2f), ("Pistol_Idle", 0.5f), ("Shoot", 0.15f), ("Hit", 0.15f), ("Death", 2.3f) })
        {
            var clip = lib.FirstOrDefault(c => c.name == cn);
            if (clip == null) { Fail("library clip missing " + cn); continue; }
            var gr = SampleAnimator(inst, clip, t);
            var bb = MeshBounds(inst);
            var lx2 = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.x;
            var rx2 = anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position.x;
            L($"  {cn}@{t:F2}s faces {(lx2 < rx2 ? "+Z" : "-Z")} meshMinY={bb.min.y:F3} max={V(bb.max)} hand={V(anim.GetBoneTransform(HumanBodyBones.RightHand).position)}");
            if (lx2 >= rx2 && cn != "Death") Fail($"{cn} facing");
            AnimationMode.StopAnimationMode();
            gr.Destroy();
        }
        {
            var clip = lib.First(c => c.name == "Pistol_Idle");
            var gr = SampleAnimator(inst, clip, 0.5f);
            var bb = MeshBounds(inst);
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_45deg.png"), Cam45(bb, 2.4f), 1.5f, 1024);
            var face = new Bounds(new Vector3(0, 1.58f, 0), new Vector3(0.5f, 0.6f, 0.5f));
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_closeup.png"), (face.center + new Vector3(0.35f, 0.08f, 1.6f), face.center), 0.42f, 1024);
            var waist = new Vector3(0, 1.15f, 0);
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_HP_hardware.png"), (waist + new Vector3(0.5f, 0.15f, 1.6f), waist), 0.42f, 1024);
            Render(inst, Path.Combine(PreviewDir, "CHR_Anim_Operative_Corpo_front.png"), CamFront(bb), 1.1f, 1024);
            foreach (var (n, lc, amb, bg) in new[] {
                ("S1_GoldenAmber", new Color(1f, 0.70f, 0.35f), new Color(0.32f, 0.20f, 0.08f), new Color(0.09f, 0.06f, 0.03f)),
                ("S2_NeonMagenta", new Color(1f, 0.45f, 0.85f), new Color(0.26f, 0.08f, 0.22f), new Color(0.07f, 0.02f, 0.07f)),
                ("S3_RainyTeal", new Color(0.55f, 0.90f, 0.95f), new Color(0.06f, 0.20f, 0.22f), new Color(0.02f, 0.06f, 0.07f)) })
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
            L($"== Player.prefab humanoid animator={(pa ? pa.name : "<none>")} valid={(pa && pa.avatar.isValid)} RightHand={(pa && pa.GetBoneTransform(HumanBodyBones.RightHand) ? pa.GetBoneTransform(HumanBodyBones.RightHand).name : "MISSING")}");
            if (!pa || !pa.GetBoneTransform(HumanBodyBones.RightHand)) Fail("Player prefab RightHand");
            var hf = pi.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m && m.GetType().Name == "PlayerHitFlash");
            if (hf)
            {
                var rs = new SerializedObject(hf).FindProperty("renderers");
                var names = Enumerable.Range(0, rs.arraySize).Select(i => rs.GetArrayElementAtIndex(i).objectReferenceValue).Select(o => o ? o.name : "<null>").ToList();
                L("  PlayerHitFlash renderers: " + string.Join(", ", names));
                if (names.Contains("<null>")) Fail("PlayerHitFlash renderer lost");
            }
            foreach (var smr in pi.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var m in smr.sharedMaterials) if (!Good(m)) Fail("Player prefab character material " + (m ? m.name : "<null>"));
            Object.DestroyImmediate(pi);
        }
        else Fail("Player.prefab not found");

        // ---------- digital enemies
        exposure = 0.6f;
        foreach (var (fbx, meshName, subs, minH, maxH, prefabs) in new[] {
            (Digital, "CHR_EnemyDigital", 2, 1.95f, 2.15f, new[] { "DigitalEnemy", "DigitalDisruptorEnemy", "DigitalBossEnemy" }),
            (Fast, "CHR_EnemyDigital_Fast", 3, 1.25f, 1.45f, new[] { "FastDigitalEnemy" }) })
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var mf = asset.GetComponentInChildren<MeshFilter>(true);
            var mesh = mf.sharedMesh;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mf, out var gg, out long mfId);
            var ai = Object.Instantiate(asset); ai.transform.position = Vector3.zero;
            var bb = MeshBounds(ai);
            L($"== {meshName} object='{mf.name}' mesh='{mesh.name}' meshFilterFileID={mfId} tris={mesh.triangles.Length / 3} submeshes={mesh.subMeshCount} uv={mesh.uv.Length == mesh.vertexCount} normals={mesh.normals.Length} tangents={mesh.tangents.Length} bounds min={V(bb.min)} max={V(bb.max)} size={V(bb.size)}");
            if (mesh.subMeshCount != subs) Fail(meshName + " submesh count");
            if (mf.name != meshName) Fail(meshName + " object name");
            if (bb.min.y < -0.001f || bb.min.y > 0.05f) Fail(meshName + " ground pivot");
            if (bb.size.y < minH || bb.size.y > maxH) Fail(meshName + " height");
            if (Mathf.Abs(bb.center.x) > 0.02f) Fail(meshName + " not centred");
            Object.DestroyImmediate(ai);
            foreach (var pn in prefabs)
            {
                var pp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/" + pn + ".prefab");
                if (!pp) { Fail("prefab missing " + pn); continue; }
                var r = pp.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(x => x.GetComponent<MeshFilter>() && x.GetComponent<MeshFilter>().sharedMesh == mesh);
                if (!r) { Fail(pn + " no longer renders " + meshName); continue; }
                var mats = r.sharedMaterials;
                L($"  {pn}: model '{r.name}' materials [{string.Join(", ", mats.Select(m => m ? m.name : "<null>"))}] for {mesh.subMeshCount} submeshes, scale={V(r.transform.lossyScale)}");
                if (mats.Length < mesh.subMeshCount || mats.Any(m => !Good(m))) Fail(pn + " materials");
            }
            var first = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/" + prefabs[0] + ".prefab");
            var model = first.GetComponentsInChildren<MeshRenderer>(true).First(x => x.GetComponent<MeshFilter>() && x.GetComponent<MeshFilter>().sharedMesh == mesh);
            var vis = (GameObject)Object.Instantiate(model.gameObject);
            vis.transform.position = Vector3.zero; vis.transform.rotation = Quaternion.identity; vis.transform.localScale = Vector3.one;
            // the offline preview camera cannot show COMBAT's transparent hologram pass: use an opaque stand-in of the same colour
            var vr = vis.GetComponent<MeshRenderer>();
            vr.sharedMaterials = vr.sharedMaterials.Select(m =>
            {
                if (!m || m.GetFloat("_Surface") < 0.5f) return m;
                var o = new Material(m); o.SetFloat("_Surface", 0); o.SetOverrideTag("RenderType", "Opaque");
                o.renderQueue = -1; o.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); o.SetFloat("_ZWrite", 1);
                o.SetFloat("_SrcBlend", 1); o.SetFloat("_DstBlend", 0);
                var c0 = m.GetColor("_BaseColor"); o.SetColor("_BaseColor", new Color(c0.r * 0.35f, c0.g * 0.35f, c0.b * 0.35f, 1f));
                o.SetFloat("_Metallic", 0.5f); o.SetFloat("_Smoothness", 0.75f);
                L($"  preview stand-in for transparent {m.name}");
                return o;
            }).ToArray();
            var vb = MeshBounds(vis);
            Render(vis, Path.Combine(PreviewDir, meshName + "_HP_45deg.png"), Cam45(vb, 2.2f), vb.size.y * 0.75f, 1024);
            Render(vis, Path.Combine(PreviewDir, meshName + "_HP_front.png"), CamFront(vb), vb.size.y * 0.62f, 1024);
            Object.DestroyImmediate(vis);
        }
        exposure = 1f;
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
                    if (!Good(m)) { bad++; L($"  bad slot {r.name} -> {(m ? m.name + "/" + m.shader.name : "<null>")}"); }
                }
            L($"scene {sp}: {slots} material slots, {bad} missing/pink");
            if (bad > 0) Fail(sp + " has missing materials");
        }
        L(errors == 0 ? "RESULT: OK" : $"RESULT: {errors} failure(s)");
    }

    static float Tone(float x)
    {
        x = Mathf.Max(0f, x) * 1.15f;
        float y = Mathf.Clamp01((x * (2.51f * x + 0.03f)) / (x * (2.43f * x + 0.59f) + 0.14f));
        return Mathf.LinearToGammaSpace(y);
    }

    static (Vector3, Vector3) Cam45(Bounds b, float dist) =>
        (b.center + (Quaternion.Euler(0, 25, 0) * Vector3.forward) * dist * 2.1f + Vector3.up * dist * 2.1f, b.center);
    static (Vector3, Vector3) CamFront(Bounds b) => (b.center + new Vector3(0.9f, 0.3f, 4f), b.center);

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
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
        c.targetTexture = rt; c.Render();
        RenderTexture.active = rt;
        var hdr = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true);
        hdr.ReadPixels(new Rect(0, 0, size, size), 0, 0); hdr.Apply();
        var px = hdr.GetPixels();
        for (int i = 0; i < px.Length; i++)
        {
            var o = px[i];
            px[i] = new Color(Tone(o.r * exposure), Tone(o.g * exposure), Tone(o.b * exposure), 1f);
        }
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.SetPixels(px); tex.Apply();
        Object.DestroyImmediate(hdr);
        File.WriteAllBytes(file, tex.EncodeToPNG());
        L($"  render {Path.GetFileName(file)}");
        RenderTexture.active = null; c.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo);
        foreach (var p in proxies) { Object.DestroyImmediate(p.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(p); }
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.enabled = true;
    }
}
