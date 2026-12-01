using System;

namespace BawsaqOffline
{
    internal sealed class PhoneQuoteFrame
    {
        // Enhanced 1.0.1013.20 appinternet dispatches HUD website 4 to BAWSAQ and 7 to LCN.
        private const int BawsaqWebsite = 4;

        internal readonly Company Company;
        internal readonly int? StoryCash;
        internal readonly EnhancedStockState NativeState;
        internal string DisplayTicker { get { return Company.Ticker == "BF" ? "BFA" : Company.Ticker; } }
        internal readonly int Cents;
        internal readonly float[] Samples;
        internal readonly int RecordedSamples;
        internal bool CanTrade { get { return StoryCash.HasValue && NativeState.Shares.HasValue && NativeState.Multiplier.HasValue; } }
        internal readonly double High;
        internal readonly double Low;
        internal readonly double Average;
        internal double Change { get { return Cents / 100d - Average; } }
        internal double ChangePercent { get { return Change / Average * 100d; } }

        private PhoneQuoteFrame(Company company, int? storyCash, EnhancedStockState nativeState,
            int baseCents, float[] samples, int recordedSamples)
        {
            Company = company;
            StoryCash = storyCash;
            NativeState = nativeState;
            Cents = Math.Max(1, (int)Math.Floor(baseCents * (double)nativeState.Multiplier.GetValueOrDefault(1f)));
            Samples = samples;
            RecordedSamples = recordedSamples;

            double current = Cents / 100d;
            double total = current;
            High = current;
            Low = current;
            foreach (float sample in samples)
            {
                High = Math.Max(High, sample);
                Low = Math.Min(Low, sample);
                total += sample;
            }
            // The browser includes the current quote with the five history samples.
            Average = total / (samples.Length + 1);
        }

        internal static bool ShouldShow(bool storyReady, bool browserOpen, int websiteId)
        {
            return storyReady && browserOpen && websiteId == BawsaqWebsite;
        }

        internal static int StepCompany(int index, int step)
        {
            int count = Companies.All.Count;
            return ((index + step) % count + count) % count;
        }

        internal static PhoneQuoteFrame Read(NativeQuoteFeed feed, int companyIndex, int? storyCash,
            EnhancedStockState nativeState = default(EnhancedStockState))
        {
            if (companyIndex < 0 || companyIndex >= Companies.All.Count)
                return null;
            Company company = Companies.All[companyIndex];
            int cents;
            if (!feed.TryGetBasePrice(company.Ticker, out cents))
                return null;

            var samples = new float[NativeQuoteFeed.ChartSampleCount];
            int recordedSamples = 0;
            for (int index = 0; index < samples.Length; index++)
            {
                if (!feed.TryGetChartSample(company.Ticker, index, out samples[index]))
                    return null;
                DateTime time;
                int close;
                if (feed.TryGetClose(company.Ticker, index, out time, out close))
                    recordedSamples++;
            }
            return new PhoneQuoteFrame(company, storyCash, nativeState, cents, samples, recordedSamples);
        }

        internal static float MovieMoney(int cents)
        {
            float dollars = (float)(cents / 100d);
            if ((double)dollars * 100d >= cents)
                return dollars;

            // The movie truncates display values. Advance one float if precision dropped below the cent.
            int bits = BitConverter.ToInt32(BitConverter.GetBytes(dollars), 0);
            return BitConverter.ToSingle(BitConverter.GetBytes(bits + (cents > 0 ? 1 : -1)), 0);
        }
    }
}
