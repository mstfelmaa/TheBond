using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Roguelite layer: loot banks RAM / CPU with floating cues, terminal pick costs and REROLL, the Esc pause menu,
    /// the HUD economy / weapon readouts and onboarding strip, the end card's CPU SAVED and ARMORY, and the main menu armory.
    /// </summary>
    public class RogueliteEconomyPlayModeTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);
        static readonly Type RunLootType = Type.GetType("TheBond.Managers.RunLoot, Assembly-CSharp", true);
        static readonly Type TerminalType = Type.GetType("TheBond.Managers.BuffTerminal, Assembly-CSharp", true);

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
            PlayerPrefs.DeleteKey("TheBond.MasterVolume");
            AudioListener.volume = 1f;
            RunEconomy.ResetMetaForTests();
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();   // before the HUD's first frame
            yield return null;
            yield return null;
        }

        static IEnumerator WaitForScene(string scene)
        {
            for (int i = 0; i < 30 && SceneManager.GetActiveScene().name != scene; i++)
                yield return null;
            yield return null;
            Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
        }

        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static Component Hud() => OnFlow("ArenaHud");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);
        static object[] Zones() => ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray();
        static Component Terminal(int zone) => Field<Component>(Zones()[zone], "terminal");
        static GameObject Player() => GameObject.Find("Player");
        static string[] Cues() => (string[])Get(Hud(), "ActiveCues");

        static IEnumerator Collect(string prefab)
        {
            var loot = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Combat/{prefab}.prefab");
            Assert.IsNotNull(loot, prefab);
            Object.Instantiate(loot, Player().transform.position + new Vector3(0.3f, 0f, 0f), Quaternion.identity);
            for (int i = 0; i < 60; i++) yield return null;
        }

        // ---------------------------------------------------------------- Loot -> economy
        [UnityTest]
        public IEnumerator Loot_BanksRamAndCpuWithFloatingCues()
        {
            yield return Load("FirstArena");
            Assert.IsNotNull(OnFlow("RunLoot"), "the sector banks loot");
            StringAssert.AreEqualIgnoringCase("0", (string)Get(Hud(), "RamReadout"));
            StringAssert.AreEqualIgnoringCase("0", (string)Get(Hud(), "CpuReadout"));

            yield return Collect("LootRamPickup");
            Assert.AreEqual(12, RunEconomy.RunRam, "a RAM chip adds 12 RAM");
            Assert.AreEqual("12", Get(Hud(), "RamReadout"));
            Assert.Contains("+12 RAM", Cues(), "floating +12 RAM");

            yield return Collect("LootCpuPickup");
            Assert.AreEqual(1, RunEconomy.SavedCpu, "a CPU chip is saved at once");
            Assert.AreEqual(1, (int)RunLootType.GetProperty("CpuThisRun").GetValue(null));
            Assert.AreEqual("1", Get(Hud(), "CpuReadout"));
            Assert.Contains("+1 CPU", Cues());

            // A fresh run clears RAM but keeps the saved CPU.
            Run.GetMethod("ResetRun").Invoke(null, null);
            Assert.AreEqual(0, RunEconomy.RunRam);
            Assert.AreEqual(1, RunEconomy.SavedCpu);
        }

        [UnityTest]
        public IEnumerator PhysicalBoltThroughDigitalEnemy_ShowsPartnerOnlyCueThrottled()
        {
            yield return Load("FirstArena");
            Component loot = OnFlow("RunLoot");
            Call(loot, "ReportPartnerOnly", new Vector3(2f, 0f, 3f));
            yield return null;
            Assert.AreEqual(1, Cues().Count(c => c == "IMMUNE"));
            Call(loot, "ReportPartnerOnly", new Vector3(2f, 0f, 3f));
            yield return null;
            Assert.AreEqual(1, Cues().Count(c => c == "IMMUNE"), "one cue per burst, not one per pellet");

            // The cue fades out.
            yield return new WaitForSecondsRealtime(1.8f);
            Assert.IsFalse(Cues().Contains("IMMUNE"));

            // A real Physical bolt passing a Digital enemy raises it too.
            Health digital = GameObject.Find("Enemies").GetComponentsInChildren<Health>().First(h => h.Domain == DamageDomain.Digital);
            PlayerShooter shooter = Player().GetComponent<PlayerShooter>();
            var prefab = (PlayerProjectile)new SerializedObject(shooter).FindProperty("projectilePrefab").objectReferenceValue;
            Vector3 from = digital.transform.position + new Vector3(-3f, 1f, 0f);
            PlayerProjectile bolt = Object.Instantiate(prefab, from, Quaternion.identity);
            bolt.Launch(Player().transform, Vector3.right, DamageDomain.Physical, 1f);
            var fired = typeof(PlayerShooter).GetField("Fired", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((Action<PlayerProjectile>)fired.GetValue(shooter))?.Invoke(bolt);
            for (int i = 0; i < 20 && !Cues().Contains("IMMUNE"); i++) yield return null;
            Assert.Contains("IMMUNE", Cues(), "a physical bolt through a digital enemy shows the cue");
        }

        // ---------------------------------------------------------------- Terminal cost and reroll
        [UnityTest]
        public IEnumerator Terminal_FirstPickFreeThen25Ram_RerollCosts20()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Call(OnFlow("ZoneDirector"), "OpenGate", 0);
            Call(Terminal(0), "RequestOpen");
            yield return null;
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"));
            StringAssert.Contains("FIRST PICK FREE", (string)Get(hud, "PickHeaderText"));
            Assert.AreEqual("REROLL (20 RAM)", Get(hud, "RerollButtonLabel"));
            Assert.IsFalse((bool)Get(hud, "RerollButtonEnabled"), "no RAM, no reroll");
            Call(hud, "PickTerminalCard", 0);
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"), "the first pick costs nothing");
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
            Assert.AreEqual(0, RunEconomy.RunRam);

            yield return null;
            yield return null;
            Call(OnFlow("ZoneDirector"), "OpenGate", 1);
            Component second = Terminal(1);
            Call(second, "RequestOpen");
            yield return null;
            StringAssert.Contains("PICK 25 RAM", (string)Get(hud, "PickHeaderText"));
            Call(hud, "PickTerminalCard", 0);
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"), "25 RAM short: nothing installs");
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
            StringAssert.StartsWith("NOT ENOUGH RAM", (string)Get(hud, "PickNoticeText"));
            Assert.IsFalse((bool)Call(hud, "RerollTerminal"));

            RunEconomy.AddRam(45);
            yield return null;
            Assert.IsTrue((bool)Get(hud, "RerollButtonEnabled"));
            string[] before = ((IEnumerable)Get(second, "Offer")).Cast<StatusEffect>().Select(e => e.Id).ToArray();
            Assert.IsTrue((bool)Call(hud, "RerollTerminal"), "REROLL with 45 RAM");
            Assert.AreEqual(25, RunEconomy.RunRam, "reroll costs 20 RAM");
            Assert.AreEqual(0f, Time.timeScale, "rerolling keeps the game paused");
            StatusEffect[] after = ((IEnumerable)Get(second, "Offer")).Cast<StatusEffect>().ToArray();
            Assert.AreEqual(3, after.Length);
            Assert.IsFalse(after.Any(e => before.Contains(e.Id)), "three fresh cards");
            Assert.IsFalse(after.Any(e => PlayerUpgradeRun.Contains(e.Id)), "never an owned card");
            CollectionAssert.AreEqual(after.Select(e => e.Label).ToArray(), (string[])Get(hud, "TerminalCardTitles"));

            Call(hud, "PickTerminalCard", 1);
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"));
            Assert.AreEqual(0, RunEconomy.RunRam, "the second pick costs 25 RAM");
            Assert.IsTrue(PlayerUpgradeRun.Contains(after[1].Id));
            Assert.AreEqual(2, (int)TerminalType.GetProperty("RunPicks").GetValue(null));
        }

        // ---------------------------------------------------------------- Pause menu
        [UnityTest]
        public IEnumerator PauseMenu_FreezesPlay_SetsVolume_AndResumes()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Behaviour[] controls =
            {
                Player().GetComponent<PlayerMotor>(), Player().GetComponent<PlayerShooter>(), Player().GetComponent<PlayerAim>(),
                Player().GetComponent<PlayerWeaponLoadout>(),
            };
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            Assert.IsTrue((bool)Get(hud, "PauseMenuVisible"));
            Assert.AreEqual(0f, Time.timeScale, "Esc pauses the game");
            Assert.IsTrue(controls.All(c => !c.enabled), "move / fire / aim / weapon keys are off while paused");
            string menuText = string.Join(" ", GameObject.Find("Pause Menu").GetComponentsInChildren<UnityEngine.UI.Text>(true).Select(t => t.text));
            foreach (string item in new[] { "RESUME", "RESTART", "MAIN MENU", "MASTER VOLUME", "WASD", "1 / 2 / 3", "ESC" })
                StringAssert.Contains(item, menuText);

            // The buff picker cannot open on top of the pause menu.
            Call(OnFlow("ZoneDirector"), "OpenGate", 0);
            Call(Terminal(0), "RequestOpen");
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"));

            Call(hud, "SetMasterVolume", 0.4f);
            Assert.AreEqual(0.4f, AudioListener.volume, 0.001f);
            Assert.AreEqual(0.4f, (float)Get(hud, "MasterVolumeSlider"), 0.001f);

            Call(hud, "ResumeFromPauseMenu");
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse((bool)Get(hud, "PauseMenuVisible"));
            yield return null;
            yield return null;
            Assert.IsTrue(controls.All(c => c.enabled), "controls come back after resuming");

            // And the pause menu cannot open on top of the picker.
            Call(Terminal(0), "RequestOpen");
            yield return null;
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"));
            Assert.IsFalse((bool)Call(hud, "OpenPauseMenu"));
            Call(hud, "ClosePicker");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator PauseMenu_MainMenuEndsTheRunAtNormalSpeed()
        {
            yield return Load("SecondArena");
            Assert.IsTrue((bool)Call(Hud(), "OpenPauseMenu"));
            Call(OnFlow("ArenaFlow"), "LoadMainMenu", false);
            yield return WaitForScene("MainMenu");
            Assert.AreEqual(1f, Time.timeScale);
        }

        // ---------------------------------------------------------------- HUD readouts and onboarding
        [UnityTest]
        public IEnumerator Hud_ShowsWeaponSlotsAndOnboardingOnlyInSectorOne()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Assert.AreEqual("1 PISTOL · 2 SHOTGUN · 3 BLADE", Get(hud, "WeaponReadout"));
            Assert.IsTrue((bool)Get(hud, "OnboardingVisible"), "Sector 01 opens with the controls strip");
            StringAssert.Contains("WASD", (string)Get(hud, "OnboardingText"));

            // Unlocked weapons switch with 1 / 2 / 3 and the active slot follows.
            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(Player().GetComponent<PlayerWeaponLoadout>().TrySelect(WeaponId.Shotgun));
            yield return null;
            string rich = (string)Get(hud, "WeaponReadoutRich");
            int shotgun = rich.IndexOf("2 SHOTGUN", StringComparison.Ordinal);
            StringAssert.Contains("#59EDFF", rich.Substring(Mathf.Max(0, shotgun - 16), 16).ToUpperInvariant(), "the active slot is cyan");

            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(2.3f);
            Time.timeScale = 1f;
            Assert.IsFalse((bool)Get(hud, "OnboardingVisible"), "the strip leaves after 8 s");

            yield return Load("SecondArena");
            Assert.IsFalse((bool)Get(Hud(), "OnboardingVisible"), "no onboarding after Sector 01");
        }

        // ---------------------------------------------------------------- End cards and armory
        [UnityTest]
        public IEnumerator GameOver_ShowsCpuSavedAndArmoryButton()
        {
            yield return Load("SecondArena");
            yield return Collect("LootCpuPickup");
            Player().GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(Player().GetComponent<Health>().TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            Component hud = Hud();
            Assert.AreEqual("SIGNAL LOST", Get(hud, "OverlayTitle"));
            StringAssert.StartsWith("+1 CPU SAVED", (string)Get(hud, "CpuSavedText"));
            Assert.AreEqual("ARMORY / MAIN MENU", Get(hud, "ArmoryButtonLabel"));
            Assert.AreEqual("RESTART", Get(hud, "PrimaryButtonLabel"));
            Assert.AreEqual("RETRY RUN", Get(hud, "SecondaryButtonLabel"));

            // The bottom row's three buttons never overlap.
            yield return null;
            var buttons = new[] { "Primary Button", "Restart Button", "Armory Button" }
                .Select(n => GameObject.Find("Arena Flow").GetComponentsInChildren<RectTransform>(true).First(r => r.name == n)).ToArray();
            for (int i = 0; i < buttons.Length; i++)
                for (int j = i + 1; j < buttons.Length; j++)
                    Assert.IsFalse(WorldRect(buttons[i]).Overlaps(WorldRect(buttons[j])), $"{buttons[i].name} overlaps {buttons[j].name}");

            buttons[2].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return WaitForScene("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Assert.IsTrue((bool)Get(menu, "ArmoryVisible"), "ARMORY / MAIN MENU opens the armory");
            Assert.AreEqual("SAVED CPU  1", Get(menu, "ArmoryCpuText"));
        }

        [UnityTest]
        public IEnumerator SectorClear_HasNoArmoryButton_VictoryDoes()
        {
            yield return Load("FirstArena");
            foreach (Health enemy in GameObject.Find("Enemies").GetComponentsInChildren<Health>()) enemy.TryDamage(10000f, enemy.Domain);
            yield return null;
            yield return null;
            Assert.AreEqual("ARENA CLEAR", Get(Hud(), "OverlayTitle"));
            Assert.IsNull(Get(Hud(), "ArmoryButtonLabel"), "mid-run clears keep going");

            yield return Load("FifthArena");
            foreach (Health enemy in GameObject.Find("Enemies").GetComponentsInChildren<Health>()) enemy.TryDamage(10000f, enemy.Domain);
            yield return null;
            yield return null;
            Assert.AreEqual("BODY SECURED", Get(Hud(), "OverlayTitle"));
            Assert.AreEqual("ARMORY / MAIN MENU", Get(Hud(), "ArmoryButtonLabel"));
            StringAssert.StartsWith("+0 CPU SAVED", (string)Get(Hud(), "CpuSavedText"));
        }

        [UnityTest]
        public IEnumerator MainMenuArmory_UnlocksWithCpuAndEquipsTheStartingWeapon()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Assert.IsFalse((bool)Get(menu, "ArmoryVisible"));
            ((UnityEngine.UI.Button)Get(menu, "ArmoryButton")).onClick.Invoke();
            Assert.IsTrue((bool)Get(menu, "ArmoryVisible"));
            Assert.AreEqual("SAVED CPU  0", Get(menu, "ArmoryCpuText"));
            Assert.AreEqual("EQUIPPED", Call(menu, "ArmoryStatus", 0), "the pistol starts equipped");
            Assert.AreEqual("LOCKED  ·  3 CPU", Call(menu, "ArmoryStatus", 1));
            Assert.AreEqual("UNLOCK  3 CPU", Call(menu, "ArmoryAction", 1));
            Assert.AreEqual("UNLOCK  4 CPU", Call(menu, "ArmoryAction", 2));
            Assert.IsFalse((bool)Call(menu, "ArmoryActivate", 1), "3 CPU short");
            Assert.IsFalse(RunEconomy.IsWeaponUnlocked(WeaponId.Shotgun));

            RunEconomy.AddCpu(7);
            Assert.AreEqual("SAVED CPU  7", Get(menu, "ArmoryCpuText"));
            Assert.IsTrue((bool)Call(menu, "ArmoryActivate", 2), "unlock the blade");
            Assert.IsTrue((bool)Call(menu, "ArmoryActivate", 1), "unlock the shotgun");
            Assert.AreEqual(0, RunEconomy.SavedCpu);
            Assert.AreEqual(WeaponId.Shotgun, RunEconomy.EquippedWeapon, "a fresh unlock is equipped");
            Assert.AreEqual("EQUIPPED", Call(menu, "ArmoryStatus", 1));
            Assert.AreEqual("UNLOCKED", Call(menu, "ArmoryStatus", 2));
            Assert.AreEqual("EQUIP", Call(menu, "ArmoryAction", 2));
            Assert.IsNull(Call(menu, "ArmoryAction", 1), "no button on the equipped weapon");

            Call(menu, "ToggleArmory");
            ((UnityEngine.UI.Button)Get(menu, "PlayButton")).onClick.Invoke();
            yield return WaitForScene("StartCorridor");   // the Awakening Chamber before Sector 01
            Assert.AreEqual(WeaponId.Shotgun, Player().GetComponent<PlayerWeaponLoadout>().CurrentWeapon, "the run starts with the equipped weapon");
            Assert.AreEqual(WeaponId.Shotgun, Player().GetComponent<PlayerShooter>().CurrentWeapon);
        }

        static Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }
    }
}
