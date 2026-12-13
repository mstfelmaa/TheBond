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
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Sector campaign: five distinct floor plans with side treasure rooms and baked NavMesh, laser gates and buff
    /// terminals, the boss and ability HUD, buff / debuff badges, Bond / Bond Sync synergy, the dark-synth score and the main menu.
    /// </summary>
    public class CorridorCampaignPlayModeTests
    {
        // Managers, Bond, Enemies and Partner compile into Assembly-CSharp, so the tests reach them by reflection.
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

        public static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();   // before the HUD's first frame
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
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static void Set(object o, string property, object value) => o.GetType().GetProperty(property).SetValue(o, value);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static object Bond() => Run.GetProperty("Bond").GetValue(null);
        static int BondValue() => (int)Get(Bond(), "Value");
        static void ModifyBond(int delta) => Call(Bond(), "Modify", delta);
        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();
        static PlayerStats Stats() => GameObject.Find("Player").GetComponent<PlayerStats>();
        static Component PartnerAttack() => GameObject.Find("DigitalPartner").GetComponent("PartnerAutoAttack");
        static Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }

        static string[] Badges() => (string[])Get(OnFlow("ArenaHud"), "BadgeLabels");

        static IEnumerator ClearSector()
        {
            ReplicaRebirth.Skip();
            foreach (Health enemy in Enemies())
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "IsClear"));
        }

        // ---------------------------------------------------------------- Floor plans, treasure rooms and NavMesh
        static readonly string[] Styles = { "Colonnade Boulevard", "Split Lanes / Zigzag", "Reactor Bridges / Central Chamber", "Cross Hub Server Hall", "Rainy Bridge / Octagonal Containment Hall" };
        static readonly int[] TreasureRooms = { 1, 1, 1, 2, 0 };

        static Component Layout() => OnFlow("SectorLayout");
        static RectInt[] Rooms() => (RectInt[])Get(Layout(), "Rooms");
        static bool InPlan(float x, float z) => (bool)Call(Layout(), "Contains", x, z);
        static Rect PlanBounds() => (Rect)Get(Layout(), "Bounds");

        [UnityTest]
        public IEnumerator Layout_IsADistinctWindowedFloorPlanWithBakedNavMesh([ValueSource(nameof(Arenas))] string arena)
        {
            int index = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Assert.AreEqual(Styles[index], Get(Layout(), "Style"), "each sector has its own architectural layout");
            RectInt[] rooms = Rooms();
            Assert.GreaterOrEqual(rooms.Length, 5, "several rooms, not one corridor");
            Rect bounds = PlanBounds();
            Assert.That(bounds.width, Is.InRange(90f, 104f), "about 100 m from entry to the east door");

            GameObject floor = GameObject.Find("Arena Floor");
            Assert.IsNotNull(floor.GetComponent("NavMeshSurface"), "the floor carries a NavMeshSurface");
            Assert.AreEqual(rooms.Length, floor.transform.Find("Ground Colliders").childCount, "one ground collider per room");

            // Tall window bays only on the northernmost edges; every other edge is a low glass parapet.
            Transform shell = GameObject.Find("Arena Shell").transform;
            Transform[] windows = shell.Cast<Transform>().Where(t => t.name == "Window Bay").ToArray();
            Assert.GreaterOrEqual(windows.Length, 8, "window bays look out over the city");
            foreach (Transform w in windows)
                for (float dz = 1f; dz < 40f; dz += 2f)
                    Assert.IsFalse(InPlan(w.position.x + 1f, w.position.z + dz), $"window bay at {w.position} hides walkable floor north of it");
            Transform[] parapets = shell.Cast<Transform>().Where(t => t.name == "Glass Parapet").ToArray();
            Assert.GreaterOrEqual(parapets.Length, 40);
            foreach (Renderer r in parapets.SelectMany(p => p.GetComponentsInChildren<Renderer>()))
                Assert.LessOrEqual(r.bounds.max.y, 1f, "parapets stay low");
            Assert.GreaterOrEqual(shell.Cast<Transform>().Count(t => t.name == "Edge Barrier" && t.GetComponent<BoxCollider>() != null), 60, "invisible barriers seal every edge");
            Assert.Greater(GameObject.Find("Megacity Backdrop").transform.childCount, 20, "city backdrop outside the glass");

            Transform ceiling = GameObject.Find("Ceiling Lights").transform;
            Assert.GreaterOrEqual(ceiling.Cast<Transform>().Count(t => t.name == "Ceiling Light Bar"), 4);
            Light[] fills = ceiling.Cast<Transform>().Where(t => t.name == "Ceiling Fill").Select(t => t.GetComponent<Light>()).ToArray();
            Assert.GreaterOrEqual(fills.Length, rooms.Length);
            Assert.IsTrue(fills.All(f => f.type == LightType.Spot && f.intensity >= 6f && Vector3.Dot(f.transform.forward, Vector3.down) > 0.9f), "bright downward fill");

            // Zone 1 is walkable to the first gate; the far end and the plan have NavMesh, the void beyond does not.
            Vector3 spawn = GameObject.Find("Player").transform.position;
            float gate1 = Field<float>(Zones()[0], "gateX");
            Assert.IsTrue(NavMesh.SamplePosition(spawn, out NavMeshHit start, 1f, NavMesh.AllAreas), "NavMesh under the spawn");
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(gate1 - 4f, 0f, -1f), out NavMeshHit end, 1.5f, NavMesh.AllAreas), "NavMesh before the first gate");
            var path = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "zone 1 is walkable");
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(bounds.xMax - 6f, 0f, -4f), out _, 1.5f, NavMesh.AllAreas), "NavMesh at the far end");
            Assert.IsFalse(NavMesh.SamplePosition(new Vector3(spawn.x, 0f, bounds.yMax + 4f), out _, 1f, NavMesh.AllAreas), "no NavMesh beyond the glass");
            Assert.IsFalse(NavMesh.SamplePosition(new Vector3(spawn.x, 0f, bounds.yMin - 4f), out _, 1f, NavMesh.AllAreas), "no NavMesh off the south edge");

            // Woken enemies (elite guards included) path on the NavMesh.
            Call(OnFlow("EncounterDirector"), "WakeAll");
            yield return null;
            foreach (Health enemy in Enemies())
            {
                // Multi-phase bosses steer some moves themselves (leaps, flanks, teleports) and pause their pursuer:
                // they must still stand on the baked NavMesh.
                if (enemy.GetComponent("EnemyBoss") != null && !((Behaviour)enemy.GetComponent("EnemyPursuer")).enabled)
                    Assert.IsTrue(NavMesh.SamplePosition(enemy.transform.position, out _, 0.6f, NavMesh.AllAreas), $"{enemy.name} at {enemy.transform.position} is not on the NavMesh");
                else
                    Assert.IsTrue((bool)Get(enemy.GetComponent("EnemyPursuer"), "UsingNavMesh"), $"{enemy.name} at {enemy.transform.position} is not on the NavMesh");
            }
        }

        [UnityTest]
        public IEnumerator Layout_SectorSignatureSpacesHaveTheirSize([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            RectInt[] rooms = Rooms();
            switch (arena)
            {
                case "FirstArena":
                    Assert.IsTrue(rooms.Count(r => r.height == 16 && r.width >= 24) >= 2, "two 16 m wide plazas");
                    Assert.IsTrue(rooms.Any(r => r.height == 12 && r.width >= 30), "a 12 m colonnade boulevard");
                    break;
                case "SecondArena":
                    Transform divider = GameObject.Find("Arena Shell").transform.Cast<Transform>().First(t => t.name == "Divider Bulkhead");
                    Assert.IsFalse(InPlan(divider.position.x, divider.position.z + 0.5f) && InPlan(divider.position.x, divider.position.z - 0.5f) && InPlan(divider.position.x, divider.position.z),
                        "the divider bulkhead stands in a hole between two lanes");
                    Assert.IsTrue(InPlan(divider.position.x, divider.position.z + 3f) && InPlan(divider.position.x, divider.position.z - 3f), "lanes on both sides of the divider");
                    break;
                case "ThirdArena":
                    RectInt chamber = rooms.Single(r => r.width == 22 && r.height == 22);
                    var nodes = Object.FindObjectsByType(Type.GetType("TheBond.Combat.ExplosiveNode, Assembly-CSharp", true), FindObjectsSortMode.None).Cast<Component>();
                    Assert.GreaterOrEqual(nodes.Count(n => chamber.Contains(new Vector2Int(Mathf.FloorToInt(n.transform.position.x), Mathf.FloorToInt(n.transform.position.z)))), 8,
                        "the 22 x 22 m reactor chamber is packed with explosive nodes");
                    Assert.IsTrue(rooms.Count(r => Mathf.Min(r.width, r.height) == 6) >= 2, "narrow 6 m reactor bridges in and out");
                    break;
                case "FourthArena":
                    Assert.IsTrue(rooms.Any(r => r.width == 24 && r.height == 20), "24 x 20 m central hub");
                    break;
                case "FifthArena":
                    Assert.IsTrue(rooms.Any(r => Mathf.Min(r.width, r.height) == 4 && Mathf.Max(r.width, r.height) >= 12), "a short narrow rainy entry bridge");
                    RectInt[] hall = rooms.Where(r => r.xMin >= 58).ToArray();
                    Assert.AreEqual(26, hall.Max(r => r.xMax) - hall.Min(r => r.xMin), "the containment hall is 26 m long");
                    Assert.AreEqual(24, hall.Max(r => r.yMax) - hall.Min(r => r.yMin), "and 24 m wide");
                    Assert.GreaterOrEqual(hall.Length, 3, "stepped corners make it octagonal");
                    GameObject capsule = GameObject.Find("Containment Capsule (Rescue Objective)");
                    Assert.Greater(capsule.transform.position.x, hall.Min(r => r.xMin) + 18f, "the capsule frames the hall's east end");
                    Assert.IsNotNull(GameObject.Find("Capsule Hero Spot").GetComponent<Light>());
                    break;
            }
        }

        [UnityTest]
        public IEnumerator TreasureRooms_HoldALootCacheAndAnOptionalEliteGuard([ValueSource(nameof(Arenas))] string arena)
        {
            int index = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Assert.AreEqual(TreasureRooms[index], (int)Get(Layout(), "TreasureRooms"));
            Component[] caches = Object.FindObjectsByType(Type.GetType("TheBond.Combat.LootCache, Assembly-CSharp", true), FindObjectsSortMode.None).Cast<Component>().ToArray();
            Assert.AreEqual(TreasureRooms[index], caches.Length, $"{arena} loot caches");
            Health[] guards = Enemies().Where(e => e.name.StartsWith("Elite Guard")).ToArray();
            Assert.AreEqual(TreasureRooms[index], guards.Length, "one elite guard per treasure room");
            foreach (Component cache in caches)
            {
                Vector3 p = cache.transform.position;
                Assert.IsTrue(InPlan(p.x, p.z), "the cache stands on the floor plan");
                Assert.IsTrue(Mathf.Abs(p.z) > 9f, "the cache sits in a side room off the main route");
                Assert.IsTrue(guards.Any(g => Vector3.Distance(g.transform.position, p) < 6f), "an elite guard stands watch");
                Assert.IsTrue(NavMesh.SamplePosition(p + new Vector3(0f, 0f, -2f), out _, 1.5f, NavMesh.AllAreas), "the room is reachable");
            }
            foreach (Health guard in guards)
            {
                StringAssert.Contains("HeavyEnforcerEnemy", guard.name, "the elite guard is a Heavy Enforcer");
                Assert.AreEqual(DamageDomain.Physical, guard.Domain);
                foreach (object zone in Zones())
                    Assert.IsFalse(Field<Health[]>(zone, "enemies").Contains(guard), "guards never hold a gate shut");
                Assert.IsFalse(((Behaviour)guard.GetComponent("EnemyPursuer")).enabled, "the guard waits in its room");
            }

            // Clearing the sector never waits on the treasure rooms.
            foreach (Health enemy in Enemies().Except(guards))
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "IsClear"), "treasure rooms are optional");
        }

        [UnityTest]
        public IEnumerator Encounter_LaterPocketsWakeAsThePlayerAdvances()
        {
            yield return Load("FirstArena");
            yield return null;
            Component director = OnFlow("EncounterDirector");
            var pockets = ((IEnumerable)Get(director, "Pockets")).Cast<object>().ToArray();
            Assert.AreEqual(5, pockets.Length, "Breach A, Breach B, Escalation, Boss climax and the treasure room guard");
            Assert.AreEqual("North Treasure Room Guard", Field<string>(pockets[4], "name"));
            Behaviour Pursuer(object pocket) => ((Health[])pocket.GetType().GetField("enemies").GetValue(pocket))[0].GetComponent("EnemyPursuer") as Behaviour;
            Assert.IsTrue(Pursuer(pockets[0]).enabled, "the opening pocket fights at once");
            Assert.IsFalse(Pursuer(pockets[1]).enabled, "pocket B waits");
            Assert.IsFalse(Pursuer(pockets[2]).enabled, "pocket C waits");

            GameObject player = GameObject.Find("Player");
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;   // a CharacterController would undo the teleport
            player.transform.position = new Vector3(12f, 0f, 0f);
            if (controller != null) controller.enabled = true;
            yield return null;
            yield return null;
            Assert.IsTrue(Pursuer(pockets[1]).enabled, "pocket B wakes when the player crosses its line");
            Assert.IsFalse(Pursuer(pockets[2]).enabled);

            // A hurt enemy wakes its pocket even before the player arrives.
            Health far = ((Health[])pockets[2].GetType().GetField("enemies").GetValue(pockets[2]))[0];
            Assert.IsTrue(far.TryDamage(1f, far.Domain));
            yield return null;
            Assert.IsTrue(Pursuer(pockets[2]).enabled);
        }

        // ---------------------------------------------------------------- Zones, gates and buff terminals
        static void Teleport(Vector3 position)
        {
            GameObject player = GameObject.Find("Player");
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;   // a CharacterController would undo the teleport
            player.transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static object[] Zones() => ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray();
        static T Field<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);

        static IEnumerator KillZone(int index)
        {
            foreach (Health enemy in Field<Health[]>(Zones()[index], "enemies"))
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Zones_ClearingAZoneOpensItsGateAndLightsItsTerminal([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            yield return null;
            Component director = OnFlow("ZoneDirector");
            object[] zones = Zones();
            Assert.AreEqual(3, zones.Length, "Breach, Escalation, Boss climax");
            Assert.AreEqual(1, (int)Get(director, "CurrentZone"));
            Assert.AreEqual("ZONE 1/3", ((string)Get(OnFlow("ArenaHud"), "ZoneLabel")).Split('·')[1].Trim());

            var gates = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("Laser Gate")).OrderBy(t => t.position.x).ToArray();
            Assert.AreEqual(2, gates.Length);
            for (int i = 0; i < 2; i++)
            {
                Assert.AreEqual(90f, gates[i].eulerAngles.y, 1f, "the gate is rotated across the 12 m width");
                GameObject beams = Field<GameObject>(zones[i], "beams");
                Assert.AreEqual("BarrierBeams", beams.name);
                Assert.IsTrue(beams.transform.IsChildOf(gates[i]));
                Assert.IsTrue(beams.activeSelf, "gate starts closed");
                Assert.IsTrue(Field<Collider>(zones[i], "barrier").enabled);
                Component terminal = Field<Component>(zones[i], "terminal");
                Assert.IsNotNull(terminal);
                Assert.Less(terminal.transform.position.x, gates[i].position.x, "the terminal sits inside the zone it rewards");
                Assert.IsFalse((bool)Get(terminal, "IsActive"));
            }
            Assert.IsTrue(Field<Health[]>(zones[1], "enemies").Any(e => e.GetComponent("EnemyDisruptor") != null), "zone 2 has a Digital Disruptor");
            Assert.IsTrue(Field<Health[]>(zones[1], "enemies").Any(e => e.name == "HeavyEnforcerEnemy"), "zone 2 has a Heavy Enforcer");
            Assert.IsTrue(Field<Health[]>(zones[2], "enemies").Any(e => e.GetComponent("EnemyBoss") != null), "zone 3 holds the boss");
            Assert.IsNull(Type.GetType("TheBond.Managers.HackZone, Assembly-CSharp"), "no Sync Breach anywhere");
            Assert.IsNull(zones[1].GetType().GetField("breach"), "zones open on clear only");

            yield return KillZone(0);
            Assert.IsFalse(Field<GameObject>(zones[0], "beams").activeSelf, "zone 1 clear switches the first gate's beams off");
            Assert.IsFalse(Field<Collider>(zones[0], "barrier").enabled);
            Assert.IsTrue(Field<GameObject>(zones[1], "beams").activeSelf, "the second gate stays closed");
            Assert.IsTrue((bool)Get(Field<Component>(zones[0], "terminal"), "IsReady"));
            Assert.IsFalse((bool)Get(Field<Component>(zones[1], "terminal"), "IsActive"));
            Assert.IsFalse((bool)Get(OnFlow("ArenaFlow"), "IsClear"));

            Teleport(new Vector3(Field<float>(zones[0], "gateX") + 3f, 0f, 0f));
            yield return null;
            Assert.AreEqual(2, (int)Get(director, "CurrentZone"));
            StringAssert.Contains("ZONE 2/3", (string)Get(OnFlow("ArenaHud"), "ZoneLabel"));

            yield return KillZone(1);
            Assert.IsFalse(Field<GameObject>(zones[1], "beams").activeSelf);
            Assert.IsTrue((bool)Get(Field<Component>(zones[1], "terminal"), "IsReady"));

            // With both gates open the sector is walkable end to end.
            yield return null;
            Assert.IsTrue(NavMesh.SamplePosition(GameObject.Find("Player").transform.position, out NavMeshHit start, 1.5f, NavMesh.AllAreas));
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(PlanBounds().xMax - 6f, 0f, -4f), out NavMeshHit end, 1.5f, NavMesh.AllAreas));
            var path = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
        }

        [UnityTest]
        public IEnumerator Terminal_OffersThreeUnownedCardsWithSpriteArtAndInstallsOne()
        {
            // Already owned at the max tier: never offered (owned cards below the max come back as upgrades).
            PlayerUpgradeRun.Add(PlayerStatusPresets.Catalog.First());
            PlayerUpgradeRun.SetLevel(PlayerStatusPresets.Catalog.First().Id, PlayerUpgradeRun.MaxLevel);
            yield return Load("FirstArena");
            yield return null;
            Component hud = OnFlow("ArenaHud");
            object zone = Zones()[0];
            Component terminal = Field<Component>(zone, "terminal");
            Call(terminal, "RequestOpen");
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"), "a dark terminal does nothing");

            yield return KillZone(0);
            Teleport(terminal.transform.position + new Vector3(0f, 0f, -1.2f));   // walk up to it
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"), "walking up opens the card picker");
            var offer = ((IEnumerable)Get(terminal, "Offer")).Cast<StatusEffect>().ToArray();
            Assert.AreEqual(3, offer.Length);
            Assert.AreEqual(3, offer.Select(o => o.Id).Distinct().Count());
            Assert.IsFalse(offer.Any(o => o.Id == PlayerStatusPresets.Catalog.First().Id), "maxed cards are not offered");
            Assert.IsTrue(offer.All(o => PlayerStatusPresets.Catalog.Any(c => c.Id == o.Id)), "cards come from CORE's catalog");
            CollectionAssert.AreEqual(offer.Select(o => o.Label).ToArray(), (string[])Get(hud, "TerminalCardTitles"));

            var sprites = (Sprite[])Get(hud, "TerminalCardSprites");
            Assert.AreEqual(3, sprites.Length);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsNotNull(sprites[i], $"card {offer[i].Id} shows its sprite");
                Assert.AreEqual("Card_" + offer[i].Id, sprites[i].name);
                Assert.AreEqual(2f / 3f, sprites[i].rect.width / sprites[i].rect.height, 0.01f, "2:3 card art");
            }
            foreach (StatusEffect card in PlayerStatusPresets.Catalog)
                Assert.IsNotNull(Call(hud, "SpriteFor", card.Id), $"all ten cards have art ({card.Id})");

            Call(hud, "PickTerminalCard", 1);
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"));
            Assert.IsTrue(PlayerUpgradeRun.Contains(offer[1].Id), "the picked card becomes a run upgrade");
            Assert.IsTrue(Stats().HasStatus(offer[1].Id));
            Assert.AreEqual(2, PlayerUpgradeRun.Count);
            Assert.IsTrue((bool)Get(terminal, "IsUsed"));
            Call(terminal, "RequestOpen");
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"), "one pick per terminal");

            // The second terminal never offers a card the run already has at the max tier.
            yield return KillZone(1);
            Component second = Field<Component>(Zones()[1], "terminal");
            var secondOffer = ((IEnumerable)Get(second, "Offer")).Cast<StatusEffect>().ToArray();
            Assert.AreEqual(3, secondOffer.Length);
            Assert.IsFalse(secondOffer.Any(o => PlayerUpgradeRun.IsMaxed(o.Id)));
        }

        [UnityTest]
        public IEnumerator BossHud_ShowsSectorBossNameAndHealthWhileItFights([ValueSource(nameof(Arenas))] string arena)
        {
            string expected = new[] { "DUNE-WORM", "ARACHNE-02", "TWIN VANGUARD", "TITAN-MECH", "MIRROR OPERATIVE" }[System.Array.IndexOf(Arenas, arena)];
            yield return Load(arena);
            yield return null;
            Component hud = OnFlow("ArenaHud");
            Assert.IsFalse((bool)Get(hud, "BossBarVisible"), "no boss bar before the climax");
            Health[] bosses = Enemies().Where(e => e.GetComponent("EnemyBoss") != null).ToArray();
            Assert.AreEqual(arena == "ThirdArena" ? 2 : 1, bosses.Length, "TWIN VANGUARD is a pair, every other sector has one boss");
            foreach (Health b in bosses) Assert.AreEqual(expected, Get(b.GetComponent("EnemyBoss"), "BossDisplayName"));
            Health boss = bosses[0];

            yield return KillZone(0);
            yield return KillZone(1);
            Teleport(new Vector3(66f, 0f, 0f));   // past the Boss Climax trigger
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(hud, "BossBarVisible"));
            Assert.AreEqual(expected, Get(hud, "BossNameText"));
            Assert.AreEqual(1f, (float)Get(hud, "BossFill01"), 0.01f);
            Assert.IsTrue(boss.TryDamage(boss.MaxHealth / 2f, boss.Domain));
            yield return null;
            // A twin pair shows its combined health on the main bar.
            float total = bosses.Sum(b => b.MaxHealth);
            Assert.AreEqual(1f - boss.MaxHealth / 2f / total, (float)Get(hud, "BossFill01"), 0.02f);
            foreach (Health b in bosses) Assert.IsTrue(b.TryDamage(100000f, b.Domain));
            yield return null;
            Assert.IsFalse((bool)Get(hud, "BossBarVisible"), "the bar leaves with the boss");
        }

        [UnityTest]
        public IEnumerator AbilityBar_TracksRailDashAndBondSync()
        {
            yield return Load("FirstArena");
            yield return null;
            Component hud = OnFlow("ArenaHud");
            var sync = GameObject.Find("Player").GetComponent<PlayerBondSync>();
            Assert.AreEqual(1f, (float)Get(hud, "RailFill01"), 0.01f, "rail ready at start");
            Assert.AreEqual(1f, (float)Get(hud, "DashFill01"), 0.01f, "dash ready at start");
            Assert.AreEqual(sync.BondSyncCharge01, (float)Get(hud, "SyncFill01"), 0.01f);
            sync.AddCharge(1f);
            yield return null;
            Assert.AreEqual(1f, (float)Get(hud, "SyncFill01"), 0.01f);
            Assert.AreEqual("READY", Get(hud, "SyncStateText"));
        }

        // ---------------------------------------------------------------- Bond Sync synergy (CORE <-> COMBAT)
        [UnityTest]
        public IEnumerator BondSync_QSyncFiresPartnerResonanceSurge()
        {
            yield return Load("FirstArena");
            yield return null;
            var sync = GameObject.Find("Player").GetComponent<PlayerBondSync>();
            Component partner = PartnerAttack();
            int before = (int)Get(partner, "SurgeCount");
            sync.AddCharge(1f);
            Assert.IsTrue(sync.TryTriggerSync());
            yield return null;
            Assert.AreEqual(before + 1, (int)Get(partner, "SurgeCount"), "Q Bond Sync triggers the partner's Resonance Surge");
            Assert.AreEqual(1, (int)Get(OnFlow("BondSynergy"), "Surges"));
        }

        [UnityTest]
        public IEnumerator BondSync_BondTierReachesPlayerAndPartnerTether()
        {
            yield return Load("FirstArena");
            yield return null;
            var sync = GameObject.Find("Player").GetComponent<PlayerBondSync>();
            Component tether = GameObject.Find("DigitalPartner").GetComponentInChildren(Type.GetType("TheBond.Partner.PartnerBondTether, Assembly-CSharp", true), true);
            Assert.AreEqual("BALANCED", Get(OnFlow("ArenaHud"), "BondTierLabel"));
            ModifyBond(20);   // 70: High
            yield return null;
            Assert.AreEqual(BondSyncTier.High, sync.Tier);
            Assert.AreEqual("High", Get(tether, "CurrentTier").ToString());
            Assert.AreEqual("HIGH SYNC", Get(OnFlow("ArenaHud"), "BondTierLabel"));
            ModifyBond(-40);  // 30: Low
            yield return null;
            Assert.AreEqual(BondSyncTier.Low, sync.Tier);
            Assert.AreEqual("Low", Get(tether, "CurrentTier").ToString());
            Assert.AreEqual("COLD PROTOCOL", Get(OnFlow("ArenaHud"), "BondTierLabel"));
        }

        [UnityTest]
        public IEnumerator BondSync_TwinBeamFollowsTheRunUpgrade()
        {
            yield return Load("FirstArena");
            yield return null;
            Component partner = PartnerAttack();
            Assert.IsFalse((bool)Get(partner, "TwinBeamEnabled"));
            Assert.IsTrue(PlayerStatusPresets.TryGet(PlayerUpgradeRun.TwinBeam, out StatusEffect twin));
            Stats().AddStatus(twin, true);
            yield return null;
            Assert.IsTrue((bool)Get(partner, "TwinBeamEnabled"));
        }

        [UnityTest]
        public IEnumerator BondSync_PartnerKillsChargeSyncAndSiphonHeals()
        {
            yield return Load("FirstArena");
            yield return null;
            var sync = GameObject.Find("Player").GetComponent<PlayerBondSync>();
            Health player = GameObject.Find("Player").GetComponent<Health>();
            Assert.IsTrue(PlayerStatusPresets.TryGet(PlayerUpgradeRun.TetherSiphon, out StatusEffect siphon));
            Stats().AddStatus(siphon, true);
            Assert.IsTrue(player.TryDamage(30f, DamageDomain.Physical));
            float hp = player.CurrentHealth, charge = sync.BondSyncCharge01;

            // The idle partner shoots the awake digital enemies near the spawn.
            Component partner = PartnerAttack();
            for (float t = 0f; t < 8f && (int)Get(partner, "Kills") == 0; t += Time.deltaTime)
                yield return null;
            Assert.Greater((int)Get(partner, "Kills"), 0, "the partner scored a kill");
            yield return null;
            Assert.Greater(sync.BondSyncCharge01, charge, "partner kills add Bond Sync charge");
            Assert.Greater(player.CurrentHealth, hp, "Tether Siphon heals the Operative on partner kills");
        }

        // ---------------------------------------------------------------- Badges
        [UnityTest]
        public IEnumerator Badges_ShowTimedDebuffAndDropItWhenItExpires()
        {
            yield return Load("FirstArena");
            Assert.AreEqual(0, Badges().Length, "Mid Bond, no statuses: no badges");
            Stats().AddStatus(new StatusEffect("test_slow", "SLOWED", true, Color.red, moveSpeed: 0.8f, duration: 0.6f));
            yield return null;
            string badge = Badges().Single();
            StringAssert.StartsWith("SLOWED", badge);
            StringAssert.EndsWith("s", badge, "timed statuses show their seconds left");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0, Badges().Length);
        }

        // ---------------------------------------------------------------- Bond synergy
        [UnityTest]
        public IEnumerator BondSynergy_HighBondBoostsPartnerAndPlayer()
        {
            yield return Load("FirstArena");
            Component partner = PartnerAttack();
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsFalse((bool)Get(partner, "IsBoosted"));

            ModifyBond(20);   // 70: High
            yield return null;
            Assert.AreEqual("Synced", Get(OnFlow("BondSynergy"), "Link").ToString());
            Assert.AreEqual(1.25f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.AreEqual(1.25f, (float)Get(partner, "FireRateMultiplier"), 0.001f);
            Assert.IsTrue((bool)Get(partner, "IsBoosted"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
            Assert.Contains("PARTNER SYNC +25%", Badges());

            ModifyBond(-20);   // back to Mid: effects removed
            yield return null;
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
            Assert.IsFalse(Badges().Any(b => b.StartsWith("PARTNER")));
        }

        [UnityTest]
        public IEnumerator BondSynergy_LowBondGlitchesPartner()
        {
            yield return Load("FirstArena");
            ModifyBond(-20);   // 30: Low
            yield return null;
            Component partner = PartnerAttack();
            Assert.AreEqual("Static", Get(OnFlow("BondSynergy"), "Link").ToString());
            Assert.AreEqual(0.85f, (float)Get(partner, "FireRateMultiplier"), 0.001f);
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsTrue((bool)Get(partner, "IsDebuffed"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.StaticDrift.Id));
            Assert.Contains("PARTNER STATIC -15%", Badges());
            Assert.IsTrue(Badges().Any(badge => badge.StartsWith(PlayerStatusPresets.StaticDrift.Label)), "player debuff badge");
        }

        [UnityTest]
        public IEnumerator BondSynergy_AppliesOnArrivalFromCarriedBond()
        {
            ModifyBond(20);   // High before the sector loads
            yield return Load("SecondArena");
            yield return null;
            Assert.IsTrue((bool)Get(PartnerAttack(), "IsBoosted"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
        }

        // ---------------------------------------------------------------- Music
        [UnityTest]
        public IEnumerator Music_LoopsAndPulseFollowsCombat()
        {
            yield return Load("FirstArena");
            Component audio = OnFlow("ArenaAudio");
            var pad = (AudioClip)Get(audio, "AmbienceClip");
            var pulse = (AudioClip)Get(audio, "PulseClip");
            Assert.AreEqual(32f, pad.length, 0.01f);
            Assert.AreEqual(pad.samples, pulse.samples, "layers share one loop length");
            Assert.IsTrue((bool)Get(audio, "CombatActive"));
            Assert.Greater((float)Get(audio, "PulseLevel"), 0.9f, "pulse plays while the sector is fought");

            var data = new float[pad.samples];
            pad.GetData(data, 0);
            Assert.Less(Mathf.Abs(data[0] - data[data.Length - 1]), 0.05f, "seamless loop point");
            Assert.LessOrEqual(data.Max(Mathf.Abs), 0.81f, "normalized below clipping");

            yield return ClearSector();
            Assert.IsFalse((bool)Get(audio, "CombatActive"));
            yield return new WaitForSeconds(0.5f);
            Assert.Less((float)Get(audio, "PulseLevel"), 0.95f, "pulse fades out once the sector is clear");
        }

        // ---------------------------------------------------------------- Main menu
        [UnityTest]
        public IEnumerator MainMenu_ControlsToggleAndPlayStartsFreshRun()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Assert.IsNotNull(menu);
            Assert.IsNotNull(GameObject.Find("Main Menu").GetComponent("ArenaAudio"), "menu music");
            Assert.IsFalse((bool)Get(menu, "ControlsVisible"));
            Assert.IsNotNull(Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>());

            var controls = (UnityEngine.UI.Button)Get(menu, "ControlsButton");
            controls.onClick.Invoke();
            Assert.IsTrue((bool)Get(menu, "ControlsVisible"));
            string overlayText = string.Join(" ", GameObject.Find("Controls Overlay").GetComponentsInChildren<UnityEngine.UI.Text>().Select(t => t.text));
            foreach (string key in new[] { "WASD", "Move", "MOUSE", "Aim", "LMB", "Primary Fire", "RMB", "Rail Piercer",
                         "SPACE / SHIFT", "Dash", "Q", "Bond Sync", "1 / 2 / 3", "Switch Weapon", "E", "Terminal", "ESC", "Pause" })
                StringAssert.Contains(key, overlayText);

            // The table is laid out by layout groups: rows never overlap and key / action cells sit side by side.
            Canvas.ForceUpdateCanvases();
            var table = GameObject.Find("Controls Table").GetComponent<RectTransform>();
            Assert.IsNotNull(table.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(table);
            Rect[] rows = table.Cast<RectTransform>().Select(WorldRect).ToArray();
            Assert.AreEqual(9, rows.Length, "one row per control");
            for (int i = 0; i < rows.Length; i++)
            {
                for (int j = i + 1; j < rows.Length; j++)
                    Assert.IsFalse(rows[i].Overlaps(rows[j]), $"control rows {i} and {j} overlap");
                RectTransform row = (RectTransform)table.GetChild(i);
                Rect key = WorldRect((RectTransform)row.Find("Key")), action = WorldRect((RectTransform)row.Find("Action"));
                Assert.IsFalse(key.Overlaps(action), $"row {i}: key and action overlap");
                Assert.Less(key.xMax, action.xMin + 0.01f);
            }
            Call(menu, "ToggleControls");
            Assert.IsFalse((bool)Get(menu, "ControlsVisible"));
            Assert.IsNotNull(Get(menu, "QuitButton"));

            // A previous run's state is cleared by PLAY.
            ModifyBond(20);
            PlayerUpgradeRun.Add(PlayerStatusPresets.DamageUp25);
            ((UnityEngine.UI.Button)Get(menu, "PlayButton")).onClick.Invoke();
            yield return WaitForScene("StartCorridor");   // PLAY enters the Awakening Chamber before Sector 01
            Assert.AreEqual(50, BondValue());
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id));
        }
    }
}
