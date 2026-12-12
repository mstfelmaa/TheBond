using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Audio, lights, glow, procedural motion, death bursts and health bars on the combat prefabs
    /// (CombatTest scene). Gameplay types live in Assembly-CSharp, so they are read by name/reflection.
    /// </summary>
    public class CombatLifePlayModeTests
    {
        const string ScenePath = "Assets/Scenes/Development/CombatTest.unity";

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
#else
            Assert.Ignore("CombatTest scene tests run in the editor only.");
            yield break;
#endif
        }

        static GameObject Find(string name)
        {
            GameObject go = GameObject.Find(name);
            Assert.IsNotNull(go, $"'{name}' missing from CombatTest scene");
            return go;
        }

        static Component Comp(GameObject go, string type)
        {
            Component c = go.GetComponent(type);
            Assert.IsNotNull(c, $"{go.name} lacks {type}");
            return c;
        }

        static object Prop(Component c, string name) => c.GetType().GetProperty(name).GetValue(c);

        static void Disable(GameObject go, string type) => ((Behaviour)Comp(go, type)).enabled = false;

        static void Freeze()
        {
            GameObject player = Find("PlayerFixture");
            Disable(player, "FixtureMover");
            Disable(player, "PhysicalDamageFixture");
        }

        [UnityTest]
        public IEnumerator PartnerHit_PlaysDigitalZap()
        {
            Component audio = Comp(Find("DigitalPartner"), "CombatAudio");
            for (float t = 0f; t < 10f && (int)Prop(audio, "PlayCount") == 0; t += Time.deltaTime)
                yield return null;
            Assert.Greater((int)Prop(audio, "PlayCount"), 0, "partner never played its attack sound");
            Assert.AreEqual("DigitalZap", Prop(audio, "LastPlayed").ToString());
        }

        [UnityTest]
        public IEnumerator EnemyHits_PlayDomainSounds_AndDeathsSpawnBurstAndSound()
        {
            Freeze();
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            GameObject physical = Find("PhysicalEnemy_1");
            GameObject digital = Find("DigitalEnemy_1");
            Component physAudio = Comp(physical, "CombatAudio");
            Component digiAudio = Comp(digital, "CombatAudio");

            Assert.IsTrue(physical.GetComponent<Health>().TryDamage(5f, DamageDomain.Physical));
            Assert.IsTrue(digital.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            yield return null;
            Assert.AreEqual("MetalHit", Prop(physAudio, "LastPlayed").ToString());
            Assert.AreEqual("GlitchHit", Prop(digiAudio, "LastPlayed").ToString());

            Assert.IsTrue(physical.GetComponent<Health>().TryDamage(1000f, DamageDomain.Physical));
            Assert.IsTrue(digital.GetComponent<Health>().TryDamage(1000f, DamageDomain.Digital));
            yield return null;

            var sounds = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Select(a => a.gameObject.name).ToArray();
            CollectionAssert.Contains(sounds, "CombatSfx_MetalShatter");
            CollectionAssert.Contains(sounds, "CombatSfx_GlitchDissolve");
            Assert.IsNotNull(GameObject.Find("VFX_PhysicalDeathBurst(Clone)"), "no amber spark burst on physical death");
            Assert.IsNotNull(GameObject.Find("VFX_DigitalDeathBurst(Clone)"), "no purple shard burst on digital death");
            Assert.Greater(GameObject.Find("VFX_PhysicalDeathBurst(Clone)").GetComponent<ParticleSystem>().particleCount, 0);

            yield return new WaitForSeconds(2.5f);
            Assert.IsNull(GameObject.Find("VFX_PhysicalDeathBurst(Clone)"), "spark burst should clean itself up");
            Assert.IsNull(GameObject.Find("VFX_DigitalDeathBurst(Clone)"), "shard burst should clean itself up");
            Assert.IsNull(GameObject.Find("CombatSfx_MetalShatter"), "death sound object should clean itself up");
        }

        [UnityTest]
        public IEnumerator ValidHits_SpawnMicroBurst_AndPunchModel_WrongDomainDoesNot()
        {
            Freeze();
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            GameObject physical = Find("PhysicalEnemy_1");
            GameObject digital = Find("DigitalEnemy_1");
            Component physFb = Comp(physical, "EnemyCombatFeedback");
            Component digiFb = Comp(digital, "EnemyCombatFeedback");
            Component physMotion = Comp(physical.transform.Find("Model").gameObject, "ProceduralModelMotion");
            Component digiMotion = Comp(digital.transform.Find("Model").gameObject, "ProceduralModelMotion");
            Vector3 physScale = physical.transform.Find("Model").localScale;
            yield return null;

            // Wrong-domain damage is rejected by Health and must not react.
            Assert.IsFalse(physical.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            Assert.IsFalse(digital.GetComponent<Health>().TryDamage(5f, DamageDomain.Physical));
            yield return null;
            Assert.AreEqual(0, (int)Prop(physFb, "HitReactions"));
            Assert.AreEqual(0, (int)Prop(digiFb, "HitReactions"));
            Assert.IsNull(GameObject.Find("VFX_PhysicalHitSparks(Clone)"));
            Assert.IsNull(GameObject.Find("VFX_DigitalHitShards(Clone)"));

            Assert.IsTrue(physical.GetComponent<Health>().TryDamage(5f, DamageDomain.Physical));
            Assert.IsTrue(digital.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            yield return null;
            yield return null;
            Assert.AreEqual(1, (int)Prop(physFb, "HitReactions"));
            Assert.AreEqual(1, (int)Prop(digiFb, "HitReactions"));
            GameObject sparks = GameObject.Find("VFX_PhysicalHitSparks(Clone)");
            GameObject shards = GameObject.Find("VFX_DigitalHitShards(Clone)");
            Assert.IsNotNull(sparks, "no amber micro-spark burst on a physical hit");
            Assert.IsNotNull(shards, "no purple micro-shard burst on a digital hit");
            Assert.Greater(sparks.GetComponent<ParticleSystem>().particleCount, 0);
            Assert.LessOrEqual(sparks.GetComponent<ParticleSystem>().main.maxParticles, 16, "hit burst should stay lightweight");
            Assert.Greater((float)Prop(physMotion, "PunchAmount"), 0.02f, "physical model should recoil");
            Assert.Greater((float)Prop(digiMotion, "PunchAmount"), 0.02f, "digital model should recoil");

            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(0f, (float)Prop(physMotion, "PunchAmount"), 0.0001f, "recoil should spring back");
            Assert.AreEqual(physScale, physical.transform.Find("Model").localScale, "squash should settle back");
            yield return new WaitForSeconds(0.6f);
            Assert.IsNull(GameObject.Find("VFX_PhysicalHitSparks(Clone)"), "hit sparks should clean themselves up");
            Assert.IsNull(GameObject.Find("VFX_DigitalHitShards(Clone)"), "hit shards should clean themselves up");
        }

        [UnityTest]
        public IEnumerator HealthBar_HiddenAtFull_ShownWhenDamaged_HiddenOnDeath()
        {
            Freeze();
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            GameObject enemy = Find("PhysicalEnemy_2");
            Health health = enemy.GetComponent<Health>();
            Component bar = Comp(enemy, "EnemyHealthBar");
            yield return null;
            Assert.IsFalse((bool)Prop(bar, "IsVisible"), "bar should be hidden at full health");

            Assert.IsTrue(health.TryDamage(health.MaxHealth * 0.4f, DamageDomain.Physical));
            yield return null;
            Assert.IsTrue((bool)Prop(bar, "IsVisible"), "bar should appear once damaged");
            Assert.AreEqual(0.6f, (float)Prop(bar, "FillFraction"), 0.01f);
            Assert.IsNull(enemy.transform.Find("HealthBar").GetComponentInChildren<Collider>(), "bar must have no colliders");

            Assert.IsTrue(health.TryDamage(1000f, DamageDomain.Physical));
            yield return null;
            Assert.IsFalse((bool)Prop(bar, "IsVisible"), "bar should hide on death");
        }

        [UnityTest]
        public IEnumerator Lights_Glow_And_ProceduralMotion()
        {
            Freeze();
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            GameObject partner = Find("DigitalPartner");
            GameObject digital = Find("DigitalEnemy_1");
            GameObject physical = Find("PhysicalEnemy_1");

            Light partnerLight = partner.GetComponentInChildren<Light>();
            Light digitalLight = digital.GetComponentInChildren<Light>();
            Assert.IsNotNull(partnerLight); Assert.IsNotNull(digitalLight);
            Assert.AreEqual(LightType.Point, partnerLight.type);
            Assert.AreEqual(LightType.Point, digitalLight.type);
            Assert.Greater(partnerLight.color.b, partnerLight.color.r, "partner light should be cyan");
            Assert.Greater(digitalLight.color.b, digitalLight.color.g, "digital enemy light should be purple");
            Assert.Greater(digitalLight.color.r, digitalLight.color.g, "digital enemy light should be purple");
            Assert.Less(digitalLight.range, partnerLight.range, "digital enemy light is the smaller one");

            // The animated security robot keeps its own PBR material (emission map, HDR x2) plus the
            // amber GlowLight; it must still glow, just not via a COMBAT *_Glow material.
            float robotEmission = physical.transform.Find("Model").GetComponentsInChildren<Renderer>()
                .SelectMany(r => r.sharedMaterials)
                .Where(m => m != null && m.IsKeywordEnabled("_EMISSION"))
                .Select(m => m.GetColor("_EmissionColor").maxColorComponent).DefaultIfEmpty(0f).Max();
            Assert.GreaterOrEqual(robotEmission, 1f, "security robot material should be emissive");

            foreach (GameObject actor in new[] { partner, digital })
            {
                float maxEmission = actor.transform.Find("Model").GetComponentsInChildren<Renderer>()
                    .SelectMany(r => r.sharedMaterials)
                    .Where(m => m != null && (m.name.EndsWith("_Glow") || (actor == partner && m.IsKeywordEnabled("_EMISSION")))) // SurrealCore uses its own HDR materials
                    .Select(m => m.GetColor("_EmissionColor").maxColorComponent).DefaultIfEmpty(0f).Max();
                Assert.GreaterOrEqual(maxEmission, 2.5f, $"{actor.name} glow should be HDR for bloom");
            }

            // Hover: the partner and digital models float even when standing still.
            Transform partnerModel = partner.transform.Find("Model");
            Transform digitalModel = digital.transform.Find("Model");
            float pMin = float.MaxValue, pMax = float.MinValue, dMin = float.MaxValue, dMax = float.MinValue;
            Disable(digital, "EnemyPursuer");
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                pMin = Mathf.Min(pMin, partnerModel.localPosition.y); pMax = Mathf.Max(pMax, partnerModel.localPosition.y);
                dMin = Mathf.Min(dMin, digitalModel.localPosition.y); dMax = Mathf.Max(dMax, digitalModel.localPosition.y);
            }
            Assert.Greater(pMax - pMin, 0.05f, "partner should hover");
            Assert.Greater(dMax - dMin, 0.1f, "digital enemy should hover");
            Assert.AreEqual(partner.transform.position.y, 0f, 0.001f, "motion must not move the actor root");

            // Mechanical bob: only while moving.
            Transform physicalModel = physical.transform.Find("Model");
            Disable(physical, "EnemyPursuer");
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(0f, physicalModel.localPosition.y, 0.005f, "robot should not bob while standing");
            float bMin = 0f;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                physical.transform.position += Vector3.right * 3f * Time.deltaTime;
                yield return null;
                bMin = Mathf.Min(bMin, physicalModel.localPosition.y);
            }
            Assert.Less(bMin, -0.03f, "robot should bob while moving");
        }
    }
}
