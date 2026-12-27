using Diagnostics.Logs;
using UnityEngine;
using UnityEngine.Assertions;

namespace Presentation.Chains
{
    /// <summary>
    /// The 3D chains of a chained player's card (maquettes enchainement v5: Q2, Poyo 2026-12-27), in place of the flat drawing
    /// it had: a cross wound round the card, on its back too, that follows every move of the card. They wind on link by link
    /// while the chained cat holds the card (<c>ChainRevealDirector</c>); a card that shows up already chained has them
    /// at once. The mesh is an asset, the winding is the shader's (<c>Corruption/Card Chain</c>): nothing is built in game.
    /// Local presentation only. Lane A, on the card's prefab.
    /// </summary>
    public sealed class CardChains : MonoBehaviour
    {
        private static readonly int WoundId = Shader.PropertyToID("_Wound");

        private const float WindSeconds = 0.75f;

        // Chained with no moment announced (a player who left for good): long enough for the chaining state, which may come
        // after the value, to say it takes care of it.
        private const float UnannouncedSeconds = 1.5f;

        // A moment that never came (cut short, several cats before it are far quicker than this).
        private const float HeldLimitSeconds = 60f;

        [SerializeField] private MeshRenderer _renderer;

        private enum State
        {
            None,
            Chained, // just chained, nobody has announced a moment yet
            Held,    // its moment is coming: not drawn until then
            Winding,
            Whole,
        }

        private State _state = State.None;
        private float _since;
        private MaterialPropertyBlock _block;

        /// <summary>Whether the chains are drawn, in part or whole.</summary>
        public bool Shown => _state == State.Winding || _state == State.Whole;

        private void Awake()
        {
            Assert.IsNotNull(_renderer, "CardChains._renderer is not wired — run Tools > Chains > Rebuild the card's chains.");
            if (_state == State.None)
            {
                Set(State.None);
            }
        }

        /// <summary>The player is chained, or not any more. <paramref name="_instant"/>: it was so before the card showed up.</summary>
        public void SetChained(bool _chained, bool _instant)
        {
            if (!_chained)
            {
                Set(State.None);
                return;
            }
            if (_state == State.Held || Shown)
            {
                return;
            }
            Set(_instant ? State.Whole : State.Chained);
        }

        /// <summary>Its moment is about to play: the chains wait for <see cref="Wind"/>, even if the card had them already.</summary>
        public void Hold() => Set(State.Held);

        /// <summary>They wind round the card, from now.</summary>
        public void Wind()
        {
            if (_state == State.Winding)
            {
                return;
            }
            Set(State.Winding);
        }

        /// <summary>The moment is over, even cut short: the card has its chains.</summary>
        public void Finish()
        {
            if (_state == State.Held)
            {
                Set(State.Whole);
            }
        }

        private void Update()
        {
            float _elapsed = Time.time - _since;
            switch (_state)
            {
                case State.Chained when _elapsed >= UnannouncedSeconds:
                    GameLog.Info("chain", "chain.card.unannounced", "card", transform.root.name);
                    Wind();
                    break;
                case State.Held when _elapsed >= HeldLimitSeconds:
                    GameLog.Warn("chain", "chain.card.held-too-long", "seconds", HeldLimitSeconds);
                    Set(State.Whole);
                    break;
                case State.Winding:
                    Draw(Mathf.SmoothStep(0f, 1f, _elapsed / WindSeconds));
                    if (_elapsed >= WindSeconds)
                    {
                        Set(State.Whole);
                    }
                    break;
            }
        }

        private void Set(State _next)
        {
            _state = _next;
            _since = Time.time;
            Draw(_next == State.Whole ? 1f : 0f);
            // Nothing to follow once they are on, or off: no Update for a table of cards.
            enabled = _next == State.Chained || _next == State.Held || _next == State.Winding;
        }

        private void Draw(float _wound)
        {
            if (_renderer == null)
            {
                return;
            }
            _renderer.enabled = Shown;
            if (!Shown)
            {
                return;
            }
            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(WoundId, _wound);
            _renderer.SetPropertyBlock(_block);
        }
    }
}
