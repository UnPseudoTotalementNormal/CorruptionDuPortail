#region

using System;
using System.Collections.Generic;
using System.Linq;
using AYellowpaper.SerializedCollections;
using CorruptionDuPortail.Domain;
using Characters;
using GameLogic;
using GameLogic.GameStates;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Assertions;

#endregion

namespace Board.UI.CharacterBar
{
    public class CharactersBar : NetworkBehaviour
    {
        public Transform charactersBarParent;
        
        [SerializeField] private GameObject characterBarObjectPrefab;

        // Story 7.4 lane A: scene-wired CharacterManager, replacing the GameManager hub-hop.
        [SerializeField] private CharacterManager characterManager;
        // Story 9.1 (Epic 9 / D3): read slice of the scene-wired characterManager (D-NFR6 internal-narrowing).
        private ICharacterQuery CharacterQuery => characterManager;

        // Story 8.2 lane A: scene-wired GameManager narrowed to the read slice for the AwakeningState
        // lookup. Stays null-tolerant (GetAwakeningState already guarded the locator) — guard #2 verifies
        // the scene wiring, runtime tolerates a missing manager in bare harnesses.
        [SerializeField] private GameManager gameManager;
        private IGameStateQuery Query => gameManager;

        [Header("Investigation board (mockups barre-roles v1, F1 + P2)")]
        [Tooltip("The camps' badges, above their roles.")]
        [SerializeField] private SerializedDictionary<FactionType, Sprite> factionIcons = new();
        [Tooltip("Paper, nails, thread: the pictures of the board.")]
        [SerializeField] private RoleBoardArt boardArt;
        [Tooltip("The cork's face (DetectiveWall) in this bar's units: what the prints are laid out on. RoleBoardTests measures it.")]
        [SerializeField] private Vector2 boardSize = new Vector2(1223f, 183.4f);

        private RoleBoard _board;

        public List<CharactersBarObject> charactersBarObjects = new();
        
        public event Action<Character> onCharacterBarClicked;
        public event Action<Character> onCharacterBarHovered;
        public event Action<Character> onCharacterBarUnhovered;

        private void Start()
        {
            Assert.IsNotNull(characterManager, "CharactersBar.characterManager is not wired — wire it in GameScene (the composition root).");
            CharacterQuery.onCharactersListUpdated += OnCharacterListUpdated;
        }

        private void OnDestroy()
        {
            // Same family as PowersBar (N5): never leave a destroyed bar subscribed to a manager that may outlive it.
            if (characterManager != null)
            {
                CharacterQuery.onCharactersListUpdated -= OnCharacterListUpdated;
            }
        }

        private void OnCharacterListUpdated(List<Character> _characters)
        {
            foreach (var _character in _characters)
            {
                var _characterBarObject = charactersBarObjects.Find(_obj => _obj.playerCharacter.ownerClientId.Value == _character.ownerClientId.Value);
                if (_characterBarObject)
                {
                    _characterBarObject.SetCharacter(_character);
                }
            }
        }
        
        public List<CharactersBarObject> GetCharacterBarObject(Role _role)
        {
            return charactersBarObjects.FindAll(_obj => _obj.playerCharacter.role.IsTheSameRole(_role));
        }

        private AwakeningState _awakeningState;

        private AwakeningState GetAwakeningState()
        {
            if (_awakeningState == null && gameManager != null)
            {
                _awakeningState = (AwakeningState)Query.GetGameStates(typeof(AwakeningState)).FirstOrDefault();
            }
            return _awakeningState;
        }

        public IEnumerable<Character> SortCharacters(IEnumerable<Character> _characters)
        {
            return SortCharacters(_characters, GetAwakeningState());
        }

        public IEnumerable<Character> SortCharacters(IEnumerable<Character> _characters, AwakeningState _state)
        {
            return _characters
                .OrderBy(_c => _state != null ? _state.GetAwakeningLayerIndex(_c.role) : int.MaxValue)
                .ThenBy(_c => _c.role != null ? (int)_c.role.roleID : int.MaxValue)
                .ThenBy(_c => _c.ownerClientId.Value);
        }

        private static FactionType GetFaction(Character _character)
        {
            return _character != null && _character.role != null ? _character.role.factionType : FactionType.unknown;
        }

        // Groups an already-sorted character sequence into consecutive runs of the same
        // faction. A new group starts every time the faction changes in awakening order,
        // so a faction that awakens at two non-contiguous layers yields two separate groups.
        public List<List<Character>> GroupConsecutiveByFaction(IEnumerable<Character> _sortedCharacters)
        {
            var _groups = new List<List<Character>>();
            List<Character> _currentGroup = null;
            bool _hasFaction = false;
            FactionType _currentFaction = FactionType.unknown;

            foreach (Character _character in _sortedCharacters)
            {
                FactionType _faction = GetFaction(_character);
                if (_currentGroup == null || !_hasFaction || _faction != _currentFaction)
                {
                    _currentGroup = new List<Character>();
                    _groups.Add(_currentGroup);
                    _currentFaction = _faction;
                    _hasFaction = true;
                }
                _currentGroup.Add(_character);
            }

            return _groups;
        }

        public void ResetCharactersBar(List<Character> _characters)
        {
            // Re-fetch the awakening state on every rebuild so a new game session
            // (rematch) cannot keep a stale reference to a previous state instance.
            _awakeningState = null;

            Clear();

            List<List<Character>> _groups = GroupConsecutiveByFaction(SortCharacters(_characters).ToList());
            var _boardGroups = new List<RoleBoard.Group>();
            foreach (List<Character> _group in _groups)
            {
                var _prints = new List<CharactersBarObject>();
                foreach (Character _character in _group) _prints.Add(AddPrint(_character));
                factionIcons.TryGetValue(GetFaction(_group[0]), out Sprite _badge);
                _boardGroups.Add(new RoleBoard.Group(_badge, _prints));
            }
            if (boardArt == null)
            {
                Debug.LogError("[CharactersBar] boardArt is not wired: the roles' board has no prints nor threads. Wire Assets/ScriptableObjects/RoleBoardArt.asset.", this);
                return;
            }
            RoleBoardPlan _plan = RoleBoardLayout.For(_groups.Select(_g => _g.Count).ToList(), boardSize.x, boardSize.y);
            if (_board == null) _board = charactersBarParent.gameObject.AddComponent<RoleBoard>();
            _board.Build(boardArt, _plan, _boardGroups);
            Diagnostics.Logs.GameLog.Info("ui", "roles.board.built", "roles", charactersBarObjects.Count, "groups", _groups.Count,
                "print", _plan.PrintSize, "threads", _board.ThreadCount);
        }

        private CharactersBarObject AddPrint(Character _character)
        {
            var _print = Instantiate(characterBarObjectPrefab, charactersBarParent).GetComponent<CharactersBarObject>();
            _print.SetCharacter(_character);
            _print.onCharacterBarObjectClicked += _clicked => onCharacterBarClicked?.Invoke(_clicked);
            _print.onCharacterBarObjectHovered += _hovered => onCharacterBarHovered?.Invoke(_hovered);
            _print.onCharacterBarObjectUnhovered += _unhovered => onCharacterBarUnhovered?.Invoke(_unhovered);
            charactersBarObjects.Add(_print);
            return _print;
        }

        public void DestroyCharactersBar() => Clear();

        // The board's own objects first: its threads follow the prints.
        private void Clear()
        {
            if (_board != null) _board.Clear();
            for (int i = 0; i < charactersBarParent.childCount; i++)
            {
                Destroy(charactersBarParent.GetChild(i).gameObject);
            }
            charactersBarObjects.Clear();
        }
    }
}
