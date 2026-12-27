using System.Reflection;
using Avatars;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>
    /// The night falls (Poyo, 2026-12-27): the cats, the black surroundings and the view all change in one frame. The day's last
    /// picture, taken just before, must cover them (it then fades to black), or the dark itself: else the grey empty room shows.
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
        private RawImage Picture => _day.GetComponentInChildren<RawImage>(true);

        private static Camera Eye(Color _colour)
        {
            foreach (Camera _other in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude)) _other.enabled = false;
            var _eye = new GameObject("Eye") { tag = "MainCamera" }.AddComponent<Camera>();
            _eye.clearFlags = CameraClearFlags.SolidColor;
            _eye.backgroundColor = _colour;
            _eye.cullingMask = 1 << 30; // alone: what other tests leave in the scene stood in front of it
            _eye.transform.position = new Vector3(0f, 5000f, 0f);
            return _eye;
        }

        [Test]
        public void TheSeatedViewEnds_ItsPictureCoversTheChange_AndIsNotBlackYet()
        {
            Camera _eye = Eye(Color.green);
            try
            {
                Set("_tableHidden", true);
                _channel.SetSeatedFirstPersonLive(true);
                Assert.That(Picture.enabled, Is.False);

                // What changes the room listens to the same channel: the picture is taken before it.
                _channel.OnSeatedFirstPersonLiveChanged += _ => _eye.backgroundColor = Color.red;
                _channel.SetSeatedFirstPersonLive(false);
                _channel.Set(CameraMode.Board);

                Assert.That(Picture.enabled, Is.True);
                Assert.That(Black.enabled, Is.False, "it fades from here");
                Color _seen = Middle((RenderTexture)Picture.texture);
                Assert.That(_seen.g, Is.GreaterThan(0.5f), $"the day, seen {_seen}");
                Assert.That(_seen.r, Is.LessThan(0.2f), $"not what came after, seen {_seen}");
            }
            finally
            {
                Call("DropPicture");
                Object.DestroyImmediate(_eye.gameObject);
            }
            Assert.That(Picture.enabled, Is.False);
        }

        private static Color Middle(RenderTexture _picture)
        {
            RenderTexture _plain = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(_picture, _plain);
            RenderTexture _before = RenderTexture.active;
            RenderTexture.active = _plain;
            var _read = new Texture2D(8, 8, TextureFormat.RGB24, false);
            _read.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
            RenderTexture.active = _before;
            RenderTexture.ReleaseTemporary(_plain);
            Color _colour = _read.GetPixel(4, 4);
            Object.DestroyImmediate(_read);
            return _colour;
        }

        [Test]
        public void TheDayEnds_WithNoPicture_TheDarkIsThereInTheSameFrame([Values(CameraMode.Board, CameraMode.FreeRoam)] CameraMode _next)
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
