using System.Collections.Generic;
using System.Linq;
using ChatSystem;
using NUnit.Framework;
using Presentation;
using Smartphone;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tests.Editor
{
    /// <summary>
    /// The written chat out of the tablet (Wouh, 2026-12-19), in the only corner no cat crosses (maquettes chat-ecrit): wired
    /// in the game scene, gone from the tablet, never taller nor wider than that corner at rest.
    /// </summary>
    [Category("ChatHud")]
    public class ChatHudWiringTests
    {
        private const string ScenePath = "Assets/Scenes/GameScene.unity";
        private const string FontPath = "Assets/UI/Fonts/EBGaramond/EBGaramond SDF.asset";
        private const string MaterialPath = "Assets/UI/Fonts/EBGaramond/EBGaramond SDF Chat.mat";
        // Measured on real captures (1600 x 900): free from 768 px down to 892, up to the day's cork board at 359.
        private const float FreeHeight = 124f, FreeRight = 359f;

        private readonly List<Object> _created = new();
        private ChatHudView _view;

        [TearDown]
        public void TearDown()
        {
            _view?.Dispose();
            _view = null;
            foreach (Object o in _created) if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private ChatHudView NewView()
        {
            var root = new GameObject("ChatHudViewTest");
            _created.Add(root);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.That(font, Is.Not.Null, FontPath);
            Assert.That(material, Is.Not.Null, MaterialPath);
            _view = new ChatHudView(camera, font, material);
            _view.Build(root.transform);
            return _view;
        }

        private static ChatHudView.Line Said(string text) => new(text, Color.white, false, null);

        [Test]
        public void GameScene_HasTheChat_AndTheTabletNoLongerDoes()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                List<GameObject> roots = scene.GetRootGameObjects().ToList();
                List<ChatHud> huds = roots.SelectMany(r => r.GetComponentsInChildren<ChatHud>(true)).ToList();
                Assert.That(huds, Has.Count.EqualTo(1));
                var serialized = new SerializedObject(huds[0]);
                foreach (string field in new[] { "_chatManager", "_characterManager", "_sceneCamera", "_arbiter", "_frostCanvasGroup",
                             "_font", "_textMaterial", "_anomalyIcon", "_inkIcon" })
                {
                    Assert.That(serialized.FindProperty(field)?.objectReferenceValue, Is.Not.Null, field);
                }

                List<SmartphoneApp> apps = roots.SelectMany(r => r.GetComponentsInChildren<SmartphoneApp>(true)).ToList();
                Assert.That(apps, Has.Count.EqualTo(3), "the notes, the players' table and the lobby's page: " + string.Join(", ", apps.Select(a => a.name)));
                foreach (SmartphoneApp app in apps)
                {
                    // The page that left must not break the row of screens: each neighbour answers back.
                    SmartphoneApp right = app.GetNeighborApp(SmartphoneController.SwipeDirection.Right);
                    if (right != null) Assert.That(right.GetNeighborApp(SmartphoneController.SwipeDirection.Left), Is.EqualTo(app), app.name);
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TextMaterial_KeepsItsShadow()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.That(material, Is.Not.Null);
            Assert.That(material.IsKeywordEnabled("UNDERLAY_ON"), Is.True, "without its shadow the text is lost on a lit chair");
        }

        [Test]
        public void Rest_StaysInTheFreeCorner_WhateverWasSaid()
        {
            ChatHudView view = NewView();
            view.SetSilent(false);
            for (int i = 0; i < 12; i++) view.AddLine(Said("Le rôle Dr Gloubi n'est pas en jeu : vous copiez temporairement son pouvoir « Soin Baveux » (usage unique)."));
            for (int i = 0; i < 100; i++) view.Tick(0.05f);
            Assert.That(view.Height, Is.LessThanOrEqualTo(FreeHeight));
            Assert.That(view.Root.anchoredPosition.x + view.Root.sizeDelta.x, Is.LessThan(FreeRight));
        }

        [Test]
        public void Writing_ShowsMore_ThenTheCornerIsFreeAgain()
        {
            ChatHudView view = NewView();
            view.SetSilent(false);
            for (int i = 0; i < 12; i++) view.AddLine(Said("ok pour Alex"));
            view.SetWriting(true);
            for (int i = 0; i < 40; i++) view.Tick(0.05f);
            Assert.That(view.Height, Is.GreaterThan(FreeHeight * 2f));
            view.SetWriting(false);
            for (int i = 0; i < 40; i++) view.Tick(0.05f);
            Assert.That(view.Height, Is.LessThanOrEqualTo(FreeHeight));
        }

        [Test]
        public void Silent_LeavesNoHole_ThenTheFirstMessageOpensTheThreeLines()
        {
            ChatHudView view = NewView();
            for (int i = 0; i < 40; i++) view.Tick(0.05f);
            float silent = view.Height;
            view.SetSilent(false);
            view.AddLine(Said("prêt"));
            for (int i = 0; i < 40; i++) view.Tick(0.05f);
            Assert.That(silent, Is.LessThan(60f));
            Assert.That(view.Height, Is.GreaterThan(silent + 60f));
        }

        // Five: an anomaly tied by an ink. Six: tied by two (the Messager and an Incomplet), something waiting in each.
        [TestCase(5, 1)]
        [TestCase(6, 5)]
        public void EveryTab_FitsOnTheRow_NeverOverTheCork(int count, int waiting)
        {
            ChatHudView view = NewView();
            string[] names = { "Tout", "Général", "Serveur", "Encre", "Anomalies", "Encre II" };
            view.SetTabs(names.Take(count).Select((n, i) => new ChatHudView.Tab(i, n, Color.white, i >= count - waiting ? 12 : 0, i == 0)).ToList());
            for (int i = 0; i < 200; i++) view.Tick(0.05f);
            var last = (RectTransform)view.TabObject(count - 1).transform;
            float right = (last.anchoredPosition.x + last.sizeDelta.x * 0.5f) * last.parent.localScale.x;
            Assert.That(right, Is.LessThan(FreeRight - view.Root.anchoredPosition.x));
            Assert.That(last.parent.localScale.x, Is.GreaterThan(0.6f), "still readable");
        }

        [Test]
        public void ThePlayersWords_AreNeverLayoutTags()
        {
            ChatHudView view = NewView();
            view.SetLines(new[] { Said(ChatHud.Plain("<size=200>boo</size> </noparse><color=red>x")) });
            Assert.That(view.LineTexts.Single(), Is.EqualTo("<size=200>boo</size> <color=red>x"));
        }

        [Test]
        public void Chat_IsDrawnUnderTheBlurAndTheTablet()
        {
            ChatHudView view = NewView();
            Assert.That(view.Canvas.gameObject.layer, Is.EqualTo(ScreenUiLayer.Index));
            Assert.That(view.Canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceCamera), "an overlay canvas would cover the blur, the tablet and the cards to pick");
            foreach (Transform child in view.Canvas.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(child.gameObject.layer, Is.EqualTo(ScreenUiLayer.Index), child.name);
            }
        }
    }
}
