using System.Collections.Generic;

namespace CorruptionDuPortail.Domain
{
    /// <summary>
    /// What the written chat shows on the left of the screen (maquettes chat-ecrit v1 S1 + S3, v2 T1 + N1): every message in
    /// the order it came, one tab « Tout » where the channels are mixed then one tab per channel, how many messages wait in a
    /// channel that is not displayed, and the channel the player writes in. Pure: the adapter owns the network, the screen and
    /// the keys. Who may read a channel stays the server's business (<see cref="ChatMembership"/>); this only sorts what arrived.
    /// </summary>
    public sealed class ChatFeed<TMessage>
    {
        /// <summary>The tab where every channel is mixed.</summary>
        public const int All = int.MinValue;

        /// <summary>Messages kept, the oldest go first.</summary>
        public const int MaxEntries = 300;

        public readonly struct Entry
        {
            public readonly TMessage Message;
            public readonly int Channel;
            /// <summary>Its channel was closed since: still read in « Tout », never in a new channel that reuses the id.</summary>
            public readonly bool Closed;

            public Entry(TMessage message, int channel, bool closed)
            {
                Message = message;
                Channel = channel;
                Closed = closed;
            }
        }

        private readonly int _general;
        private readonly int _server;
        private readonly List<int> _tabs = new();
        private readonly List<Entry> _entries = new();
        private readonly Dictionary<int, int> _unread = new();
        private int _lastWritten;

        public ChatFeed(int generalChannel, int serverChannel)
        {
            _general = generalChannel;
            _server = serverChannel;
            _lastWritten = generalChannel;
            _tabs.Add(All);
            _tabs.Add(generalChannel);
            _tabs.Add(serverChannel);
            Tab = All;
        }

        /// <summary>« Tout », the general channel, the server's, then the private ones in the order they opened.</summary>
        public IReadOnlyList<int> Tabs => _tabs;

        /// <summary>The displayed tab.</summary>
        public int Tab { get; private set; }

        /// <summary>
        /// Where a sentence typed now would go: the displayed channel; from « Tout », the last channel written in
        /// (maquettes chat-ecrit v1 E1), the general one when it is closed or none was.
        /// </summary>
        public int WriteChannel => Tab != All ? Tab : _tabs.Contains(_lastWritten) ? _lastWritten : _general;

        /// <summary>Nobody answers the server: its channel is read only.</summary>
        public bool CanWrite => WriteChannel != _server;

        /// <summary>A private channel opens. False when it already had its tab (a channel can be granted twice).</summary>
        public bool Open(int channel)
        {
            if (_tabs.Contains(channel)) return false;
            _tabs.Add(channel);
            return true;
        }

        /// <summary>A private channel closes: its tab goes, its messages stay in « Tout ». True when it was displayed (back to
        /// « Tout »). The general and the server channels never close.</summary>
        public bool Close(int channel)
        {
            if (channel == All || channel == _general || channel == _server || !_tabs.Remove(channel)) return false;
            _unread.Remove(channel);
            if (_lastWritten == channel) _lastWritten = _general;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Channel == channel && !_entries[i].Closed)
                {
                    _entries[i] = new Entry(_entries[i].Message, channel, true);
                }
            }
            if (Tab != channel) return false;
            Select(All);
            return true;
        }

        /// <summary>A message arrived. True when the displayed tab shows it; otherwise it waits in its channel, unless it is the
        /// player's own.</summary>
        public bool Add(TMessage message, int channel, bool own)
        {
            _entries.Add(new Entry(message, channel, false));
            if (_entries.Count > MaxEntries) _entries.RemoveAt(0);
            if (IsDisplayed(channel)) return true;
            if (!own && _tabs.Contains(channel)) _unread[channel] = Unread(channel) + 1;
            return false;
        }

        /// <summary>Messages of this channel that came while it was not displayed. Always 0 for « Tout ».</summary>
        public int Unread(int tab) => _unread.TryGetValue(tab, out int count) ? count : 0;

        /// <summary>Displays a tab: what it shows is read (everything, on « Tout »). False for an unknown tab.</summary>
        public bool Select(int tab)
        {
            if (!_tabs.Contains(tab)) return false;
            Tab = tab;
            if (tab == All) _unread.Clear();
            else _unread.Remove(tab);
            return true;
        }

        /// <summary>The tab after the displayed one, back to the first after the last (maquettes chat-ecrit v1 E1).</summary>
        public int NextTab => _tabs[(_tabs.IndexOf(Tab) + 1) % _tabs.Count];

        /// <summary>The player wrote in this channel: « Tout » writes there next time.</summary>
        public void Sent(int channel) => _lastWritten = channel;

        /// <summary>The messages of the displayed tab, oldest first.</summary>
        public IEnumerable<Entry> Displayed()
        {
            foreach (Entry entry in _entries)
            {
                if (Tab == All || (entry.Channel == Tab && !entry.Closed)) yield return entry;
            }
        }

        private bool IsDisplayed(int channel) => Tab == All || Tab == channel;
    }
}
