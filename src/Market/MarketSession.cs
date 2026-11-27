using System;
using System.Collections.ObjectModel;

namespace BawsaqOffline
{
    public sealed class MarketSession : IDisposable
    {
        private readonly MarketStore store;
        private MarketState state;

        private MarketSession(MarketStore store, MarketState state)
        {
            this.store = store;
            this.state = state;
        }

        public static MarketSession Open(string directory)
        {
            var store = new MarketStore(directory);
            try
            {
                return new MarketSession(store, store.Load());
            }
            catch
            {
                store.Dispose();
                throw;
            }
        }

        public ReadOnlyCollection<HistoryClose> History
        {
            get { return state.History.AsReadOnly(); }
        }

        public int BasePrice(int company) { return Market.BasePrice(state, company); }
        public int Price(int company) { return Market.Price(state, company); }
        public long Cash(Protagonist player) { return state.Accounts[(int)player].Cash; }
        public int Shares(Protagonist player, int company) { return state.Accounts[(int)player].Shares[company]; }

        public long PositionValue(Protagonist player)
        {
            long value = 0;
            for (int company = 0; company < Companies.All.Count; company++)
                value += (long)Shares(player, company) * Price(company);
            return value;
        }

        public void Observe(DateTime gameTime)
        {
            if (gameTime.Ticks / MarketState.TicksPerSlot == state.ObservedSlot)
                return;

            var next = state.Copy();
            if (Market.Observe(next, gameTime))
                Commit(next);
        }

        public string Trade(Protagonist player, int company, int shares, bool buy)
        {
            var next = state.Copy();
            string error = Market.Trade(next, player, company, shares, buy);
            if (error == null)
                Commit(next);
            return error;
        }

        public bool HasRecorded(StoryEvent storyEvent)
        {
            return state.EventStarts[(int)storyEvent] >= 0;
        }

        public bool RecordStoryEvent(StoryEvent storyEvent)
        {
            int index = (int)storyEvent;
            if (index < 0 || index >= state.EventStarts.Length)
                throw new ArgumentOutOfRangeException("storyEvent");
            if (state.ObservedSlot < 0 || HasRecorded(storyEvent))
                return false;

            var next = state.Copy();
            next.EventStarts[index] = state.Sequence;
            Commit(next);
            return true;
        }

        private void Commit(MarketState next)
        {
            store.Save(next);
            state = next;
        }

        public void Dispose()
        {
            store.Dispose();
        }
    }
}
