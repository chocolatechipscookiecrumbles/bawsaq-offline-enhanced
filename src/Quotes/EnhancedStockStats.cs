using System.Collections.Generic;

namespace BawsaqOffline
{
    internal static class EnhancedStockStats
    {
        private static readonly Dictionary<uint, int> CompanyByStat = BuildMap();

        internal static int CompanyIndex(uint statHash)
        {
            int company;
            return CompanyByStat.TryGetValue(statHash, out company) ? company : -1;
        }

        private static Dictionary<uint, int> BuildMap()
        {
            // The 1.0.1013.20 stock controller names three stats differently from the feed's tickers.
            var statNames = new Dictionary<string, string>
            {
                { "BF", "BFA" }, { "BET", "MOL" }, { "SUB", "PKW" }
            };
            var companies = new Dictionary<uint, int>();
            for (int company = 0; company < Companies.All.Count; company++)
            {
                string ticker = Companies.All[company].Ticker;
                string name;
                if (!statNames.TryGetValue(ticker, out name))
                    name = ticker;
                companies.Add(HashName("sm_price_" + name.ToLowerInvariant()), company);
            }
            return companies;
        }

        private static uint HashName(string name)
        {
            // GTA's Jenkins one-at-a-time hash for ASCII stat names.
            unchecked
            {
                uint hash = 0;
                foreach (char character in name)
                {
                    hash += character;
                    hash += hash << 10;
                    hash ^= hash >> 6;
                }
                hash += hash << 3;
                hash ^= hash >> 11;
                return hash + (hash << 15);
            }
        }
    }
}
