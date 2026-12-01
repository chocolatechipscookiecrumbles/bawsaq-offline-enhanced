namespace BawsaqOffline
{
    internal sealed class PhoneQuoteFrame
    {
        // Enhanced 1.0.1013.20 appinternet dispatches HUD website 4 to BAWSAQ and 7 to LCN.
        private const int BawsaqWebsite = 4;
        internal const string Ticker = "AMU";

        internal readonly int Cents;
        internal readonly float[] Samples;

        private PhoneQuoteFrame(int cents, float[] samples)
        {
            Cents = cents;
            Samples = samples;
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
            for (int index = 0; index < samples.Length; index++)
            {
                if (!feed.TryGetChartSample(Ticker, index, out samples[index]))
                    return null;
            }
            return new PhoneQuoteFrame(cents, samples);
        }
    }
}
