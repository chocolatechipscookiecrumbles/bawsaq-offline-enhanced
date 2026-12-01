using System;

namespace BawsaqOffline
{
    internal sealed class PhoneQuoteFrame
    {
        // Enhanced 1.0.1013.20 appinternet dispatches HUD website 4 to BAWSAQ and 7 to LCN.
        private const int BawsaqWebsite = 4;
        internal const string Ticker = "AMU";

        internal readonly int Cents;
        internal readonly float[] Samples;
        internal readonly int RecordedSamples;
        internal readonly double High;
        internal readonly double Low;
        internal readonly double Average;
        internal double Change { get { return Cents / 100d - Average; } }
        internal double ChangePercent { get { return Change / Average * 100d; } }

        private PhoneQuoteFrame(int cents, float[] samples, int recordedSamples)
        {
            Cents = cents;
            Samples = samples;
            RecordedSamples = recordedSamples;

            double current = cents / 100d;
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

        internal static PhoneQuoteFrame Read(NativeQuoteFeed feed)
        {
            int cents;
            if (!feed.TryGetBasePrice(Ticker, out cents))
                return null;

            var samples = new float[NativeQuoteFeed.ChartSampleCount];
            int recordedSamples = 0;
            for (int index = 0; index < samples.Length; index++)
            {
                if (!feed.TryGetChartSample(Ticker, index, out samples[index]))
                    return null;
                DateTime time;
                int close;
                if (feed.TryGetClose(Ticker, index, out time, out close))
                    recordedSamples++;
            }
            return new PhoneQuoteFrame(cents, samples, recordedSamples);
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
