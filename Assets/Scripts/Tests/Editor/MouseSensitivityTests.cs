using Avatars;
using CorruptionDuPortail.Domain.Localization;
using NUnit.Framework;
using UI.Settings;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>The mouse sensitivity of the options: kept, clamped, the default in the middle of its slider.</summary>
    public class MouseSensitivityTests
    {
        private const string Key = MouseSensitivity.Key;
        private bool _had;
        private float _saved;
        private float _before;

        [SetUp]
        public void SetUp()
        {
            _before = MouseSensitivity.Factor;
            _had = PlayerPrefs.HasKey(Key);
            _saved = PlayerPrefs.GetFloat(Key, MouseSensitivity.Default);
            PlayerPrefs.DeleteKey(Key);
            MouseSensitivity.UseForThisSession(MouseSensitivity.Default);
        }

        [TearDown]
        public void TearDown()
        {
            MouseSensitivity.UseForThisSession(_before);
            if (_had) PlayerPrefs.SetFloat(Key, _saved);
            else PlayerPrefs.DeleteKey(Key);
        }

        [Test]
        public void Slider_HasTheDefaultInTheMiddle_AndTheBoundsAtItsEnds()
        {
            Assert.AreEqual(0.5f, MouseSensitivity.ToSlider(MouseSensitivity.Default), 1e-4f);
            Assert.AreEqual(MouseSensitivity.Min, MouseSensitivity.FromSlider(0f), 1e-4f);
            Assert.AreEqual(MouseSensitivity.Default, MouseSensitivity.FromSlider(0.5f), 1e-4f);
            Assert.AreEqual(MouseSensitivity.Max, MouseSensitivity.FromSlider(1f), 1e-3f);
        }

        [Test]
        public void Slider_GoesBackToTheSamePlace([Values(0f, 0.2f, 0.5f, 0.77f, 1f)] float _position)
        {
            Assert.AreEqual(_position, MouseSensitivity.ToSlider(MouseSensitivity.FromSlider(_position)), 0.008f, "two decimals");
        }

        [Test]
        public void Slider_CatchesOnTheDefault_AndKeepsTheRest()
        {
            Assert.AreEqual(1f, MouseSensitivity.FromSlider(MouseSensitivity.SnapSlider(0.48f)));
            Assert.AreEqual(1f, MouseSensitivity.FromSlider(MouseSensitivity.SnapSlider(0.52f)));
            Assert.AreEqual(0.4f, MouseSensitivity.SnapSlider(0.4f));
            Assert.AreEqual(1f, MouseSensitivity.SnapSlider(1f));
        }

        [Test]
        public void Number_HasTwoDecimals_WithTheSignOfTheLanguage()
        {
            Assert.AreEqual("0,61", MouseSensitivitySettings.Written(MouseSensitivity.FromSlider(0.32f), GameLanguage.French));
            Assert.AreEqual("1,00", MouseSensitivitySettings.Written(MouseSensitivity.Default, GameLanguage.French));
            Assert.AreEqual("4.00", MouseSensitivitySettings.Written(MouseSensitivity.Max, GameLanguage.English));
        }

        [Test]
        public void Set_IsSaved_Clamped_AndTold()
        {
            float _told = -1f;
            void Listen(float _value) => _told = _value;
            MouseSensitivity.OnChanged += Listen;
            try
            {
                MouseSensitivity.Set(2f);
                Assert.AreEqual(2f, MouseSensitivity.Factor);
                Assert.AreEqual(2f, PlayerPrefs.GetFloat(Key));
                Assert.AreEqual(2f, _told);

                MouseSensitivity.Set(50f);
                Assert.AreEqual(MouseSensitivity.Max, MouseSensitivity.Factor);
                MouseSensitivity.Set(0f);
                Assert.AreEqual(MouseSensitivity.Min, MouseSensitivity.Factor, "0 would freeze the view");
                MouseSensitivity.Set(float.NaN);
                Assert.AreEqual(MouseSensitivity.Default, MouseSensitivity.Factor);
            }
            finally
            {
                MouseSensitivity.OnChanged -= Listen;
            }
        }

        [Test]
        public void UseForThisSession_SavesNothing()
        {
            MouseSensitivity.UseForThisSession(3f);
            Assert.AreEqual(3f, MouseSensitivity.Factor);
            Assert.IsFalse(PlayerPrefs.HasKey(Key));
        }
    }
}
