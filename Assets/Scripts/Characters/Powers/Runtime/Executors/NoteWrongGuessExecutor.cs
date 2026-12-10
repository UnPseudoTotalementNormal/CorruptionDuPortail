using System;
using GameLogic;
using CorruptionDuPortail.Domain;

namespace Characters.Powers.Runtime.Executors
{
    /// <summary>
    /// Executes a <see cref="NoteWrongGuess"/> (vrac 09/12 T1): the server sends the guesser the (target, role) pair
    /// its power got wrong, for its deduction grid to note « Pas lui ».
    /// </summary>
    public sealed class NoteWrongGuessExecutor : IEffectExecutor
    {
        public Type DescriptorType => typeof(NoteWrongGuess);

        public void Execute(EffectDescriptor effect, EffectRuntime runtime)
        {
            var e = (NoteWrongGuess)effect;
            if (runtime.NetworkManager == null || !runtime.NetworkManager.IsServer)
            {
                return;
            }
            CompositionRoot.For(runtime.NetworkManager).GameInfoRevealer?.NoteWrongGuessServer((ulong)e.OwnerSlot, (ulong)e.TargetSlot, e.RoleName, (int)e.Power);
        }
    }
}
