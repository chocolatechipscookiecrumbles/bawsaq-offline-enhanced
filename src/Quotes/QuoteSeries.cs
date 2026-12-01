using System;

namespace BawsaqOffline
{
    internal static class QuoteSeries
    {
        internal const long TicksPerSlot = TimeSpan.TicksPerMinute * MarketRules.MinutesPerStep;
        internal static readonly long LastPossibleSlot = DateTime.MaxValue.Ticks / TicksPerSlot;
        private const int BasisPoints = 10000;

        internal static bool Observe(ref long observedSlot, DateTime gameTime, Action<long> advance,
            int maxCatchUpSteps = MarketRules.MaxCatchUpSteps)
        {
            long slot = gameTime.Ticks / TicksPerSlot;
            if (slot == observedSlot)
                return false;

            if (observedSlot >= 0 && slot > observedSlot)
            {
                long first = Math.Max(observedSlot + 1, slot - maxCatchUpSteps + 1);
                for (long step = first; step <= slot; step++)
                    advance(step);
            }

            observedSlot = slot;
            return true;
        }

        internal static void Advance(int[] offsets, ref uint randomState)
        {
            for (int company = 0; company < offsets.Length; company++)
            {
                int previous = offsets[company];
                int pull = -Math.Sign(previous) * ((Math.Abs(previous) + 9) / 10);
                int volatility = Companies.All[company].OpeningCents < 2500 ? 85 : 55;
                int shock = (int)(NextRandom(ref randomState) % (uint)(2 * volatility + 1)) - volatility;
                offsets[company] = Math.Max(-MarketRules.BaseBandBasisPoints,
                    Math.Min(MarketRules.BaseBandBasisPoints, previous + pull + shock));
            }
        }

        internal static uint NextRandom(ref uint randomState)
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return randomState;
        }

        internal static int BasePrice(int[] offsets, int company)
        {
            return Scale(Companies.All[company].OpeningCents, offsets[company]);
        }

        internal static int Scale(int price, int offset)
        {
            return Math.Max(1, (price * (BasisPoints + offset) + BasisPoints / 2) / BasisPoints);
        }
    }
}
