using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>Buff card row: 3 and 4 cards never overlap each other or the HUD and stay inside the canvas.</summary>
    public class CardLayoutPlayModeTests
    {
        static readonly int[] Counts = { 3, 4 };
        // Canvas reference sizes for 16:9 (1920x1080, 1600x900 and 1280x720 all scale to this), 16:10 and 4:3.
        static readonly Vector2[] Canvases = { new Vector2(1920f, 1080f), new Vector2(1728f, 1080f), new Vector2(1440f, 1080f) };

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
        }

        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");

        static Rect InCanvas(RectTransform rect, RectTransform canvas)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector3 a = canvas.InverseTransformPoint(corners[0]), b = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        [UnityTest]
        public IEnumerator Cards_NeverOverlapAndStayInsideTheCanvasAndClearOfTheHud([ValueSource(nameof(Counts))] int count)
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Canvas canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(c => c.name == "HUD Canvas");
            var root = (RectTransform)canvas.transform;
            var scaler = canvas.GetComponent<CanvasScaler>();
            StatusEffect[] cards = PlayerStatusPresets.Catalog.Take(count).ToArray();

            foreach (Vector2 size in Canvases)
            {
                // Drive the canvas to this aspect: with match-height scaling the canvas is (aspect x 1080) wide.
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                canvas.renderMode = RenderMode.WorldSpace;
                root.sizeDelta = size;
                root.localScale = Vector3.one;
                hud.GetType().GetMethod("PreviewCards").Invoke(hud, new object[] { cards });
                yield return null;
                Canvas.ForceUpdateCanvases();

                Transform picker = root.Find("Terminal Picker");
                RectTransform[] shown = picker.Cast<Transform>().Where(t => t.name.StartsWith("Card ") && t.gameObject.activeSelf).Cast<RectTransform>().ToArray();
                Assert.AreEqual(count, shown.Length, $"{count} cards shown at {size}");
                Rect canvasRect = root.rect;
                Rect[] rects = shown.Select(r => InCanvas(r, root)).OrderBy(r => r.xMin).ToArray();
                string where = $"{count} cards on a {size.x}x{size.y} canvas";
                for (int i = 0; i < rects.Length; i++)
                {
                    Assert.IsTrue(canvasRect.Contains(rects[i].min) && canvasRect.Contains(rects[i].max), $"{where}: card {i + 1} {rects[i]} leaves the canvas {canvasRect}");
                    Assert.AreEqual(2f / 3f, rects[i].width / rects[i].height, 0.02f, $"{where}: 2:3 aspect");
                    for (int j = i + 1; j < rects.Length; j++)
                        Assert.IsFalse(rects[i].Overlaps(rects[j]), $"{where}: cards {i + 1} and {j + 1} overlap");
                    if (i > 0) Assert.GreaterOrEqual(rects[i].xMin - rects[i - 1].xMax, 40f - 0.5f, $"{where}: gap >= 40 px");
                }
                float centre = (rects.First().xMin + rects.Last().xMax) / 2f;
                Assert.AreEqual(canvasRect.center.x, centre, 1f, $"{where}: row is centred");
                if (size.x >= 1920f) Assert.That(rects[0].width / size.x, Is.InRange(0.19f, 0.24f), $"{where}: card width share");

                foreach (string panel in new[] { "Operative Status", "Status Badges", "Threats", "Ability Bar" })
                {
                    Rect hudRect = InCanvas((RectTransform)root.GetComponentsInChildren<Transform>(true).First(t => t.name == panel), root);
                    foreach (Rect card in rects)
                        Assert.IsFalse(card.Overlaps(hudRect), $"{where}: a card overlaps {panel}");
                }

                // Title and effect stay on one line inside their fixed band boxes, best fit within 20-30 px.
                foreach (RectTransform card in shown)
                {
                    RectTransform band = card.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "Band");
                    Rect bandRect = InCanvas(band, root);
                    foreach (string line in new[] { "Title", "Effect", "Category" })
                    {
                        Text text = band.GetComponentsInChildren<Text>(true).First(t => t.name == line);
                        Assert.IsTrue(text.resizeTextForBestFit);
                        Assert.GreaterOrEqual(text.resizeTextMinSize, 20, $"{line} best fit floor");
                        Assert.LessOrEqual(text.resizeTextMaxSize, 30, $"{line} best fit ceiling");
                        Assert.AreEqual(VerticalWrapMode.Truncate, text.verticalOverflow, $"{line} never overflows its box");
                        Assert.AreEqual(1, text.cachedTextGenerator.lineCount, $"{where}: '{text.text}' fits on one line");
                        Assert.AreEqual(text.text.Length, text.cachedTextGenerator.characterCountVisible, $"{where}: '{text.text}' is not clipped");
                        Rect textRect = InCanvas(text.rectTransform, root);
                        Assert.IsTrue(bandRect.Contains(textRect.min + Vector2.one * 0.5f) && bandRect.Contains(textRect.max - Vector2.one * 0.5f), $"{line} sits inside the band");
                    }
                    // Art keeps the sprite's aspect and its emblem area (top 70% of the art) stays clear of the band.
                    Image art = card.GetComponentsInChildren<Image>(true).First(t => t.name == "Art");
                    Assert.IsTrue(art.preserveAspect, "card art is never stretched");
                    Rect artRect = InCanvas(art.rectTransform, root);
                    if (art.sprite != null)
                        Assert.AreEqual(art.sprite.rect.width / art.sprite.rect.height, artRect.width / artRect.height,
                            0.02f * art.sprite.rect.width / art.sprite.rect.height, $"{where}: art keeps the sprite aspect");
                    Rect emblem = Rect.MinMaxRect(artRect.xMin, artRect.yMax - 0.7f * artRect.height, artRect.xMax, artRect.yMax);
                    Assert.IsFalse(emblem.Overlaps(bandRect), $"{where}: the emblem area {emblem} overlaps the band {bandRect}");
                    Rect cardRect = InCanvas(card, root);
                    Assert.AreEqual(cardRect.yMax, artRect.yMax, 0.01f * cardRect.height + 2f, $"{where}: art hangs from the top of the card");

                    var button = card.GetComponent<Button>();
                    Assert.AreEqual(Selectable.Transition.ColorTint, button.transition, "hover tints, it never scales into a neighbour");
                }
            }
        }
    }
}
