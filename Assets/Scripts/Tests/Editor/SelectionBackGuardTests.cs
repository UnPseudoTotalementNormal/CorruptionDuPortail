using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CorruptionDuPortail.Domain;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// Maquettes bouton-retour v1 (2026-12-16): every player or role choice has a back, except where reaching the step
    /// already told the player something a free back would let him fish for again (Luma's « who holds it? » appears only
    /// when the chosen role is in play). Poyo: « faut bien check les trucs comme ça pour tous les pouvoirs, y compris les
    /// futurs pouvoirs ou les futures modifications ». So no choice may rely on the default: every call that opens a
    /// selection says <c>backAllowed</c> itself, which makes whoever writes or changes a power ask the question
    /// (`.claude/rules/selection-back.md`). Source scan, like the DI guards.
    /// </summary>
    [Category("SelectionBackGuard")]
    public class SelectionBackGuardTests
    {
        private static readonly Regex StartCall = new(@"\.Start(Role|Character|CharacterThenRole|MultiCharacter)Selection\s*\(");

        // The selection flow itself and the autoplay's answers never open a choice for a player.
        private static readonly string[] Skipped = { "/Tests/", "/Autoplay/", "/UI/BoardUI/Selection/" };

        [Test]
        public void EverySelectionSaysWhetherItHasABack()
        {
            string _root = Path.Combine(Application.dataPath, "Scripts");
            var _missing = new List<string>();
            int _calls = 0;
            foreach (string _file in Directory.GetFiles(_root, "*.cs", SearchOption.AllDirectories))
            {
                string _path = _file.Replace('\\', '/');
                if (Skipped.Any(_path.Contains))
                {
                    continue;
                }
                string _source = File.ReadAllText(_file);
                foreach (Match _match in StartCall.Matches(_source))
                {
                    _calls++;
                    if (!SaysBack(_source, _match.Index))
                    {
                        int _line = _source.Take(_match.Index).Count(_c => _c == '\n') + 1;
                        _missing.Add($"{_path.Substring(_path.IndexOf("Assets/"))}:{_line}");
                    }
                }
            }
            Assert.Greater(_calls, 10, "the scan found no selection call: the regex or the folder moved");
            Assert.IsEmpty(_missing,
                "These selections do not say whether they offer the back. Set backAllowed in their SelectionFlowOptions " +
                "(false when reaching the step already tells the player something, see .claude/rules/selection-back.md):\n" +
                string.Join("\n", _missing));
        }

        [Test]
        public void TheBackHintShowsUnderTheRoleSheetOnlyWhenAChoiceCanGoBack()
        {
            var _hints = new List<KeyHintAction>();
            KeyHints.For(new KeyHintContext(true, false, false, false, false, false, true, false,
                roleSheetAvailable: true, backAvailable: true), _hints);
            int _sheet = _hints.IndexOf(KeyHintAction.RoleSheet), _back = _hints.IndexOf(KeyHintAction.Back);
            Assert.That(_back, Is.EqualTo(_sheet + 1), "the back sits right under R (maquettes bouton-retour v1 A1)");

            KeyHints.For(new KeyHintContext(true, false, false, false, false, false, true, false, roleSheetAvailable: true), _hints);
            CollectionAssert.DoesNotContain(_hints, KeyHintAction.Back);
        }

        // The call's own arguments, or (options built in a variable) the method around it, name backAllowed.
        private static bool SaysBack(string _source, int _callIndex)
        {
            int _open = _source.IndexOf('(', _callIndex);
            int _depth = 0, _end = _open;
            for (; _end < _source.Length; _end++)
            {
                if (_source[_end] == '(') _depth++;
                else if (_source[_end] == ')' && --_depth == 0) break;
            }
            if (_source.Substring(_open, _end - _open).Contains("backAllowed"))
            {
                return true;
            }
            int _methodStart = MethodStart(_source, _callIndex);
            return _source.Substring(_methodStart, _callIndex - _methodStart).Contains("backAllowed");
        }

        private static readonly Regex MethodHeader = new(@"\n\s*(public|private|protected|internal)[^\n;=]*\(");

        private static int MethodStart(string _source, int _before)
        {
            int _start = 0;
            foreach (Match _match in MethodHeader.Matches(_source.Substring(0, _before)))
            {
                _start = _match.Index;
            }
            return _start;
        }
    }
}
