#region

using System;
using System.Linq;
using Board.UI.PowerBar.Acts;
using Characters.Powers;
using DG.Tweening;
using Extensions;
using FMODUnity;
using FX;
using GameLogic;
using TooltipSystem;
using UnityEngine;
using UnityEngine.EventSystems;

#endregion

namespace Board.UI.PowerBar
{
    /// <summary>
    /// Implémentation 3D de PowersBarObject utilisant des objets 3D dans le monde
    /// </summary>
    public class PowerBarObject3D : PowersBarObject, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        global::UI.CatPaw.ICursorHint
    {
        // Every live power object, so the cat paw can show its cross over one that cannot be used (it has no collider
        // then, the mouse ray goes through it).
        private static readonly System.Collections.Generic.List<PowerBarObject3D> s_live = new();

        [SerializeField] private Transform modelParentTransform;
        private Collider powerCollider;
        private HoverTooltipComponent hoverTooltipComponent;
        
        [SerializeField] private GameObject defaultPower3DModel;

        [Header("Feedback")]
        [SerializeField] private EventReference hoverSound;
        [SerializeField] private EventReference clickSound;
        [SerializeField] private float hoverScale = 1.12f;
        [SerializeField] private float hoverTweenDuration = 0.15f;
        [SerializeField] private float clickPunchIntensity = 0.18f;
        [SerializeField] private float clickPunchDuration = 0.25f;

        // APPENDED (board T2) — a one-shot copied power is coated in slime (see SingleUseSlimeMark).
        [Header("Single-use copy")]
        [SerializeField] private Material singleUseCoatMaterial;
        [SerializeField] private GameObject singleUseDripPrefab;
        // APPENDED (board T26) — red for a copy usable at once (no Marque budget); the green pair above is for the copies
        // under Ugës's one-per-night budget.
        [SerializeField] private Material singleUseFreeCoatMaterial;
        [SerializeField] private GameObject singleUseFreeDripPrefab;

        private Power stolenCopyWatched;
        // The coat currently on the model (null = no mark yet), so a budget change swaps it instead of stacking.
        private Material appliedCoat;

        private Transform powerViusalTransform;
        private Transform powerColliderTransform;

        // The object that moves (corruptors, cube, skull), null for the others.
        private PowerObjectActor actor;

        private bool hovering;

        protected override void InitializeComponents()
        {
            powerCollider = GetComponent<Collider>();
            hoverTooltipComponent = GetComponentInChildren<HoverTooltipComponent>();
        }

        protected override void SetupInteraction()
        {
            SetTooltip();
        }
        
        protected override void Init()
        {
            base.Init();
            
            if (power != null)
            {
                power.onStartUse -= StartUsePower;
                power.onStopUse -= StopUsePower;
                
                power.onStartUse += StartUsePower;
                power.onStopUse += StopUsePower;

                // A copy is flagged one-shot by its grant hook AFTER it spawned: the bar may already show it, so the
                // slime follows the flag instead of being decided once here.
                UnwatchStolenCopy();
                stolenCopyWatched = power;
                power.isStolenCopy.OnValueChanged += OnStolenCopyChanged;
                power.marqueSourceId.OnValueChanged += OnMarqueSourceChanged;
            }

            if (powerViusalTransform != null)
            {
                Destroy(powerViusalTransform.gameObject);
            }
            appliedCoat = null;
            if (powerColliderTransform != null)
            {
                Destroy(powerColliderTransform.gameObject);
            }

            GameObject _spawnPrefab = defaultPower3DModel;
            if (power.power3DObjectPrefab)
            {
                _spawnPrefab = power.power3DObjectPrefab;
            }
            GameObject _power3DModel = Instantiate(_spawnPrefab, modelParentTransform);
            GameObject _power3DModelCollider = Instantiate(_spawnPrefab, modelParentTransform);
            powerViusalTransform = _power3DModel.transform;
            powerColliderTransform = _power3DModelCollider.transform;
            // Snap the spawned copies to the parent origin but keep the model prefab's
            // authored localRotation — FBX imports bake an axis-correction rotation on the
            // root, and forcing identity here lays the model on its side.
            ResetLocalPositionAndScale(powerViusalTransform);
            ResetLocalPositionAndScale(powerColliderTransform);
            
            foreach (var _renderer in powerColliderTransform.GetComponentsInChildren<Renderer>(true).ToList())
            {
                Destroy(_renderer);
            }
            // The copy that only takes the clicks: nothing in it moves.
            foreach (var _behaviour in powerColliderTransform.GetComponentsInChildren<MonoBehaviour>(true).ToList())
            {
                Destroy(_behaviour);
            }
            foreach (var _animation in powerColliderTransform.GetComponentsInChildren<Animation>(true).ToList())
            {
                Destroy(_animation);
            }
            foreach (var _collider in powerViusalTransform.GetComponentsInChildren<Collider>().ToList())
            {
                Destroy(_collider);
            }

            KeepTooltipStill();

            actor = powerViusalTransform.GetComponent<PowerObjectActor>();
            if (actor)
            {
                actor.Bind(power);
                power.actPlayer = actor;
            }

            if (power.isStolenCopy.Value)
            {
                ApplySingleUseMark();
            }
        }

