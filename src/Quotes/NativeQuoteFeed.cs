using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;

namespace BawsaqOffline
{
    // The game adapter owns the feed on its script thread. Prices are integer cents before game modifiers.
    public sealed class NativeQuoteFeed : IDisposable
    {
        public const int ChartSampleCount = 5;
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
            var store = new SnapshotStore<State>(directory, "native-quotes-reference", State.Create,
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
            QuoteSeries.Observe(ref next.ObservedSlot, gameTime, next.Advance, NativeQuoteMarket.MaxCatchUpSteps);
            store.Save(next);
            state = next;
        }

        public bool TryGetBasePrice(string ticker, out int cents)
        {
            return TryGetBasePrice(NativeQuoteMarket.CompanyIndex(ticker), out cents);
        }

        public bool TryGetBasePrice(uint statHash, out int cents)
        {
            return TryGetBasePrice(EnhancedStockStats.CompanyIndex(statHash), out cents);
        }

        private bool TryGetBasePrice(int company, out int cents)
        {
            cents = 0;
            if (company < 0)
                return false;

            cents = state.Prices[company];
            return true;
        }

        // An age of zero selects the most recently recorded close. Missing samples remain missing.
        public bool TryGetClose(string ticker, int age, out DateTime gameTime, out int cents)
        {
            gameTime = default(DateTime);
            cents = 0;
            int company = NativeQuoteMarket.CompanyIndex(ticker);
            if (company < 0 || age < 0 || age >= state.Closes.Count)
                return false;

            Close close = state.Closes[state.Closes.Count - 1 - age];
            gameTime = new DateTime(close.Slot * QuoteSeries.TicksPerSlot);
            cents = close.Prices[company];
            return true;
        }

        // Chart indices are oldest first. Until five closes have been observed, use the reference baseline.
        public bool TryGetChartSample(string ticker, int index, out float dollars)
        {
            return TryGetChartSample(NativeQuoteMarket.CompanyIndex(ticker), index, out dollars);
        }

        public bool TryGetChartSample(uint statHash, int index, out float dollars)
        {
            return TryGetChartSample(EnhancedStockStats.CompanyIndex(statHash), index, out dollars);
        }

        private bool TryGetChartSample(int company, int index, out float dollars)
        {
            dollars = 0f;
            if (company < 0 || index < 0 || index >= ChartSampleCount)
                return false;

            dollars = ChartSample(company, index);
            return true;
        }

        private float ChartSample(int company, int index)
        {
            int close = state.Closes.Count - ChartSampleCount + index;
            return close >= 0 ? state.Closes[close].Prices[company] / 100f :
                NativeQuoteMarket.ForCompany(company).SeededClose;
        }

        public bool TryGetSummary(string ticker, int displayedPriceCents, out NativeQuoteSummary summary)
        {
            summary = default(NativeQuoteSummary);
            int company = NativeQuoteMarket.CompanyIndex(ticker);
            if (company < 0 || displayedPriceCents <= 0)
                return false;

            float displayed = displayedPriceCents / 100f;
            float basePrice = state.Prices[company] / 100f;
            float high = Math.Max(basePrice, displayed);
            float low = Math.Min(basePrice, displayed);
            float sum = 0f;
            for (int index = 0; index < ChartSampleCount; index++)
            {
                float sample = ChartSample(company, index);
                high = Math.Max(high, sample);
                low = Math.Min(low, sample);
                sum += sample;
            }

            float average = sum / ChartSampleCount;
            float change = displayed - average;
            summary = new NativeQuoteSummary(high, low, change, change / average * 100f);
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
            [DataMember(IsRequired = true)] public int[] Prices;
            [DataMember(IsRequired = true)] public float[] Anchors;
            [DataMember(IsRequired = true)] public List<Close> Closes = new List<Close>();

            public static State Create()
            {
                int count = Companies.All.Count;
                var state = new State { Prices = new int[count], Anchors = new float[count] };
                for (int company = 0; company < count; company++)
                {
                    NativeQuoteMarket.Reference entry = NativeQuoteMarket.ForCompany(company);
                    state.Prices[company] = entry.OpeningCents;
                    state.Anchors[company] = entry.OpeningDollars;
                }
                return state;
            }

            public State Copy()
            {
                var copy = (State)MemberwiseClone();
                copy.Prices = (int[])Prices.Clone();
                copy.Anchors = (float[])Anchors.Clone();
                copy.Closes = new List<Close>(Closes);
                return copy;
            }

            public void Advance(long slot)
            {
                for (int company = 0; company < Prices.Length; company++)
                    NativeQuoteMarket.Advance(company, ref Prices[company], ref Anchors[company], ref RandomState);
                if (slot % MarketRules.HistoryEverySteps != 0)
                    return;

                if (Closes.Count == MarketRules.HistoryLimit)
                    Closes.RemoveAt(0);
                Closes.Add(new Close { Slot = slot, Prices = (int[])Prices.Clone() });
            }

            public void Validate()
            {
                if (Version != 1 || ObservedSlot < -1 || ObservedSlot > QuoteSeries.LastPossibleSlot ||
                    RandomState == 0 || Prices == null || Prices.Length != Companies.All.Count ||
                    Anchors == null || Anchors.Length != Companies.All.Count ||
                    Closes == null || Closes.Count > MarketRules.HistoryLimit)
                    throw new InvalidDataException("Invalid native quote snapshot.");

                for (int company = 0; company < Prices.Length; company++)
                {
                    NativeQuoteMarket.Reference entry = NativeQuoteMarket.ForCompany(company);
                    if (Prices[company] < entry.MinimumCents || Prices[company] > entry.MaximumCents ||
                        !(Anchors[company] >= entry.MinimumAnchor && Anchors[company] <= entry.MaximumAnchor))
                        throw new InvalidDataException("Invalid native quote price or anchor.");
                }

                foreach (Close close in Closes)
                {
                    if (close == null || close.Slot < 0 || close.Slot > QuoteSeries.LastPossibleSlot ||
                        close.Slot % MarketRules.HistoryEverySteps != 0 || close.Prices == null ||
                        close.Prices.Length != Companies.All.Count)
                        throw new InvalidDataException("Invalid native quote close.");

                    for (int company = 0; company < close.Prices.Length; company++)
                    {
                        NativeQuoteMarket.Reference entry = NativeQuoteMarket.ForCompany(company);
                        if (close.Prices[company] < entry.MinimumCents || close.Prices[company] > entry.MaximumCents)
                            throw new InvalidDataException("Native close outside its base band.");
                    }
                }
            }
        }
    }

    public struct NativeQuoteSummary
    {
        public readonly float High;
        public readonly float Low;
        public readonly float AverageChange;
        public readonly float AverageChangePercent;

        internal NativeQuoteSummary(float high, float low, float averageChange, float averageChangePercent)
        {
            High = high;
            Low = low;
            AverageChange = averageChange;
            AverageChangePercent = averageChangePercent;
        }
    }
}
