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
using UnityEngine.UI;

namespace TheBond.Integration.Tests
{
    /// <summary>Perfect Reload and Katana Deflect HUD feedback through BondMechanicsBridge's test seams, and the new
    /// R / LMB (Blade) lines in the main menu Controls table and the Esc pause briefing.</summary>
    public class NewBondMechanicsHudTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);
        static readonly Type Bridge = Type.GetType("TheBond.Managers.BondMechanicsBridge, Assembly-CSharp", true);
        const string PerfectWindow = "RELOAD [R]!", PerfectCue = "PERFECT RELOAD! +30% DMG", DeflectCue = "DEFLECT!";
        const string ReloadAction = "Reload / Perfect Reload (gold zone: +30% DMG)", BladeAction = "Slash & Deflect Enemy Shots";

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
            Bridge.GetMethod("ClearOverrides").Invoke(null, null);
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
        }

        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, args.Select(a => a.GetType()).ToArray()).Invoke(o, args);
        static void SetWindow(bool? on) => Bridge.GetField("PerfectWindowOverride").SetValue(null, on);

        [UnityTest]
        public IEnumerator PerfectReload_WindowTurnsTheBarGoldAndTheTriggerPopsAGoldCue()
        {
            yield return Load("FirstArena");
            ReplicaRebirth.Skip();
            Component hud = Hud();
            StringAssert.StartsWith("SOUL ENERGY", (string)Get(hud, "EnergyText"));
            Assert.IsFalse((bool)Get(hud, "PerfectWindowShown"));

            SetWindow(true);
            yield return null;
            Assert.IsTrue((bool)Get(hud, "PerfectWindowShown"));
            Assert.AreEqual(PerfectWindow, Get(hud, "EnergyText"));
            var energy = GameObject.Find("Soul Energy").GetComponent<Text>();
            Assert.Greater(energy.color.r, 0.9f, "gold");
            Assert.Greater(energy.color.g, 0.7f, "gold");
            Assert.Less(energy.color.b, 0.5f, "gold");

            SetWindow(false);
            yield return null;
            Assert.IsFalse((bool)Get(hud, "PerfectWindowShown"));
            StringAssert.StartsWith("SOUL ENERGY", (string)Get(hud, "EnergyText"));

            Bridge.GetMethod("SimulatePerfectReload").Invoke(null, null);
            yield return null;
            Assert.AreEqual(1, Get(hud, "PerfectReloadCues"));
            CollectionAssert.Contains((string[])Get(hud, "ActiveCues"), PerfectCue);
            Text cue = GameObject.FindObjectsByType<Text>(FindObjectsSortMode.None).First(t => t.name == "Cue" && t.text == PerfectCue && t.gameObject.activeInHierarchy);
            Assert.AreEqual(FontStyle.Bold, cue.fontStyle);
            Assert.LessOrEqual(cue.preferredWidth, cue.rectTransform.rect.width, "the cue fits its label");
        }

        [UnityTest]
        public IEnumerator KatanaDeflect_PopsAGoldenDeflectCallout()
        {
            yield return Load("FirstArena");
            ReplicaRebirth.Skip();
            Component hud = Hud();
            Vector3 at = GameObject.Find("Player").transform.position + Vector3.forward;
            Bridge.GetMethod("SimulateDeflect").Invoke(null, new object[] { at, 2 });
            yield return null;
            Assert.AreEqual(1, Get(hud, "DeflectCallouts"));
            Text callout = GameObject.FindObjectsByType<Text>(FindObjectsSortMode.None).FirstOrDefault(t => t.text == DeflectCue && t.gameObject.activeInHierarchy);
            Assert.IsNotNull(callout, "DEFLECT! call-out on screen");
            Assert.Greater(callout.color.r, 0.9f, "gold");
            Assert.Less(callout.color.b, 0.5f, "gold");
        }

        [UnityTest]
        public IEnumerator Controls_MainMenuAndPauseListPerfectReloadAndBladeDeflectWithoutOverflow()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Call(menu, "ToggleControls");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var table = (RectTransform)GameObject.Find("Controls Table").transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(table);
            Canvas.ForceUpdateCanvases();
            string[] keys = table.Cast<Transform>().Select(r => r.Find("Key").GetComponent<Text>().text).ToArray();
            CollectionAssert.Contains(keys, "R");
            CollectionAssert.Contains(keys, "LMB (Blade)");
            CollectionAssert.DoesNotContain(keys, "E");
            Rect tableRect = table.rect;
            foreach (Transform row in table)
            {
                foreach (Text cell in row.GetComponentsInChildren<Text>())
                {
                    AssertFits(cell, $"Controls row {row.name}");
                }
                Rect r = ((RectTransform)row).rect;
                Assert.GreaterOrEqual(row.localPosition.y + r.yMin, tableRect.yMin - 0.5f, $"{row.name} stays inside the table");
            }
            Assert.AreEqual(ReloadAction, table.Find("Row R/Action").GetComponent<Text>().text);
            Assert.AreEqual(BladeAction, table.Find("Row LMB (Blade)/Action").GetComponent<Text>().text);
            Call(menu, "ToggleControls");

            yield return Load("FirstArena");
            ReplicaRebirth.Skip();
            Component hud = Hud();
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            yield return null;
            string controls = (string)Get(hud, "PauseControlsText");
            StringAssert.Contains(ReloadAction, controls);
            StringAssert.Contains("LMB (Blade)", controls);
            StringAssert.Contains(BladeAction, controls);
            Canvas.ForceUpdateCanvases();
            foreach (string name in new[] { "Keys", "Actions" })
                AssertFits(GameObject.Find("Pause Menu").GetComponentsInChildren<Text>(true).First(t => t.name == name), "Pause " + name);
            Call(hud, "ResumeFromPauseMenu");
        }

        /// <summary>Every character is drawn and the drawn glyphs stay inside the box (canvas units, 3 px rounding slack).</summary>
        static void AssertFits(Text text, string what)
        {
            Rect box = text.rectTransform.rect;
            TextGenerator gen = text.cachedTextGenerator;
            var settings = text.GetGenerationSettings(box.size);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            var full = new TextGenerator();
            full.Populate(text.text, settings);
            Assert.AreEqual(full.characterCountVisible, gen.characterCountVisible, $"{what}: \"{text.text}\" is truncated");
            float scale = Mathf.Max(0.01f, text.pixelsPerUnit);
            float slack = Mathf.Max(3f, 2.5f / scale);
            var verts = gen.verts;
            for (int i = 0; i + 3 < verts.Count; i += 4)
            {
                if (Mathf.Abs(verts[i].position.x - verts[i + 2].position.x) < 0.01f) continue;   // whitespace quad
                for (int k = i; k < i + 4; k++)
                {
                Vector2 p = verts[k].position / scale;
                Assert.IsTrue(p.x >= box.xMin - slack && p.x <= box.xMax + slack && p.y >= box.yMin - slack - text.fontSize * 0.25f && p.y <= box.yMax + slack + text.fontSize * 0.25f,
                    $"{what}: \"{text.text}\" spills its box ({p} vs {box})");
                }
            }
        }
    }
}