        // The bubble sits beside the copy that takes the clicks, which never moves, at the size the model takes under the
        // pointer. Beside the model itself it went up and down with the corruptors (Poyo, 2026-12-26).
        private void KeepTooltipStill()
        {
            if (hoverTooltipComponent == null)
            {
                hoverTooltipComponent = GetComponentInChildren<HoverTooltipComponent>();
            }
            BoxCollider _box = powerColliderTransform.GetComponentInChildren<BoxCollider>();
            if (hoverTooltipComponent == null || _box == null)
            {
                return;
            }
            Transform _space = hoverTooltipComponent.transform;
            Bounds _still = new Bounds(_box.center, _box.size)
                .TransformedBy(_space.worldToLocalMatrix * _box.transform.localToWorldMatrix);
            Vector3 _foot = _space.InverseTransformPoint(powerColliderTransform.position);
            hoverTooltipComponent.StillBox = new Bounds(_foot + (_still.center - _foot) * hoverScale, _still.size * hoverScale);
        }

        /// <summary>The model shown (the one that grows under the pointer, wears the slime and the outline).</summary>
        public Transform Visual => powerViusalTransform;

        protected override float BusySeconds => actor ? actor.ActSecondsLeft : 0f;
        
        private static void ResetLocalPositionAndScale(Transform _transform)
        {
            _transform.localPosition = Vector3.zero;
            _transform.localScale = Vector3.one;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (power != null)
            {
                power.onStartUse -= StartUsePower;
                power.onStopUse -= StopUsePower;
            }
            UnwatchStolenCopy();
        }

        // SetPower can swap the power under an existing bar object: never leave the previous power's flag driving it.
        private void UnwatchStolenCopy()
        {
            if (stolenCopyWatched != null)
            {
                stolenCopyWatched.isStolenCopy.OnValueChanged -= OnStolenCopyChanged;
                stolenCopyWatched.marqueSourceId.OnValueChanged -= OnMarqueSourceChanged;
            }
            stolenCopyWatched = null;
        }

        private void OnStolenCopyChanged(bool _previous, bool _isStolenCopy)
        {
            if (_isStolenCopy)
            {
                wasStolenCopy = true;
                ApplySingleUseMark();
            }
        }

        // The budget link is written in the same server tick as the one-shot flag but may replicate after it.
        private void OnMarqueSourceChanged(ulong _previous, ulong _source)
        {
            if (power != null && power.isStolenCopy.Value)
            {
                ApplySingleUseMark();
            }
        }

        private void ApplySingleUseMark()
        {
            bool _underMarqueBudget = power != null && power.marqueSourceId.Value != 0;
            Material _coat = _underMarqueBudget || !singleUseFreeCoatMaterial ? singleUseCoatMaterial : singleUseFreeCoatMaterial;
            GameObject _drips = _underMarqueBudget || !singleUseFreeDripPrefab ? singleUseDripPrefab : singleUseFreeDripPrefab;
            if (appliedCoat == _coat)
            {
                return;
            }
            if (appliedCoat)
            {
                SingleUseSlimeMark.Remove(powerViusalTransform, appliedCoat);
            }
            SingleUseSlimeMark.Apply(powerViusalTransform, _coat, _drips);
            appliedCoat = _coat;
        }

        protected override void OnAnimateOut()
        {
            SingleUseSlimeMark.ReleaseDrips(powerViusalTransform);
        }

