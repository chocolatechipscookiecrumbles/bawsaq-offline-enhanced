using System;
using System.Collections.Generic;

namespace BawsaqOffline
{
    internal struct EnhancedStockState
    {
        internal readonly int? Shares;
        internal readonly float? Multiplier;

        private EnhancedStockState(int? shares, float? multiplier)
        {
            Shares = shares;
            Multiplier = multiplier;
        }

        // Global layout from the 1.0.1013.20 community decompilation. The host checks the exact build first.
        private const int Stocks = 57326;
        private const int CommunityStats = 60207;
        private const int SavedGame = 114931;
        internal const int SavedStocks = SavedGame + 20571;
        internal const int Cash = 62201;
        private const int MissionFlags = SavedGame + 9092 + 330;
        internal const int PositionSlots = 10;
        private const int EventSlots = 8;
        internal const int StockCount = 80;

        internal static EnhancedStockState Read(Func<int, int?> read, int company, int player)
        {
            if (player < 0 || player > 2)
                return default(EnhancedStockState);
            int row = FindStockRow(read, company);
            if (row < 0)
                return default(EnhancedStockState);

            return new EnhancedStockState(ReadShares(read, row, player), ReadMultiplier(read, row));
        }

        internal static int FindStockRow(Func<int, int?> read, int company)
        {
            if (company < 0 || company >= Companies.All.Count || read(Stocks) != StockCount ||
                read(CommunityStats) != Companies.All.Count)
                return -1;

            for (int row = 0; row < StockCount; row++)
            {
                if (CompanyForRow(read, row) == company)
                    return row;
            }
            return -1;
        }

        internal static List<int> ReadPortfolio(Func<int, int?> read, int player)
        {
            int ids = SavedStocks + 33 * player;
            if (player < 0 || player > 2 || read(Stocks) != StockCount || read(CommunityStats) != Companies.All.Count ||
                read(ids) != PositionSlots || read(ids + 22) != PositionSlots)
                return null;

            var companies = new List<int>();
            for (int slot = 0; slot < PositionSlots; slot++)
            {
                int? shares = read(ids + 23 + slot);
                int? row = read(ids + 1 + slot);
                if (!shares.HasValue || shares.Value < 0 || !row.HasValue ||
                    (shares.Value > 0 && (row.Value < 0 || row.Value >= StockCount)))
                    return null;
                if (shares.Value == 0)
                    continue;
                int company = CompanyForRow(read, row.Value);
                if (company >= 0 && !companies.Contains(company))
                    companies.Add(company);
            }
            companies.Sort();
            return companies;
        }

        private static int CompanyForRow(Func<int, int?> read, int row)
        {
            int stock = Stocks + 1 + row * 36;
            if (read(stock + 8) != 1)
                return -1;
            int? stat = read(stock + 35);
            if (!stat.HasValue || stat.Value < 0 || stat.Value >= Companies.All.Count)
                return -1;
            int? hash = read(CommunityStats + 1 + stat.Value * 7);
            return hash.HasValue ? EnhancedStockStats.CompanyIndex(unchecked((uint)hash.Value)) : -1;
        }

        private static int? ReadShares(Func<int, int?> read, int row, int player)
        {
            int ids = SavedStocks + 33 * player;
            int amounts = ids + 22;
            if (read(ids) != PositionSlots || read(amounts) != PositionSlots)
                return null;

            for (int slot = 0; slot < PositionSlots; slot++)
            {
                int? id = read(ids + 1 + slot);
                if (!id.HasValue)
                    return null;
                if (id.Value != row)
                    continue;
                int? shares = read(amounts + 1 + slot);
                if (!shares.HasValue || shares.Value < 0)
                    return null;
                if (shares.Value > 0)
                    return shares;
            }
            return 0;
        }

        private static float? ReadMultiplier(Func<int, int?> read, int row)
        {
            int? count = read(SavedStocks + 442);
            if (!count.HasValue || count.Value < 0 || count.Value > EventSlots)
                return null;
            if (count.Value == 0)
                return 1f;
            if (read(SavedStocks + 443) != EventSlots || read(SavedStocks + 452) != EventSlots ||
                read(SavedStocks + 461) != EventSlots)
                return null;

            int eventIndex = -1;
            for (int slot = 0; slot < EventSlots; slot++)
            {
                int? stock = read(SavedStocks + 444 + slot);
                if (!stock.HasValue)
                    return null;
                if (stock.Value == row)
                    eventIndex = slot;
            }
            if (eventIndex < 0)
                return 1f;

            int? remaining = read(SavedStocks + 453 + eventIndex);
            int? flags = read(SavedStocks + 462 + eventIndex);
            if (!remaining.HasValue || !flags.HasValue || flags.Value < 0)
                return null;

            bool canceled = false;
            if (remaining.Value > 0 && Has(flags.Value, 1))
            {
                int? missionCount = read(MissionFlags);
                if (missionCount.GetValueOrDefault() <= 21)
                    return null;
                int? mission = read(MissionFlags + 1 + 21 * 6);
                if (!mission.HasValue)
                    return null;
                canceled = mission.Value != 0;
            }

            float result = EventMultiplier(remaining.Value, flags.Value, canceled);
            if (float.IsNaN(result) || float.IsInfinity(result) || result <= 0f || result > 3f)
                return null;
            return result > 1f && row < PositionSlots ? ReadGainLimit(read, row, result) : result;
        }

