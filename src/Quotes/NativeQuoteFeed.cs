using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
                State loaded = store.Load();
                loaded.NormalizeHistory();
                return new NativeQuoteFeed(store, loaded);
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
            long slot = gameTime.Ticks / QuoteSeries.TicksPerSlot;
            if (slot == state.ObservedSlot)
                return;

            State next = state.Copy();
            next.Observe(gameTime, slot);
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
            int count = state.VisibleCloseCount;
            if (company < 0 || age < 0 || age >= count)
                return false;

            Close close = state.Closes[count - 1 - age];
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
            int close = state.VisibleCloseCount - ChartSampleCount + index;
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
        private sealed class QuoteCheckpoint
        {
            [DataMember(IsRequired = true)] public long Slot;
            [DataMember(IsRequired = true)] public uint RandomState;
            [DataMember(IsRequired = true)] public int[] Prices;
            [DataMember(IsRequired = true)] public float[] Anchors;
        }

        [DataContract]
        private sealed class State
        {
            private const int CheckpointLimit = 2 * 24 * 2 + 1;

            [DataMember(IsRequired = true)] public int Version = 1;
            [DataMember(IsRequired = true)] public long ObservedSlot = -1;
            [DataMember(IsRequired = true)] public uint RandomState = MarketRules.InitialSeed;
            [DataMember(IsRequired = true)] public int[] Prices;
            [DataMember(IsRequired = true)] public float[] Anchors;
            [DataMember(IsRequired = true)] public List<Close> Closes = new List<Close>();
            [DataMember(EmitDefaultValue = false)] public List<QuoteCheckpoint> Checkpoints;

            public int VisibleCloseCount { get { return Closes.FindLastIndex(close => close.Slot <= ObservedSlot) + 1; } }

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
                copy.Checkpoints = new List<QuoteCheckpoint>(Checkpoints);
                return copy;
            }

            public void NormalizeHistory()
            {
                if (Checkpoints != null)
                    return;
                Checkpoints = new List<QuoteCheckpoint>();
                // Older snapshots appended a second closing price when the clock repeated.
                Closes = Closes.Where(close => close.Slot <= ObservedSlot)
                    .GroupBy(close => close.Slot).Select(group => group.Last())
                    .OrderBy(close => close.Slot).ToList();
            }

            public void Observe(DateTime gameTime, long slot)
            {
                Remember(ObservedSlot);
                if (Restore(slot))
                {
                    ObservedSlot = slot;
                    return;
                }

                if (slot < ObservedSlot)
                {
                    // An older slot without a saved quote starts from the current base prices.
                    Checkpoints.Clear();
                    Closes.RemoveAll(close => close.Slot > slot);
                }

                QuoteSeries.Observe(ref ObservedSlot, gameTime, Advance, NativeQuoteMarket.MaxCatchUpSteps);
                Remember(slot);
            }

            private bool Restore(long slot)
            {
                QuoteCheckpoint point = Checkpoints.Find(candidate => candidate.Slot == slot);
                if (point == null)
                    return false;
                Prices = (int[])point.Prices.Clone();
                Anchors = (float[])point.Anchors.Clone();
                RandomState = point.RandomState;
                return true;
            }

            private void Remember(long slot)
            {
                if (slot < 0)
                    return;

                long newestSlot = Checkpoints.Count == 0 ? slot : Math.Max(slot, Checkpoints[Checkpoints.Count - 1].Slot);
                long oldestSlot = newestSlot - CheckpointLimit + 1;
                if (slot < oldestSlot)
                    return;
                int index = Checkpoints.FindIndex(point => point.Slot >= slot);
                if (index >= 0 && Checkpoints[index].Slot == slot)
                    return;
                Checkpoints.Insert(index < 0 ? Checkpoints.Count : index, new QuoteCheckpoint
                {
                    Slot = slot, RandomState = RandomState, Prices = (int[])Prices.Clone(), Anchors = (float[])Anchors.Clone()
                });
                Checkpoints.RemoveAll(point => point.Slot < oldestSlot);
            }

            private void Advance(long slot)
            {
                if (Restore(slot))
                    return;

                for (int company = 0; company < Prices.Length; company++)
                    NativeQuoteMarket.Advance(company, ref Prices[company], ref Anchors[company], ref RandomState);
                Remember(slot);
                if (slot % MarketRules.HistoryEverySteps != 0)
                    return;

                int index = Closes.FindLastIndex(close => close.Slot <= slot) + 1;
                if (index > 0 && Closes[index - 1].Slot == slot)
                    Closes[index - 1] = new Close { Slot = slot, Prices = (int[])Prices.Clone() };
                else
                    Closes.Insert(index, new Close { Slot = slot, Prices = (int[])Prices.Clone() });
                if (Closes.Count > MarketRules.HistoryLimit)
                    Closes.RemoveAt(0);
            }

            public void Validate()
            {
                if (Version != 1 || ObservedSlot < -1 || ObservedSlot > QuoteSeries.LastPossibleSlot ||
                    RandomState == 0 || Closes == null || Closes.Count > MarketRules.HistoryLimit ||
                    (Checkpoints != null && Checkpoints.Count > CheckpointLimit))
                    throw new InvalidDataException("Invalid native quote snapshot.");

                ValidatePrices(Prices, Anchors);
                if (Checkpoints != null)
                {
                    long previousSlot = -1;
                    foreach (QuoteCheckpoint point in Checkpoints)
                    {
                        if (point == null || point.Slot <= previousSlot || point.Slot > QuoteSeries.LastPossibleSlot ||
                            point.RandomState == 0)
                            throw new InvalidDataException("Invalid recent quote checkpoint.");
                        ValidatePrices(point.Prices, point.Anchors);
                        previousSlot = point.Slot;
                    }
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

            private static void ValidatePrices(int[] prices, float[] anchors)
            {
                if (prices == null || prices.Length != Companies.All.Count ||
                    anchors == null || anchors.Length != Companies.All.Count)
                    throw new InvalidDataException("Invalid native quote arrays.");
                for (int company = 0; company < prices.Length; company++)
                {
                    NativeQuoteMarket.Reference entry = NativeQuoteMarket.ForCompany(company);
                    if (prices[company] < entry.MinimumCents || prices[company] > entry.MaximumCents ||
                        !(anchors[company] >= entry.MinimumAnchor && anchors[company] <= entry.MaximumAnchor))
                        throw new InvalidDataException("Invalid native quote price or anchor.");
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
