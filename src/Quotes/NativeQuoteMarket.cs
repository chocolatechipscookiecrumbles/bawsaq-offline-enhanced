using System;
using System.Collections.Generic;

namespace BawsaqOffline
{
    internal static class NativeQuoteMarket
    {
        internal const int MaxCatchUpSteps = 64;
        private const double AnchorVolatility = .002;
        private const double AnchorReversion = .001;
        private const double PriceReversion = .02;

        // Opening values and market parameters from Fix BAWSAQ Offline 1.0.0, MIT, © 2026 omesis-sec.
        // The author reports these opening values from the April 2026 BAWSAQ listing.
        private static readonly Dictionary<string, Reference> Listing = new Dictionary<string, Reference>
        {
            { "AMU", new Reference(78148, -0.1532f, 0) },
            { "BDG", new Reference(29776, -0.6832f, 1) },
            { "BET", new Reference(58398, -0.2250f, 43) },
            { "BF", new Reference(21027, -0.5850f, 3) },
            { "BIN", new Reference(62178, 0.7950f, 4) },
            { "BLE", new Reference(21977, 0.6901f, 6) },
            { "BRU", new Reference(27764, 0.2025f, 7) },
            { "BTR", new Reference(603, 0.0689f, 5) },
            { "CNT", new Reference(6090, 0.2112f, 8) },
            { "CRE", new Reference(9869, 0.7718f, 9) },
            { "DGP", new Reference(375154, -0.0625f, 10) },
            { "EYE", new Reference(675, -0.0348f, 46) },
            { "FAC", new Reference(623, 0.1007f, 12) },
            { "FRT", new Reference(1231, 0.1092f, 15) },
            { "GOT", new Reference(16207, 0.1825f, 45) },
            { "HAL", new Reference(3372, -0.1984f, 77) },
            { "HVY", new Reference(9972, -0.0325f, 71) },
            { "LSC", new Reference(355995, 0.2650f, 20) },
            { "LST", new Reference(12770, 0.1540f, 21) },
            { "LTD", new Reference(24483, 0.2725f, 22) },
            { "MAI", new Reference(21671, 0.1533f, 23) },
            { "PIS", new Reference(14555, -0.0123f, 27) },
            { "PMP", new Reference(386235, 0.1725f, 44) },
            { "PON", new Reference(368201, -0.0525f, 28) },
            { "RON", new Reference(22861, 0.7125f, 30) },
            { "SHK", new Reference(29948, -0.0849f, 42) },
            { "SHR", new Reference(384670, -0.3150f, 76) },
            { "SHT", new Reference(18377, -0.4988f, 31) },
            { "SPU", new Reference(24708, 0.1491f, 32) },
            { "SUB", new Reference(387809, -0.6150f, 25) },
            { "TNK", new Reference(33164, 0.5325f, 33) },
            { "UMA", new Reference(28545, 0.8325f, 35) },
            { "VAP", new Reference(16164, 0.6420f, 36) },
            { "VOM", new Reference(381742, -0.1425f, 37) },
            { "WAP", new Reference(22178, 0.1420f, 11) },
            { "WIW", new Reference(21861, 0.1825f, 34) },
            { "WIZ", new Reference(3209, 0.1346f, 39) },
            { "WZL", new Reference(24558, 0.3225f, 38) },
            { "ZIT", new Reference(19833, -0.1544f, 41) },
        };

        private static readonly Reference[] ByCompany = Array.ConvertAll(
            new List<Company>(Companies.All).ToArray(), company => Listing[company.Ticker]);

        internal static int CompanyIndex(string ticker)
        {
            return Companies.IndexOf(string.Equals(ticker, "BFA", StringComparison.OrdinalIgnoreCase) ? "BF" : ticker);
        }

        internal static Reference ForCompany(int company)
        {
            return ByCompany[company];
        }

        internal static void Advance(int company, ref int cents, ref float anchor, ref uint random)
        {
            Reference reference = ForCompany(company);
            double nextAnchor = anchor * Math.Exp(AnchorVolatility * Gaussian(ref random) +
                AnchorReversion * Math.Log((double)reference.OpeningDollars / anchor));
            anchor = (float)Math.Min(reference.MaximumAnchor, Math.Max(reference.MinimumAnchor, nextAnchor));

            double nextCents = cents * Math.Exp(PriceReversion * Math.Log(anchor / (cents / 100d)) +
                reference.Volatility * Gaussian(ref random));
            double bounded = Math.Min(reference.OpeningCents * 4d,
                Math.Max(reference.OpeningCents / 4d, nextCents));
            cents = (int)Math.Round(bounded);
        }

        private static double Gaussian(ref uint random)
        {
            const double divisor = 4294967296d;
            double radius = Math.Sqrt(-2d * Math.Log(1d - QuoteSeries.NextRandom(ref random) / divisor));
            double angle = 2d * Math.PI * (QuoteSeries.NextRandom(ref random) / divisor);
            return radius * Math.Cos(angle);
        }

        internal struct Reference
        {
            internal readonly int OpeningCents;
            internal readonly double Volatility;
            private readonly float openingChange;

            internal Reference(int openingCents, float openingChange, int legacyListingIndex)
            {
                OpeningCents = openingCents;
                this.openingChange = openingChange;
                // The listing index only distinguishes volatility tiers; it is never used as a game address.
                Volatility = openingCents < 1500 ? .008 : openingCents < 10000 ? .005 :
                    .003 + .0005 * (legacyListingIndex % 3);
            }

            internal float OpeningDollars { get { return OpeningCents / 100f; } }
            internal float SeededClose { get { return OpeningDollars - openingChange; } }
            internal int MinimumCents { get { return (int)Math.Round(OpeningCents / 4d); } }
            internal int MaximumCents { get { return OpeningCents * 4; } }
            internal float MinimumAnchor { get { return OpeningDollars * .5f; } }
            internal float MaximumAnchor { get { return OpeningDollars * 2f; } }
        }
    }
}
