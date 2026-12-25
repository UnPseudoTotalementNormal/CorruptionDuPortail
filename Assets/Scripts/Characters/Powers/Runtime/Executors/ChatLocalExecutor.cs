using System;
using Characters;
using ChatSystem;
using CorruptionDuPortail.Domain;
using Cysharp.Threading.Tasks;
using GameLogic;

namespace Characters.Powers.Runtime.Executors
{
    public sealed class ChatLocalExecutor : IEffectExecutor
    {
        public Type DescriptorType => typeof(ChatLocal);

        public void Execute(EffectDescriptor effect, EffectRuntime runtime)
        {
            var e = (ChatLocal)effect;
            var chat = CompositionRoot.For(runtime.NetworkManager).ChatManager;

            // NET-09: a decision running on the SERVER for a specific player delivers its "local" line to that player.
            if (runtime.RoutesToViewer && chat != null && chat.IsSpawned)
            {
                var message = new ChatMessage(ChatManager.SERVER_CLIENT_ID, e.Message, e.WindowId);
                var characters = CompositionRoot.For(runtime.NetworkManager).CharacterManager;
                ulong viewer = runtime.LocalViewer.Value;
                if (runtime.ViewerDelay > 0f)
                {
                    SendLater(chat, characters, message, viewer, runtime.ViewerDelay).Forget();
                    return;
                }
                chat.ReceiveChatMessageRpc(message, characters.GetSafeRpcTarget(viewer));
                return;
            }

            chat.AddMessageLocal(e.Message, ChatManager.SERVER_CLIENT_ID, e.WindowId);
        }

        // The line tells the result: it comes when the power's object has reached the card, not before (maquettes
        // objets-animes v1, the Repentant's ghost). The target is asked again then: the player may have rejoined.
        private static async UniTaskVoid SendLater(ChatManager chat, CharacterManager characters, ChatMessage message, ulong viewer, float seconds)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(seconds), cancellationToken: chat.GetCancellationTokenOnDestroy());
            if (chat.IsSpawned && characters != null)
            {
                chat.ReceiveChatMessageRpc(message, characters.GetSafeRpcTarget(viewer));
            }
        }
    }
}
