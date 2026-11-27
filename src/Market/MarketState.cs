using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;

namespace BawsaqOffline
{
    public enum Protagonist { Michael, Franklin, Trevor }
    public enum StoryEvent { Hotel, Vice, Bus }

    [DataContract]
    internal sealed class Account
    {
        [DataMember(IsRequired = true)] public long Cash;
        [DataMember(IsRequired = true)] public int[] Shares;

        public Account Copy()
        {
            return new Account { Cash = Cash, Shares = (int[])Shares.Clone() };
        }
    }

    [DataContract]
    public sealed class HistoryClose
    {
        [DataMember(IsRequired = true)] internal long Slot;
        [DataMember(IsRequired = true)] internal long Sequence;
        [DataMember(IsRequired = true)] internal int[] Prices;

        public DateTime GameTime
        {
            get { return new DateTime(Slot * MarketState.TicksPerSlot); }
        }

        public int Price(int company)
        {
            return Prices[company];
        }
    }

    [DataContract]
    internal sealed class MarketState
    {
        internal const long TicksPerSlot = TimeSpan.TicksPerMinute * MarketRules.MinutesPerStep;
        internal static readonly long LastPossibleSlot = DateTime.MaxValue.Ticks / TicksPerSlot;

        [DataMember(IsRequired = true)] public int Version;
        [DataMember(IsRequired = true)] public long ObservedSlot;
        [DataMember(IsRequired = true)] public long Sequence;
        [DataMember(IsRequired = true)] public uint RandomState;
        [DataMember(IsRequired = true)] public int[] Offsets;
        [DataMember(IsRequired = true)] public Account[] Accounts;
        [DataMember(IsRequired = true)] public long[] EventStarts;
        [DataMember(IsRequired = true)] public List<HistoryClose> History;

        public static MarketState Create()
        {
            var accounts = new Account[3];
            for (int index = 0; index < accounts.Length; index++)
            {
                accounts[index] = new Account
                {
                    Cash = MarketRules.StartingCashCents,
                    Shares = new int[Companies.All.Count]
                };
            }

            return new MarketState
            {
                Version = 1,
                ObservedSlot = -1,
                RandomState = MarketRules.InitialSeed,
                Offsets = new int[Companies.All.Count],
                Accounts = accounts,
                EventStarts = new long[] { -1, -1, -1 },
                History = new List<HistoryClose>()
            };
        }

        public MarketState Copy()
        {
            var copy = (MarketState)MemberwiseClone();
            copy.Offsets = (int[])Offsets.Clone();
            copy.Accounts = Array.ConvertAll(Accounts, account => account.Copy());
            copy.EventStarts = (long[])EventStarts.Clone();
            copy.History = new List<HistoryClose>(History);
            return copy;
        }

        public void Validate()
        {
            Require(Version == 1, "Unsupported market state version.");
            Require(ObservedSlot >= -1 && ObservedSlot <= LastPossibleSlot, "Invalid game clock.");
            Require(Sequence >= 0 && Sequence <= long.MaxValue - MarketRules.MaxCatchUpSteps,
                "Invalid market sequence.");
            Require(RandomState != 0, "Invalid random state.");
            Require(Offsets != null && Offsets.Length == Companies.All.Count, "Invalid price list.");
            foreach (int offset in Offsets)
                Require(Math.Abs((long)offset) <= MarketRules.BaseBandBasisPoints, "Price outside its base band.");

            Require(Accounts != null && Accounts.Length == 3, "Invalid portfolio list.");
            foreach (Account account in Accounts)
            {
                Require(account != null && account.Cash >= 0 && account.Cash <= MarketRules.MaxCashCents,
                    "Invalid cash balance.");
                Require(account.Shares != null && account.Shares.Length == Companies.All.Count, "Invalid holdings.");
                foreach (int shares in account.Shares)
                    Require(shares >= 0 && shares <= MarketRules.MaxSharesPerCompany, "Invalid share count.");
            }

            Require(EventStarts != null && EventStarts.Length == 3, "Invalid event list.");
            foreach (long start in EventStarts)
                Require(start >= -1 && start <= Sequence, "Invalid event sequence.");

            Require(History != null && History.Count <= MarketRules.HistoryLimit, "Invalid price history.");
            long previous = -1;
            foreach (HistoryClose close in History)
            {
                Require(close != null && close.Sequence > previous && close.Sequence <= Sequence,
                    "Invalid close sequence.");
                Require(close.Slot >= 0 && close.Slot <= LastPossibleSlot &&
                    close.Slot % MarketRules.HistoryEverySteps == 0, "Invalid close time.");
                Require(close.Prices != null && close.Prices.Length == Companies.All.Count, "Invalid close prices.");
                for (int company = 0; company < close.Prices.Length; company++)
                {
                    Require(close.Prices[company] > 0 &&
                        close.Prices[company] <= Companies.All[company].OpeningCents * 2, "Invalid close price.");
                }
                previous = close.Sequence;
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidDataException(message);
        }
    }
}
