using System.Reflection;
using NUnit.Framework;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tests.Editor
{
    /// <summary>
    /// The day's lamp (maquettes jolie-lumiere v1, L1 in today's black): it takes the place of the light over the table while
    /// it is lit and gives it back, its light goes down with the vote candle and the chaining, it goes up out of the way of a
    /// chained cat, and out it leaves nothing behind for the other views (the globals the cats' fur and the air read). Its air
    /// is worked out as finely as the game's speed allows.
    /// EditMode does not run MonoBehaviour messages: the private methods are called by reflection.
    /// </summary>
    [Category("DayLamp")]
    public class DayLampTests
    {
        private static readonly int LampId = Shader.PropertyToID("_DayLamp");
        private static readonly int RimId = Shader.PropertyToID("_DayLampRim");

        private GameObject _host;
        private DayLamp _dayLamp;
        private Transform _lamp;
        private Light _circle;
        private Light _near;
        private Light _table;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("DayLamp");
            _dayLamp = _host.AddComponent<DayLamp>();
            _lamp = Child("Lamp").transform;
            _lamp.localPosition = new Vector3(0f, 30f, 0f);
            _circle = Child("Circle").AddComponent<Light>();
            _circle.type = LightType.Spot;
            _circle.intensity = 700f;
            _circle.transform.position = new Vector3(0f, 30f, 0f);
            _near = Child("Near").AddComponent<Light>();
            _near.intensity = 300f;
            _table = Child("MainLight").AddComponent<Light>();
            Set("_lamp", _lamp);
            Set("_circleLight", _circle);
            Set("_nearLight", _near);
            Set("_tableLight", _table);
        }

        [TearDown]
        public void TearDown()
        {
            if (_host == null)
            {
                return; // the scene test opened GameScene over it
            }
            Call("Show", false);
            Object.DestroyImmediate(_host);
        }

        [Test]
        public void Lit_TakesThePlaceOfTheLightOverTheTable_AndGivesItBack()
        {
            Call("Show", true);
            Assert.IsTrue(_lamp.gameObject.activeSelf);
            Assert.IsTrue(_circle.enabled && _near.enabled);
            Assert.IsFalse(_table.enabled, "The table's light would double the lamp by day.");

            Call("Show", false);
            Assert.IsFalse(_lamp.gameObject.activeSelf);
            Assert.IsFalse(_circle.enabled || _near.enabled);
            Assert.IsTrue(_table.enabled, "The night needs its light over the table back.");
        }

        [Test]
        public void Dimmed_BothItsLightsGoDown_AndComeBackAsTuned()
        {
            Call("Show", true);
            Call("Apply", 0.25f, 0f, 0f);
            Assert.AreEqual(175f, _circle.intensity, 0.01f);
            Assert.AreEqual(75f, _near.intensity, 0.01f);
            Assert.AreEqual(0.25f, Shader.GetGlobalVector(LampId).w, 1e-4f);

            Call("Apply", 1f, 0f, 0f);
            Assert.AreEqual(700f, _circle.intensity, 0.01f, "Dimming must not eat the tuned strength.");
            Assert.AreEqual(300f, _near.intensity, 0.01f);
        }

        [Test]
        public void ForAChainedCat_TheLampGoesUp_ItsLightStays()
        {
            Call("Show", true);
            Call("Apply", 0.2f, 1f, 0f);
            Assert.Greater(_lamp.localPosition.y, 45f, "A chained cat floats where the lamp hangs.");
            Assert.AreEqual(30f, _circle.transform.position.y, 0.01f);

            Call("Apply", 1f, 0f, 0f);
            Assert.AreEqual(30f, _lamp.localPosition.y, 0.01f);
        }

        [Test]
        public void Out_LeavesNothingOnTheFurNorInTheAir()
        {
            Call("Show", true);
            Call("Apply", 1f, 0f, 0f);
            Assert.Greater(Shader.GetGlobalVector(RimId).x, 0f);

            Call("Show", false);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector(RimId));
            Assert.AreEqual(0f, Shader.GetGlobalVector(LampId).w);
        }

        [TestCase(144f, 0)]
        [TestCase(60f, 0)]
        [TestCase(35f, 1)] // an Arc laptop of the testers
        [TestCase(7f, 2)] // an Intel UHD one
        public void TheAir_IsAsFineAsTheGamesSpeedAllows(float _fps, int _expected)
        {
            Call("Show", true);
            Play(_fps, 12f);
            Assert.AreEqual(_expected, Detail);
        }

        [Test]
        public void TheAir_KeepsItsDetailThroughAHitch_AndNeverComesBackFiner()
        {
            Call("Show", true);
            Play(60f, 6f);
            Call("Watch", 2.5f); // a freeze, not a slow game
            Play(60f, 6f);
            Assert.AreEqual(0, Detail);

            Play(30f, 6f);
            Assert.AreEqual(1, Detail);
            Play(144f, 12f);
            Assert.AreEqual(1, Detail, "Going back and forth would show.");
        }

        [Test]
        public void TheAir_IgnoresTheSecondsTheDayComesUpIn()
        {
            Call("Show", true);
            Play(5f, 1.8f); // the cards and the cats arrive
            Play(60f, 6f);
            Assert.AreEqual(0, Detail);
        }

        [Test]
        public void InTheGame_TheFloorTakesTheLampOnly_AndTheCatsTakeBoth()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Single);
            var _inScene = Object.FindFirstObjectByType<DayLamp>(FindObjectsInactive.Include);
            Assert.IsNotNull(_inScene, "No DayLamp in GameScene.");
            var _so = new SerializedObject(_inScene);
            foreach (string _field in new[] { "_day", "_catSpotlights", "_tableLight", "_lamp", "_circleLight", "_nearLight" })
            {
                Assert.IsNotNull(_so.FindProperty(_field).objectReferenceValue, $"DayLamp.{_field} is not wired.");
            }
            var _light = (Light)_so.FindProperty("_circleLight").objectReferenceValue;
            Assert.AreEqual(DayLamp.CircleLayer, (uint)_light.GetComponent<UniversalAdditionalLightData>().renderingLayers);

            var _surroundings = new SerializedObject(Object.FindFirstObjectByType<SeatedSurroundings>(FindObjectsInactive.Include));
            var _floor = (GameObject)_surroundings.FindProperty("_seatedFloor").objectReferenceValue;
            Assert.AreEqual(DayLamp.CircleLayer, _floor.GetComponent<Renderer>().renderingLayerMask,
                "The cats' own lights would make pools on the floor.");

            var _avatar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Avatars/PlayerAvatar.prefab");
            foreach (SkinnedMeshRenderer _part in _avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Assert.AreEqual(DayLamp.CircleLayer | 1u, _part.renderingLayerMask & (DayLamp.CircleLayer | 1u), $"{_part.name} misses the lamp or the cats' own light.");
            }
        }

        private int Detail => (int)typeof(DayLamp).GetField("_detail", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_dayLamp);

        private void Play(float _fps, float _seconds)
        {
            for (float _t = 0f; _t < _seconds; _t += 1f / _fps) Call("Watch", 1f / _fps);
        }

        private GameObject Child(string _name)
        {
            var _child = new GameObject(_name);
            _child.transform.SetParent(_host.transform, false);
            return _child;
        }

        private void Set(string _name, object _value) =>
            typeof(DayLamp).GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_dayLamp, _value);

        private void Call(string _name, params object[] _arguments) =>
            typeof(DayLamp).GetMethod(_name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_dayLamp, _arguments);
    }
}
