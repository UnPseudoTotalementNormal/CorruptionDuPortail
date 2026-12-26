using System.Collections.Generic;
using System.Linq;
using CorruptionDuPortail.Domain;
using FX.Letter;
using NUnit.Framework;
using TMPro;
using UI.KeyHints;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tests.Editor
{
    /// <summary>The written letter (maquettes message-anonyme v1: F1, E2, G1 + G2): its moves have no jump, the sheet folds without
    /// tearing, and the game scene holds it.</summary>
    [Category("Letter")]
    public class LetterWritingTests
    {
        private const double Picture = 1.0 / 60.0;
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private static void NoJump(LetterWritingFrame a, LetterWritingFrame b, string when)
        {
            Assert.That(System.Math.Abs(a.EnvelopeY - b.EnvelopeY), Is.LessThan(20), "envelope " + when);
            Assert.That(System.Math.Abs(a.Flap - b.Flap), Is.LessThan(0.4), "flap " + when);
            Assert.That(System.Math.Abs(a.Fold - b.Fold), Is.LessThan(0.08), "fold " + when);
            Assert.That(System.Math.Abs(a.Veil - b.Veil), Is.LessThan(0.08), "blur " + when);
            if (a.SheetSeen && b.SheetSeen) Assert.That(System.Math.Abs(a.SheetY - b.SheetY), Is.LessThan(60), "sheet " + when);
        }

        [Test]
        public void Nothing_Jumps_FromTheTableToTheCandle()
        {
            for (double t = 0; t < LetterWritingTimeline.OpenSeconds; t += Picture)
                NoJump(LetterWritingTimeline.Opening(t), LetterWritingTimeline.Opening(t + Picture), $"opening at {t:0.00}");
            NoJump(LetterWritingTimeline.Writing, LetterWritingTimeline.Sending(0), "when sent");
            NoJump(LetterWritingTimeline.Writing, LetterWritingTimeline.Pulled(0), "when taken by hand");
            for (double t = 0; t < LetterWritingTimeline.CandleSeconds; t += Picture)
                NoJump(LetterWritingTimeline.Sending(t), LetterWritingTimeline.Sending(t + Picture), $"sending at {t:0.00}");
        }

        [Test]
        public void TheSheet_IsHiddenOnlyByAClosedFlap()
        {
            for (double t = 0; t < LetterWritingTimeline.CandleSeconds; t += Picture)
            {
                LetterWritingFrame f = LetterWritingTimeline.Sending(t);
                if (!f.SheetSeen) Assert.That(f.Flap, Is.Zero, $"at {t:0.00}");
                if (f.Candle > 0) Assert.That(f.SheetSeen, Is.False, "it flies closed");
            }
            LetterWritingFrame there = LetterWritingTimeline.Sending(LetterWritingTimeline.CandleSeconds);
            Assert.That((there.Candle, there.Veil), Is.EqualTo((1.0, 0.0)));
        }

        [Test]
        public void PulledAllTheWay_TheSheetIsIn()
        {
            LetterWritingFrame f = LetterWritingTimeline.Pulled(1);
            Assert.That(f.Fold, Is.EqualTo(1).Within(1e-9));
            double envelopeTop = f.EnvelopeY - LetterWritingTimeline.EnvelopeHeight / 2;
            Assert.That(f.SheetY, Is.GreaterThan(envelopeTop));
            Assert.That(f.SheetY + LetterWritingTimeline.SheetHeight / 2, Is.LessThan(f.EnvelopeY + LetterWritingTimeline.EnvelopeHeight / 2));
        }

        [Test]
        public void TheSheet_FoldsInTwo_WithoutTearing()
        {
            var parent = new GameObject("LetterSheetTest");
            _created.Add(parent);
            var material = new Material(Shader.Find("Corruption/Letter Stage"));
            _created.Add(material);
            using var sheet = new LetterSheet(parent.transform, material, 0);
            float step = (float)LetterWritingTimeline.SheetHeight / (LetterSheet.Rows - 1);
            for (float fold = 0f; fold <= 1f; fold += 0.05f)
            {
                sheet.SetFold(fold);
                for (int row = 1; row < LetterSheet.Rows; row++)
                {
                    int k = row * LetterSheet.Columns + LetterSheet.Columns / 2;
                    Assert.That((sheet.Points[k] - sheet.Points[k - LetterSheet.Columns]).magnitude, Is.InRange(0.2f, 2f * step), $"fold {fold:0.00}, row {row}");
                }
            }
            sheet.SetFold(1f);
            Vector3 top = sheet.Points[LetterSheet.Columns / 2], bottom = sheet.Points[sheet.Points.Length - 1 - LetterSheet.Columns / 2];
            Assert.That(Mathf.Abs(top.y - bottom.y), Is.LessThan(12f), "its lower edge comes up to the upper one");
            Assert.That(sheet.Points.Max(p => -p.z) - sheet.Points.Min(p => -p.z), Is.LessThan(14f), "thin enough for the envelope's pocket");
        }

        [Test]
        public void TheHand_WritesEveryFrenchLetter()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Fonts/LaBelleAurore/LaBelleAurore SDF.asset");
            Assert.That(font, Is.Not.Null);
            const string letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZàâäçéèêëîïôöùûüÿœæÀÂÇÉÈÊËÎÏÔÙÛŒ0123456789 .,;:!?'’\"()-…«»";
            var source = (Font)new SerializedObject(font).FindProperty("m_SourceFontFile").objectReferenceValue;
            Assert.That(letters.Where(c => !source.HasCharacter(c)).ToArray(), Is.Empty);
            Assert.That(font.fallbackFontAssetTable, Is.Not.Empty, "another alphabet is lent by another font");
        }

        [Test]
        public void GameScene_HoldsTheLetter()
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Additive);
            try
            {
                List<GameObject> roots = scene.GetRootGameObjects().ToList();
                LetterWriting letter = roots.SelectMany(r => r.GetComponentsInChildren<LetterWriting>(true)).Single();
                SerializedProperty field = new SerializedObject(letter).GetIterator();
                while (field.NextVisible(true))
                {
                    if (field.propertyType == SerializedPropertyType.ObjectReference) Assert.That(field.objectReferenceValue, Is.Not.Null, field.name);
                }
                var panel = roots.SelectMany(r => r.GetComponentsInChildren<SendMessagePanel>(true)).Single();
                Assert.That(new SerializedObject(panel).FindProperty("letter").objectReferenceValue, Is.EqualTo(letter));
                var hints = roots.SelectMany(r => r.GetComponentsInChildren<KeyHintsHud>(true)).Single();
                Assert.That(new SerializedObject(hints).FindProperty("_letter").objectReferenceValue, Is.EqualTo(letter), "the back's hint");
                TMP_InputField typed = letter.Field;
                Assert.That(typed.lineType, Is.EqualTo(TMP_InputField.LineType.MultiLineNewline), "one line only was the bug of 2026-12-26");
                Assert.That(typed.restoreOriginalTextOnEscape, Is.False, "Escape keeps the draft");
                Assert.That(typed.richText, Is.False);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
