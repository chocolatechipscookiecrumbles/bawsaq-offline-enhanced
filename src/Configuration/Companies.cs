using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BawsaqOffline
{
    public sealed class Company
    {
        public readonly string Ticker;
        public readonly string Name;
        public readonly int OpeningCents;

        internal Company(string ticker, string name, int openingCents)
        {
            Ticker = ticker;
            Name = name;
            OpeningCents = openingCents;
        }
    }

    public static class Companies
    {
        // Stable order for snapshot format 1. Opening prices are synthetic game dollars.
        public static readonly ReadOnlyCollection<Company> All = Array.AsReadOnly(new[]
        {
            new Company("AMU", "Ammu-Nation", 4380),
            new Company("BDG", "Badger", 2810),
            new Company("BET", "Betta Pharmaceuticals", 4920),
            new Company("BF", "Burgerfahrzeug", 3690),
            new Company("BIN", "Binco", 1430),
            new Company("BLE", "Bleeter", 1770),
            new Company("BRU", "Brute", 3260),
            new Company("BTR", "BitterSweet", 2450),
            new Company("CNT", "CNT", 4130),
            new Company("CRE", "Crevis", 1280),
            new Company("DGP", "Daily Globe", 2360),
            new Company("EYE", "Eyefind", 5830),
            new Company("FAC", "Facade", 6040),
            new Company("FRT", "Fruit", 8420),
            new Company("GOT", "The Grain of Truth", 2140),
            new Company("HAL", "Hawk & Little", 2970),
            new Company("HVY", "HVY", 5370),
            new Company("LSC", "Los Santos Customs", 3820),
            new Company("LST", "Los Santos Transit", 1860),
            new Company("LTD", "LTD Gasoline", 4730),
            new Company("MAI", "Maibatsu", 5280),
            new Company("PIS", "Pisswasser", 3110),
            new Company("PMP", "Pump & Run Gymnasium", 1670),
            new Company("PON", "Ponsonbys", 4660),
            new Company("RON", "RON", 6740),
            new Company("SHK", "Shark", 1590),
            new Company("SHR", "Shrewsbury", 3340),
            new Company("SHT", "Schyster", 5640),
            new Company("SPU", "Sprunk", 5750),
            new Company("SUB", "Sub Urban", 3530),
            new Company("TNK", "Tinkle", 6040),
            new Company("UMA", "Ubermacht", 7280),
            new Company("VAP", "Vapid", 6130),
            new Company("VOM", "Vom Feuer", 3750),
            new Company("WAP", "Los Santos Department of Water & Power", 2840),
            new Company("WIW", "Wiwang", 2560),
            new Company("WIZ", "Whiz", 4480),
            new Company("WZL", "Weazel", 3780),
            new Company("ZIT", "ZiT", 920)
        });

        public static int IndexOf(string ticker)
        {
            for (int index = 0; index < All.Count; index++)
            {
                if (string.Equals(All[index].Ticker, ticker, StringComparison.OrdinalIgnoreCase))
                    return index;
            }
            return -1;
        }
    }

    public static class MarketRules
    {
        public const int MinutesPerStep = 30;
        public const int StepsPerDay = 48;
        public const int HistoryEverySteps = 16;
        public const int HistoryLimit = 90;
        public const int MaxCatchUpSteps = 30 * StepsPerDay;
        public const int BaseBandBasisPoints = 1500;
        public const long StartingCashCents = 1000000;
        public const long MaxCashCents = 1000000000000;
        public const int MaxSharesPerCompany = 10000000;
        public const uint InitialSeed = 0x76A8C431u;
    }
}
