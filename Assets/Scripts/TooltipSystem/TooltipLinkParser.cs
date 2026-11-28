using CorruptionDuPortail.Domain.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AYellowpaper.SerializedCollections;
using Characters;
using Characters.Powers;
using Characters.Powers.PowerComponents;
using GameLogic;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TooltipSystem
{
    public class TooltipLinkParser : MonoBehaviour
    {
        [SerializeField] private SerializedDictionary<string, TooltipReference> textTooltipReferences = new();
        // Story 12.2 lane A: scene-wired CharacterManager, replacing the façade route. SceneWiringGuard is the wiring control.
        [SerializeField] private CharacterManager characterManager;

        private void Awake()
        {
            foreach (var _key in new List<string>(textTooltipReferences.Keys))
            {
                var _value = textTooltipReferences[_key];
                textTooltipReferences.Remove(_key);
                textTooltipReferences[_key.ToLower()] = _value;
            }
        }

        public TooltipReference GetTooltipReference(string _linkKey)
        {
            _linkKey = _linkKey.ToLower();
            
            if (_linkKey.StartsWith("power_"))
            {
                _linkKey = _linkKey.Replace("power_", "");
                return GetPowerTooltipReference(_linkKey);
            }

            if (_linkKey.StartsWith("powercomponent_"))
            {
                _linkKey = _linkKey.Replace("powercomponent_", "");
                return GetPowerComponentTooltipReference(_linkKey);
            }
            
            // T36: a keyword card authored in the scene, shown in the player's language.
            TooltipReference _authored = textTooltipReferences.GetValueOrDefault(_linkKey);
            return _authored == null
                ? null
                : new TooltipReference { title = Loc.Tr(_authored.title), description = Loc.Tr(_authored.description), sourceTitle = _authored.title };
        }

        private TooltipReference GetPowerComponentTooltipReference(string _linkKey)
        {
            var _ids = _linkKey.Split('_');
            ulong _ownerClientId = ulong.Parse(_ids[0]);
            ulong _powerObjectId = ulong.Parse(_ids[1]);
            int _componentIndex = int.Parse(_ids[2]);

            Power _power = characterManager
                .GetCharacter(_ownerClientId, false)?.role.powers.Find(_p => _p.NetworkObjectId == _powerObjectId);
            if (!_power)
            {
                Debug.LogWarning("Power not found for tooltip: " + _linkKey);
                return null;
            }

            List<PowerComponent> _powerComponents = _power.powerComponents.ToList();
            if (_componentIndex < 0 || _componentIndex >= _powerComponents.Count)
            {
                Debug.LogWarning("PowerComponent index out of range for tooltip: " + _linkKey);
                return null;
            }

            PowerComponent _powerComponent = _powerComponents[_componentIndex];
            
            var _tooltipReference = new TooltipReference()
            {
                title = Loc.Tr(_powerComponent.componentName.ToString()),
                description = _powerComponent.description.ToString(),
                sourceTitle = _powerComponent.componentName.ToString(),
            };
            
            _tooltipReference.description = ParseText(_powerComponent, _tooltipReference.description);

            return _tooltipReference;
        }

        private TooltipReference GetPowerTooltipReference(string _linkID)
        {
            var _ids = _linkID.Split('_');
            ulong _ownerClientId = ulong.Parse(_ids[0]);
            ulong _powerObjectId = ulong.Parse(_ids[1]);

            Power _power = characterManager
                .GetCharacter(_ownerClientId, false)?.role.powers.Find(_p => _p.NetworkObjectId == _powerObjectId);
            if (!_power)
            {
                Debug.LogWarning("Power not found for tooltip: " + _linkID);
                return null;
            }
            
            return new TooltipReference()
            {
                title = Loc.Tr(_power.powerName.ToString()),
                description = PowerTooltipText.Describe(_power),
                sourceTitle = _power.powerName.ToString(),
            };
        }
        
        public string ParseText(Object _parsingObject, string _text, bool _deepParsing = true)
        {
            return ParseVars(_parsingObject, _text, _deepParsing);
        }

        /// <summary>
        /// Fills the {var:name} of a text with the fields / properties of <paramref name="_parsingObject"/>.
        /// T36: <paramref name="_text"/> is the French text authored on the asset; it is translated first, so the
        /// translation keeps the same {var:name}. A value read from a property comes as that property gives it: one
        /// that returns a game text translates it itself (PLegacy.effectDescription).
        /// </summary>
        public static string ParseVars(Object _parsingObject, string _text, bool _deepParsing = true)
        {
            if (!IsLoneVar(_text))
            {
                _text = Loc.Tr(_text);
            }
            string _textOriginal = _text;
            int _iterationLimit = 10;
            int _iterationCount = 0;
            while (_iterationCount < _iterationLimit)
            {
                var _customBalises = GetTextBetweenBraces(_text);

                foreach (var _balise in _customBalises)
                {
                    var _baliseCommand = _balise.Split(':')[0];
                    var _baliseParam = _balise.Split(':')[1];
                    string _replaceText = "";
                    switch (_baliseCommand)
                    {
                        case "var":
                            var _varName = GetVarValue(_parsingObject, _baliseParam);
                            if (_varName != null)
                            {
                                _replaceText = _varName.ToString();
                            }
                            break;
                        default:
                            Debug.LogWarning("Unknown balise command: " + _baliseCommand);
                            break;
                    }

                    _text = _text.Replace("{" + _balise + "}", _replaceText);
                }

                _iterationCount++;
                if (!_deepParsing || _text == _textOriginal)
                {
                    break;
                }
                _textOriginal = _text;
            }

            return _text;
        }
        
        private static object GetVarValue(Object _parsingObject, string _varName)
        {
            var _type = _parsingObject.GetType();
            
            var _field = _type.GetField(_varName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object _varValue = null;
            if (_field != null)
            {
                _varValue = _field.GetValue(_parsingObject);
            }
            else
            {
                // Si pas de champ, cherche une propriété (getter)
                var _prop = _type.GetProperty(_varName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (_prop == null || _prop.GetIndexParameters().Length > 0)
                {
                    return null;
                }
                _varValue = _prop.GetValue(_parsingObject);
            }
            
            if (_varValue is Object _unityObject)
            {
                if (_unityObject == null)
                {
                    return null;
                }
                if (_unityObject is Sprite _sprite)
                {
                    return _sprite.name;
                }
                
                // Gestion générique de NetworkVariable<T>
                var _nvType = _unityObject.GetType();
                if (_nvType.IsGenericType && _nvType.GetGenericTypeDefinition().Name.StartsWith("NetworkVariable"))
                {
                    var _valueProp = _nvType.GetProperty("Value");
                    if (_valueProp != null)
                    {
                        return _valueProp.GetValue(_unityObject);
                    }
                }
                
                return _unityObject.ToString();
            }
            return _varValue;
        }
        
        // "{var:effectDescription}": the whole text is one variable, there is nothing to translate.
        private static bool IsLoneVar(string _text)
        {
            if (string.IsNullOrEmpty(_text))
            {
                return true;
            }
            string _trimmed = _text.Trim();
            return _trimmed.Length > 2 && _trimmed[0] == '{' && _trimmed.IndexOf('}') == _trimmed.Length - 1;
        }

        private static List<string> GetTextBetweenBraces(string _text)
        {
            var _matches = System.Text.RegularExpressions.Regex.Matches(_text, @"\{([^}]*)\}");
            return _matches.Select(m => m.Groups[1].Value).ToList();
        }
    }
}
