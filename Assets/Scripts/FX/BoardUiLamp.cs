using GameLogic;
using GameLogic.GameStates;
using UnityEngine;
using UnityEngine.Assertions;

namespace FX
{
    /// <summary>
    /// A small lamp on board UI that stands in the room (the corruption and robot counters, the « Fin de tour » plank):
    /// everything in the room takes its light (Poyo, 2026-12-18), and these sit outside the cork board's pool, so each
    /// gets its own little pool at night, like <see cref="CorkBoardLamp"/> (maquettes icones-factions v5). The pool is
    /// framed on the union of the targets' rectangles where they stand in the scene (their night place), on the canvas'
    /// face. Fades in when the night (<see cref="AwakeningState"/>) begins and out when it ends. Every player sees it.
    /// </summary>
    public class BoardUiLamp : FramedLamp
    {
        [Tooltip("The UI rectangles to light, on one world-space canvas: the pool covers them all.")]
        [SerializeField] private RectTransform[] _targets;
        [Tooltip("Margin added around the targets (world units), so the pool does not stop at their very edge.")]
        [SerializeField] private float _margin = 0.2f;
        // Lane A (scene-wired), narrowed to the read slice like CorkBoardLamp.
        [SerializeField] private GameManager _gameManager;

        private IGameStateQuery Query => _gameManager;

        protected override void Awake()
        {
            Assert.IsTrue(_targets != null && _targets.Length > 0, "BoardUiLamp._targets is empty: wire it in GameScene (the composition root).");
            Assert.IsNotNull(_gameManager, "BoardUiLamp._gameManager is not wired: wire it in GameScene (the composition root).");
            base.Awake();
        }

        private void Start()
        {
            Query.currentGameStateIndex.OnValueChanged += OnGameStateChanged;
        }

        protected override void OnDestroy()
        {
            if (_gameManager != null)
            {
                Query.currentGameStateIndex.OnValueChanged -= OnGameStateChanged;
            }
            base.OnDestroy();
        }

        protected override LampFraming.Framing FrameTarget(float _distance, float _spill)
        {
            // Every target's corners in the canvas plane: the pool is their bounding rectangle.
            Transform _plane = _targets[0].GetComponentInParent<Canvas>().rootCanvas.transform;
            var _corners = new Vector3[4];
            Vector2 _min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 _max = new Vector2(float.MinValue, float.MinValue);
            float _depth = 0f;
            foreach (RectTransform _target in _targets)
            {
                _target.GetWorldCorners(_corners);
                foreach (Vector3 _corner in _corners)
                {
                    Vector3 _local = _plane.InverseTransformPoint(_corner);
                    _min = Vector2.Min(_min, _local);
                    _max = Vector2.Max(_max, _local);
                    _depth = _local.z;
                }
            }
            Vector3 _scale = _plane.lossyScale;
            Vector2 _centre = (_min + _max) * 0.5f;
            Vector3 _faceCentre = _plane.TransformPoint(new Vector3(_centre.x, _centre.y, _depth));
            float _halfLength = (_max.x - _min.x) * 0.5f * Mathf.Abs(_scale.x) + _margin;
            float _halfHeight = (_max.y - _min.y) * 0.5f * Mathf.Abs(_scale.y) + _margin;
            Diagnostics.Logs.GameLog.Info("fx", "fx.board.ui.lamp.framed", "lamp", name, "centre", _faceCentre,
                "halfLength", _halfLength, "halfHeight", _halfHeight);
            // A world-space canvas is seen looking along its forward: its face looks along -forward.
            return LampFraming.Frame(_faceCentre, -_plane.forward, _plane.up, _halfLength, _halfHeight, _distance, _spill);
        }

        protected override LampFraming.Profile DefaultProfile => new LampFraming.Profile
        {
            endFade = 0.4f, edgeFade = 0.4f, endLevel = 1f, bottomLevel = 1f, spill = 0.3f, spillPastTopEdge = true,
        };

        private void OnGameStateChanged(int _previousValue, int _newValue)
        {
            SetLit(Query.GetGameState(_newValue) is AwakeningState);
        }
    }
}
