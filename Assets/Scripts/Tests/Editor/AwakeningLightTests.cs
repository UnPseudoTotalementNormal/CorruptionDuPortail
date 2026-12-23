using System.Reflection;
using CorruptionDuPortail.Domain;
using FX;
using FX.Candle;
using NUnit.Framework;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// The lamp over the table on my turn at night (maquettes jolie-lumiere v2, T1): it catches then holds while the table's
    /// own light gives way to it, it sways and comes back to its place, it dies at the end of the turn and leaves nothing
    /// behind (the day's lamp uses the same air). The table's light has one writer, whoever lowers it.
    /// EditMode does not run MonoBehaviour messages: the frames are played by hand.
    /// </summary>
    [Category("Awakening")]
    public class AwakeningLightTests
    {
        private static readonly int LampId = Shader.PropertyToID("_DayLamp");
        private static readonly int DustId = Shader.PropertyToID("_LampAirColour");

        private GameObject _host;
        private AwakeningLight _turn;
        private Light _lamp;
        private Light _table;
        private LightManager _room;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("AwakeningLight");
            _lamp = _host.AddComponent<Light>();
            _lamp.type = LightType.Spot;
            _lamp.intensity = 640f;
            _host.transform.position = new Vector3(0f, -0.8f, 0f);
            _turn = _host.AddComponent<AwakeningLight>();
            var _tableObject = new GameObject("MainLight");
            _tableObject.transform.SetParent(_host.transform, false);
            _table = _tableObject.AddComponent<Light>();
            _table.intensity = 331f;
            _room = _tableObject.AddComponent<LightManager>();
            Set(_room, "mainLight", _table);
            Set(_turn, "lightComponent", _lamp);
            Set(_turn, "room", _room);
            _turn.ReadBases();
        }

        [TearDown]
        public void TearDown()
        {
            LampAir.Out();
            if (_host != null)
            {
                Object.DestroyImmediate(_host);
            }
        }

        [Test]
        public void BeforeMyTurn_TheLampIsOut()
        {
            Assert.IsFalse(_lamp.enabled);
            Assert.AreEqual(331f, _table.intensity, 0.01f);
        }

        [Test]
        public void MyTurn_TheLampHolds_AndTheTablesOwnLightGivesWay()
        {
            _turn.Switch(true);
            Play(1.5f);
            Assert.IsTrue(_lamp.enabled);
            Assert.AreEqual(640f, _lamp.intensity, 0.01f);
            Assert.AreEqual(331f * 0.4f, _table.intensity, 0.01f);
            Assert.AreEqual(1f, Shader.GetGlobalVector(LampId).w, 1e-3f);
            Assert.Greater(Shader.GetGlobalVector(DustId).w, 0f, "No dust in its light.");
        }

        [Test]
        public void TheTurnEnds_TheLampDies_AndTheTableGetsItsLightBack()
        {
            _turn.Switch(true);
            Play(8f);
            _turn.Switch(false);
            Play(0.3f);
            Assert.Greater(_lamp.intensity, 0f, "It crackles before it goes out.");
            Play(1f);
            Assert.IsFalse(_lamp.enabled);
            Assert.AreEqual(331f, _table.intensity, 0.01f);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector(LampId), "Its air would stay over the table, or in the menu.");
            Assert.AreEqual(0f, Shader.GetGlobalVector(DustId).w);
        }

        [Test]
        public void ATurnEndedAtOnce_NeverFlaresBrighterThanItWas()
        {
            _turn.Switch(true);
            Play(0.3f); // still hesitating
            float _was = _lamp.intensity;
            _turn.Switch(false);
            for (int _i = 0; _i < 60; _i++)
            {
                Play(0.02f);
                Assert.LessOrEqual(_lamp.intensity, _was + 0.01f);
            }
            Assert.IsFalse(_lamp.enabled);
        }

        [Test]
        public void TheLamp_SwaysThenComesBackToItsPlace()
        {
            Vector3 _place = _host.transform.position;
            _turn.Switch(true);
            float _farthest = 0f;
            for (int _i = 0; _i < 100; _i++)
            {
                Play(0.02f);
                _farthest = Mathf.Max(_farthest, Vector3.Distance(_place, _host.transform.position));
            }
            Assert.Greater(_farthest, 0.8f, "The shadows on the table must be seen to sway.");
            Assert.Less(_farthest, 2f);
            Play((float)TurnLampTimeline.StillSeconds);
            Assert.AreEqual(0f, Vector3.Distance(_place, _host.transform.position), 1e-4f);
        }

        [Test]
        public void TheTablesLight_IsLoweredByTheCandleAndTheLamp_AndComesBackWhole()
        {
            _room.CandleShare = 0.5f;
            _room.LampShare = 0.4f;
            Assert.AreEqual(331f * 0.2f, _table.intensity, 0.01f);
            _room.CandleShare = 1f;
            Assert.AreEqual(331f * 0.4f, _table.intensity, 0.01f);
            _room.LampShare = 1f;
            Assert.AreEqual(331f, _table.intensity, 0.01f);
        }

        [Test]
        public void InTheGame_EverythingIsWired_AndTheVotedChoicesAreThere()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Single);
            var _inScene = Object.FindFirstObjectByType<AwakeningLight>(FindObjectsInactive.Include);
            Assert.IsNotNull(_inScene, "No AwakeningLight in GameScene.");
            var _so = new SerializedObject(_inScene);
            foreach (string _field in new[] { "lightComponent", "characterManager", "gameManager", "room" })
            {
                Assert.IsNotNull(_so.FindProperty(_field).objectReferenceValue, $"AwakeningLight.{_field} is not wired.");
            }
            var _light = (Light)_so.FindProperty("lightComponent").objectReferenceValue;
            Assert.AreNotEqual(LightShadows.None, _light.shadows, "Without shadows nothing is seen to sway.");
            Assert.Greater(_light.color.b, 0.5f, "The orange stays light (maquettes jolie-lumiere v1, L1).");

            var _candle = new SerializedObject(Object.FindFirstObjectByType<VoteCandle>(FindObjectsInactive.Include));
            Assert.AreSame(_so.FindProperty("room").objectReferenceValue, _candle.FindProperty("_roomLight").objectReferenceValue,
                "The candle and the lamp lower the same light through its one owner.");

            // G1: where Poyo put the small table himself, 9 to the left of the chair, 4 ahead, low (its top 13.4 above the floor).
            var _stand = new SerializedObject(Object.FindFirstObjectByType<MessageStationStand>(FindObjectsInactive.Include));
            Assert.AreEqual(new Vector2(-9f, 4f), _stand.FindProperty("_dayFromChair").vector2Value);
            var _table = (MessageStationStand)_stand.targetObject;
            float _top = _table.transform.position.y + _stand.FindProperty("_topLocalY").floatValue - _stand.FindProperty("_dayDrop").floatValue;
            Assert.AreEqual(13.4f, _top - ((Transform)_stand.FindProperty("_floor").objectReferenceValue).position.y, 0.02f);

            // « Faut fix le carré de lumière sur la table basse »: a round pool on a round top.
            var _letter = new SerializedObject(Object.FindFirstObjectByType<LetterLamp>(FindObjectsInactive.Include));
            Assert.IsTrue(_letter.FindProperty("_profile.round").boolValue);
        }

        private void Play(float _seconds)
        {
            for (float _t = 0f; _t < _seconds - 1e-4f; _t += 0.01f) _turn.Advance(0.01f);
        }

        private static void Set(object _target, string _name, object _value) =>
            _target.GetType().GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_target, _value);
    }
}
