using System.Collections.Generic;
using System.Linq;
using Characters;
using CorruptionDuPortail.Domain;
using GameLogic.GameStates;
using NUnit.Framework;
using UI.LobbyRoles;
using UI.RoleCard;
using UnityEditor;
using UnityEngine.UIElements;

namespace Tests.Editor
{
    /// <summary>
    /// The role sheet shown on the right during the night (maquettes role-nuit v1: R1 + V1): on the real authored roles,
    /// it says the role's name, its camp, how it wins, its passives and the text of its powers, like the grimoire.
    /// </summary>
    [Category("RoleBook")]
    public class NightRoleSheetTests
    {
        private const string PoolPath = "Assets/ScriptableObjects/GameStates/RoleAttributionState.asset";

        [Test]
        public void Dryade_ShowsName_Camp_Victory_Passive_AndBlessingText()
        {
            List<string> texts = SheetTexts(RoleID.Dryade);

            Assert.That(texts, Has.Member("La Dryade"));
            Assert.That(texts, Has.Some.Contains("Les Innocents gagnent quand toutes les Anomalies sont enchaînées."));
            Assert.That(texts, Has.Some.Contains("Elle connaît l'état de corruption"));
            Assert.That(texts, Has.Member("Bénédiction"));
            Assert.That(texts, Has.Some.Contains("deviner le rôle d'un autre innocent"));
        }

        [Test]
        public void Robot_ShowsBothOfItsVictoryConditions()
        {
            List<string> texts = SheetTexts(RoleID.Robot);
            string victory = texts.Single(t => t.Contains("Il gagne si l'innocent"));

            Assert.That(victory, Does.Contain("Il gagne s'il se fait enchaîner."));
            Assert.That(texts, Has.Member("Piratage"));
        }

        [Test]
        public void IsNight_OnlyForTheAwakeningAndItsRecap()
        {
            var awakening = UnityEngine.ScriptableObject.CreateInstance<AwakeningState>();
            var recap = UnityEngine.ScriptableObject.CreateInstance<AwakeningRecapState>();
            var vote = UnityEngine.ScriptableObject.CreateInstance<VoteState>();
            try
            {
                Assert.IsTrue(NightRoleSheetController.IsNight(awakening));
                Assert.IsTrue(NightRoleSheetController.IsNight(recap));
                Assert.IsFalse(NightRoleSheetController.IsNight(vote));
                Assert.IsFalse(NightRoleSheetController.IsNight(null));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(awakening);
                UnityEngine.Object.DestroyImmediate(recap);
                UnityEngine.Object.DestroyImmediate(vote);
            }
        }

        private static List<string> SheetTexts(RoleID id)
        {
            var pool = AssetDatabase.LoadAssetAtPath<RoleAttributionState>(PoolPath);
            Assert.IsNotNull(pool, PoolPath);
            Role role = pool.roleAttributionDictionary.Keys.Select(LobbyRoleDetail.From).Single(r => r.roleID == id);
            var assets = new RoleSheetAssets(
                AssetDatabase.LoadAssetAtPath<FactionDatabase>("Assets/ScriptableObjects/FactionDatabase.asset"), null,
                AssetDatabase.FindAssets("t:RoleCardTexts").Select(AssetDatabase.GUIDToAssetPath)
                    .Select(AssetDatabase.LoadAssetAtPath<RoleCardTexts>).FirstOrDefault());

            var identity = new VisualElement();
            var kit = new VisualElement();
            NightRoleSheetController.Fill(role, assets, identity, kit);
            return identity.Query<Label>().ToList().Concat(kit.Query<Label>().ToList()).Select(l => l.text).ToList();
        }
    }
}
