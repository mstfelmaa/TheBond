using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// HUD polish: the 0.35 s missclick guard and open animation on the buff picker and the clear card's replies, the
    /// camera occluder fade, the S5 fall safety net and dialogue freeze, the Esc tactical briefing (weapon skills and
    /// tiered buffs), icon-only RAM / CPU, the icon ability cards and the 15-card catalog copy with tier pills.
    /// </summary>
    public class HudPolishPlayModeTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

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
            yield return null;
            yield return null;
        }

        static Type T(string fullName) => Type.GetType(fullName + ", Assembly-CSharp", true);
        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static Component Hud() => OnFlow("ArenaHud");
        static Component Flow() => OnFlow("ArenaFlow");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static T F<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);
        static object[] Zones() => ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray();
        static Component Terminal(int zone) => F<Component>(Zones()[zone], "terminal");
        static GameObject Player() => GameObject.Find("Player");

        static void Teleport(Vector3 position)
        {
            var controller = Player().GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            Player().transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator ClearSector()
        {
            ReplicaRebirth.Skip();
            foreach (Health enemy in GameObject.Find("Enemies").GetComponentsInChildren<Health>())
                if (!enemy.IsDead) enemy.TryDamage(100000f, enemy.Domain);
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(Flow(), "IsClear"));
            Assert.IsTrue((bool)Get(Hud(), "OverlayVisible"));
        }

        // ---------------------------------------------------------------- Missclick guard + open animation
        [UnityTest]
        public IEnumerator Guard_PickerIgnoresClicksAndKeysForTheFirst035sThenInstalls()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Call(OnFlow("ZoneDirector"), "OpenGate", 0);
            Call(Terminal(0), "RequestOpen");
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"));
            Assert.IsTrue((bool)Get(hud, "PickerInputLocked"), "guard is up right after opening");
            yield return null;
            Assert.IsFalse((bool)Get(hud, "PickerCardsInteractable"), "cards are not clickable yet");
            Assert.Less((float)Get(hud, "PickerReveal01"), 1f, "cards are still animating in");
            Assert.IsFalse((bool)Call(hud, "SubmitCardInput", 0), "an early click / key is ignored");
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"));
            Assert.AreEqual(0, PlayerUpgradeRun.Count);

            yield return new WaitForSecondsRealtime(HudConst("InputLockSeconds") + 0.05f);
            yield return null;
            Assert.IsFalse((bool)Get(hud, "PickerInputLocked"));
            Assert.IsTrue((bool)Get(hud, "PickerCardsInteractable"));
            Assert.AreEqual(1f, (float)Get(hud, "PickerReveal01"), 0.001f, "the 0.25 s open animation is done");
            Transform card = GameObject.Find("Terminal Picker").transform.Find("Card 1");
            Assert.AreEqual(1f, card.GetComponent<CanvasGroup>().alpha, 0.001f);
            Assert.IsTrue((bool)Call(hud, "SubmitCardInput", 0), "after the guard the pick goes through");
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"));
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
        }

        [UnityTest]
        public IEnumerator Guard_ClearCardRepliesIgnoreInputForTheFirst035s()
        {
            yield return Load("FirstArena");
            yield return ClearSector();
            Component hud = Hud();
            Assert.IsTrue((bool)Get(hud, "OverlayInputLocked"));
            Assert.IsFalse((bool)Get(hud, "ReplyButtonsInteractable"));
            Assert.IsFalse((bool)Call(hud, "SubmitReplyInput", 0));
            Assert.IsFalse((bool)Get(Flow(), "ChoiceResolved"), "no reply was picked by the stray input");
            Assert.Less((float)Get(hud, "OverlayReveal01"), 1f);

            yield return new WaitForSecondsRealtime(HudConst("InputLockSeconds") + 0.05f);
            yield return null;
            Assert.IsTrue((bool)Get(hud, "ReplyButtonsInteractable"));
            Assert.IsTrue((bool)Call(hud, "SubmitReplyInput", 1));
            Assert.IsTrue((bool)Get(Flow(), "ChoiceResolved"));
        }

        static float HudConst(string name) => (float)T("TheBond.Managers.ArenaHud").GetField(name).GetValue(null);

        // ---------------------------------------------------------------- Camera occluder fade
        [UnityTest]
        public IEnumerator Occluder_PillarBetweenCameraAndOperativeFadesAndRestores()
        {
            yield return Load("FirstArena");
            Component fade = (Component)Get(Flow(), "OccluderFade");
            Assert.IsNotNull(fade, "ArenaFlow wires the fade");
            Assert.AreSame(Camera.main.gameObject, fade.gameObject, "on the main camera");

            Vector3 chest = Player().transform.position + Vector3.up * 1.1f;
            Vector3 cam = Camera.main.transform.position;
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pillar.name = "Test Pillar";
            pillar.transform.position = Vector3.Lerp(cam, chest, 0.6f);
            pillar.transform.localScale = new Vector3(1.4f, 1.4f, 1.4f);
            var renderer = pillar.GetComponent<Renderer>();
            Material original = renderer.sharedMaterial;
            Assert.IsTrue(original.HasProperty("_BaseColor") || original.HasProperty("_Color"));
            Physics.SyncTransforms();

            yield return new WaitForSecondsRealtime(0.4f);
            Assert.IsTrue((bool)Call(fade, "IsFaded", renderer), "the blocking pillar fades");
            Assert.AreEqual(0.28f, (float)Call(fade, "AlphaOf", renderer), 0.02f);
            Assert.AreNotSame(original, renderer.sharedMaterial, "a transparent runtime clone stands in");
            Assert.AreEqual(3000, renderer.sharedMaterial.renderQueue);
            Assert.IsFalse(GameObject.Find("Arena Floor").GetComponentsInChildren<Renderer>().Any(r => (bool)Call(fade, "IsFaded", r)), "floors never fade");

            pillar.transform.position += new Vector3(40f, 0f, 0f);
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsFalse((bool)Call(fade, "IsFaded", renderer), "stepping clear restores it");
            Assert.AreSame(original, renderer.sharedMaterial, "the exact original shared material is back");

            // Disabling the fade mid-fade restores at once (no leaked clones on scene change).
            pillar.transform.position -= new Vector3(40f, 0f, 0f);
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsTrue((bool)Call(fade, "IsFaded", renderer));
            ((Behaviour)fade).enabled = false;
            Assert.AreSame(original, renderer.sharedMaterial);
            Assert.AreEqual(0, (int)Get(fade, "FadedCount"));
        }

        // ---------------------------------------------------------------- S5 floor, safety net, dialogue freeze
        [UnityTest]
        public IEnumerator SectorFive_FloorIsContinuousAndAFallSnapsBackOntoTheNavMesh()
        {
            yield return Load("FifthArena");
            Component layout = OnFlow("SectorLayout");
            // Every walkable 1 m sample has ground under it and NavMesh on it (no seams to slip through).
            foreach (RectInt room in (RectInt[])Get(layout, "Rooms"))
                for (float x = room.xMin + 0.5f; x < room.xMax; x += 1f)
                    for (float z = room.yMin + 0.5f; z < room.yMax; z += 1f)
                    {
                        Assert.IsTrue(Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore), $"ground at ({x}, {z})");
                        Assert.Greater(hit.point.y, -0.3f, $"no hole at ({x}, {z})");
                    }

            Component flow = Flow();
            Teleport(new Vector3(40f, -3f, 0f));
            yield return null;
            yield return null;
            Assert.AreEqual(1, (int)Get(flow, "SafetySnaps"), "the safety net fired");
            Vector3 p = Player().transform.position;
            Assert.Greater(p.y, -0.5f, "back on the floor");
            Assert.IsTrue(NavMesh.SamplePosition(p, out _, 1f, NavMesh.AllAreas), "on the NavMesh");
            for (int i = 0; i < 20; i++) yield return null;
            Assert.Greater(Player().transform.position.y, -0.5f, "and she stays there");
        }

        [UnityTest]
        public IEnumerator SectorFive_DialogueFreezesTheOperativeAndThePickerToo()
        {
            yield return Load("FifthArena");
            Component flow = Flow();
            var motor = Player().GetComponent<PlayerMotor>();
            Assert.IsFalse((bool)Get(flow, "OperativeMotionFrozen"));
            yield return ClearSector();
            yield return null;
            Assert.IsTrue((bool)Get(flow, "OperativeMotionFrozen"), "the ending card holds her still");
            Assert.IsFalse(motor.enabled);
            Vector3 before = Player().transform.position;
            motor.MoveInputOverride = new Vector2(1f, 0f);
            for (int i = 0; i < 15; i++) yield return null;
            Assert.Less(Vector3.Distance(before, Player().transform.position), 0.01f, "no drift, dash momentum or gravity during dialogue");
            motor.MoveInputOverride = null;
        }

        [UnityTest]
        public IEnumerator Picker_HoldsTheOperativeAndHandsControlBackOnClose()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            var motor = Player().GetComponent<PlayerMotor>();
            Call(OnFlow("ZoneDirector"), "OpenGate", 0);
            Call(Terminal(0), "RequestOpen");
            yield return null;
            Assert.IsTrue((bool)Get(Flow(), "OperativeMotionFrozen"));
            Assert.IsFalse(motor.enabled);
            Call(hud, "ClosePicker");
            yield return null;
            yield return null;
            Assert.IsFalse((bool)Get(Flow(), "OperativeMotionFrozen"));
            Assert.IsTrue(motor.enabled, "control comes back once the picker closes");
        }

        // ---------------------------------------------------------------- Esc briefing, economy icons, ability icons
        [UnityTest]
        public IEnumerator Pause_BriefingListsWeaponSkillsAndTieredBuffs()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            Assert.AreEqual("No buffs acquired yet", Get(hud, "PauseEmptyBuffText"));
            StringAssert.Contains("PISTOL", (string)Get(hud, "PauseEquippedText"));
            string controls = (string)Get(hud, "PauseControlsText");
            foreach (string item in new[] { "LMB", "RMB", "RAIL PIERCER", "CONCUSSION BLAST", "WHIRLWIND PLASMA SLASH", "SPACE / SHIFT", "Soul Dash", "Bond Sync", "1 / 2 / 3", "SCROLL" })
                StringAssert.Contains(item, controls);
            Call(hud, "ResumeFromPauseMenu");
            yield return null;
            yield return null;

            StatusEffect[] catalog = PlayerStatusPresets.Catalog.Take(2).ToArray();
            foreach (StatusEffect card in catalog) PlayerUpgradeRun.Add(card);
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            string[] lines = (string[])Get(hud, "PauseBuffLines");
            Assert.AreEqual(2, lines.Length);
            for (int i = 0; i < 2; i++)
            {
                StringAssert.StartsWith("LV.1", lines[i], "tier badge");
                StringAssert.Contains(catalog[i].Label, lines[i]);
            }
            Assert.IsNull(Get(hud, "PauseEmptyBuffText"));
            Call(hud, "ResumeFromPauseMenu");
        }

        [UnityTest]
        public IEnumerator Hud_EconomyUsesIconsAndAbilityCardsFillAndSwapTheRmbIcon()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Assert.IsTrue((bool)Get(hud, "EconomyUsesIcons"));
            Assert.AreEqual("0", Get(hud, "RamReadout"), "number only, no RAM text");
            RunEconomy.AddRam(12);
            yield return null;
            Assert.AreEqual("12", Get(hud, "RamReadout"));
            CollectionAssert.AreEqual(new[] { "RMB", "SHIFT", "Q" }, (string[])Get(hud, "AbilityBadges"));
            Assert.AreEqual(1f, (float)Get(hud, "DashIconFill01"), 0.01f, "dash ready: full fill");

            Sprite rail = (Sprite)Get(hud, "RmbIconSprite");
            RunEconomy.AddCpu(100000);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return null;
            Sprite blast = (Sprite)Get(hud, "RmbIconSprite");
            Assert.AreNotSame(rail, blast, "the RMB icon follows the weapon");
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return null;
            Assert.AreSame(rail, Get(hud, "RmbIconSprite"));

            Player().GetComponent<PlayerMotor>().TryDash(Vector3.forward);
            yield return null;
            yield return null;
            Assert.Less((float)Get(hud, "DashIconFill01"), 1f, "dash on cooldown: the icon refills");
        }

        // ---------------------------------------------------------------- Card copy and tiers
        [UnityTest]
        public IEnumerator Cards_AllFifteenHaveCopyAndThePickerShowsTierPills()
        {
            Type text = T("TheBond.Managers.UpgradeCardText");
            Assert.AreEqual(15, (int)text.GetProperty("CardCount").GetValue(null));
            foreach (string id in new[] { "FrostRounds", "VampiricEdge", "OverloadShield", "SoulMagnet", "HeavyCaliber" })
            {
                Assert.IsTrue((bool)text.GetMethod("Has").Invoke(null, new object[] { id }), id);
                Assert.IsNotEmpty((string)text.GetMethod("Effect", new[] { typeof(string) }).Invoke(null, new object[] { id }));
            }
            foreach (StatusEffect card in PlayerStatusPresets.Catalog)
                Assert.IsTrue((bool)text.GetMethod("Has").Invoke(null, new object[] { card.Id }), $"{card.Id} has copy");
            Assert.AreEqual("PARTNER", text.GetMethod("CategoryLabel").Invoke(null, new object[] { "SoulMagnet" }));
            Assert.AreEqual("MOBILITY", text.GetMethod("CategoryLabel").Invoke(null, new object[] { "OverloadShield" }));
            Assert.AreEqual("NEW · LV.1", text.GetMethod("TierPill").Invoke(null, new object[] { 1 }));
            Assert.AreEqual("UPGRADE · LV.2", text.GetMethod("TierPill").Invoke(null, new object[] { 2 }));
            Assert.AreEqual("MAX · LV.3", text.GetMethod("TierPill").Invoke(null, new object[] { 3 }));

            Type levels = T("TheBond.Managers.UpgradeLevels");
            Assert.AreEqual(3, (int)levels.GetProperty("MaxLevel").GetValue(null));
            StatusEffect first = PlayerStatusPresets.Catalog[0];
            Assert.AreEqual(0, (int)levels.GetMethod("LevelOf").Invoke(null, new object[] { first.Id }));
            PlayerUpgradeRun.Add(first);
            Assert.GreaterOrEqual((int)levels.GetMethod("LevelOf").Invoke(null, new object[] { first.Id }), 1);
            PlayerUpgradeRun.Reset();

            yield return Load("FirstArena");
            Component hud = Hud();
            Call(OnFlow("ZoneDirector"), "OpenGate", 0);
            Call(Terminal(0), "RequestOpen");
            string[] tiers = (string[])Get(hud, "TerminalCardTiers");
            Assert.AreEqual(3, tiers.Length);
            Assert.IsTrue(tiers.All(t => t == "NEW · LV.1"), "a fresh run offers new cards at Lv.1");
            Assert.IsTrue(((Sprite[])Get(hud, "TerminalCardSprites")).All(s => s != null), "art, or a crest fallback");
            Call(hud, "ClosePicker");
        }
    }
}
