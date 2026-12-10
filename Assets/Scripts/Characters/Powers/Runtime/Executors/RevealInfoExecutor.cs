using System;
using System.Collections.Generic;
using GameLogic;
using CorruptionDuPortail.Domain;

namespace Characters.Powers.Runtime.Executors
{
    /// <summary>
    /// Executes a <see cref="RevealInfo"/>: broadcast → GameInfoRevealer.SendRevealLevelRpc, else the
    /// server-local SetRevealLevel. The revealer is resolved per-NetworkManager via CompositionRoot.
    /// </summary>
    public sealed class RevealInfoExecutor : IEffectExecutor
    {
        public Type DescriptorType => typeof(RevealInfo);

        public void Execute(EffectDescriptor effect, EffectRuntime runtime)
        {
            var e = (RevealInfo)effect;
            var revealer = CompositionRoot.For(runtime.NetworkManager).GameInfoRevealer;
            // NET-09: a viewer-local reveal produced by a decision that runs on the SERVER is sent to that viewer —
            // applying it "locally" would write it into the HOST's knowledge instead of the caster's.
            if (e.Broadcast || runtime.RoutesToViewer)
            {
                revealer.SendRevealLevelRpc((ulong)e.TargetSlot, FieldName(e.Field), ToLevel(e.Level), (ulong)e.ViewerSlot, true);
            }
            else
            {
                revealer.SetRevealLevel((ulong)e.TargetSlot, FieldName(e.Field), ToLevel(e.Level), (ulong)e.ViewerSlot);
            }
            ShareWithTheOtherAnomalies(e, runtime, revealer);
        }

        // Vrac 09/12 R1: a card an Anomaly's power turns over turns over for every other Anomaly too (they know each
        // other from the first night). Only the card's role, only personal reveals (a public one already reaches all).
        private static void ShareWithTheOtherAnomalies(RevealInfo e, EffectRuntime runtime, GameInfoRevealer revealer)
        {
            if (e.Level != RevealVisibility.Personal
                || (e.Field != RevealField.RoleRevealed && e.Field != RevealField.ForceCorruptOnRoleRevealed)
                || runtime.NetworkManager == null || !runtime.NetworkManager.IsServer)
            {
                return;
            }
            var characters = CompositionRoot.For(runtime.NetworkManager).CharacterManager;
            Character viewer = characters != null ? characters.GetCharacter((ulong)e.ViewerSlot, false) : null;
            if (viewer == null || viewer.isFake || viewer.role == null || viewer.role.factionType != FactionType.anomaly)
            {
                return;
            }
            var shared = new List<ulong>();
            foreach (Character other in characters.GetCharacters(false))
            {
                ulong seat = other.ownerClientId.Value;
                if (other == viewer || other.isFake || other.role == null || other.role.factionType != FactionType.anomaly
                    || seat == (ulong)e.TargetSlot)
                {
                    continue;
                }
                revealer.SendRevealLevelRpc((ulong)e.TargetSlot, FieldName(e.Field), ToLevel(e.Level), seat, true);
                // A1: the card carries the Anomalies' logo for them, its bubble says who turned it over.
                revealer.MarkRevealedByAnomalyServer(seat, (ulong)e.TargetSlot, viewer.GetOwnerPseudo(), viewer.role.roleName.ToString());
                shared.Add(seat);
            }
            Diagnostics.Logs.GameLog.Info("knowledge", "knowledge.reveal.anomalies", "target", e.TargetSlot, "field", e.Field,
                "from", e.ViewerSlot, "to", shared);
        }

        private static string FieldName(RevealField field) => field switch
        {
            RevealField.CorruptRevealed => nameof(CharacterInfoReveal.isCorruptRevealed),
            RevealField.RoleRevealed => nameof(CharacterInfoReveal.isRoleRevealed),
            RevealField.ForceCorruptOnRoleRevealed => nameof(CharacterInfoReveal.forceCorruptOnRoleRevealed),
            RevealField.Hacked => nameof(CharacterInfoReveal.isHacked),
            _ => throw new NotSupportedException($"Unknown RevealField {field}")
        };

        private static RevealLevel ToLevel(RevealVisibility visibility) => visibility switch
        {
            RevealVisibility.False => RevealLevel.False,
            RevealVisibility.Personal => RevealLevel.Personal,
            RevealVisibility.Public => RevealLevel.Public,
            _ => throw new NotSupportedException($"Unknown RevealVisibility {visibility}")
        };
    }
}
