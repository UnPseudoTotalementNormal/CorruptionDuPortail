using System;
using System.Collections.Generic;
using System.Reflection;
using Characters;
using NUnit.Framework;
using Smartphone;
using UI.InfoTable;
using UI.RoleCard;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tests.Editor
{
    /// <summary>
    /// Task « Voir les rôles depuis la tablette en cliquant dessus » (Wouh): a role's name at the top of the tablet's table
    /// opens the page its character opens at night, and the page goes away with the table it was opened from.
    /// </summary>
    [Category("InfoTable")]
    public class InfoTableRolePageTests
    {
        private const string Mage = "Va'ahl, le Mage Occulte";
        private const string Dryade = "La Dryade";

        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        // ---- which role, and is it fake ----

        [Test]
        public void FindRole_ReturnsTheColumnsRole_NullWhenNobodyHoldsIt()
        {
            Character mage = NewCharacter(Mage, 1), dryade = NewCharacter(Dryade, 2);
            var all = new List<Character> { mage, null, dryade };

            Assert.That(GameInfoTableDataSource.FindRole(all, Dryade, _ => false, out bool fake), Is.SameAs(dryade.role));
            Assert.IsFalse(fake);
            Assert.That(GameInfoTableDataSource.FindRole(all, "Abyss", _ => true, out fake), Is.Null);
            Assert.IsFalse(fake, "no holder: nothing is known");
        }

        [Test]
        public void FindRole_KnownFake_OnlyWhenEveryHolderIs()
        {
            Character real = NewCharacter(Dryade, 1), fakeOne = NewCharacter(Dryade, 2);

            GameInfoTableDataSource.FindRole(new[] { real, fakeOne }, Dryade, c => c == fakeOne, out bool fake);
            Assert.IsFalse(fake, "somebody does play it");
            GameInfoTableDataSource.FindRole(new[] { fakeOne }, Dryade, c => c == fakeOne, out fake);
            Assert.IsTrue(fake);
        }

        // ---- the click ----

        [Test]
        public void ClickOnARoleName_OpensItsPage_ThatLeavesWithTheTablet()
        {
            Rig rig = NewRig(knownFake: false);

            Assert.IsTrue(Head(rig, Mage).ClassListContains(UI.CatPaw.CatPawCursor.ClickableClass), "the paw shows its claws over it");
            Click(Head(rig, Mage));
            Assert.IsTrue(rig.Page.IsOpen);
            Assert.That(PageRoot(rig).Q<Label>("role-name").text, Is.EqualTo(Mage));
            Assert.IsTrue(PageRoot(rig).Q<Label>("fake-badge").ClassListContains("cdp-is-collapsed"));

            rig.Tablet.onPanelClosed.Invoke();
            Assert.IsFalse(rig.Page.IsOpen, "the tablet put away takes the page with it");
        }

        [Test]
        public void ClickOnARoleKnownFake_SaysSoOnThePage()
        {
            Rig rig = NewRig(knownFake: true);
            Click(Head(rig, Mage));
            Assert.IsFalse(PageRoot(rig).Q<Label>("fake-badge").ClassListContains("cdp-is-collapsed"));
        }

        [Test]
        public void APageNotOpenedFromTheTable_StaysWhenTheTabletLeaves()
        {
            Rig rig = NewRig(knownFake: false);
            Click(Head(rig, Mage));
            rig.Page.Close();
            rig.Page.Open(NewRole(Dryade)); // a character clicked in the bar

            rig.Tablet.onPanelClosed.Invoke();
            Assert.IsTrue(rig.Page.IsOpen);
        }

        [Test]
        public void ClosingThePage_LeavesTheBlurOfAnOpenSelection()
        {
            Rig rig = NewRig(knownFake: false);
            var veil = NewObject("Veil").AddComponent<CanvasGroup>();
            var picker = NewObject("Picker").AddComponent<UI.BoardUI.CardPickerManager>();
            Set(rig.Page, "frostCanvasGroup", veil);
            Set(rig.Page, "cardPicker", picker);

            Set(picker, "isPickerActive", true);
            Click(Head(rig, Mage));
            Settle(veil);
            rig.Page.Close();
            Settle(veil);
            Assert.That(veil.alpha, Is.EqualTo(1f), "the selection still needs its blur");

            Set(picker, "isPickerActive", false);
            Click(Head(rig, Mage));
            rig.Page.Close();
            Settle(veil);
            Assert.That(veil.alpha, Is.EqualTo(0f));
        }

        // Starting a fade first brings the one under way to its end: the veil is then where that one was going.
        private static void Settle(CanvasGroup veil) => Extensions.CanvasGroupExtensions.DoShowGroup(veil, 1f);

        // ---- the scene ----

        [Test]
        public void GameScene_TheTableOpensTheSamePageAsTheCharactersBar()
        {
            string scene = System.IO.File.ReadAllText("Assets/Scenes/GameScene.unity").Replace("\r\n", "\n");
            string page = Block(scene, "Game::UI.RoleCard.RoleCardController");
            string table = Block(scene, "Game::UI.InfoTable.InfoTableUitkController");
            Assert.That(Reference(table, "_roleCardOverlay"), Is.EqualTo(page.Substring(0, page.IndexOf('\n')).Trim()));
            Assert.That(Reference(table, "_tablet"), Is.Not.EqualTo("0"));
            Assert.That(Reference(page, "charactersBar"), Is.Not.EqualTo("0"));
            Assert.That(Reference(page, "cardPicker"), Is.Not.EqualTo("0"));
        }

        // The serialized block of the component, starting with its fileID.
        private static string Block(string scene, string identifier)
        {
            foreach (string block in scene.Split(new[] { "--- !u!114 &" }, StringSplitOptions.None))
            {
                if (block.Contains("m_EditorClassIdentifier: " + identifier + "\n")) return block;
            }
            Assert.Fail(identifier + " not in GameScene");
            return null;
        }

        private static string Reference(string block, string field)
        {
            var match = System.Text.RegularExpressions.Regex.Match(block, "\n  " + field + @": \{fileID: (\d+)\}");
            Assert.IsTrue(match.Success, field + " missing");
            return match.Groups[1].Value;
        }

        // ---- rig: the real two screens on their own panels ----

        private sealed class Rig
        {
            public UIDocument TableDocument;
            public UIDocument PageDocument;
            public RoleCardController Page;
            public SmartphoneController Tablet;
        }

        private sealed class Source : MonoBehaviour, IInfoTableDataSource
        {
            public bool KnownFake;
            public event Action OnRebuildRequested { add { } remove { } }
            public event Action OnRevealChanged { add { } remove { } }
            public event Action OnNamesChanged { add { } remove { } }
            public IReadOnlyList<InfoTablePlayer> GetPlayers() => new[] { new InfoTablePlayer(0, "A"), new InfoTablePlayer(1, "B") };
            public IReadOnlyList<InfoTableRole> GetRoles() => new[] { new InfoTableRole(Mage, 1), new InfoTableRole(Dryade, 2) };
            public string GetRevealedRoleName(ulong clientId) => null;
            public string GetPseudo(ulong clientId) => "A";
            public IReadOnlyList<InfoTableWrongGuess> GetWrongGuesses() => Array.Empty<InfoTableWrongGuess>();
            public Role GetRole(string roleName, out bool knownFake)
            {
                knownFake = KnownFake;
                return NewRole(roleName);
            }
        }

        private Rig NewRig(bool knownFake)
        {
            var rig = new Rig { Tablet = NewObject("Tablet").AddComponent<SmartphoneController>() };

            rig.PageDocument = NewDocument("Page", "Assets/UI/Screens/RoleCard/RoleCard.uxml");
            rig.Page = rig.PageDocument.gameObject.AddComponent<RoleCardController>();
            Call(rig.Page, "OnEnable");

            rig.TableDocument = NewDocument("Table", "Assets/UI/Screens/InfoTable/InfoTable.uxml");
            var source = rig.TableDocument.gameObject.AddComponent<Source>();
            source.KnownFake = knownFake;
            var table = rig.TableDocument.gameObject.AddComponent<InfoTableUitkController>();
            Set(table, "_dataSourceBehaviour", source);
            Set(table, "_roleCardOverlay", rig.Page);
            Set(table, "_tablet", rig.Tablet);
            Call(table, "OnEnable");
            Call(table, "Start");
            return rig;
        }

        private UIDocument NewDocument(string name, string uxml)
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            _created.Add(settings);
            var document = NewObject(name).AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxml);
            Assert.That(document.rootVisualElement, Is.Not.Null, uxml);
            return document;
        }

        private static Label Head(Rig rig, string role)
        {
            Label head = rig.TableDocument.rootVisualElement.Query<Label>(className: "info-table__role-head").ToList()
                .Find(l => l.text.StartsWith(role));
            Assert.That(head, Is.Not.Null, role);
            return head;
        }

        private static VisualElement PageRoot(Rig rig) => rig.PageDocument.rootVisualElement.Q<VisualElement>("role-card");

        private static void Click(VisualElement target)
        {
            using ClickEvent click = ClickEvent.GetPooled();
            click.target = target;
            target.SendEvent(click);
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _created.Add(go);
            return go;
        }

        private Character NewCharacter(string role, ulong owner)
        {
            var character = NewObject(role).AddComponent<Character>();
            character.role = NewRole(role);
            character.ownerClientId = new NetworkVariable<ulong>(owner);
            return character;
        }

        private static Role NewRole(string name) => new Role { roleName = name, factionType = FactionType.chosen };

        private static void Call(object target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        private static void Set(object target, string field, object value)
        {
            FieldInfo info = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(info, Is.Not.Null, field);
            info.SetValue(target, value);
        }
    }
}
