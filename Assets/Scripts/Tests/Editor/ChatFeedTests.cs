using System.Linq;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// The written chat on the left of the screen (maquettes chat-ecrit v2 T1 + N1): « Tout » misses nothing, a message for a
    /// channel that is not displayed is counted until it is read, and a sentence never slips into another channel than the one
    /// written in front of it.
    /// </summary>
    [Category("ChatFeed")]
    public class ChatFeedTests
    {
        private const int General = 0;
        private const int Server = -1;
        private const int Anomalies = 1;
        private const int Ink = 1000;

        private ChatFeed<string> _feed;

        [SetUp]
        public void SetUp() => _feed = new ChatFeed<string>(General, Server);

        private string[] Shown() => _feed.Displayed().Select(e => e.Message).ToArray();

        [Test]
        public void Starts_OnEverything_WithTheTwoPublicChannels()
        {
            Assert.AreEqual(ChatFeed<string>.All, _feed.Tab);
            CollectionAssert.AreEqual(new[] { ChatFeed<string>.All, General, Server }, _feed.Tabs);
            Assert.AreEqual(General, _feed.WriteChannel);
        }

        [Test]
        public void Everything_MixesTheChannels_InOrder_AndNothingWaits()
        {
            _feed.Open(Ink);
            Assert.IsTrue(_feed.Add("a", General, false));
            Assert.IsTrue(_feed.Add("b", Server, false));
            Assert.IsTrue(_feed.Add("c", Ink, false));
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, Shown());
            Assert.Zero(_feed.Unread(Server) + _feed.Unread(Ink) + _feed.Unread(General));
        }

        [Test]
        public void MessageElsewhere_Waits_UntilItsTabIsDisplayed()
        {
            _feed.Select(General);
            Assert.IsFalse(_feed.Add("one", Server, false));
            Assert.IsFalse(_feed.Add("two", Server, false));
            Assert.AreEqual(2, _feed.Unread(Server));
            CollectionAssert.IsEmpty(Shown());

            _feed.Select(Server);
            Assert.Zero(_feed.Unread(Server));
            CollectionAssert.AreEqual(new[] { "one", "two" }, Shown());
        }

        [Test]
        public void Everything_ReadsAllThatWaited()
        {
            _feed.Open(Ink);
            _feed.Select(General);
            _feed.Add("s", Server, false);
            _feed.Add("i", Ink, false);
            _feed.Select(ChatFeed<string>.All);
            Assert.Zero(_feed.Unread(Server) + _feed.Unread(Ink));
        }

        [Test]
        public void OwnMessage_NeverWaits()
        {
            _feed.Open(Ink);
            _feed.Select(Server);
            _feed.Add("mine", Ink, true);
            Assert.Zero(_feed.Unread(Ink));
        }

        [Test]
        public void Open_Twice_KeepsOneTab()
        {
            Assert.IsTrue(_feed.Open(Anomalies));
            Assert.IsFalse(_feed.Open(Anomalies));
            Assert.AreEqual(1, _feed.Tabs.Count(t => t == Anomalies));
        }

        [Test]
        public void NextTab_GoesRound()
        {
            _feed.Open(Ink);
            foreach (int expected in new[] { General, Server, Ink, ChatFeed<string>.All })
            {
                Assert.AreEqual(expected, _feed.NextTab);
                _feed.Select(_feed.NextTab);
            }
        }

        [Test]
        public void Write_GoesToTheDisplayedChannel_AndNeverToTheServer()
        {
            _feed.Open(Ink);
            _feed.Select(Ink);
            Assert.AreEqual(Ink, _feed.WriteChannel);
            Assert.IsTrue(_feed.CanWrite);
            _feed.Select(Server);
            Assert.AreEqual(Server, _feed.WriteChannel);
            Assert.IsFalse(_feed.CanWrite);
        }

        [Test]
        public void Write_FromEverything_GoesToTheLastChannelWrittenIn()
        {
            _feed.Open(Ink);
            _feed.Sent(Ink);
            Assert.AreEqual(Ink, _feed.WriteChannel);
            _feed.Sent(General);
            Assert.AreEqual(General, _feed.WriteChannel);
        }

        [Test]
        public void Close_DisplayedChannel_GoesBackToEverything_AndWritesInGeneral()
        {
            _feed.Open(Ink);
            _feed.Select(Ink);
            _feed.Sent(Ink);
            Assert.IsTrue(_feed.Close(Ink));
            Assert.AreEqual(ChatFeed<string>.All, _feed.Tab);
            Assert.AreEqual(General, _feed.WriteChannel);
            CollectionAssert.DoesNotContain(_feed.Tabs, Ink);
        }

        [Test]
        public void Close_AnotherChannel_LeavesTheTab()
        {
            _feed.Open(Ink);
            _feed.Select(General);
            _feed.Add("i", Ink, false);
            Assert.IsFalse(_feed.Close(Ink));
            Assert.AreEqual(General, _feed.Tab);
            Assert.Zero(_feed.Unread(Ink));
        }

        [Test]
        public void PublicChannels_NeverClose()
        {
            _feed.Close(General);
            _feed.Close(Server);
            _feed.Close(ChatFeed<string>.All);
            Assert.AreEqual(3, _feed.Tabs.Count);
        }

        // The ink channel's id is given again to another pair the next night: the new channel starts empty.
        [Test]
        public void ReopenedId_DoesNotShowTheOldConversation_ButEverythingKeepsIt()
        {
            _feed.Open(Ink);
            _feed.Add("old", Ink, false);
            _feed.Close(Ink);
            _feed.Open(Ink);
            _feed.Add("new", Ink, false);
            _feed.Select(Ink);
            CollectionAssert.AreEqual(new[] { "new" }, Shown());
            _feed.Select(ChatFeed<string>.All);
            CollectionAssert.AreEqual(new[] { "old", "new" }, Shown());
        }

        [Test]
        public void Select_UnknownTab_IsRefused()
        {
            Assert.IsFalse(_feed.Select(Ink));
            Assert.AreEqual(ChatFeed<string>.All, _feed.Tab);
        }

        [Test]
        public void OldestMessages_GoFirst()
        {
            for (int i = 0; i <= ChatFeed<string>.MaxEntries; i++) _feed.Add(i.ToString(), General, false);
            string[] shown = Shown();
            Assert.AreEqual(ChatFeed<string>.MaxEntries, shown.Length);
            Assert.AreEqual("1", shown[0]);
        }
    }
}
