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
    /// <summary>Stand-in for COMBAT's upcoming BossPhaseShield: the HUD finds any boss component with a bool IsShieldActive.</summary>
    public class FakePhaseShield : MonoBehaviour
    {
        public bool IsShieldActive { get; set; } = true;
        public float ShieldNormalized { get; set; } = 0.6f;
    }

    /// <summary>Stand-in for BossReplica's upcoming HasRebirthed.</summary>
    public class FakeReplicaRebirth : MonoBehaviour
    {
        public bool HasRebirthed { get; set; }
    }

    /// <summary>
    /// "IMMUNE" for Physical shots through Digital enemies, the "+25 HP" health pickup cue, HP carried across sectors with a
    /// +28 recovery (never a full heal, reset on a fresh run), the wider electric floor gauntlets, the S3 bridge side rails,
    /// and the boss shield / replica rebirth HUD.
    /// </summary>
    public class HealthTrapsPlayModeTests
    {
        static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly int[] Pads = { 3, 4, 5, 5, 4 };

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
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static GameObject Player() => GameObject.Find("Player");
        static string[] Cues() => (string[])Get(Hud(), "ActiveCues");
        static float? Saved() => (float?)Run.GetProperty("SavedOperativeHealth").GetValue(null);
        static Health[] Bosses() => GameObject.Find("Enemies").GetComponentsInChildren<Health>().Where(e => e.GetComponent("EnemyBoss") != null).ToArray();

        static void Teleport(Vector3 position)
        {
            GameObject player = Player();
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator WaitForScene(string scene)
        {
            for (int i = 0; i < 200 && SceneManager.GetActiveScene().name != scene; i++) yield return null;
            Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
            for (int i = 0; i < 4; i++) yield return null;
        }

        // ---------------------------------------------------------------- IMMUNE and pickups
        [UnityTest]
        public IEnumerator Immune_PhysicalShotsThroughDigitalEnemiesFloatImmuneOnce()
        {
            yield return Load("FirstArena");
            Component loot = OnFlow("RunLoot");
            Call(loot, "ReportPartnerOnly", new Vector3(2f, 0f, 3f));
            yield return null;
            Assert.AreEqual(1, Cues().Count(c => c == "IMMUNE"));
            for (int i = 0; i < 5; i++) Call(loot, "ReportPartnerOnly", new Vector3(2f, 0f, 3f));
            yield return null;
            Assert.AreEqual(1, Cues().Count(c => c == "IMMUNE"), "rapid shots do not stack");
            Assert.IsFalse(Cues().Any(c => c.Contains("PARTNER ONLY")), "the old cue is gone");
        }

        [UnityTest]
        public IEnumerator Pickups_HealthPickupFloatsGreenPlusTwentyFiveHpWithoutBanking()
        {
            yield return Load("FirstArena");
            Type hud = T("TheBond.Managers.ArenaHud");
            Type kind = T("TheBond.Combat.LootKind");
            object K(int v) => Enum.ToObject(kind, v);
            Assert.AreEqual("+25 HP", hud.GetMethod("BankedText").Invoke(null, new[] { K(2), 25 }));
            Assert.AreEqual("+12 RAM", hud.GetMethod("BankedText").Invoke(null, new[] { K(0), 12 }));
            Assert.AreEqual("+1 CPU", hud.GetMethod("BankedText").Invoke(null, new[] { K(1), 1 }));

            Component loot = OnFlow("RunLoot");
            int ram = RunEconomy.RunRam, cpu = RunEconomy.SavedCpu;
            loot.GetType().GetMethod("OnCollected", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(loot, new[] { K(2), 25, (object)Player().transform.position });
            yield return null;
            Assert.Contains("+25 HP", Cues(), "emerald +25 HP cue");
            Assert.AreEqual(ram, RunEconomy.RunRam, "a health pickup is not RAM");
            Assert.AreEqual(cpu, RunEconomy.SavedCpu, "nor CPU");
        }

        // ---------------------------------------------------------------- Carried health
        [UnityTest]
        public IEnumerator CarriedHealth_NextSectorStartsWithExitHpPlusTwentyEightNotAFullHeal()
        {
            yield return Load("FirstArena");
            Health hp = Player().GetComponent<Health>();
            Player().GetComponent<PlayerLastStand>().enabled = false;
            hp.TryDamage(hp.MaxHealth - 40f, DamageDomain.Physical);
            Assert.AreEqual(40f, hp.CurrentHealth, 0.01f);
            Assert.IsNull(Saved());
            Call(GameObject.Find("Arena Flow").GetComponent("ArenaFlow"), "LoadNextSector");
            Assert.AreEqual(68f, Saved().Value, 0.01f, "exit HP + 28");
            yield return WaitForScene("SecondArena");

            Health next = Player().GetComponent<Health>();
            Assert.AreEqual(Mathf.Min(next.MaxHealth, 68f), next.CurrentHealth, 0.01f, "carried HP, not a full heal");
            Assert.Less(next.CurrentHealth, next.MaxHealth);
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "CarriedHealthApplied"));
            Assert.IsTrue((bool)Get(Player().GetComponent<PlayerLastStand>(), "LastStandAvailable"), "the adjustment never spends Last Stand");
            Assert.AreEqual(1, (int)Get(Hud(), "RecoveryToasts"));
            Assert.Contains("+28 HP RECOVERY", Cues(), "green recovery toast");
        }

        [UnityTest]
        public IEnumerator CarriedHealth_IsCappedAtMaxAndClearedByAFreshRun()
        {
            yield return Load("FirstArena");
            Health hp = Player().GetComponent<Health>();
            hp.TryDamage(10f, DamageDomain.Physical);
            Call(OnFlow("ArenaFlow"), "LoadNextSector");
            Assert.AreEqual(hp.MaxHealth, Saved().Value, 0.01f, "never above max");
            yield return WaitForScene("SecondArena");
            Assert.AreEqual(Player().GetComponent<Health>().MaxHealth, Player().GetComponent<Health>().CurrentHealth, 0.01f);

            // A full-run retry starts fresh at full HP.
            Player().GetComponent<Health>().TryDamage(50f, DamageDomain.Physical);
            Call(OnFlow("ArenaFlow"), "RetryRun");
            Assert.IsNull(Saved(), "retry clears the carried HP");
            yield return WaitForScene("FirstArena");
            Health fresh = Player().GetComponent<Health>();
            Assert.AreEqual(fresh.MaxHealth, fresh.CurrentHealth, 0.01f);
            Assert.IsFalse((bool)Get(OnFlow("ArenaFlow"), "CarriedHealthApplied"));
            Assert.AreEqual(0, (int)Get(Hud(), "RecoveryToasts"));
        }

        // ---------------------------------------------------------------- Floor traps
        [UnityTest]
        public IEnumerator FloorTraps_EverySectorRunsAStaggeredGauntletClearOfSpawnsAndTerminals([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Component[] pads = GameObject.Find("Interactive Hazards").GetComponentsInChildren(T("TheBond.Combat.Hazards.FloorHazardPad"));
            Assert.AreEqual(Pads[i], pads.Length, $"{arena} electric floor pads");
            var delays = pads.Select(p => (float)p.GetType().GetField("startDelay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(p)).ToArray();
            Assert.GreaterOrEqual(delays.Distinct().Count(), Mathf.Min(3, pads.Length - 1), "staggered phase offsets");
            Vector3[] terminals = UnityEngine.Object.FindObjectsByType(T("TheBond.Managers.BuffTerminal"), FindObjectsSortMode.None).Cast<Component>().Select(c => c.transform.position).ToArray();
            Health[] enemies = GameObject.Find("Enemies").GetComponentsInChildren<Health>();
            foreach (Component pad in pads)
            {
                Vector3 p = pad.transform.position;
                Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", p.x, p.z));
                Assert.Greater(Vector3.Distance(p, new Vector3(-6f, 0f, 0f)), 4f, "not on the spawn");
                foreach (Vector3 t in terminals) Assert.Greater(Flat(p - t), 2.5f, "not under a terminal");
                foreach (Health e in enemies) Assert.GreaterOrEqual(Flat(p - e.transform.position), 1.9f, $"{pad.name} at {p} sits on {e.name}");
            }
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // ---------------------------------------------------------------- S3 bridge rails
        [UnityTest]
        public IEnumerator Bridges_SectorThreeBridgesHaveSolidSideRails()
        {
            yield return Load("ThirdArena");
            // Reactor bridge 1 (x 2..16, z -4..2) and bridge 2 (x 46..56, z -2..4).
            foreach (var (x0, x1, z0, z1) in new[] { (2f, 16f, -4f, 2f), (46f, 56f, -2f, 4f) })
            {
                float mid = (z0 + z1) * 0.5f;
                for (float x = x0 + 1f; x < x1; x += 2f)
                    foreach (float dir in new[] { -1f, 1f })
                    {
                        float reach = (z1 - z0) * 0.5f + 0.6f;
                        var hits = Physics.RaycastAll(new Vector3(x, 1f, mid), new Vector3(0f, 0f, dir), reach, ~0, QueryTriggerInteraction.Ignore);
                        Assert.IsTrue(hits.Any(h => h.collider.name == "Edge Barrier"), $"rail at x={x} on the {(dir < 0 ? "south" : "north")} edge of the bridge");
                    }
            }

            // Shoving the operative sideways never takes her off the bridge.
            Teleport(new Vector3(10f, 0f, -1f));
            yield return null;
            var controller = Player().GetComponent<CharacterController>();
            for (int i = 0; i < 30; i++) controller.Move(new Vector3(0f, 0f, -0.5f));
            Assert.GreaterOrEqual(Player().transform.position.z, -4.1f, "south rail holds");
            for (int i = 0; i < 40; i++) controller.Move(new Vector3(0f, 0f, 0.5f));
            Assert.LessOrEqual(Player().transform.position.z, 2.1f, "north rail holds");
        }

        // ---------------------------------------------------------------- Boss shield / rebirth HUD
        [UnityTest]
        public IEnumerator BossHud_ShieldBarAndRebirthBannerFollowTheBossComponents()
        {
            yield return Load("FifthArena");
            Component zones = OnFlow("ZoneDirector");
            Call(zones, "OpenGate", 0);
            Call(zones, "OpenGate", 1);
            foreach (Health e in GameObject.Find("Enemies").GetComponentsInChildren<Health>())
                if (e != (Health)Get(zones, "BossHealth") && !e.IsDead) e.TryDamage(100000f, e.Domain);
            Teleport(new Vector3(60.5f, 0f, 0f));
            for (int f = 0; f < 4; f++) yield return null;
            Assert.IsTrue((bool)Get(Hud(), "BossBarVisible"));
            Health boss = (Health)Get(zones, "BossHealth");
            var shield = boss.gameObject.AddComponent<FakePhaseShield>();
            var rebirth = boss.gameObject.AddComponent<FakeReplicaRebirth>();
            yield return new WaitForSecondsRealtime(0.6f);

            Assert.IsTrue((bool)Get(Hud(), "ShieldBarVisible"), "cyan shield bar while the shield is up");
            Assert.AreEqual(0.6f, (float)Get(Hud(), "ShieldFill01"), 0.01f);
            Assert.AreEqual("DIGITAL SHIELD — BREAK TO STOP REGEN!", Get(Hud(), "BossNameText"));
            shield.IsShieldActive = false;
            yield return null;
            Assert.IsFalse((bool)Get(Hud(), "ShieldBarVisible"));
            Assert.AreEqual("MIRROR OPERATIVE", Get(Hud(), "BossNameText"));

            rebirth.HasRebirthed = true;
            yield return null;
            Assert.IsTrue((bool)Get(Hud(), "RebirthFlashing"));
            Assert.AreEqual("PHASE 2 — REPLICA REBIRTH!", Get(Hud(), "BossNameText"));
        }
    }
}
