using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameLogic.GameStates;
using NUnit.Framework;
using Smartphone;
using UI.InfoTable;
using UI.RoleBook;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tests.Editor
{
    /// <summary>
    /// Task « Voir les rôles depuis la tablette en cliquant dessus » (Wouh): a role's name at the top of the tablet's table
    /// opens the role book on its page, like its character in the bar and its card in the lobby (maquettes livre-fiche v1).
    /// The book goes away with the table it was opened from.
    /// </summary>
    [Category("InfoTable")]
    public class InfoTableRolePageTests
    {
        private const string PoolPath = "Assets/ScriptableObjects/GameStates/RoleAttributionState.asset";

        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        // ---- the click ----

        [Test]
        public void ClickOnARoleName_OpensTheBookOnItsPage_ThatLeavesWithTheTablet()
        {
            Rig rig = NewRig();

            Assert.IsTrue(Head(rig, First).ClassListContains(UI.CatPaw.CatPawCursor.ClickableClass), "the paw shows its claws over it");
            Click(Head(rig, First));
            Assert.IsTrue(rig.Book.IsOpen);
            Assert.That(rig.Book.CurrentPage, Is.EqualTo(First));

            rig.Tablet.onPanelClosed.Invoke();
            Assert.IsFalse(rig.Book.IsOpen, "the tablet put away takes the book with it");
        }

        [Test]
        public void ABookNotOpenedFromTheTable_StaysWhenTheTabletLeaves()
        {
            Rig rig = NewRig();
            Click(Head(rig, First));
            rig.Book.Close();
            Assert.IsTrue(rig.Book.OpenAtRole(Second)); // a character clicked in the bar

            rig.Tablet.onPanelClosed.Invoke();
            Assert.IsTrue(rig.Book.IsOpen);
        }

        // ---- the book ----

        [Test]
        public void OpenAtRole_HasThePageOfEveryRoleAGameCanDeal()
        {
            Rig rig = NewRig();
            foreach (string role in PoolNames())
            {
                rig.Book.Close();
                Assert.IsTrue(rig.Book.OpenAtRole(role), role);
                Assert.IsTrue(rig.Book.IsOpen, role);
                Assert.That(rig.Book.CurrentPage, Is.EqualTo(role));
            }
            // Already open: it goes to the page.
            Assert.IsTrue(rig.Book.OpenAtRole(First));
            Assert.That(rig.Book.CurrentPage, Is.EqualTo(First));
        }

        [Test]
        public void OpenAtRole_UnknownRole_OpensNothing()
        {
            Rig rig = NewRig();
            Assert.IsFalse(rig.Book.OpenAtRole("Personne"));
            Assert.IsFalse(rig.Book.IsOpen);
        }

        // Closed, then asked for its last page again, before its first frames ever came: nothing of the quick opening stays.
        [Test]
        public void OpenAtRole_ClosedBeforeItMoves_LeavesNothingBehind()
        {
            Rig rig = NewRig();
            rig.Book.OpenAtRole(Second);
            Assert.IsTrue(rig.Book.IsMoving);
            rig.Book.Close();
            Assert.IsFalse(rig.Book.IsMoving);
            Assert.That(BookRoot(rig).Q<Label>("page-left-number").text, Is.EqualTo((2 * rig.Book.CurrentSpread + 1).ToString()),
                "the left page is the role's, not the one the sheet was falling from");
        }

        [Test]
        public void TheBook_WritesNoReminderOfTheKeys()
        {
            Rig rig = NewRig();
            rig.Book.OpenAtRole(First);
            foreach (Label label in BookRoot(rig).Query<Label>().ToList())
            {
                Assert.That(label.text, Does.Not.Contain("Échap").And.Not.Contain("Flèches").And.Not.Contain("Q / D"));
            }
        }

        // ---- the scene ----

        [Test]
        public void GameScene_TheTable_TheLobbyAndTheCharactersBar_OpenTheSameBook()
        {
            string scene = System.IO.File.ReadAllText("Assets/Scenes/GameScene.unity").Replace("\r\n", "\n");
            string book = Block(scene, "Game::UI.RoleBook.RoleBookController");
            string bookId = book.Substring(0, book.IndexOf('\n')).Trim();
            string table = Block(scene, "Game::UI.InfoTable.InfoTableUitkController");
            string entry = Block(scene, "Game::UI.RoleBook.PauseRoleBookEntry");
            Assert.That(Reference(table, "_book"), Is.EqualTo(bookId));
            Assert.That(Reference(table, "_tablet"), Is.Not.EqualTo("0"));
            Assert.That(Reference(Block(scene, "Game::UI.LobbyRoles.LobbyRolesUitkController"), "_book"), Is.EqualTo(bookId));
            Assert.That(Reference(entry, "_book"), Is.EqualTo(bookId));
            Assert.That(Reference(entry, "_charactersBar"), Is.Not.EqualTo("0"));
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
            public UIDocument BookDocument;
            public RoleBookController Book;
            public SmartphoneController Tablet;
        }

        private sealed class Source : MonoBehaviour, IInfoTableDataSource
        {
            public event Action OnRebuildRequested { add { } remove { } }
            public event Action OnRevealChanged { add { } remove { } }
            public event Action OnNamesChanged { add { } remove { } }
            public IReadOnlyList<InfoTablePlayer> GetPlayers() => new[] { new InfoTablePlayer(0, "A"), new InfoTablePlayer(1, "B") };
            public IReadOnlyList<InfoTableRole> GetRoles() => new[] { new InfoTableRole(First, 1), new InfoTableRole(Second, 2) };
            public string GetRevealedRoleName(ulong clientId) => null;
            public string GetPseudo(ulong clientId) => "A";
            public IReadOnlyList<InfoTableWrongGuess> GetWrongGuesses() => Array.Empty<InfoTableWrongGuess>();
        }

        private Rig NewRig()
        {
            var rig = new Rig { Tablet = NewObject("Tablet").AddComponent<SmartphoneController>() };

            rig.BookDocument = NewDocument("Book", "Assets/UI/Screens/RoleBook/RoleBook.uxml");
            rig.Book = rig.BookDocument.gameObject.AddComponent<RoleBookController>();
            Set(rig.Book, "rolePool", Pool());
            Call(rig.Book, "OnEnable");

            rig.TableDocument = NewDocument("Table", "Assets/UI/Screens/InfoTable/InfoTable.uxml");
            var source = rig.TableDocument.gameObject.AddComponent<Source>();
            var table = rig.TableDocument.gameObject.AddComponent<InfoTableUitkController>();
            Set(table, "_dataSourceBehaviour", source);
            Set(table, "_book", rig.Book);
            Set(table, "_tablet", rig.Tablet);
            Call(table, "OnEnable");
            Call(table, "Start");
            return rig;
        }

        private static RoleAttributionState Pool()
        {
            var pool = AssetDatabase.LoadAssetAtPath<RoleAttributionState>(PoolPath);
            Assert.That(pool, Is.Not.Null, PoolPath);
            return pool;
        }

        private static List<string> PoolNames() => Pool().roleAttributionDictionary.Keys.Select(r => r.role.roleName.ToString()).ToList();

        // Two roles of the real pool, as the table names them.
        private static string First => PoolNames()[0];
        private static string Second => PoolNames()[1];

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

        private static VisualElement BookRoot(Rig rig) => rig.BookDocument.rootVisualElement.Q<VisualElement>("role-book");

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
