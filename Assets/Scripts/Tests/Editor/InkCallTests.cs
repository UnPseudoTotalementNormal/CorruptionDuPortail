using System;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>The Messager's call (maquettes messager-appel v1 R1) and the shelf that brings the phone (v3 A1).</summary>
    [Category("Powers")]
    public class InkCallTests
    {
        [Test]
        public void Call_RingsThenOpens_ForThePlayerCalledOnly()
        {
            var call = new InkCall();
            Assert.IsTrue(call.Ring(4));
            Assert.AreEqual(InkCallPhase.Ringing, call.Phase);
            Assert.IsFalse(call.Ring(5), "one call at a time");
            Assert.IsFalse(call.Answer(5), "somebody else cannot pick up");
            Assert.IsFalse(call.Tick(3));
            Assert.IsTrue(call.Answer(4));
            Assert.AreEqual(InkCallPhase.Open, call.Phase);
            Assert.IsFalse(call.Answer(4), "already open");
            Assert.IsFalse(call.Tick(InkCall.RingSeconds * 10), "an open call lasts until it is ended");
            Assert.AreEqual(InkCallPhase.Open, call.End());
            Assert.AreEqual(InkCallPhase.None, call.Phase);
        }

        [Test]
        public void Call_NobodyPicksUp_IsLostOnce()
        {
            var call = new InkCall();
            call.Ring(4);
            Assert.IsFalse(call.Tick(InkCall.RingSeconds - 0.1));
            Assert.IsTrue(call.Tick(0.2));
            Assert.AreEqual(InkCallPhase.None, call.Phase);
            Assert.IsFalse(call.Tick(1), "said once");
            Assert.IsFalse(call.Answer(4), "too late");
            Assert.IsTrue(call.Ring(4), "another night, the same player may be called");
        }

        [Test]
        public void Bell_RingsThenStopsThenRingsAgain()
        {
            Assert.AreEqual(1, PhoneBell.Level(0.5), 1e-9);
            Assert.AreEqual(0, PhoneBell.Level(PhoneBell.RingFor + 0.1), 1e-9);
            Assert.AreEqual(1, PhoneBell.Level(PhoneBell.Period + 0.5), 1e-9);
            Assert.AreEqual(0, PhoneBell.Level(-1), 1e-9);
        }

        [Test]
        public void Bell_IsHeardOncePerRing_AsItStartsTrembling()
        {
            int _heard = 0, _round = -1;
            for (double _t = 0; _t < InkCall.RingSeconds; _t += 1 / 60.0)
            {
                int _now = PhoneBell.Round(_t);
                if (_now == _round) continue;
                _heard++;
                _round = _now;
                Assert.Less(PhoneBell.Level(_t), 0.5, "heard before it trembles at full strength");
            }
            Assert.AreEqual((int)Math.Ceiling(InkCall.RingSeconds / PhoneBell.Period), _heard);
            Assert.AreEqual(-1, PhoneBell.Round(-0.1));
        }

        [Test]
        public void Shelf_GoesAllTheWayOut_AndAllTheWayBack()
        {
            AssertPose(0, 0, PhoneShelfMotion.Opening(0));
            AssertPose(1, 1, PhoneShelfMotion.Opening(PhoneShelfMotion.OutSeconds));
            AssertPose(1, 1, PhoneShelfMotion.Folding(0));
            AssertPose(0, 0, PhoneShelfMotion.Folding(PhoneShelfMotion.FoldSeconds));
        }

        [Test]
        public void Shelf_NeverJumps()
        {
            const double step = 1.0 / 60;
            for (double t = 0; t < PhoneShelfMotion.OutSeconds + 0.1; t += step)
            {
                AssertSmall(PhoneShelfMotion.Opening(t), PhoneShelfMotion.Opening(t + step), t, "out");
                AssertSmall(PhoneShelfMotion.Folding(t), PhoneShelfMotion.Folding(t + step), t, "back");
            }
        }

        // Autoplay capture, 2026-12-25: once out, the shelf played its way out a second time, its lamp lit.
        [Test]
        public void Shelf_ComesOutOnce_StaysOut_AndGoesBackOnceCleared()
        {
            const double step = 1.0 / 60;
            var shelf = new PhoneShelfMover();
            double now = 100;
            Assert.IsFalse(shelf.Step(false, true, now), "nobody needs it");
            PhoneShelfMotion.Pose before = shelf.PoseAt(now);
            for (int i = 0; i < 60 * 12; i++, now += step)
            {
                bool wanted = i < 60 * 8, cleared = i > 60 * 9;
                shelf.Step(wanted, cleared, now);
                PhoneShelfMotion.Pose pose = shelf.PoseAt(now);
                AssertSmall(before, pose, i * step, "whole call");
                if (i * step > PhoneShelfMotion.OutSeconds + 0.05 && !cleared) AssertPose(1, 1, pose);
                before = pose;
            }
            Assert.AreEqual(PhoneShelfState.Folded, shelf.State);
            AssertPose(0, 0, shelf.PoseAt(now));
        }

        // The phone is higher than the gap once the shelf climbs: it must stand clear of the table's edge by then, both ways.
        [Test]
        public void Shelf_ThePhoneNeverGoesThroughTheTablesTop()
        {
            const double step = 1.0 / 240;
            for (double t = 0; t <= PhoneShelfMotion.OutSeconds; t += step)
            {
                AssertClear(PhoneShelfMotion.Opening(t), $"out at {t:0.00} s");
                AssertClear(PhoneShelfMotion.Folding(t), $"back at {t:0.00} s");
            }
        }

        // Seen from the night's camera, straight above the middle of the big table (GameScene: 14.49 above the small table's top,
        // which stands at −14.54, −4.69), nothing of the folded shelf sticks out from behind the top.
        [Test]
        public void Shelf_FoldedIsHiddenFromTheNightsCamera()
        {
            const double height = 14.49, tableX = -14.54, tableZ = -4.69;
            PhoneShelfPlace.Middle(0, out double x, out double z);
            Assert.AreEqual(PhoneShelfPlace.FoldedX, x, 1e-6);
            Assert.AreEqual(PhoneShelfPlace.FoldedZ, z, 1e-6);
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                double a = degrees * Math.PI / 180;
                AssertHidden(x + PhoneShelfPlace.ShelfRadius * Math.Cos(a), z + PhoneShelfPlace.ShelfRadius * Math.Sin(a), PhoneShelfPlace.FoldedDrop, "the shelf's edge");
            }
            // The phone's outline (its base, its shoulders, the two ends and the back of its handset), leaning as it is shown.
            foreach ((double px, double py, double pz) in new[]
                     {
                         (1.22, 0.0, -1.02), (1.22, 0.0, 0.86), (0.66, 1.26, -0.12), (0.66, 1.26, 0.60),
                         (1.10, 1.35, 0.22), (1.43, 1.62, -0.11), (1.43, 1.62, 0.55), (1.10, 1.75, 0.22), (0.6, 2.09, 0.22),
                     })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    double roll = -11 * Math.PI / 180, yaw = PhoneShelfPlace.PhoneYaw * Math.PI / 180;
                    double lx = side * px * Math.Cos(roll) - py * Math.Sin(roll), ly = side * px * Math.Sin(roll) + py * Math.Cos(roll);
                    double tx = lx * Math.Cos(yaw) + pz * Math.Sin(yaw) + PhoneShelfPlace.PhoneX, tz = -lx * Math.Sin(yaw) + pz * Math.Cos(yaw) + PhoneShelfPlace.PhoneZ;
                    AssertHidden(x - tx, z - tz, PhoneShelfPlace.FoldedDrop - ly, $"the phone at {side * px}, {py}, {pz}");
                }
            }

            void AssertHidden(double atX, double atZ, double below, string what)
            {
                double shrink = height / (height + below);
                double seenX = (tableX + atX) * shrink - tableX, seenZ = (tableZ + atZ) * shrink - tableZ;
                Assert.Less(Math.Sqrt(seenX * seenX + seenZ * seenZ), PhoneShelfPlace.TableRadius, what);
            }
        }

        private static void AssertClear(PhoneShelfMotion.Pose pose, string when)
        {
            double phoneTop = -PhoneShelfPlace.Drop(pose.Climb) + PhoneShelfPlace.PhoneHeight;
            if (phoneTop <= -PhoneShelfPlace.TopThickness) return; // passes under
            Assert.Greater(PhoneShelfPlace.PhoneToAxis(pose.Turn), PhoneShelfPlace.TableRadius, $"{when}: the phone is in the table's top");
        }

        private static void AssertPose(double turn, double climb, PhoneShelfMotion.Pose pose)
        {
            Assert.AreEqual(turn, pose.Turn, 1e-6);
            Assert.AreEqual(climb, pose.Climb, 1e-6);
        }

        private static void AssertSmall(PhoneShelfMotion.Pose a, PhoneShelfMotion.Pose b, double t, string way)
        {
            Assert.Less(Math.Abs(a.Turn - b.Turn), 0.06, $"{way} at {t:0.00} s");
            Assert.Less(Math.Abs(a.Climb - b.Climb), 0.12, $"{way} at {t:0.00} s");
        }
    }
}
