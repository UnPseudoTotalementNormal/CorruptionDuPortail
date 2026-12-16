using MessageSystem;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>
    /// When a player can send an anonymous message: the send button works and the letters' lamp is lit (board task T11)
    /// exactly then, at night, with messages left, once per night.
    /// </summary>
    public class MessageAvailabilityTests
    {
        [Test]
        public void AtNight_WithMessagesLeft_NotSentYet_CanSend()
        {
            Assert.IsTrue(MessageAvailability.CanSend(true, 1, false));
            Assert.IsTrue(MessageAvailability.CanSend(true, 1001, false), "the infinite-message power");
        }

        [Test]
        public void ByDay_CannotSend()
        {
            Assert.IsFalse(MessageAvailability.CanSend(false, 3, false));
        }

        [Test]
        public void WithNoMessageLeft_CannotSend()
        {
            Assert.IsFalse(MessageAvailability.CanSend(true, 0, false));
        }

        [Test]
        public void OnceSentThisNight_CannotSendAgain()
        {
            Assert.IsFalse(MessageAvailability.CanSend(true, 2, true));
        }

        [Test]
        public void Status_TellsWhatTheLetterAllows()
        {
            Assert.AreEqual(MessageStatus.CanSend, MessageAvailability.Status(true, 1, false));
            Assert.AreEqual(MessageStatus.NightOnly, MessageAvailability.Status(false, 1, false));
            Assert.AreEqual(MessageStatus.NoneLeft, MessageAvailability.Status(true, 0, false));
            Assert.AreEqual(MessageStatus.NoneLeft, MessageAvailability.Status(false, 0, true), "none left wins over sent tonight");
            Assert.AreEqual(MessageStatus.SentTonight, MessageAvailability.Status(true, int.MaxValue - 1, true), "the Robot after its message");
        }

        [Test]
        public void Unlimited_IsThePowerOfInfiniteMessages_EvenAfterSomeSent()
        {
            Assert.IsTrue(MessageAvailability.IsUnlimited(int.MaxValue));
            Assert.IsTrue(MessageAvailability.IsUnlimited(int.MaxValue - 40));
            Assert.IsFalse(MessageAvailability.IsUnlimited(1));
        }
    }
}
