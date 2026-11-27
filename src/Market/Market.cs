using System;

namespace BawsaqOffline
{
    internal static class Market
    {
        private const int BasisPoints = 10000;
        private static readonly int Betta = Companies.IndexOf("BET");
        private static readonly int Fruit = Companies.IndexOf("FRT");
        private static readonly int Facade = Companies.IndexOf("FAC");
        private static readonly int Vapid = Companies.IndexOf("VAP");

        public static bool Observe(MarketState state, DateTime gameTime)
        {
            long slot = gameTime.Ticks / MarketState.TicksPerSlot;
            if (state.ObservedSlot == slot)
                return false;
            if (state.ObservedSlot < 0 || slot < state.ObservedSlot)
            {
                // Loading an older Story Mode save moves the clock, while the market keeps its state.
                state.ObservedSlot = slot;
                return true;
            }

            long first = Math.Max(state.ObservedSlot + 1, slot - MarketRules.MaxCatchUpSteps + 1);
            for (long step = first; step <= slot; step++)
            {
                state.Sequence++;
                UpdatePrices(state);
                if (step % MarketRules.HistoryEverySteps == 0)
                    RecordClose(state, step);
            }
            state.ObservedSlot = slot;
            return true;
        }

        private static void UpdatePrices(MarketState state)
        {
            for (int company = 0; company < state.Offsets.Length; company++)
            {
                int previous = state.Offsets[company];
                int pull = -Math.Sign(previous) * ((Math.Abs(previous) + 9) / 10);
                int volatility = Companies.All[company].OpeningCents < 2500 ? 85 : 55;
                int shock = (int)(NextRandom(state) % (uint)(2 * volatility + 1)) - volatility;
                state.Offsets[company] = Math.Max(-MarketRules.BaseBandBasisPoints,
                    Math.Min(MarketRules.BaseBandBasisPoints, previous + pull + shock));
            }
        }

        private static uint NextRandom(MarketState state)
        {
            uint value = state.RandomState;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            state.RandomState = value;
            return value;
        }

        private static void RecordClose(MarketState state, long slot)
        {
            var prices = new int[Companies.All.Count];
            for (int company = 0; company < prices.Length; company++)
                prices[company] = Price(state, company);

            if (state.History.Count == MarketRules.HistoryLimit)
                state.History.RemoveAt(0);
            state.History.Add(new HistoryClose { Slot = slot, Sequence = state.Sequence, Prices = prices });
        }

        public static int BasePrice(MarketState state, int company)
        {
            return Scale(Companies.All[company].OpeningCents, state.Offsets[company]);
        }

        public static int Price(MarketState state, int company)
        {
            int effect = 0;
            if (company == Betta)
                effect = EventEffect(state, StoryEvent.Hotel, 5000, 32, 144);
            else if (company == Fruit)
                effect = EventEffect(state, StoryEvent.Vice, 2500, 16, 96);
            else if (company == Facade)
                effect = EventEffect(state, StoryEvent.Vice, -2500, 16, 96);
            else if (company == Vapid)
                effect = EventEffect(state, StoryEvent.Bus, -5000, 0, 96);

            return Scale(BasePrice(state, company), effect);
        }

        private static int EventEffect(MarketState state, StoryEvent storyEvent, int peak, int rise, int recovery)
        {
            long start = state.EventStarts[(int)storyEvent];
            if (start < 0)
                return 0;

            long elapsed = state.Sequence - start;
            if (elapsed < rise)
                return (int)(peak * elapsed / rise);
            if (elapsed >= rise + recovery)
                return 0;
            return (int)(peak * (rise + recovery - elapsed) / recovery);
        }

        private static int Scale(int price, int offset)
        {
            return Math.Max(1, (price * (BasisPoints + offset) + BasisPoints / 2) / BasisPoints);
        }

        public static string Trade(MarketState state, Protagonist protagonist, int company, int shares, bool buy)
        {
            int player = (int)protagonist;
            if (player < 0 || player >= state.Accounts.Length || company < 0 || company >= Companies.All.Count)
                return "Choose a valid account and company.";
            if (shares <= 0 || shares > MarketRules.MaxSharesPerCompany)
                return "Enter a valid share quantity.";

            Account account = state.Accounts[player];
            long amount = (long)Price(state, company) * shares;
            if (buy)
            {
                if (account.Cash < amount)
                    return "Insufficient trading balance.";
                if (shares > MarketRules.MaxSharesPerCompany - account.Shares[company])
                    return "Position limit reached.";

                account.Cash -= amount;
                account.Shares[company] += shares;
            }
            else
            {
                if (account.Shares[company] < shares)
                    return "Insufficient shares.";
                if (amount > MarketRules.MaxCashCents - account.Cash)
                    return "Balance limit reached.";

                account.Cash += amount;
                account.Shares[company] -= shares;
            }
            return null;
        }
    }
}
