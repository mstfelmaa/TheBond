using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Armory 5-level weapon upgrades (pips, level label, power, UPGRADE · X CPU), the HUD reload state on the Soul
    /// Energy bar, the equipped weapon level readouts, the Overload Shield bar over HP, and exact Lv.1-3 card copy.
    /// Weapon levels and reload come from CORE through WeaponAndReloadBridge, so each check holds with or without them.
    /// </summary>
    public class ArmoryUpgradeAndReloadHudTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);
        static readonly Type Bridge = Type.GetType("TheBond.Managers.WeaponAndReloadBridge, Assembly-CSharp", true);
        static readonly Type CardText = Type.GetType("TheBond.Managers.UpgradeCardText, Assembly-CSharp", true);

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            ClearOverrides();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            ClearOverrides();
            Time.timeScale = 1f;
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        static void ClearOverrides() => Bridge.GetMethod("ClearOverrides").Invoke(null, null);
        static object B(string property) => Bridge.GetProperty(property).GetValue(null);
        static object BCall(string method, params object[] args) => Bridge.GetMethod(method).Invoke(null, args);
        static void BSet(string field, object value) => Bridge.GetField(field).SetValue(null, value);
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
        }

        // ---------------------------------------------------------------- Armory
        [UnityTest]
        public IEnumerator Armory_ShowsFivePipsLevelPowerAndUpgradeButtonState()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            ((UnityEngine.UI.Button)Get(menu, "ArmoryButton")).onClick.Invoke();
            int max = (int)B("MaxWeaponLevel");
            bool core = (bool)B("HasWeaponLevels");

            // Existing armory APIs untouched.
            Assert.AreEqual("EQUIPPED", Call(menu, "ArmoryStatus", 0));
            Assert.AreEqual("UNLOCK  3 CPU", Call(menu, "ArmoryAction", 1));

            // Pistol (unlocked, fresh meta): Lv.1 of 5, one lit pip, 52% power, an upgrade button.
            Assert.AreEqual(5, max, "five weapon levels");
            Assert.AreEqual($"LV.1 / {max}", Call(menu, "ArmoryLevelText", 0));
            Assert.AreEqual(max, (int)Call(menu, "ArmoryPipsShown", 0));
            Assert.AreEqual(1, (int)Call(menu, "ArmoryPipsFilled", 0));
            Assert.AreEqual("POWER 52%", Call(menu, "ArmoryPowerText", 0));
            int cost = (int)BCall("GetWeaponUpgradeCost", WeaponId.Handgun);
            Assert.AreEqual(core ? $"UPGRADE · {cost} CPU" : "UPGRADES OFFLINE", Call(menu, "ArmoryUpgradeLabel", 0));
            Assert.IsNull(Call(menu, "ArmoryUpgradeLabel", 1), "no upgrade on a locked weapon");

            if (!core)
            {
                Assert.IsFalse((bool)Call(menu, "ArmoryUpgradeInteractable", 0), "upgrades wait for CORE's weapon levels");
                Assert.IsFalse((bool)Call(menu, "ArmoryUpgrade", 0));
                Assert.AreEqual("WEAPON UPGRADES OFFLINE", Get(menu, "ArmoryNoticeText"));
                yield break;
            }

            // With CORE's levels: short on CPU -> disabled and a clear notice; then pay and level up.
            if (cost > 0)
            {
                Assert.IsFalse((bool)Call(menu, "ArmoryUpgradeInteractable", 0), "0 CPU cannot pay");
                Assert.IsFalse((bool)Call(menu, "ArmoryUpgrade", 0));
                Assert.AreEqual($"NEED {cost} CPU · YOU HAVE 0", Get(menu, "ArmoryNoticeText"));
            }
            RunEconomy.AddCpu(500);
            Assert.IsTrue((bool)Call(menu, "ArmoryUpgradeInteractable", 0));
            Assert.IsTrue((bool)Call(menu, "ArmoryUpgrade", 0));
            Assert.AreEqual("PISTOL UPGRADED TO LV.2", Get(menu, "ArmoryNoticeText"));
            Assert.AreEqual($"LV.2 / {max}", Call(menu, "ArmoryLevelText", 0));
            Assert.AreEqual(2, (int)Call(menu, "ArmoryPipsFilled", 0));
            Assert.AreEqual($"SAVED CPU  {RunEconomy.SavedCpu}", Get(menu, "ArmoryCpuText"), "CPU refreshed at once");

            for (int i = 0; i < 10 && !(bool)BCall("IsWeaponMaxed", WeaponId.Handgun); i++)
                Assert.IsTrue((bool)Call(menu, "ArmoryUpgrade", 0), $"upgrade step {i}");
            Assert.AreEqual($"LV.{max} MAX", Call(menu, "ArmoryLevelText", 0));
            Assert.AreEqual(max, (int)Call(menu, "ArmoryPipsFilled", 0));
            Assert.AreEqual("POWER 100%", Call(menu, "ArmoryPowerText", 0));
            Assert.AreEqual("MAXED", Call(menu, "ArmoryUpgradeLabel", 0));
            Assert.IsFalse((bool)Call(menu, "ArmoryUpgradeInteractable", 0));
            Assert.IsFalse((bool)Call(menu, "ArmoryUpgrade", 0));
        }

        // ---------------------------------------------------------------- Combat HUD
        [UnityTest]
        public IEnumerator Hud_ReloadTurnsTheSoulEnergyBarAmberAndShowsTheCue()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            yield return null;
            Assert.IsFalse((bool)Get(hud, "EnergyReloading"));
            Assert.IsFalse((bool)Get(hud, "ReloadCueVisible"));
            StringAssert.StartsWith("SOUL ENERGY", (string)Get(hud, "EnergyText"));

            BSet("ReloadOverride", (bool?)true);
            BSet("ReloadProgressOverride", 0.4f);
            yield return null;
            Assert.IsTrue((bool)Get(hud, "EnergyReloading"));
            Assert.AreEqual("RELOADING...", Get(hud, "EnergyText"));
            Assert.AreEqual(0.4f, (float)Get(hud, "EnergyFill01"), 0.001f, "bar follows reload progress");
            Assert.IsFalse((bool)Get(hud, "EnergyBright"), "amber, not the cyan near-partner tint");
            Assert.IsTrue((bool)Get(hud, "ReloadCueVisible"));
            Assert.AreEqual("RELOADING  40%", Get(hud, "ReloadCueText"));

            BSet("ReloadProgressOverride", 0.9f);
            yield return null;
            Assert.AreEqual(0.9f, (float)Get(hud, "EnergyFill01"), 0.001f);

            BSet("ReloadOverride", (bool?)false);
            yield return null;
            Assert.IsFalse((bool)Get(hud, "EnergyReloading"));
            Assert.IsFalse((bool)Get(hud, "ReloadCueVisible"));
            StringAssert.StartsWith("SOUL ENERGY", (string)Get(hud, "EnergyText"));
        }

        [UnityTest]
        public IEnumerator Hud_ShowsEquippedWeaponLevelOnTheWeaponBoxAndEscBriefing()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            yield return null;
            int level = (int)BCall("GetWeaponLevel", WeaponId.Handgun);
            Assert.AreEqual($"PISTOL · LV.{level}", Get(hud, "WeaponLevelText"));

            Call(hud, "OpenPauseMenu");
            yield return null;
            StringAssert.StartsWith($"EQUIPPED: PISTOL · LV.{level}", (string)Get(hud, "PauseEquippedText"));
            Call(hud, "ResumeFromPauseMenu");
            yield return null;

            Assert.AreEqual($"MELEE BLADE · LV.{BCall("GetWeaponLevel", WeaponId.MeleeBlade)}", BCall("LevelLabel", WeaponId.MeleeBlade));
        }

        [UnityTest]
        public IEnumerator Hud_OverloadShieldBarAppearsOverHpOnlyWhenOwned()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            yield return null;
            Assert.IsFalse((bool)Get(hud, "OperativeShieldVisible"), "no shield without Overload Shield");

            BSet("ShieldOverride", (Vector2?)new Vector2(14f, 35f));
            yield return null;
            Assert.IsTrue((bool)Get(hud, "OperativeShieldVisible"));
            Assert.AreEqual(0.4f, (float)Get(hud, "OperativeShieldFill01"), 0.001f);

            BSet("ShieldOverride", (Vector2?)Vector2.zero);
            yield return null;
            Assert.IsFalse((bool)Get(hud, "OperativeShieldVisible"));
        }

        // ---------------------------------------------------------------- Card copy
        static string Effect(string id, int level) => (string)CardText.GetMethod("Effect", new[] { typeof(string), typeof(int) }).Invoke(null, new object[] { id, level });

        [Test]
        public void Cards_EveryCardHasExactCopyAtEachTier()
        {
            Assert.AreEqual("+25% fire rate", Effect(PlayerUpgradeRun.OverclockedCadence, 1));
            Assert.AreEqual("+45% fire rate", Effect(PlayerUpgradeRun.OverclockedCadence, 2));
            Assert.AreEqual("+65% fire rate", Effect(PlayerUpgradeRun.OverclockedCadence, 3));
            Assert.AreEqual("-30% dash cooldown + wake", Effect(PlayerUpgradeRun.PhaseDash, 1));
            Assert.AreEqual("-45% dash CD + stronger wake", Effect(PlayerUpgradeRun.PhaseDash, 2));
            Assert.AreEqual("-55% dash CD + max wake", Effect(PlayerUpgradeRun.PhaseDash, 3));
            Assert.AreEqual("+30 max health", Effect(PlayerUpgradeRun.KineticPlating, 1));
            Assert.AreEqual("+65 max health", Effect(PlayerUpgradeRun.KineticPlating, 2));
            Assert.AreEqual("+105 max health", Effect(PlayerUpgradeRun.KineticPlating, 3));
            Assert.AreEqual("Partner kills heal you 13", Effect(PlayerUpgradeRun.TetherSiphon, 2));
            Assert.AreEqual("Regenerating 50 HP shield", Effect("OverloadShield", 3));

            // Lv.1 copy carries CORE's own numbers.
            Assert.AreEqual($"+{Mathf.RoundToInt(PlayerUpgradeLevels.KineticPlatingBonus(1))} max health", Effect(PlayerUpgradeRun.KineticPlating, 1));
            Assert.AreEqual($"+{Mathf.RoundToInt((PlayerUpgradeLevels.CadenceFireRate(1) - 1f) * 100f)}% fire rate", Effect(PlayerUpgradeRun.OverclockedCadence, 1));
            Assert.AreEqual($"Partner kills heal you {Mathf.RoundToInt(PlayerUpgradeLevels.TetherSiphonHeal(1))}", Effect(PlayerUpgradeRun.TetherSiphon, 1));

            var ids = ((IEnumerable)CardText.GetProperty("Ids").GetValue(null)).Cast<string>().ToArray();
            Assert.AreEqual(15, ids.Length);
            foreach (string id in ids)
            {
                string l1 = Effect(id, 1), l2 = Effect(id, 2), l3 = Effect(id, 3);
                Assert.IsNotEmpty(l1, id);
                Assert.AreNotEqual(l1, l2, $"{id} Lv.2 differs from Lv.1");
                Assert.AreNotEqual(l2, l3, $"{id} Lv.3 differs from Lv.2");
                foreach (string line in new[] { l1, l2, l3 })
                {
                    StringAssert.DoesNotContain("STRONGER", line);
                    StringAssert.DoesNotContain("MAX POWER", line);
                }
                Assert.AreEqual(l3, Effect(id, 7), "clamped to Lv.3");
            }
        }
    }
}
