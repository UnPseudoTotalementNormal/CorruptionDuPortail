using System;
using System.Collections.Generic;
using System.Linq;
using Board.CardComponents;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using Presentation;
using UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tests.Editor
{
    /// <summary>The image quality of the options: which card gets which level, when a slow game gets a lighter picture, and the
    /// three levels of the project saying what the code expects.</summary>
    public class ImageQualityTests
    {
        private bool _had;
        private int _saved;
        private int _level;

        [SetUp]
        public void SetUp()
        {
            _had = PlayerPrefs.HasKey(ImageQuality.Key);
            _saved = PlayerPrefs.GetInt(ImageQuality.Key, 0);
            _level = QualitySettings.GetQualityLevel();
        }

        [TearDown]
        public void TearDown()
        {
            ImageQuality.UseForThisSession(ImageQualityChoice.Automatic);
            if (_had) PlayerPrefs.SetInt(ImageQuality.Key, _saved); else PlayerPrefs.DeleteKey(ImageQuality.Key);
            QualitySettings.SetQualityLevel(_level, true);
        }

        [TestCase("Intel(R) UHD Graphics", 3864, ImageQualityLevel.Light)]
        [TestCase("Intel(R) Iris(R) Xe Graphics", 8100, ImageQualityLevel.Light)]
        [TestCase("Intel(R) Arc(TM) Graphics", 9099, ImageQualityLevel.Normal)]
        [TestCase("Intel(R) Arc(TM) 140V GPU (16GB)", 9100, ImageQualityLevel.Normal)]
        [TestCase("Intel(R) Arc(TM) A770 Graphics", 16100, ImageQualityLevel.High)]
        [TestCase("Intel(R) Arc(TM) A370M Graphics", 3900, ImageQualityLevel.Normal)]
        [TestCase("NVIDIA GeForce GTX 960M", 2019, ImageQualityLevel.Normal)]
        [TestCase("NVIDIA GeForce GTX 1650", 3935, ImageQualityLevel.Normal)]
        [TestCase("NVIDIA GeForce GT 710", 980, ImageQualityLevel.Light)]
        [TestCase("NVIDIA GeForce GTX 1070", 8060, ImageQualityLevel.High)]
        [TestCase("NVIDIA GeForce RTX 4060 Laptop GPU", 7956, ImageQualityLevel.High)]
        [TestCase("AMD Radeon RX 6650 XT", 8146, ImageQualityLevel.High)]
        [TestCase("AMD Radeon RX 6600M", 8146, ImageQualityLevel.High)]
        [TestCase("AMD Radeon RX Vega 56", 8146, ImageQualityLevel.High)]
        [TestCase("AMD Radeon 780M Graphics", 8300, ImageQualityLevel.Normal)]
        [TestCase("AMD Radeon(TM) Graphics", 6200, ImageQualityLevel.Normal)]
        [TestCase("AMD Radeon(TM) Vega 8 Graphics", 6200, ImageQualityLevel.Normal)]
        [TestCase("Apple M1", 10922, ImageQualityLevel.Normal)]
        [TestCase(null, 0, ImageQualityLevel.Light)]
        public void EachCard_GetsItsLevel(string _card, int _memoryMb, ImageQualityLevel _expected)
        {
            Assert.AreEqual(_expected, ImageQualityRules.ForCard(_card, _memoryMb));
        }

        // Seconds until the watch asks for a lighter picture (-1: never, over a minute).
        private static double AsksAfter(double _fps, double _cardShare)
        {
            var _watch = new SlowPictureWatch();
            for (double _t = 0; _t < 60; _t += 1 / _fps)
            {
                if (_watch.Step(1 / _fps, _cardShare / _fps)) return _t;
            }
            return -1;
        }

        [Test]
        public void ASlowPicture_IsMadeLighter_AfterTwoSlowWindows()
        {
            Assert.That(AsksAfter(30, 0.95), Is.EqualTo(10).Within(0.2));
        }

        [Test]
        public void AFastGame_ASlowProcessor_AndASlowScreen_AreLeftAlone()
        {
            Assert.AreEqual(-1, AsksAfter(60, 0.95));
            Assert.AreEqual(-1, AsksAfter(30, 0.3), "The card waits for the processor, or for a screen at 30 Hz: a lighter picture changes nothing.");
            Assert.AreEqual(-1, AsksAfter(20, 0), "The system does not tell what the card spends: never a blind change.");
        }

        [Test]
        public void AHitch_OrOneSlowWindow_DoesNotCount()
        {
            var _watch = new SlowPictureWatch();
            for (int _window = 0; _window < 6; _window++)
            {
                double _fps = _window % 2 == 0 ? 25 : 60;
                for (double _t = 0; _t < SlowPictureWatch.WindowSeconds + 0.1; _t += 1 / _fps)
                {
                    Assert.IsFalse(_watch.Step(1 / _fps, 0.95 / _fps));
                }
                Assert.IsFalse(_watch.Step(2, 2), "A two-second load");
            }
        }

        [Test]
        public void TheLine_GoesThroughTheFourChoices_AndBack()
        {
            var _seen = new List<ImageQualityChoice>();
            ImageQualityChoice _choice = ImageQualityChoice.Automatic;
            for (int _i = 0; _i < 4; _i++) { _seen.Add(_choice); _choice = ImageQualityRules.Next(_choice); }
            CollectionAssert.AreEqual(new[] { ImageQualityChoice.Automatic, ImageQualityChoice.High, ImageQualityChoice.Normal, ImageQualityChoice.Light }, _seen);
            Assert.AreEqual(ImageQualityChoice.Automatic, _choice);
            CollectionAssert.AreEqual(new[] { "Automatique", "Haute", "Normale", "Légère" }, _seen.Select(ImageQualitySettings.Written));
        }

        [Test]
        public void AChoice_IsKept_AndDrawsWithItsOwnSettings()
        {
            var _assets = new HashSet<RenderPipelineAsset>();
            foreach (ImageQualityLevel _wanted in Enum.GetValues(typeof(ImageQualityLevel)))
            {
                ImageQuality.Set((ImageQualityChoice)((int)_wanted + 1));
                Assert.AreEqual(_wanted, ImageQuality.Level);
                Assert.AreEqual((int)_wanted + 1, PlayerPrefs.GetInt(ImageQuality.Key));
                Assert.AreEqual(ImageQuality.QualityName(_wanted), QualitySettings.names[QualitySettings.GetQualityLevel()]);
                Assert.IsTrue(_assets.Add(QualitySettings.renderPipeline), "Each level has its own URP asset.");
            }
        }

        private static ScriptableRendererData RendererOf(ImageQualityLevel _level)
        {
            var _asset = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(Array.IndexOf(QualitySettings.names, ImageQuality.QualityName(_level)));
            return _asset.rendererDataList[0];
        }

        // What a renderer says besides its name and its features.
        private static List<string> OwnSettings(ScriptableRendererData _renderer)
        {
            var _said = new List<string>();
            SerializedProperty _at = new SerializedObject(_renderer).GetIterator();
            for (bool _in = true; _at.NextVisible(_in); _in = !_at.propertyPath.StartsWith("m_RendererFeature"))
            {
                if (_at.propertyPath == "m_Name" || _at.propertyPath.StartsWith("m_RendererFeature") || _at.hasVisibleChildren) continue;
                _said.Add(_at.propertyPath + "=" + (_at.propertyType == SerializedPropertyType.ObjectReference ? _at.objectReferenceValue ? _at.objectReferenceValue.name : "none" : _at.boxedValue));
            }
            Assert.IsTrue(_said.Any(_line => _line.StartsWith("m_OpaqueLayerMask")), "Nothing compared: " + string.Join(", ", _said));
            return _said;
        }

        // Three renderers, one picture: an outline or a blur tuned on one of them only would change with the quality.
        [Test]
        public void TheRenderers_DifferByTheirAmbientOcclusionOnly()
        {
            ScriptableRendererData _high = RendererOf(ImageQualityLevel.High);
            foreach (ImageQualityLevel _level in new[] { ImageQualityLevel.Normal, ImageQualityLevel.Light })
            {
                ScriptableRendererData _other = RendererOf(_level);
                CollectionAssert.AreEqual(OwnSettings(_high), OwnSettings(_other), $"The settings of {_other.name} itself (layers, passes) must be those of {_high.name}.");
                Assert.AreEqual(_high.rendererFeatures.Count, _other.rendererFeatures.Count, $"{_other.name}: as many features as {_high.name}");
                for (int _i = 0; _i < _high.rendererFeatures.Count; _i++)
                {
                    ScriptableRendererFeature _a = _high.rendererFeatures[_i], _b = _other.rendererFeatures[_i];
                    if (_a.GetType().Name == "ScreenSpaceAmbientOcclusion") continue;
                    Assert.AreEqual(EditorJsonUtility.ToJson(_a), EditorJsonUtility.ToJson(_b), $"« {_a.name} » must be the same in {_high.name} and {_other.name}: copy the change.");
                }
            }
        }

        [Test]
        public void ACard_CarriesTheBodyOfItsThinShadow()
        {
            var _card = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Card.prefab");
            Assert.IsNotNull(_card.GetComponent<CardTableShadow>());
            MeshRenderer _caster = _card.GetComponentsInChildren<MeshRenderer>(true).Single(_r => _r.name == "TableShadow");
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, _caster.shadowCastingMode, "Never drawn, or a black edge shows under every card.");
        }
    }
}
