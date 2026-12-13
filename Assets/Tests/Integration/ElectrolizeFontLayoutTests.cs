using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Electrolize UI font: it loads, every UI / narrative / card string renders without missing glyphs, and every visible
    /// Text on the menu, start corridor and Sector 01 screens (HUD, picker at Lv.1-3, pause briefing, dialogue, onboarding,
    /// boss banner) draws inside its box, is not truncated, and does not overlap another text on the same screen.
    /// </summary>
    public class ElectrolizeFontLayoutTests
    {
        static readonly Assembly Game = Type.GetType("TheBond.Managers.ArenaHud, Assembly-CSharp", true).Assembly;
        static Type T(string name) => Game.GetType("TheBond." + name, true);
        static readonly Type Run = T("Managers.NarrativeRun");
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
        }

        static Font UiFont() => (Font)T("Managers.UiFont").GetMethod("Load").Invoke(null, null);
        static object Field(object o, string name) => o.GetType().GetField(name, Any).GetValue(o);
        static object Prop(object o, string name) => o.GetType().GetProperty(name, Any).GetValue(o);
        static object Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, Any).Invoke(o, args);
        static object CallStatic(Type t, string name, params object[] args) =>
            t.GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(null, args);
        static string LineText(object line) => (string)line.GetType().GetProperty("Text").GetValue(line);
        static IEnumerable<string> Lines(object list) => ((IEnumerable)list).Cast<object>().Select(LineText);

        // ---------------------------------------------------------------- Font + glyphs
        [Test]
        public void UiFont_LoadsElectrolize()
        {
            Font font = UiFont();
            Assert.IsNotNull(font);
            Assert.AreEqual("Electrolize-Regular", font.name);
            Assert.AreNotEqual("LegacyRuntime", font.name);
            Assert.IsTrue(font.dynamic);
        }

        /// <summary>Every string the UI can show: narrative, comms, memories, cards at every tier, menu, corridor, banners.</summary>
        static IEnumerable<string> AllUiStrings()
        {
            Type campaign = T("Managers.CampaignScript"), narrative = T("Narrative.NarrativeScript"), cards = T("Managers.UpgradeCardText");
            Type cue = campaign.GetNestedType("CommsCue");
            for (int s = 1; s <= 5; s++)
            {
                foreach (string l in Lines(CallStatic(campaign, "GetEntry", s))) yield return l;
                if ((bool)CallStatic(campaign, "HasChoiceAfter", s))
                {
                    object choice = CallStatic(campaign, "GetChoiceAfter", s);
                    yield return LineText(Prop(choice, "Prompt"));
                    foreach (object option in (IEnumerable)Prop(choice, "Options"))
                    {
                        yield return (string)Prop(option, "Reply");
                        yield return LineText(Prop(option, "Reaction"));
                    }
                }
                for (int m = 0; m < (int)CallStatic(campaign, "MemoryCount", s); m++) yield return LineText(CallStatic(campaign, "GetMemory", s, m));
                foreach (object c in Enum.GetValues(cue)) yield return LineText(campaign.GetMethod("GetComms", new[] { cue, typeof(int) }).Invoke(null, new[] { c, s }));
                yield return (string)CallStatic(T("Managers.ArenaHud"), "BossIntroTitle", s, "X");
            }
            foreach (object tier in Enum.GetValues(T("Bond.BondTier"))) foreach (string l in Lines(CallStatic(narrative, "GetEnding", tier))) yield return l;
            foreach (string l in Lines(narrative.GetProperty("GoodMemory").GetValue(null))) yield return l;
            foreach (string l in Lines(narrative.GetProperty("SeparationMemory").GetValue(null))) yield return l;
            yield return LineText(narrative.GetProperty("RetryEntry").GetValue(null));
            foreach (string id in ((IEnumerable)cards.GetProperty("Ids").GetValue(null)).Cast<string>())
            {
                yield return (string)CallStatic(cards, "CategoryLabel", id);
                for (int level = 1; level <= 3; level++) yield return (string)cards.GetMethod("Effect", new[] { typeof(string), typeof(int) }).Invoke(null, new object[] { id, level });
            }
            for (int level = 1; level <= 3; level++) yield return (string)CallStatic(cards, "TierPill", level);
            foreach (StatusEffect e in PlayerStatusPresets.Catalog) yield return e.Label;
            Type corridor = T("Managers.StartCorridorController");
            foreach (string f in new[] { "HeaderTitle", "HeaderHint", "MenuHint" }) yield return (string)corridor.GetField(f).GetValue(null);
            foreach (object l in (Array)corridor.GetField("OpeningLines").GetValue(null)) yield return LineText(l);
            foreach (object row in (Array)T("Managers.MainMenu").GetField("Controls").GetValue(null)) yield return row.ToString();
            foreach (object row in (Array)T("Managers.ArenaHud").GetField("WeaponSkills").GetValue(null)) yield return row.ToString();
            yield return "STILL ME";
            yield return "Two halves of one mind. One way out of the tower that split you.";
        }

        static readonly HashSet<char> ScreenChars = new HashSet<char>();

        static List<char> MissingGlyphs(Font font, IEnumerable<string> strings)
        {
            var missing = new List<char>();
            foreach (char c in strings.Where(s => s != null).SelectMany(s => s).Distinct())
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) continue;
                font.RequestCharactersInTexture(c.ToString(), 22);
                if (!font.GetCharacterInfo(c, out CharacterInfo info, 22) || info.advance <= 0 || info.glyphWidth <= 0) missing.Add(c);
            }
            return missing;
        }

        [Test]
        public void Glyphs_EveryUiStringRendersWithoutMissingGlyphs()
        {
            Font font = UiFont();
            string[] strings = AllUiStrings().ToArray();
            Assert.Greater(strings.Length, 150, "string inventory");
            List<char> missing = MissingGlyphs(font, strings);
            Assert.IsEmpty(missing, "missing glyphs: " + string.Join(" ", missing.Select(c => $"'{c}' U+{(int)c:X4}")));
            // The audited special symbols all resolve (Electrolize, or its OS fallback for the ellipsis).
            Assert.IsEmpty(MissingGlyphs(font, new[] { "·—…’×•%/–" }));
            // The detector itself works: an unassigned code point (U+0378) no font has is reported missing.
            Assert.AreEqual(new[] { '\u0378' }, MissingGlyphs(font, new[] { "\u0378" }).ToArray());
        }

        // ---------------------------------------------------------------- Layout checker
        static float Alpha(Graphic g)
        {
            float a = g.color.a;
            for (Transform t = g.transform; t != null; t = t.parent)
                if (t.TryGetComponent(out CanvasGroup group)) a *= group.alpha;
            return a;
        }

        static bool Visible(Text t) => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && Alpha(t) > 0.01f && t.canvas != null;

        /// <summary>Drawn glyph bounds of <paramref name="text"/> in its own local space (whitespace quads skipped).</summary>
        static Rect? Drawn(Text text)
        {
            TextGenerator gen = text.cachedTextGenerator;
            IList<UIVertex> verts = gen.verts;
            float unit = 1f / text.pixelsPerUnit;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (int q = 0; q + 3 < verts.Count; q += 4)
            {
                Vector3 a = verts[q].position, c = verts[q + 2].position;
                if (Mathf.Abs(a.x - c.x) < 0.01f || Mathf.Abs(a.y - c.y) < 0.01f) continue;
                xMin = Mathf.Min(xMin, Mathf.Min(a.x, c.x) * unit); xMax = Mathf.Max(xMax, Mathf.Max(a.x, c.x) * unit);
                yMin = Mathf.Min(yMin, Mathf.Min(a.y, c.y) * unit); yMax = Mathf.Max(yMax, Mathf.Max(a.y, c.y) * unit);
            }
            return xMin == float.MaxValue ? (Rect?)null : Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        static Rect ToSpace(Transform from, Rect r, Transform space)
        {
            Vector3 a = space.InverseTransformPoint(from.TransformPoint(new Vector3(r.xMin, r.yMin)));
            Vector3 b = space.InverseTransformPoint(from.TransformPoint(new Vector3(r.xMax, r.yMax)));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        static int VisibleChars(Text text, Vector2 extents, bool overflowVertically, bool bestFit)
        {
            TextGenerationSettings s = text.GetGenerationSettings(extents);
            if (overflowVertically) s.verticalOverflow = VerticalWrapMode.Overflow;
            s.resizeTextForBestFit = bestFit;
            var gen = new TextGenerator();
            gen.Populate(text.text, s);
            return gen.characterCountVisible;
        }

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (; t != null && t.GetComponent<Canvas>() == null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>Checks every visible Text under <paramref name="root"/>: inside its box, not truncated, no overlap.</summary>
        static void CheckTexts(Transform root, string screen, List<string> problems, params string[] skip)
        {
            Canvas.ForceUpdateCanvases();
            Text[] texts = root.GetComponentsInChildren<Text>(true)
                .Where(Visible)
                .Where(t => !skip.Any(s => PathOf(t.transform).Contains(s)))
                .ToArray();
            var drawn = new List<(Text text, Rect world)>();
            Transform space = root;
            foreach (Text text in texts)
            {
                foreach (char c in text.text) ScreenChars.Add(c);
                Rect box = text.rectTransform.rect;
                Rect? glyphs = Drawn(text);
                string id = $"{screen}: '{PathOf(text.transform)}' \"{Trim(text.text)}\"";
                if (glyphs == null) continue;
                Rect g = glyphs.Value;
                // Glyph quads snap to whole screen pixels: allow ~2.5 px of rounding at any resolution.
                float snap = 2.5f / Mathf.Max(0.1f, text.pixelsPerUnit);
                float tolX = Mathf.Max(3f, snap), tolY = Mathf.Max(Mathf.Max(3f, snap), text.fontSize * 0.25f);
                if (g.xMin < box.xMin - tolX || g.xMax > box.xMax + tolX)
                    problems.Add($"{id} spills horizontally: glyphs {g.xMin:0}..{g.xMax:0} vs box {box.xMin:0}..{box.xMax:0}");
                if (g.yMin < box.yMin - tolY || g.yMax > box.yMax + tolY)
                    problems.Add($"{id} spills vertically: glyphs {g.yMin:0}..{g.yMax:0} vs box {box.yMin:0}..{box.yMax:0}");
                int shown = VisibleChars(text, box.size, false, text.resizeTextForBestFit);
                int full = VisibleChars(text, box.size, true, false);
                if (shown < full) problems.Add($"{id} is truncated: {shown}/{full} characters drawn");
                // Best fit never goes under its min size (the generator works in whole screen pixels: floor(min x scale)).
                int usedPx = text.cachedTextGenerator.fontSizeUsedForBestFit, minPx = Mathf.FloorToInt(text.resizeTextMinSize * text.pixelsPerUnit);
                if (text.resizeTextForBestFit && usedPx < minPx)
                    problems.Add($"{id} best-fit size {usedPx}px < min {minPx}px");
                drawn.Add((text, ToSpace(text.transform, g, space)));
            }
            // Corner-anchored HUD panels are laid out for 16:9; batchmode renders at 640x480 (4:3), where panels
            // from opposite corners legitimately meet. There only texts inside the same panel are compared.
            bool wide = (float)Screen.width / Mathf.Max(1, Screen.height) >= 1.7f;
            float pad = drawn.Count > 0 ? Mathf.Max(1.5f, 2.5f / Mathf.Max(0.1f, drawn[0].text.pixelsPerUnit)) : 1.5f;
            for (int i = 0; i < drawn.Count; i++)
                for (int j = i + 1; j < drawn.Count; j++)
                {
                    if (!wide && Panel(drawn[i].text.transform, root) != Panel(drawn[j].text.transform, root)) continue;
                    Rect a = Shrink(drawn[i].world, pad), b = Shrink(drawn[j].world, pad);
                    if (a.Overlaps(b))
                        problems.Add($"{screen}: '{PathOf(drawn[i].text.transform)}' \"{Trim(drawn[i].text.text)}\" overlaps '{PathOf(drawn[j].text.transform)}' \"{Trim(drawn[j].text.text)}\"");
                }
            Assert.Greater(texts.Length, 0, $"{screen}: no visible text found");
        }

        static Transform Panel(Transform t, Transform root)
        {
            while (t.parent != null && t.parent != root) t = t.parent;
            return t;
        }

        static Rect Shrink(Rect r, float by) => Rect.MinMaxRect(r.xMin + by, r.yMin + by, r.xMax - by, r.yMax - by);
        static string Trim(string s) { s = s.Replace("\n", " / "); return s.Length > 48 ? s.Substring(0, 48) + "…" : s; }

        static void Report(List<string> problems)
        {
            if (problems.Count == 0) return;
            var sb = new StringBuilder($"{problems.Count} layout problem(s) at {Screen.width}x{Screen.height}:\n");
            foreach (string p in problems.Distinct()) sb.Append(" - ").Append(p).Append('\n');
            Debug.Log(sb.ToString());
            Assert.Fail(sb.ToString());
        }

        // ---------------------------------------------------------------- Screens
        [UnityTest]
        public IEnumerator MainMenu_TitleButtonsArmorySettingsAndControlsFit()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Transform canvas = menu.GetComponentsInChildren<Canvas>(true).Select(c => c.transform).FirstOrDefault()
                               ?? Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First().transform;
            var problems = new List<string>();
            Assert.AreEqual(UiFont(), canvas.GetComponentsInChildren<Text>(true).First(t => t.name == "Title").font, "menu uses Electrolize");
            // The tagline wraps inside the 820 px left shade instead of running off to the right.
            Text tagline = canvas.GetComponentsInChildren<Text>(true).First(t => t.name == "Tagline");
            Assert.LessOrEqual(tagline.rectTransform.rect.width, 620f, "inside the 820 px shade");
            Assert.Greater(tagline.cachedTextGenerator.lines[1].startCharIdx, 30, "no orphan word on line two");
            Assert.AreEqual(HorizontalWrapMode.Wrap, tagline.horizontalOverflow);
            Assert.AreEqual(2, tagline.cachedTextGenerator.lineCount, "tagline wraps to two lines");
            // There is no E interaction: the controls table never lists one.
            var controls = (System.Array)T("Managers.MainMenu").GetField("Controls").GetValue(null);
            foreach (object row in controls) Assert.AreNotEqual("E", row.GetType().GetField("Item1").GetValue(row));
            CheckTexts(canvas, "Main menu", problems, "Overlay");

            // Armory with every row state: locked, unlocked, equipped, levelled.
            Call(menu, "ToggleArmory");
            yield return null;
            CheckTexts(Find(canvas, "Armory Overlay"), "Armory", problems);
            RunEconomy.AddCpu(500);
            yield return null;
            CheckTexts(Find(canvas, "Armory Overlay"), "Armory (rich)", problems);
            Call(menu, "ToggleArmory");

            Call(menu, "ToggleSettings");
            CheckTexts(Find(canvas, "Settings Overlay"), "Settings", problems);
            Call(menu, "ToggleSettingsFullscreen");
            CheckTexts(Find(canvas, "Settings Overlay"), "Settings (windowed)", problems);
            Call(menu, "ToggleSettingsFullscreen");
            Call(menu, "ToggleSettings");

            Call(menu, "ToggleControls");
            CheckTexts(Find(canvas, "Controls Overlay"), "Controls", problems);
            Report(problems);
        }

        static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        [UnityTest]
        public IEnumerator StartCorridor_HeaderAndBothSubtitleLinesFit()
        {
            yield return Load("StartCorridor");
            Component corridor = GameObject.Find("Start Corridor").GetComponent("StartCorridorController");
            Transform hud = corridor.transform.Find("Corridor HUD");
            var problems = new List<string>();
            CheckTexts(hud, "Corridor (line 1)", problems);
            Text line = Find(hud, "Opening Subtitle").Find("Line").GetComponent<Text>();
            foreach (object opening in (Array)corridor.GetType().GetField("OpeningLines").GetValue(null))
            {
                line.text = LineText(opening);
                CheckTexts(hud, "Corridor subtitle", problems);
            }
            Report(problems);
        }

        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");
        static Transform HudCanvas() => Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(c => c.name == "HUD Canvas").transform;

        [UnityTest]
        public IEnumerator Hud_StatusCommsBossOnboardingAndBannerFit()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Transform canvas = HudCanvas();
            var problems = new List<string>();
            Assert.IsTrue((bool)Prop(hud, "MicroOnboardingVisible"), "S1 onboarding up");
            string stripText = Find(canvas, "Onboarding Strip").GetComponentInChildren<Text>(true).text;
            StringAssert.DoesNotContain("TERMINAL", stripText);
            StringAssert.Contains("RMB SKILL", stripText);
            StringAssert.DoesNotContain("terminal", (string)Prop(hud, "PauseControlsText") ?? "");
            // Waypoint captions track world targets each frame and may stack at the screen edge by design.
            CheckTexts(canvas, "HUD (sector 01)", problems, "Terminal Picker", "Pause Menu", "Overlay", "Waypoints");

            // Longest comms line, the boss bar with the longest boss name, and the longest boss intro title.
            Type campaign = T("Managers.CampaignScript");
            Type cue = campaign.GetNestedType("CommsCue");
            object longest = Enumerable.Range(1, 5).SelectMany(s => Enum.GetValues(cue).Cast<object>()
                    .Select(c => campaign.GetMethod("GetComms", new[] { cue, typeof(int) }).Invoke(null, new[] { c, (object)s })))
                .OrderByDescending(l => LineText(l).Length).First();
            Call(hud, "ShowComms", "OPERATIVE  //  CONTACT", longest);
            // In play the boss fight never shares the screen with Sector 01's opening onboarding strips.
            foreach (string strip in new[] { "Onboarding Strip", "Combat Basics" })
                foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true).Where(t => t.name == strip)) t.gameObject.SetActive(false);
            ((GameObject)Field(hud, "bossGroup")).SetActive(true);
            ((Text)Field(hud, "bossName")).text = "IRON WARDEN MECHA";
            string title = Enumerable.Range(1, 5).Select(s => (string)CallStatic(T("Managers.ArenaHud"), "BossIntroTitle", s, "X")).OrderByDescending(s => s.Length).First();
            Assert.AreEqual("APEX THREAT // IRON WARDEN MECHA", title);
            ((GameObject)Field(hud, "bossIntro")).SetActive(true);
            ((Text)Field(hud, "bossIntroLabel")).text = title;
            ((CanvasGroup)Field(hud, "bossIntroGroup")).alpha = 1f;
            CheckTexts(canvas, "HUD (comms + boss + banner)", problems, "Terminal Picker", "Pause Menu", "Overlay", "Waypoints");
            Report(problems);
        }

        static readonly string[] AllCards =
        {
            "AdrenalineLoop", "KineticPlating", "OverclockedCadence", "PhaseDash", "PiercingRail", "ResonanceCapacitor", "RicochetRounds",
            "TetherSiphon", "TwinBeam", "VolatileImpact", "FrostRounds", "HeavyCaliber", "OverloadShield", "SoulMagnet", "VampiricEdge",
        };

        static StatusEffect Card(string id)
        {
            Assert.IsTrue(PlayerStatusPresets.TryGet(id, out StatusEffect card), id);
            return card;
        }

        [UnityTest]
        public IEnumerator Picker_AllFifteenCardsAtEveryTierFit()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Transform canvas = HudCanvas();
            var problems = new List<string>();
            for (int level = 1; level <= 3; level++)
                for (int first = 0; first < AllCards.Length; first += 3)
                {
                    PlayerUpgradeRun.Reset();
                    StatusEffect[] cards = AllCards.Skip(first).Take(3).Select(Card).ToArray();
                    if (level > 1)
                        foreach (StatusEffect c in cards) { PlayerUpgradeRun.Add(c); PlayerUpgradeRun.SetLevel(c.Id, level - 1); }
                    Call(hud, "PreviewCards", (IReadOnlyList<StatusEffect>)cards);
                    yield return null;
                    CheckTexts(Find(canvas, "Terminal Picker"), $"Picker Lv.{level} [{string.Join(", ", cards.Select(c => c.Id))}]", problems);
                }
            Report(problems);
        }

        [UnityTest]
        public IEnumerator PauseMenu_BriefingBuffsVolumeAndDisplayFit()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Transform canvas = HudCanvas();
            var problems = new List<string>();
            for (int level = 1; level <= 3; level++)
                for (int first = 0; first < AllCards.Length; first += 7)
                {
                    PlayerUpgradeRun.Reset();
                    foreach (string id in AllCards.Skip(first).Take(7)) { PlayerUpgradeRun.Add(Card(id)); PlayerUpgradeRun.SetLevel(id, level); }
                    Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
                    yield return null;
                    CheckTexts(Find(canvas, "Pause Menu"), $"Pause Lv.{level} from {AllCards[first]}", problems);
                    Call(hud, "ResumeFromPauseMenu");
                    yield return null;
                }
            // Overflow line with every card owned, and the windowed label.
            PlayerUpgradeRun.Reset();
            foreach (string id in AllCards) PlayerUpgradeRun.Add(Card(id));
            GameDisplayToggle(hud);
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            yield return null;
            CheckTexts(Find(canvas, "Pause Menu"), "Pause (all buffs, windowed)", problems);
            Call(hud, "ResumeFromPauseMenu");
            GameDisplayToggle(hud);
            Report(problems);
        }

        static void GameDisplayToggle(Component hud) => T("Managers.GameDisplaySettings").GetMethod("ToggleFullscreen").Invoke(null, null);

        [UnityTest]
        public IEnumerator Dialogue_ChoicesRepliesEndingsAndDefeatLinesFit()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Transform canvas = HudCanvas();
            foreach (Health enemy in GameObject.Find("Enemies").GetComponentsInChildren<Health>()) enemy.TryDamage(100000f, enemy.Domain);
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Prop(hud, "OverlayVisible"));
            var problems = new List<string>();
            CheckTexts(Find(canvas, "Overlay"), "Clear overlay (S1 choice)", problems);

            Type campaign = T("Managers.CampaignScript");
            Text prompt = (Text)Field(hud, "promptText"), reaction = (Text)Field(hud, "reactionText");
            Text[] replies = (Text[])Field(hud, "replyLabels");
            for (int s = 1; s <= 4; s++)
            {
                object choice = CallStatic(campaign, "GetChoiceAfter", s);
                prompt.text = LineText(Prop(choice, "Prompt"));
                object[] options = ((IEnumerable)Prop(choice, "Options")).Cast<object>().ToArray();
                for (int i = 0; i < options.Length; i++) replies[i].text = $"[{i + 1}]  {Prop(options[i], "Reply")}";
                foreach (object option in options)
                {
                    reaction.gameObject.SetActive(true);
                    reaction.text = LineText(Prop(option, "Reaction"));
                    CheckTexts(Find(canvas, "Overlay"), $"Choice after S{s}", problems);
                }
            }
            reaction.gameObject.SetActive(false);
            prompt.gameObject.SetActive(false);
            foreach (Text r in replies) r.transform.parent.gameObject.SetActive(false);
            Type narrative = T("Narrative.NarrativeScript");
            foreach (object tier in Enum.GetValues(T("Bond.BondTier")))
            {
                Call(hud, "SetDialogue", CallStatic(narrative, "GetEnding", tier));
                CheckTexts(Find(canvas, "Overlay"), $"Ending {tier}", problems);
            }
            Call(hud, "SetDialogue", Prop(GameObject.Find("Arena Flow").GetComponent("ArenaFlow"), "DefeatLines"));
            CheckTexts(Find(canvas, "Overlay"), "Defeat memories", problems);
            Report(problems);
        }
    }
}
