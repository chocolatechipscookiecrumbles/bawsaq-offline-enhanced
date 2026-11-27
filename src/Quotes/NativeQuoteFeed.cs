using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;

namespace BawsaqOffline
{
    // The game adapter owns the feed on its script thread. Prices are integer cents before game modifiers.
    public sealed class NativeQuoteFeed : IDisposable
    {
        private readonly SnapshotStore<State> store;
        private State state;
        private bool disposed;

        private NativeQuoteFeed(SnapshotStore<State> store, State state)
        {
            this.store = store;
            this.state = state;
        }

        public static NativeQuoteFeed Open(string directory)
        {
            var store = new SnapshotStore<State>(directory, "native-quotes", () => new State(),
                snapshot => snapshot.Validate());
            try
            {
                return new NativeQuoteFeed(store, store.Load());
            }
            catch
            {
                store.Dispose();
                throw;
            }
        }

        public void Observe(DateTime gameTime)
        {
            if (disposed)
                throw new ObjectDisposedException("NativeQuoteFeed");
            if (gameTime.Ticks / QuoteSeries.TicksPerSlot == state.ObservedSlot)
                return;

            State next = state.Copy();
            QuoteSeries.Observe(ref next.ObservedSlot, gameTime, next.Advance);
            store.Save(next);
            state = next;
        }

        public bool TryGetBasePrice(string ticker, out int cents)
        {
            cents = 0;
            int company = Companies.IndexOf(ticker);
            if (company < 0)
                return false;

            cents = QuoteSeries.BasePrice(state.Offsets, company);
            return true;
        }

        // An age of zero selects the most recently recorded close. Missing samples remain missing.
        public bool TryGetClose(string ticker, int age, out DateTime gameTime, out int cents)
        {
            gameTime = default(DateTime);
            cents = 0;
            int company = Companies.IndexOf(ticker);
            if (company < 0 || age < 0 || age >= state.Closes.Count)
                return false;

            Close close = state.Closes[state.Closes.Count - 1 - age];
            gameTime = new DateTime(close.Slot * QuoteSeries.TicksPerSlot);
            cents = close.Prices[company];
            return true;
        }

        public void Dispose()
        {
            disposed = true;
            store.Dispose();
        }

        [DataContract]
        private sealed class Close
        {
            [DataMember(IsRequired = true)] public long Slot;
            [DataMember(IsRequired = true)] public int[] Prices;
        }

        [DataContract]
        private sealed class State
        {
            [DataMember(IsRequired = true)] public int Version = 1;
            [DataMember(IsRequired = true)] public long ObservedSlot = -1;
            [DataMember(IsRequired = true)] public uint RandomState = MarketRules.InitialSeed;
            [DataMember(IsRequired = true)] public int[] Offsets = new int[Companies.All.Count];
            [DataMember(IsRequired = true)] public List<Close> Closes = new List<Close>();

            public State Copy()
            {
                var copy = (State)MemberwiseClone();
                copy.Offsets = (int[])Offsets.Clone();
                copy.Closes = new List<Close>(Closes);
                return copy;
            }

            public void Advance(long slot)
            {
                QuoteSeries.Advance(Offsets, ref RandomState);
                if (slot % MarketRules.HistoryEverySteps != 0)
                    return;

                var prices = new int[Offsets.Length];
                for (int company = 0; company < prices.Length; company++)
                    prices[company] = QuoteSeries.BasePrice(Offsets, company);

                if (Closes.Count == MarketRules.HistoryLimit)
                    Closes.RemoveAt(0);
                Closes.Add(new Close { Slot = slot, Prices = prices });
            }

            public void Validate()
            {
                if (Version != 1 || ObservedSlot < -1 || ObservedSlot > QuoteSeries.LastPossibleSlot ||
                    RandomState == 0 || Offsets == null || Offsets.Length != Companies.All.Count ||
                    Closes == null || Closes.Count > MarketRules.HistoryLimit)
                    throw new InvalidDataException("Invalid native quote snapshot.");

                int band = MarketRules.BaseBandBasisPoints;
                foreach (int offset in Offsets)
                {
                    if (offset < -band || offset > band)
                        throw new InvalidDataException("Invalid native quote offset.");
                }

                foreach (Close close in Closes)
                {
                    if (close == null || close.Slot < 0 || close.Slot > QuoteSeries.LastPossibleSlot ||
                        close.Slot % MarketRules.HistoryEverySteps != 0 || close.Prices == null ||
                        close.Prices.Length != Companies.All.Count)
                        throw new InvalidDataException("Invalid native quote close.");

                    for (int company = 0; company < close.Prices.Length; company++)
                    {
                        int opening = Companies.All[company].OpeningCents;
                        if (close.Prices[company] < QuoteSeries.Scale(opening, -band) ||
                            close.Prices[company] > QuoteSeries.Scale(opening, band))
                            throw new InvalidDataException("Native close outside its base band.");
                    }
                }
            }
        }
    }
}