        private static float? ReadGainLimit(Func<int, int?> read, int row, float multiplier)
        {
            bool hasShares = false;
            for (int player = 0; player < 3; player++)
            {
                int amounts = SavedStocks + 33 * player + 22;
                if (read(amounts) != PositionSlots)
                    return null;
                int? shares = read(amounts + 1 + row);
                if (!shares.HasValue || shares.Value < 0)
                    return null;
                hasShares |= shares.Value > 0;
            }
            if (!hasShares)
                return multiplier;

            int? cashCount = read(Cash);
            if (cashCount.GetValueOrDefault() < 3 || cashCount.GetValueOrDefault() > 8)
                return null;
            int wealth = 0;
            for (int player = 0; player < 3; player++)
            {
                int? cash = read(Cash + 1 + player);
                if (!cash.HasValue || cash.Value < 0)
                    return null;
                wealth = unchecked(wealth + cash.Value);

                int amounts = SavedStocks + 33 * player + 22;
                int costs = amounts - 11;
                if (read(costs) != PositionSlots)
                    return null;
                for (int slot = 0; slot < PositionSlots; slot++)
                {
                    int? shares = read(amounts + 1 + slot);
                    if (!shares.HasValue || shares.Value < 0)
                        return null;
                    if (shares.Value == 0)
                        continue;
                    int? bits = read(costs + 1 + slot);
                    if (!bits.HasValue)
                        return null;
                    float cost = BitConverter.ToSingle(BitConverter.GetBytes(bits.Value), 0);
                    if (float.IsNaN(cost) || cost < 0f || (double)cost > int.MaxValue)
                        return null;
                    wealth = unchecked(wealth + (int)Math.Floor(cost));
                }
            }
            return LimitGain(multiplier, wealth);
        }

        internal static float LimitGain(float multiplier, int wealth)
        {
            if (wealth > 1000000000)
                return 1f;
            if (wealth < 700000000)
                return 2f;
            return 1f + (multiplier - 1f) * (1f - (wealth - 700000000) / 300000000f);
        }

        private static bool Has(int flags, int bit) { return (flags & (1 << bit)) != 0; }

        internal static float EventMultiplier(int remaining, int flags, bool canceled)
        {
            if (remaining <= 0 || canceled)
                return 1f;

            bool persistent = Has(flags, 1);
            int units = ((flags >> 3) & 7) + (Has(flags, 20) ? 8 : 0);
            float duration = 3f * units * (Has(flags, 2) ? 7f : 1f);
            if (!persistent && duration < 1f)
                return 1f;

            float change = 0f;
            if (Has(flags, 16)) change -= .5f;
            if (Has(flags, 17)) change -= .25f;
            if (Has(flags, 18)) change -= .1f;
            if (Has(flags, 19)) change -= .33f;
            if (Has(flags, 0)) change = -change;
            if (persistent)
                return 1f + change;

            float progress = 1f - remaining / duration;
            float rise = PhaseFraction(flags, 8);
            if (Has(flags, 6) && rise > 0f && progress < rise)
            {
                float fraction = progress / rise;
                if (Has(flags, 7))
                {
                    float inverse = 1f - fraction;
                    fraction = 1f - inverse * inverse;
                }
                change *= fraction;
            }

            float decline = PhaseFraction(flags, 13);
            if (Has(flags, 11) && decline > 0f && progress > 1f - decline)
            {
                float fraction = (progress - (1f - decline)) / decline;
                if (Has(flags, 12))
                    fraction *= fraction;
                change *= 1f - fraction;
            }
            return 1f + change;
        }

        private static float PhaseFraction(int flags, int offset)
        {
            return (Has(flags, offset) ? .5f : 0f) + (Has(flags, offset + 1) ? .25f : 0f) +
                (Has(flags, offset + 2) ? .125f : 0f);
        }
    }
}
