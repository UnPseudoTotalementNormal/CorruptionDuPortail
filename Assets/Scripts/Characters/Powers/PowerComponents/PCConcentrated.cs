using CorruptionDuPortail.Domain.Localization;
using System;
using Characters.Powers.Interfaces;
using UnityEngine;

namespace Characters.Powers.PowerComponents
{
    [Tooltip("Ends the turn (spends the precedent power); does the concentrated action if the precedent power wasn't used this turn")]
    public class PCConcentrated : PowerComponent
    {
        // T36: both are read by the tooltip's {var:…}, so they come out in the player's language. The second half is
        // the power's own text, authored on its prefab (the sentence keeps this order in every language).
        public string concentratedEffectDescription => Loc.Tr("Termine le tour ; si \"{var:precedentPowerName}\" n'est pas utilisé, ")
                                                       + Loc.Tr((power as IConcentratedPowerEffect)?.concentratedEffectDescription);
        public string precedentPowerName => GetPrecedentPower() ? Loc.Tr(GetPrecedentPower().powerName.ToString()) : "Power not found";
        
        protected override void Init()
        {
            if (!NetworkManager.IsServer)
            {
                return;
            }
            
            power.onPowerUsedServer += OnPowerUsed;
        }

        private void Reset()
        {
            componentName = "Concentration"; // loc (editor default: the text then lives on the prefab)
            description = "{var:concentratedEffectDescription}";
        }

        private void OnPowerUsed()
        {
            var _precedentPower = GetPrecedentPower();
            if (!_precedentPower)
            {
                return;
            }

            // The concentrated effect only when the precedent power is untouched this turn...
            bool _precedentUntouched = EffectReady;
            Diagnostics.Logs.GameLog.Info("power", "power.concentrated", "power", power.powerName.ToString(),
                "owner", power.ownerClientId.Value, "precedent", _precedentPower.powerName.ToString(),
                "effect", _precedentUntouched ? "applied" : "skipped");
            if (_precedentUntouched)
            {
                if (power is IConcentratedPowerEffect _cPower)
                {
                    _cPower.OnConcentratedEffectServer();
                }
                else
                {
                    Debug.LogError("PCConcentrated used on a power that doesn't implement IConcentratedPowerEffect: " + power.powerName);
                }
            }

            // ...but using this power always ends the turn (GD wording of Corruption Ciblée: "puis finit son tour"):
            // the precedent power is spent too, so AwakeningState's no-usable-power check puts the owner to sleep.
            _precedentPower.powerUseLeft.Value = 0;
        }

        /// <summary>Used now, the power would also have its concentrated effect: the precedent power is untouched this turn.
        /// Read on every peer (the arcane cube's light tells it to the player).</summary>
        public bool EffectReady
        {
            get
            {
                Power _precedent = GetPrecedentPower();
                return _precedent && _precedent.powerUseLeft.Value == _precedent.maxPowerUse;
            }
        }

        private Power GetPrecedentPower()
        {
            if (!power || !power.transform.parent)
            {
                return null;
            }
            int _siblingIndex = power.transform.GetSiblingIndex();
            Power _precedentPower = null;
            
            if (_siblingIndex == 0)
            {
                return _precedentPower;
            }
            
            _precedentPower = power.transform.parent.GetChild(_siblingIndex - 1).GetComponent<Power>();

            return _precedentPower;
        }
    }
}