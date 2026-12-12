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
    /// The five sector themes (ART PR #70 floor / wall materials and signature props), PR #72's off-screen waypoints and
    /// world beacons on terminals, caches, open gates and bosses, and the HUD's weapon-aware RMB label with its
    /// low-energy pulse.
    /// </summary>
    public class ThemesWaypointsPlayModeTests
    {
        static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly string[] Props = { "ENV_S1_RuinedPillar", "ENV_S2_NeonKiosk", "ENV_S3_ReactorTank", "ENV_S4_ServerMonolith", "ENV_S5_CryoConsole" };
        static readonly int[] TreasureRooms = { 1, 1, 1, 2, 0 };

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
        static Component Director() => OnFlow("ZoneDirector");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static GameObject Player() => GameObject.Find("Player");
        static Health[] Bosses() => GameObject.Find("Enemies").GetComponentsInChildren<Health>().Where(e => e.GetComponent("EnemyBoss") != null).ToArray();
        static bool Visible(Component marker) => (bool)Get(marker, "IsVisible");
        static string Kind(Component marker) => Get(marker, "Kind").ToString();
        static GameObject BeaconOf(Component target) => target.transform.Find("Beacon")?.gameObject;
        static object[] Zones() => ((IEnumerable)Get(Director(), "Zones")).Cast<object>().ToArray();
        static T2 ZoneField<T2>(object zone, string field) => (T2)zone.GetType().GetField(field).GetValue(zone);

        static void Teleport(Vector3 position)
        {
            GameObject player = Player();
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator KillZone(int zone)
        {
            foreach (Health e in ZoneField<Health[]>(Zones()[zone], "enemies"))
                if (e != null && !e.IsDead) e.TryDamage(100000f, e.Domain);
            yield return null;
            yield return null;
        }

        // ---------------------------------------------------------------- Sector themes
        [UnityTest]
        public IEnumerator Themes_FloorsAndWallsWearOnlyTheirSectorsMaterials([ValueSource(nameof(Arenas))] string arena)
        {
            int sector = Array.IndexOf(Arenas, arena) + 1;
            yield return Load(arena);
            string[] floorMats = GameObject.Find("Arena Floor").GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct().ToArray();
            string[] shellMats = GameObject.Find("Arena Shell").GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct().ToArray();
            CollectionAssert.Contains(floorMats, $"M_Theme_S{sector}_Floor", "the floor tiles carry the sector's floor texture");
            CollectionAssert.Contains(shellMats, $"M_Theme_S{sector}_Wall", "walls, bays and bulkheads carry the sector's wall texture");
            CollectionAssert.DoesNotContain(floorMats, "01 Warm grey concrete", "no generic concrete floor is left");
            CollectionAssert.DoesNotContain(shellMats, "01 Warm grey concrete", "no generic concrete wall is left");
            CollectionAssert.DoesNotContain(shellMats, "M_BulkheadArmour");
            for (int other = 1; other <= 5; other++)
            {
                if (other == sector) continue;
                CollectionAssert.DoesNotContain(floorMats, $"M_Theme_S{other}_Floor");
                CollectionAssert.DoesNotContain(shellMats, $"M_Theme_S{other}_Wall");
            }
            Material floorTheme = GameObject.Find("Arena Floor").GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials)
                .First(m => m != null && m.name == $"M_Theme_S{sector}_Floor");
            Assert.IsNotNull(floorTheme.GetTexture("_BaseMap"), "the theme floor is textured, not a flat tint");
        }

        [UnityTest]
        public IEnumerator Themes_SignaturePropsStandInTheHallsAndTreasureRoomsWithoutBlockingThePath([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Transform root = GameObject.Find("Sector Signature Props").transform;
            Transform[] props = root.Cast<Transform>().ToArray();
            Assert.GreaterOrEqual(props.Length, 4, "the sector's signature prop is placed across its halls");
            foreach (Transform prop in props)
            {
                StringAssert.StartsWith(Props[i], prop.name, "only this sector's signature prop");
                Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", prop.position.x, prop.position.z), $"{prop.name} at {prop.position} is on the floor plan");
                Assert.IsNotNull(prop.GetComponent<Collider>(), "props are solid");
                Assert.Greater(Vector3.Distance(prop.position, new Vector3(-6f, 0f, 0f)), 4f, "the spawn stays clear");
                foreach (Renderer r in prop.GetComponentsInChildren<Renderer>())
                    foreach (Material m in r.sharedMaterials)
                        StringAssert.StartsWith("M_Theme_", m.name, "PR #70's theme materials");
            }
            Assert.AreEqual(TreasureRooms[i], props.Count(p => p.name.EndsWith("(Treasure Room)")), "one prop dresses every treasure room");
            Assert.AreEqual(props.Select(p => (Mathf.Round(p.position.x), Mathf.Round(p.position.z))).Distinct().Count(), props.Length, "no stacked props");

            // With both gates open the boss is still reachable from the spawn.
            Call(Director(), "OpenGate", 0);
            Call(Director(), "OpenGate", 1);
            yield return null;
            yield return null;
            NavMesh.SamplePosition(new Vector3(-6f, 0f, 0f), out NavMeshHit from, 1f, NavMesh.AllAreas);
            foreach (Health boss in Bosses())
            {
                Assert.IsTrue(NavMesh.SamplePosition(boss.transform.position, out NavMeshHit to, 1.5f, NavMesh.AllAreas));
                var path = new NavMeshPath();
                Assert.IsTrue(NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path));
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, $"{arena}: the props leave the route to {boss.name} open");
            }
        }

        // ---------------------------------------------------------------- Waypoints and beacons
        [UnityTest]
        public IEnumerator Waypoints_HudCanvasCarriesTheOffscreenArrows([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            var waypoints = (Component)Get(Hud(), "Waypoints");
            Assert.IsNotNull(waypoints);
            Assert.AreEqual("OffscreenWaypoints", waypoints.GetType().Name);
            Assert.IsNotNull(waypoints.GetComponent<Canvas>(), "OffscreenWaypoints sits on the HUD canvas");
            Assert.AreEqual("HUD Canvas", waypoints.name);
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType(T("TheBond.Managers.OffscreenWaypoints"), FindObjectsSortMode.None).Length);
        }

        [UnityTest]
        public IEnumerator Waypoints_TerminalsCachesGatesAndBossesAreMarked([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Type marker = T("TheBond.Managers.WaypointMarker"), beacon = T("TheBond.Managers.WorldBeaconIndicator");
            Component[] terminals = UnityEngine.Object.FindObjectsByType(T("TheBond.Managers.BuffTerminal"), FindObjectsSortMode.None).Cast<Component>().ToArray();
            Assert.AreEqual(2, terminals.Length);
            foreach (Component t in terminals)
            {
                Assert.AreEqual("BuffTerminal", Kind(t.GetComponent(marker)));
                Assert.IsNotNull(t.GetComponent(beacon), "cyan beacon on every terminal");
                Assert.IsNotNull(BeaconOf(t));
            }
            Component[] caches = UnityEngine.Object.FindObjectsByType(T("TheBond.Combat.LootCache"), FindObjectsSortMode.None).Cast<Component>().ToArray();
            Assert.AreEqual(TreasureRooms[i], caches.Length);
            foreach (Component c in caches)
            {
                Assert.AreEqual("LootCache", Kind(c.GetComponent(marker)));
                Assert.IsNotNull(c.GetComponent(beacon), "amber beacon on every treasure cache");
                Assert.IsTrue(BeaconOf(c).activeSelf);
            }
            foreach (object zone in Zones().Take(2))
            {
                var gate = ZoneField<Component>(zone, "waypoint");
                Assert.IsNotNull(gate);
                Assert.AreEqual("Objective", Kind(gate));
                Assert.IsFalse(Visible(gate), "no gold arrow on a closed gate");
            }
            foreach (Health boss in Bosses())
            {
                Component m = boss.GetComponent(marker);
                Assert.AreEqual("Boss", Kind(m));
                Assert.IsFalse(Visible(m), "no crimson arrow before the boss wakes");
            }
        }

        [UnityTest]
        public IEnumerator Beacons_TerminalBeaconAndArrowSwitchOffOnceTheUpgradeIsInstalled()
        {
            yield return Load("FirstArena");
            Component terminal = ZoneField<Component>(Zones()[0], "terminal");
            Component marker = terminal.GetComponent("WaypointMarker");
            Assert.IsTrue(BeaconOf(terminal).activeSelf);
            Assert.IsTrue(Visible(marker));
            Call(Director(), "OpenGate", 0);
            RunEconomy.AddRam(1000);
            yield return null;
            Assert.IsTrue((bool)Call(terminal, "Install", 0, Player().GetComponent<PlayerStats>()), "install the first upgrade card");
            Assert.IsTrue((bool)Get(terminal, "IsUsed"));
            yield return null;
            Assert.IsFalse(BeaconOf(terminal).activeSelf, "the cyan beacon switches off on use");
            Assert.IsFalse(Visible(marker), "and its arrow leaves the screen edge");
        }

        [UnityTest]
        public IEnumerator Beacons_LootCacheBeaconAndArrowSwitchOffWhenItBreaks()
        {
            yield return Load("FourthArena");
            Component[] caches = UnityEngine.Object.FindObjectsByType(T("TheBond.Combat.LootCache"), FindObjectsSortMode.None).Cast<Component>().ToArray();
            Component cache = caches[0], other = caches[1];
            Call(cache, "Open");
            yield return null;
            Assert.IsTrue((bool)Get(cache, "IsOpened"));
            Assert.IsFalse(BeaconOf(cache).activeSelf, "the amber beacon switches off on break");
            Assert.IsFalse(Visible(cache.GetComponent("WaypointMarker")));
            Assert.IsTrue(BeaconOf(other).activeSelf, "the other wing's cache keeps its beacon");
            Assert.IsTrue(Visible(other.GetComponent("WaypointMarker")));
        }

        [UnityTest]
        public IEnumerator Waypoints_GoldArrowOnTheOpenGateAheadAndCrimsonArrowOnTheAwakeBoss()
        {
            yield return Load("ThirdArena");
            Component gate0 = ZoneField<Component>(Zones()[0], "waypoint"), gate1 = ZoneField<Component>(Zones()[1], "waypoint");
            yield return KillZone(0);
            yield return null;
            Assert.IsTrue(Visible(gate0), "the open gate ahead gets a gold arrow");
            Assert.IsFalse(Visible(gate1), "the next gate is still closed");

            // The arrow is drawn at the screen edge while the gate is off screen.
            Transform overlay = ((Component)Get(Hud(), "Waypoints")).transform.Find("Waypoints");
            Assert.IsNotNull(overlay);
            Assert.Greater(overlay.Cast<Transform>().Count(w => w.gameObject.activeSelf), 0, "off-screen markers draw edge arrows");

            float gateX = ZoneField<float>(Zones()[0], "gateX");
            Teleport(new Vector3(gateX + 2f, 0f, 0f));
            yield return null;
            yield return null;
            Assert.IsFalse(Visible(gate0), "a passed gate drops its arrow");

            yield return KillZone(1);
            Teleport(new Vector3(66.5f, 0f, 0f));
            for (int f = 0; f < 4; f++) yield return null;
            Health[] bosses = Bosses();
            Assert.AreEqual(2, bosses.Length, "TWIN VANGUARD");
            foreach (Health boss in bosses) Assert.IsTrue(Visible(boss.GetComponent("WaypointMarker")), "crimson arrow on each awake twin");
            Assert.AreEqual("TWIN VANGUARD", Get(bosses[0].GetComponent("WaypointMarker"), "Label"));
            bosses[0].TryDamage(1000000f, bosses[0].Domain);
            yield return null;
            yield return null;
            Assert.IsFalse(Visible(bosses[0].GetComponent("WaypointMarker")), "a dead boss drops its arrow");
            Assert.IsTrue(Visible(bosses[1].GetComponent("WaypointMarker")), "its twin keeps one");
        }

        // ---------------------------------------------------------------- HUD weapon skill label and low-energy pulse
        [UnityTest]
        public IEnumerator Hud_RmbLabelFollowsTheEquippedWeapon()
        {
            yield return Load("FirstArena");
            yield return null;
            Assert.AreEqual("RMB  RAIL", Get(Hud(), "RmbAbilityLabel"), "Handgun: Rail Piercer");
            RunEconomy.AddCpu(100000);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return null;
            Assert.AreEqual("RMB  BLAST", Get(Hud(), "RmbAbilityLabel"), "Shotgun: Concussion Blast");
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return null;
            Assert.AreEqual("RMB  SPIN", Get(Hud(), "RmbAbilityLabel"), "Blade: Whirlwind Slash");
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return null;
            Assert.AreEqual("RMB  RAIL", Get(Hud(), "RmbAbilityLabel"));
        }

        [UnityTest]
        public IEnumerator Hud_RmbSlotPulsesAmberUnderTwentyPercentSoulEnergy()
        {
            yield return Load("FirstArena");
            var ammo = Player().GetComponent<PlayerEnergyAmmo>();
            ammo.SetAmmo(ammo.MaxAmmo);
            yield return null;
            Assert.IsFalse((bool)Get(Hud(), "LowEnergyPulse"));
            ammo.SetAmmo(ammo.MaxAmmo * 0.1f);
            yield return null;
            Assert.Less(ammo.AmmoNormalized, 0.2f);
            Assert.IsTrue((bool)Get(Hud(), "LowEnergyPulse"), "low Soul Energy pulses the RMB slot amber");
            ammo.SetAmmo(ammo.MaxAmmo * 0.5f);
            yield return null;
            Assert.IsFalse((bool)Get(Hud(), "LowEnergyPulse"));
        }
    }
}
