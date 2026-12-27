using System.Reflection;
using Avatars;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>
    /// The night falls (Poyo, 2026-12-27): the cats, the black surroundings and the view all change in the frame the mode
    /// changes. The dark must be there in that same frame, or the grey empty room shows.
    /// </summary>
    public class DayTableTransitionTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;

        private CameraModeChannel _channel;
        private DayTableTransition _day;

        [SetUp]
        public void SetUp()
        {
            _channel = ScriptableObject.CreateInstance<CameraModeChannel>();
            _channel.Set(CameraMode.Embodied);
            _day = new GameObject("DayTableTransition").AddComponent<DayTableTransition>();
            Set("_cameraMode", _channel);
            Call("BuildOverlay");
            Call("OnEnable");
        }

        [TearDown]
        public void TearDown()
        {
            Call("OnDisable");
            Object.DestroyImmediate(_day.gameObject);
            Object.DestroyImmediate(_channel);
        }

        private void Set(string _field, object _value) => typeof(DayTableTransition).GetField(_field, Any)!.SetValue(_day, _value);
        private void Call(string _method) => typeof(DayTableTransition).GetMethod(_method, Any)!.Invoke(_day, null);
        private Image Black => _day.GetComponentInChildren<Image>(true);

        [Test]
        public void TheDayEnds_TheDarkIsThereInTheSameFrame([Values(CameraMode.Board, CameraMode.FreeRoam)] CameraMode _next)
        {
            Set("_tableHidden", true);
            Assert.That(Black.enabled, Is.False, "lit by day");

            _channel.Set(_next);

            Assert.That(Black.enabled, Is.True);
            Assert.That(Black.color.a, Is.EqualTo(1f));
        }

        [Test]
        public void TheDayStarts_OrEndsBeforeItsTableIsGone_NoDarkYet()
        {
            _channel.Set(CameraMode.Board);
            Assert.That(Black.enabled, Is.False, "the table is still there");
            _channel.Set(CameraMode.Embodied);
            Assert.That(Black.enabled, Is.False);
        }
    }
}
