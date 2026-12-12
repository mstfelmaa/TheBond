using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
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
    /// Five-sector side systems: the zone 2 "Hold the Ring" Sync Breach, ExplosiveNode hazards and their camera shake,
    /// memory nodes, the non-pausing comms banner, HUD readability and the de-hazed grade.
    /// </summary>
    public class SectorSystemsPlayModeTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);
        static readonly Type ExplosiveNodeType = Type.GetType("TheBond.Combat.ExplosiveNode, Assembly-CSharp", true);

        public static readonly string[] Arenas = ThreeArenaPlayModeTests.Arenas;
        public static readonly string[] BreachArenas = { "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly int[] MinExplosives = { 5, 6, 14, 6, 6 };

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            yield return null;
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
        }

        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static int BondValue() => (int)Get(Run.GetProperty("Bond").GetValue(null), "Value");
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);
        static object[] Zones() => ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray();
        static Component Hack() => Object.FindAnyObjectByType(Type.GetType("TheBond.Managers.HackZone, Assembly-CSharp", true)) as Component;

        static void Teleport(Vector3 position)
        {
            GameObject player = GameObject.Find("Player");
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator KillZone(int index)
        {
            foreach (Health enemy in Field<Health[]>(Zones()[index], "enemies"))
                enemy.TryDamage(10000f, enemy.Domain);
            yield return null;
            yield return null;
        }

        // ---------------------------------------------------------------- Sync Breach
        [UnityTest]
        public IEnumerator SyncBreach_HoldingTheRingDoublesSpeedRewardsBondAndDropsGateTwo([ValueSource(nameof(BreachArenas))] string arena)
        {
            yield return Load(arena);
            Component hack = Hack();
            Assert.IsNotNull(hack, $"{arena} has a Sync Breach ring");
            Assert.AreSame(hack, Field<Component>(Zones()[1], "breach"), "the breach gates zone 2");
            Assert.That(hack.transform.position.x, Is.InRange(27f, 59f), "the ring sits inside zone 2");
            Assert.AreEqual(3f, (float)Get(hack, "Radius"), 0.01f);
            Assert.IsFalse((bool)Get(hack, "IsActive"));

            // Reinforcements wait in their own pocket until the breach starts.
            Component encounter = OnFlow("EncounterDirector");
            object pocket = ((IEnumerable)Get(encounter, "Pockets")).Cast<object>().Single(p => Field<string>(p, "name") == "Breach Reinforcements");
            Health reinforcement = Field<Health[]>(pocket, "enemies")[0];
            Assert.IsFalse(((Behaviour)reinforcement.GetComponent("EnemyPursuer")).enabled);

            yield return KillZone(0);
            Teleport(new Vector3(30f, 0f, 0f));
            foreach (Health enemy in Field<Health[]>(Zones()[1], "enemies").Except(Field<Health[]>(pocket, "enemies")))
                enemy.TryDamage(10000f, enemy.Domain);
            yield return null;
            yield return null;
            Assert.IsTrue(Field<GameObject>(Zones()[1], "beams").activeSelf, "clearing zone 2's waves alone keeps gate 2 up");

            Teleport(hack.transform.position);
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(hack, "IsActive"), "stepping into the ring starts the breach");
            Assert.IsTrue((bool)Get(hack, "PlayerInside"));
            Assert.IsTrue(((Behaviour)reinforcement.GetComponent("EnemyPursuer")).enabled, "reinforcements attack during the breach");
            Component hud = OnFlow("ArenaHud");
            Assert.IsTrue((bool)Get(hud, "BreachVisible"));
            StringAssert.StartsWith("SYNC BREACH · ", (string)Get(hud, "BreachLabel"));
            StringAssert.Contains("%", (string)Get(hud, "BreachLabel"));

            // Inside the ring: 9 s base, doubled. Outside: base rate.
            float before = (float)Get(hack, "Progress01");
            Call(hack, "Advance", 0.9f);
            Assert.AreEqual(before + 0.2f, (float)Get(hack, "Progress01"), 0.02f, "inside the ring the breach runs at double speed");
            Teleport(new Vector3(30f, 0f, -4f));
            yield return null;
            Assert.IsFalse((bool)Get(hack, "PlayerInside"));
            before = (float)Get(hack, "Progress01");
            Call(hack, "Advance", 0.9f);
            Assert.AreEqual(before + 0.1f, (float)Get(hack, "Progress01"), 0.02f, "outside the ring the partner breaches alone");

            int bond = BondValue();
            Call(hack, "Advance", 20f);
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(hack, "IsComplete"));
            Assert.AreEqual(bond + 5, BondValue(), "+5 Bond on completion");
            Assert.IsFalse(Field<GameObject>(Zones()[1], "beams").activeSelf, "Laser Gate 2 drops when the breach completes");
            Assert.IsFalse(Field<Collider>(Zones()[1], "barrier").enabled);
            Assert.IsFalse((bool)Get(hud, "BreachVisible"));
            Assert.IsTrue(((System.Collections.Generic.List<string>)Get(hud, "CommsHistory")).Count >= 2, "breach start / complete go out over comms");
        }

        [UnityTest]
        public IEnumerator SyncBreach_OnlyInSectorsTwoToFive()
        {
            yield return Load("FirstArena");
            Assert.IsNull(Hack());
            Assert.IsNull(Field<Component>(Zones()[1], "breach"));
        }

        // ---------------------------------------------------------------- Explosive nodes
        [UnityTest]
        public IEnumerator ExplosiveNodes_PlacedInTacticalClustersDensestInSectorThree([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Component[] nodes = Object.FindObjectsByType(ExplosiveNodeType, FindObjectsSortMode.None).Cast<Component>().ToArray();
            int index = Array.IndexOf(Arenas, arena);
            Assert.GreaterOrEqual(nodes.Length, MinExplosives[index], $"{arena} explosive nodes");
            Assert.IsTrue(nodes.All(n => n.transform.parent != null && n.transform.parent.name == "Hazards"), "nodes are not counted as enemies");
            Health player = GameObject.Find("Player").GetComponent<Health>();
            foreach (Component node in nodes)
            {
                Assert.AreSame(player, new UnityEditor.SerializedObject(node).FindProperty("player").objectReferenceValue, "node damages the operative");
                Assert.Greater(Vector3.Distance(node.transform.position, GameObject.Find("Player").transform.position), 6f, "no node at the spawn");
            }
            Assert.IsNotNull(OnFlow("HazardFeedback"));
            if (arena == "ThirdArena")
                foreach (string other in Arenas.Where(a => a != "ThirdArena"))
                    Assert.Greater(nodes.Length, MinExplosives[Array.IndexOf(Arenas, other)], "the reactor deck is the densest trap field");
        }

        [UnityTest]
        public IEnumerator ExplosiveNode_DetonationShakesTheCamera()
        {
            yield return Load("ThirdArena");
            Component feedback = OnFlow("HazardFeedback");
            Component node = Object.FindObjectsByType(ExplosiveNodeType, FindObjectsSortMode.None).Cast<Component>()
                .OrderByDescending(n => Vector3.Distance(n.transform.position, GameObject.Find("Player").transform.position)).First();
            int shakes = (int)Get(feedback, "Shakes");
            Call(node, "Detonate");
            yield return null;
            Assert.IsTrue((bool)Get(node, "HasDetonated"));
            Assert.AreEqual(shakes + 1, (int)Get(feedback, "Shakes"), "Detonated -> PlayerCameraShake.TriggerGlobalShake(0.32, 0.28)");
        }

        // ---------------------------------------------------------------- Memory nodes and comms
        [UnityTest]
        public IEnumerator MemoryNodes_OneOrTwoPerSectorShowOnTheCommsBannerWithoutPausing([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Type memoryType = Type.GetType("TheBond.Managers.MemoryNode, Assembly-CSharp", true);
            Component[] memories = Object.FindObjectsByType(memoryType, FindObjectsSortMode.None).Cast<Component>().ToArray();
            Assert.That(memories.Length, Is.InRange(1, 2), $"{arena} memory nodes");
            Component memory = memories[0];
            Assert.IsFalse((bool)Get(memory, "IsRead"));
            Teleport(memory.transform.position + new Vector3(0.5f, 0f, 0f));   // walk-by
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(memory, "IsRead"));
            Component hud = OnFlow("ArenaHud");
            Assert.IsTrue((bool)Get(hud, "CommsVisible"));
            string text = (string)Get(Get(memory, "Line"), "Text");
            Assert.IsFalse(string.IsNullOrEmpty(text));
            Assert.AreEqual(text, Get(hud, "CommsText"));
            Assert.AreEqual(1f, Time.timeScale, "comms never pause play");
            Assert.IsFalse((bool)Get(hud, "OverlayVisible"));
        }

        [UnityTest]
        public IEnumerator MemoryNode_ShowsAnEPromptInRange()
        {
            yield return Load("FirstArena");
            Type memoryType = Type.GetType("TheBond.Managers.MemoryNode, Assembly-CSharp", true);
            Component memory = Object.FindObjectsByType(memoryType, FindObjectsSortMode.None).Cast<Component>().First();
            Component hud = OnFlow("ArenaHud");
            Assert.IsFalse((bool)Get(hud, "MemoryPromptVisible"));
            Teleport(memory.transform.position + new Vector3(2.2f, 0f, 0f));   // inside E range, outside walk-by
            yield return null;
            yield return null;
            Assert.IsFalse((bool)Get(memory, "IsRead"));
            Assert.IsTrue((bool)Get(hud, "MemoryPromptVisible"), "[E] prompt near an unread memory");
            Call(memory, "Trigger");
            yield return null;
            yield return null;
            Assert.IsFalse((bool)Get(hud, "MemoryPromptVisible"), "prompt leaves once read");
        }

        [UnityTest]
        public IEnumerator Comms_GateOpeningRadiosThePartner()
        {
            yield return Load("FirstArena");
            Component hud = OnFlow("ArenaHud");
            Assert.IsFalse((bool)Get(hud, "CommsVisible"));
            yield return KillZone(0);
            yield return null;
            Assert.IsTrue((bool)Get(hud, "CommsVisible"), "gate 1 opening triggers a comms line");
            StringAssert.Contains("PARTNER", (string)Get(hud, "CommsChannel"));
            Assert.AreEqual(1f, Time.timeScale);
        }

        // ---------------------------------------------------------------- HUD readability and grade
        [UnityTest]
        public IEnumerator Hud_PanelsAreOpaqueAndKeyTextIsBoldOutlined()
        {
            yield return Load("SecondArena");
            Transform canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(c => c.name.Contains("HUD")).transform;
            foreach (string panel in new[] { "Operative Status", "Boss Bar", "Sync Breach", "Comms Banner", "Threats", "Dialogue Strip", "Memory Prompt", "RMB  RAIL" })
            {
                Transform t = canvas.GetComponentsInChildren<Transform>(true).First(x => x.name == panel);
                Image fill = t.GetComponent<Image>();
                Assert.IsNotNull(fill, $"{panel} has a backing");
                Assert.That(fill.color.a, Is.InRange(0.9f, 0.92f), $"{panel} is 90-92% opaque obsidian");
                Assert.Less(Mathf.Max(fill.color.r, fill.color.g, fill.color.b), 0.05f, $"{panel} is near-black");
                Image[] border = t.Cast<Transform>().Where(c => c.name == "Hairline").Select(c => c.GetComponent<Image>()).ToArray();
                Assert.AreEqual(4, border.Length, $"{panel} has a 4-sided border");
                foreach (Image edge in border)
                {
                    var r = (RectTransform)edge.transform;
                    Assert.AreEqual(2f, Mathf.Min(r.rect.width, r.rect.height), 0.01f, $"{panel} border is 2 px");
                    Assert.GreaterOrEqual(edge.color.a, 0.95f, $"{panel} border is solid");
                }
            }

            // Every HUD label is at least 22 px at the 1080p reference (best-fit labels never shrink below it).
            foreach (Text t in canvas.GetComponentsInChildren<Text>(true))
            {
                int smallest = t.resizeTextForBestFit ? t.resizeTextMinSize : t.fontSize;
                Assert.GreaterOrEqual(smallest, 22, $"'{t.name}' ({t.text}) under {t.transform.parent.name} is too small");
            }
            var scaler = canvas.GetComponent<CanvasScaler>();
            Assert.AreEqual(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            Assert.AreEqual(new Vector2(1920f, 1080f), scaler.referenceResolution);

            Text[] texts = canvas.GetComponentsInChildren<Text>(true);
            Component hud = OnFlow("ArenaHud");
            foreach (string value in new[] { (string)Get(hud, "ZoneLabel"), (string)Get(hud, "BondReadout") })
            {
                Text text = texts.First(t => t.text == value);
                Assert.AreEqual(FontStyle.Bold, text.fontStyle, $"'{value}' is bold");
                Assert.That(text.fontSize, Is.InRange(28, 32), $"'{value}' is 28-32 px");
                Outline outline = text.GetComponent<Outline>();
                Assert.IsNotNull(outline, $"'{value}' has an outline");
                Assert.GreaterOrEqual(Mathf.Abs(outline.effectDistance.x), 2f, "outline distance ~2");
            }
            foreach (string label in new[] { "RMB", "SPACE / SHIFT", "Q" })
            {
                Text key = texts.First(t => t.name == "Key" && t.text.StartsWith(label));
                Assert.IsTrue(key.GetComponents<Shadow>().Length >= 2, $"ability key {label} has an outline and a drop shadow");
                Assert.AreEqual(FontStyle.Bold, key.fontStyle);
                Assert.GreaterOrEqual(key.fontSize, 22);
            }
            Text title = canvas.GetComponentsInChildren<Text>(true).First(t => t.name == "Title" && t.GetComponentsInParent<Transform>(true).Any(p => p.name == "Band"));
            Assert.GreaterOrEqual(title.fontSize, 30, "terminal card titles are large");
            Text effect = canvas.GetComponentsInChildren<Text>(true).First(t => t.name == "Effect");
            Assert.GreaterOrEqual(effect.fontSize, 22);
            Assert.IsNotNull(effect.GetComponent<Outline>());
        }

        [UnityTest]
        public IEnumerator Grade_IsDeHazedWithTightBloom([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Assert.IsFalse(RenderSettings.fog, "no global fog veil");
            Assert.Less(RenderSettings.ambientLight.maxColorComponent, 0.15f, "flat ambient stays low so blacks stay dark");
            // URP types live outside this test assembly's references: read the profile by reflection.
            Component volume = GameObject.Find("Global Volume").GetComponent("Volume");
            object profile = (object)volume.GetType().GetField("sharedProfile")?.GetValue(volume) ?? volume.GetType().GetProperty("sharedProfile").GetValue(volume);
            var components = ((IEnumerable)profile.GetType().GetField("components").GetValue(profile)).Cast<object>().ToArray();
            object Find(string component) => components.FirstOrDefault(x => x.GetType().Name == component);
            bool Active(string component) { object c = Find(component); return c != null && (bool)c.GetType().GetField("active").GetValue(c); }
            object Value(string component, string parameter)
            {
                object c = Find(component);
                object p = c.GetType().GetField(parameter).GetValue(c);
                return p.GetType().GetProperty("value").GetValue(p);
            }
            float Param(string component, string parameter) => (float)Value(component, parameter);
            Assert.GreaterOrEqual(Param("Bloom", "threshold"), 1f, "bloom threshold");
            Assert.LessOrEqual(Param("Bloom", "intensity"), 0.35f, "tight bloom intensity");
            Assert.LessOrEqual(Param("Bloom", "scatter"), 0.5f, "tight bloom scatter");
            Assert.LessOrEqual(Param("Bloom", "clamp"), 10f, "bloom is clamped");
            Assert.That(Param("ColorAdjustments", "contrast"), Is.InRange(20f, 25f));
            Assert.That(Param("ColorAdjustments", "saturation"), Is.InRange(10f, 15f));
            Assert.AreEqual("ACES", Value("Tonemapping", "mode").ToString());
            Assert.LessOrEqual(Param("Vignette", "intensity"), 0.25f);
            foreach (string lifting in new[] { "LiftGammaGain", "SplitToning", "ShadowsMidtonesHighlights", "ChromaticAberration" })
                Assert.IsFalse(Active(lifting), $"{lifting} is removed");
            if (Find("FilmGrain") != null && Active("FilmGrain")) Assert.AreEqual(0f, Param("FilmGrain", "intensity"));
            if (Find("DepthOfField") != null && Active("DepthOfField")) Assert.AreEqual("Off", Value("DepthOfField", "mode").ToString());
            Assert.IsTrue(GameObject.Find("Ceiling Lights").GetComponentsInChildren<Light>().Length >= 8, "ceiling bars and fills stay");
        }

        // ---------------------------------------------------------------- Sector identity
        [UnityTest]
        public IEnumerator SectorFour_IsDigitalHeavyWithDigitalBoss()
        {
            yield return Load("FourthArena");
            Health[] enemies = GameObject.Find("Enemies").GetComponentsInChildren<Health>();
            Assert.Greater(enemies.Count(e => e.Domain == DamageDomain.Digital), 2 * enemies.Count(e => e.Domain == DamageDomain.Physical));
            Health boss = enemies.Single(e => e.GetComponent("EnemyBoss") != null);
            Assert.AreEqual("DigitalBossEnemy", boss.name);
            Assert.AreEqual(DamageDomain.Digital, boss.Domain);
            Assert.AreEqual("NULL-SOVEREIGN", Get(boss.GetComponent("EnemyBoss"), "BossDisplayName"));
        }

        [UnityTest]
        public IEnumerator Capsule_OnlyInTheFinalSector([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            GameObject capsule = GameObject.Find("Containment Capsule (Rescue Objective)");
            if (arena == "FifthArena")
            {
                Assert.IsNotNull(capsule);
                Assert.Greater(capsule.transform.position.x, 80f, "far east end");
            }
            else Assert.IsNull(capsule, $"{arena} has no capsule");
        }
    }
}
