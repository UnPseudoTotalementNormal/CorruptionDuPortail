using Avatars;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>The emote voices' own volume (Options › Audio › Emotes, Wouh 2026-11-21): kept, clamped, 0 mutes.</summary>
    public class EmoteVolumeTests
    {
        private const string Key = "EmoteVolume";
        private bool _had;
        private float _saved;

        [SetUp]
        public void SetUp()
        {
            _had = PlayerPrefs.HasKey(Key);
            _saved = PlayerPrefs.GetFloat(Key, 1f);
            PlayerPrefs.DeleteKey(Key);
        }

        [TearDown]
        public void TearDown()
        {
            if (_had) PlayerPrefs.SetFloat(Key, _saved);
            else PlayerPrefs.DeleteKey(Key);
        }

        [Test]
        public void Default_IsFullVolume_NotMuted()
        {
            Assert.AreEqual(1f, EmoteVolume.Value);
            Assert.IsFalse(EmoteVolume.Muted);
        }

        [Test]
        public void Set_KeepsTheValue_ClampsIt_AndZeroMutes()
        {
            float heard = -1f;
            void Listen(float v) => heard = v;
            EmoteVolume.OnChanged += Listen;
            try
            {
                EmoteVolume.Set(0.4f);
                Assert.AreEqual(0.4f, EmoteVolume.Value, 1e-5f);
                Assert.AreEqual(0.4f, heard, 1e-5f);

                EmoteVolume.Set(3f);
                Assert.AreEqual(1f, EmoteVolume.Value);

                EmoteVolume.Set(0f);
                Assert.IsTrue(EmoteVolume.Muted);
            }
            finally
            {
                EmoteVolume.OnChanged -= Listen;
            }
        }
    }
}
