using System.Linq;
using CorruptionDuPortail.Domain;
using NUnit.Framework;

namespace Tests.Editor
{
    /// <summary>Where the roles' prints and the camps' badges hang (mockups barre-roles v1, F1 + P2).</summary>
    public class RoleBoardLayoutTests
    {
        private const float Width = 1223f;
        private const float Height = 183.4f;

        private static readonly TestCaseData[] Tables =
        {
            Table(1), Table(3, 1, 1), Table(5, 2, 4), Table(6, 2, 1, 4), Table(1, 7, 3, 6), Table(2, 8, 4, 1, 7),
        };

        private static TestCaseData Table(params int[] _groups) => new TestCaseData(new object[] { _groups }).SetName("{m}(" + string.Join("+", _groups) + ")");

        [TestCaseSource(nameof(Tables))]
        public void EverythingStaysOnTheCork(int[] _groups)
        {
            RoleBoardPlan _plan = RoleBoardLayout.For(_groups, Width, Height);
            Assert.AreEqual(_groups.Sum(), _plan.Prints.Length);
            Assert.AreEqual(_groups.Length, _plan.Badges.Length);
            foreach (RolePrintSlot _print in _plan.Prints)
            {
                float _top = _print.Y + _plan.NailInset;
                Assert.LessOrEqual(_print.X + _plan.PrintSize / 2f, Width / 2f, "right edge");
                Assert.GreaterOrEqual(_print.X - _plan.PrintSize / 2f, -Width / 2f, "left edge");
                Assert.GreaterOrEqual(_top - _plan.PrintSize, -Height / 2f, "bottom edge");
            }
            foreach (RoleBadgeSlot _badge in _plan.Badges) Assert.LessOrEqual(_badge.Y + _plan.BadgeSize / 2f, Height / 2f, "badge top");
        }

        [TestCaseSource(nameof(Tables))]
        public void ABadgeIsAboveTheMiddleOfItsRoles(int[] _groups)
        {
            RoleBoardPlan _plan = RoleBoardLayout.For(_groups, Width, Height);
            int _first = 0;
            for (int _g = 0; _g < _groups.Length; _g++)
            {
                float _middle = (_plan.Prints[_first].X + _plan.Prints[_first + _groups[_g] - 1].X) / 2f;
                Assert.AreEqual(_middle, _plan.Badges[_g].X, 0.01f);
                for (int _k = 0; _k < _groups[_g]; _k++)
                {
                    Assert.Less(_plan.Prints[_first + _k].Y + _plan.NailInset, _plan.Badges[_g].Y, "a print hangs under its badge");
                }
                _first += _groups[_g];
            }
        }

        [Test]
        public void ElevenRoles_HangSideBySide_AndGroupsAreApart()
        {
            RoleBoardPlan _plan = RoleBoardLayout.For(new[] { 5, 2, 4 }, Width, Height);
            float _inside = _plan.Prints[1].X - _plan.Prints[0].X;
            float _between = _plan.Prints[5].X - _plan.Prints[4].X;
            Assert.GreaterOrEqual(_inside, _plan.PrintSize, "no overlap at a usual table");
            Assert.Greater(_between, _inside * 1.3f);
        }

        // Fourteen players bring about seventeen roles: the prints overlap a little, they never hide each other's face.
        [Test]
        public void AFullTable_OverlapsByAFifthAtMost()
        {
            RoleBoardPlan _plan = RoleBoardLayout.For(new[] { 1, 7, 3, 6 }, Width, Height);
            float _step = _plan.Prints[2].X - _plan.Prints[1].X;
            Assert.Less(_plan.PrintSize - _step, _plan.PrintSize * 0.2f);
        }

        [Test]
        public void ThePrints_AreBiggerThanTheOldThumbnails()
        {
            // 75 units, then shrunk with the whole row on a large table.
            Assert.Greater(RoleBoardLayout.For(new[] { 5, 2, 4 }, Width, Height).PrintSize, 75f * 1.15f);
        }

        [Test]
        public void TheSameRole_AlwaysHangsTheSameWay()
        {
            RoleBoardPlan _a = RoleBoardLayout.For(new[] { 5, 2, 4 }, Width, Height), _b = RoleBoardLayout.For(new[] { 5, 2, 4 }, Width, Height);
            for (int _i = 0; _i < _a.Prints.Length; _i++)
            {
                Assert.AreEqual(_a.Prints[_i].Tilt, _b.Prints[_i].Tilt);
                Assert.Less(System.Math.Abs(_a.Prints[_i].Tilt), 8f, "a little crooked, not thrown there");
            }
        }

        [Test]
        public void NoRole_NothingToHang()
        {
            RoleBoardPlan _plan = RoleBoardLayout.For(new int[0], Width, Height);
            Assert.IsEmpty(_plan.Prints);
            Assert.IsEmpty(_plan.Badges);
        }
    }
}
