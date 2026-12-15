using NUnit.Framework;
using TheEmptying.Core.Timekeeping;

namespace TheEmptying.Tests.EditMode.Timekeeping
{
    public class TickRateCalculatorTests
    {
        /// <summary>R29: 1x/2x/3x are each their own "game minutes per real second" placeholder (1, 15, 30), converted to ticks through the fixed 10-ticks-per-game-minute clock.</summary>
        [Test]
        public void TicksPerRealSecond_MatchesEachSpeedsGameMinutesMapping()
        {
            Assert.AreEqual(10.0, TickRateCalculator.TicksPerRealSecond(1), 0.0001, "1x: 1 game minute per real second.");
            Assert.AreEqual(150.0, TickRateCalculator.TicksPerRealSecond(15), 0.0001, "2x: 15 game minutes per real second.");
            Assert.AreEqual(300.0, TickRateCalculator.TicksPerRealSecond(30), 0.0001, "3x: 30 game minutes per real second.");
        }

        [Test]
        public void TicksPerRealSecond_ZeroOrBelow_IsZero()
        {
            Assert.AreEqual(0.0, TickRateCalculator.TicksPerRealSecond(0), 0.0001);
            Assert.AreEqual(0.0, TickRateCalculator.TicksPerRealSecond(-5), 0.0001);
        }

        [Test]
        public void TicksToRun_ConsumesExactTimeAndCarriesLeftover()
        {
            int ticks = TickRateCalculator.TicksToRun(0.12, 20.0, out double leftover);

            Assert.AreEqual(2, ticks);
            Assert.AreEqual(0.02, leftover, 0.0001);
        }

        [Test]
        public void TicksToRun_NoTicksPerRealSecond_ReturnsZeroAndKeepsAccumulatedTime()
        {
            int ticks = TickRateCalculator.TicksToRun(5.0, 0.0, out double leftover);

            Assert.AreEqual(0, ticks);
            Assert.AreEqual(5.0, leftover, 0.0001);
        }

        [Test]
        public void ResolveLeftover_AllDueTicksRan_KeepsTheNormalLeftover()
        {
            double leftover = TickRateCalculator.ResolveLeftover(0.02, 5, 5);

            Assert.AreEqual(0.02, leftover, 0.0001);
        }

        /// <summary>R29: the honest speed limit - a frame whose time budget cuts ticks short drops the undone backlog instead of queuing it for the next frame.</summary>
        [Test]
        public void ResolveLeftover_BudgetCutTicksShort_DropsTheBacklogInsteadOfQueuingIt()
        {
            double leftover = TickRateCalculator.ResolveLeftover(0.02, 300, 150);

            Assert.AreEqual(0.0, leftover, 0.0001);
        }

        [Test]
        public void ResolveLeftover_NoTicksWereDue_KeepsTheNormalLeftover()
        {
            double leftover = TickRateCalculator.ResolveLeftover(1.5, 0, 0);

            Assert.AreEqual(1.5, leftover, 0.0001);
        }
    }
}