        private void SetTooltip()
        {
            if (hoverTooltipComponent != null)
            {
                hoverTooltipComponent.SetTooltipTitle(power.powerName.ToString());
                // Read when the bubble opens: {var:…} values follow the game.
                Power _power = power;
                hoverTooltipComponent.SetTooltipDescription(() => PowerTooltipText.Describe(_power));
            }
        }

        protected override void UpdatePowerDisplay()
        {
            if (power == null) return;
        }

        private void OnEnable() => s_live.Add(this);

        private void OnDisable() => s_live.Remove(this);

        /// <summary>The cat paw: the power clicks while its collider is on (PowersBar keeps it on only while CanUse).</summary>
        public global::UI.CatPaw.CursorHint CursorHint =>
            powerCollider != null && powerCollider.enabled ? global::UI.CatPaw.CursorHint.Clickable : global::UI.CatPaw.CursorHint.Refused;

        /// <summary>A power object that cannot be used under this ray (its renderers' bounds), for the cat paw's cross.</summary>
        public static bool InertUnder(Ray _ray, out string _name)
        {
            _name = null;
            foreach (PowerBarObject3D _p in s_live)
            {
                if (_p == null || _p.powerCollider == null || _p.powerCollider.enabled || _p.power == null)
                {
                    continue;
                }
                foreach (Renderer _r in _p.GetComponentsInChildren<Renderer>())
                {
                    if (_r.enabled && _r.bounds.IntersectRay(_ray))
                    {
                        _name = _p.name;
                        return true;
                    }
                }
            }
            return false;
        }

        public override void SetInteractable(bool _interactable)
        {
            if (powerCollider != null)
            {
                powerCollider.enabled = _interactable;
            }
        }

        private void Activate()
        {
            clickSound.TryPlayOneShot();
            PunchClick();
            OnButtonClicked();
        }

        // Legacy screen picking. Embodied (locked cursor) is driven by the reticle via OnPointerClick, so
        // OnMouseDown handles ONLY the free-cursor mode — the two are mutually exclusive on the cursor lock
        // state, which stops the same collider firing twice while seated.
        private void OnMouseDown()
        {
            // Locked → the reticle drives this power via OnPointerClick. Over uGUI → don't let the click reach
            // the collider through an open panel (powers have no free-cursor hover, so only the click needs it).
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                return;
            }
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                // Locked-cursor exit above is the normal reticle route (it logs its own click): only this one is a refusal.
                Diagnostics.Logs.GameLog.Info("ui", "ui.powerbar.refused", "name", name, "reason", "over-ui");
                return;
            }
            Activate();
        }

        private void ScaleHover(bool _entered)
        {
            if (powerViusalTransform == null)
            {
                return;
            }
            powerViusalTransform.DOKill();
            float _target = _entered ? hoverScale : 1f;
            powerViusalTransform.DOScale(_target, hoverTweenDuration).SetEase(Ease.OutQuint);
        }

        private void PunchClick()
        {
            if (powerViusalTransform == null)
            {
                return;
            }
            powerViusalTransform.DOPunchScale(Vector3.one * clickPunchIntensity, clickPunchDuration, 1, 0.2f);
        }

        public void OnPointerClick(PointerEventData _eventData)
        {
            Activate();
        }

        public void OnPointerEnter(PointerEventData _eventData)
        {
            hovering = true;
            hoverSound.TryPlayOneShot();
            ScaleHover(true);
            RefreshOutline();
        }

        public void OnPointerExit(PointerEventData _eventData)
        {
            hovering = false;
            ScaleHover(false);
            RefreshOutline();
        }

        private void StartUsePower()
        {
            RefreshOutline();
        }

        private void StopUsePower()
        {
            RefreshOutline();
        }

        // The power can become usable or not at any moment (turn, phase, charges): the outline follows it every frame.
        // SetOutline does nothing when the state did not change.
        private void Update()
        {
            RefreshOutline();
        }

        /// <summary>In use (picking its target) > under the pointer > usable this turn > nothing.</summary>
        private void RefreshOutline()
        {
            if (powerViusalTransform == null)
            {
                return;
            }
            OutlineState _state = OutlineState.None;
            if (power != null && power.isCurrentlyUsed)
            {
                _state = OutlineState.Active;
            }
            else if (hovering)
            {
                _state = OutlineState.Hover;
            }
            else if (power != null && power.CanUse())
            {
                _state = OutlineState.Available;
            }
            powerViusalTransform.gameObject.SetOutline(_state);
        }
    }
}