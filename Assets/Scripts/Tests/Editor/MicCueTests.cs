using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The microphone next to a speaker's name (mockups logo-micro v1 B3).</summary>
    public class MicCueTests
    {
        private const double Frame = 1.0 / 60.0;

        private static void Run(MicCue cue, double level, double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += Frame)
            {
                cue.Update(level, Frame);
            }
        }

        [Test]
        public void Silent_ShowsNothing()
        {
            var cue = new MicCue();
            Run(cue, 0.0, 1.0);
            Assert.That(cue.Visible, Is.False);
            Assert.That(cue.Near, Is.Zero);
            Assert.That(cue.Far, Is.Zero);
        }

        [Test]
        public void Speaking_ShowsAtOnce_AndSaysItChanged()
        {
            var cue = new MicCue();
            Assert.That(cue.Update(0.5, Frame), Is.True);
            Assert.That(cue.Visible, Is.True);
            Assert.That(cue.Update(0.5, Frame), Is.False, "no change while it keeps speaking");
        }

        [Test]
        public void PauseBetweenTwoWords_KeepsTheMicrophone()
        {
            var cue = new MicCue();
            Run(cue, 0.6, 0.5);
            Run(cue, 0.0, 0.25); // shorter than the hold
            Assert.That(cue.Visible, Is.True);
            Run(cue, 0.6, 0.2);
            Assert.That(cue.Visible, Is.True);
        }

        [Test]
        public void AfterTheHold_TheMicrophoneGoes()
        {
            var cue = new MicCue();
            Run(cue, 0.6, 0.5);
            Run(cue, 0.0, MicCue.HoldSeconds + 0.05);
            Assert.That(cue.Visible, Is.False);
            Assert.That(cue.Near, Is.Zero);
        }

        [Test]
        public void BreathingBelowTheSpeakingLevel_DoesNotShow()
        {
            var cue = new MicCue();
            Run(cue, MicCue.SpeakingLevel * 0.5, 1.0);
            Assert.That(cue.Visible, Is.False);
        }

        [Test]
        public void QuietVoice_LightsOnlyTheNearWaves()
        {
            var cue = new MicCue();
            Run(cue, 0.3, 0.2);
            Assert.That(cue.Near, Is.GreaterThan(0.3));
            Assert.That(cue.Far, Is.Zero);
        }

        [Test]
        public void LoudVoice_LightsBothWaves()
        {
            var cue = new MicCue();
            Run(cue, 0.95, 0.2);
            Assert.That(cue.Near, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(cue.Far, Is.GreaterThan(0.5));
        }

        [Test]
        public void Waves_FallBackSmoothly_NotAtOnce()
        {
            var cue = new MicCue();
            Run(cue, 0.95, 0.2);
            cue.Update(0.1, Frame);
            Assert.That(cue.Far, Is.GreaterThan(0.5), "one frame later the outer waves are still mostly lit");
            Run(cue, 0.1, 0.2);
            Assert.That(cue.Far, Is.Zero);
        }

        [Test]
        public void Reset_HidesAtOnce()
        {
            var cue = new MicCue();
            Run(cue, 0.8, 0.2);
            cue.Reset();
            Assert.That(cue.Visible, Is.False);
            Assert.That(cue.Near, Is.Zero);
        }

        [Test]
        public void NaNLevel_IsSilence()
        {
            var cue = new MicCue();
            cue.Update(double.NaN, Frame);
            Assert.That(cue.Visible, Is.False);
        }
    }
}
