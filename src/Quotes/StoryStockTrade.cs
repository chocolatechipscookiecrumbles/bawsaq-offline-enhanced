using System;

namespace BawsaqOffline
{
    internal enum StockTradeResult
    {
        Completed, Inactive, UnverifiedState, Changed, InvalidOrder, InsufficientCash,
        InsufficientShares, PortfolioFull, RolledBack, RollbackFailed
    }

    internal struct StockOrder
    {
        internal readonly int Company, Player, Shares, PriceCents, ExpectedCash, ExpectedShares;
        internal readonly bool Buy;

        internal StockOrder(int company, int player, int shares, int priceCents, bool buy,
            int expectedCash, int expectedShares)
        {
            Company = company;
            Player = player;
            Shares = shares;
            PriceCents = priceCents;
            Buy = buy;
            ExpectedCash = expectedCash;
            ExpectedShares = expectedShares;
        }

        internal long TotalCents { get { return (long)PriceCents * Shares; } }
        internal long CashDollars { get { return (TotalCents + (Buy ? 99L : 0L)) / 100L; } }

        internal static int MaxBuyShares(int cash, int priceCents, int owned)
        {
            if (cash <= 0 || priceCents <= 0 || owned < 0)
                return 0;
            // Rounding the total up to dollars still permits any cent total up to cash * 100.
            return (int)Math.Min((long)cash * 100 / priceCents, int.MaxValue - owned);
        }
    }

    // The caller holds the current Story Mode script tick for the entire operation.
    internal sealed class StoryStockTrade
    {
        private readonly Func<int, int?> read;
        private readonly Action<int, int> write;
        private readonly Func<int, int?> readCash;
        private readonly Func<int, int, bool> writeCash;

        internal StoryStockTrade(Func<int, int?> read, Action<int, int> write,
            Func<int, int?> readCash, Func<int, int, bool> writeCash)
        {
            this.read = read;
            this.write = write;
            this.readCash = readCash;
            this.writeCash = writeCash;
        }

        internal StockTradeResult Execute(StockOrder order, Func<bool> canTrade)
        {
            if (!canTrade())
                return StockTradeResult.Inactive;
            if (order.Player < 0 || order.Player > 2 || order.Shares <= 0 || order.PriceCents <= 0 ||
                order.CashDollars < 1 || order.CashDollars > int.MaxValue)
                return StockTradeResult.InvalidOrder;

            int row = EnhancedStockState.FindStockRow(read, order.Company);
            int ids = EnhancedStockState.SavedStocks + 33 * order.Player;
            int cashIndex = EnhancedStockState.Cash + 1 + order.Player;
            int? cash = readCash(order.Player);
            int? cashLength = read(EnhancedStockState.Cash);
            int size = EnhancedStockState.PositionSlots;
            if (row < 0 || !cash.HasValue || cash.Value < 0 || read(cashIndex) != cash ||
                !cashLength.HasValue || cashLength.Value < 3 || cashLength.Value > 8 ||
                read(ids) != size || read(ids + 11) != size || read(ids + 22) != size)
                return StockTradeResult.UnverifiedState;
            if (cash.Value != order.ExpectedCash)
                return StockTradeResult.Changed;

            int heldSlot = -1;
            int emptySlot = -1;
            for (int slot = 0; slot < size; slot++)
            {
                int? qty = read(ids + 23 + slot);
                int? id = read(ids + 1 + slot);
                if (!qty.HasValue || qty.Value < 0 || !id.HasValue ||
                    (qty.Value > 0 && (id.Value < 0 || id.Value >= EnhancedStockState.StockCount)))
                    return StockTradeResult.UnverifiedState;

                if (qty.Value == 0 && emptySlot < 0)
                    emptySlot = slot;
                if (qty.Value > 0 && id.Value == row)
                {
                    if (heldSlot >= 0)
                        return StockTradeResult.UnverifiedState;
                    heldSlot = slot;
                }
            }

            int position = heldSlot < 0 ? emptySlot : heldSlot;
            if (heldSlot < 0 && !order.Buy)
                return StockTradeResult.InsufficientShares;
            if (position < 0)
                return StockTradeResult.PortfolioFull;

            int[] indices = { ids + 1 + position, ids + 12 + position, ids + 23 + position, cashIndex };
            var before = new int[indices.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                int? value = read(indices[i]);
                if (!value.HasValue)
                    return StockTradeResult.UnverifiedState;
                before[i] = value.Value;
            }
            if (before[2] != order.ExpectedShares || before[3] != cash.Value)
                return StockTradeResult.Changed;
            if (!order.Buy && order.Shares > before[2])
                return StockTradeResult.InsufficientShares;

            long nextShares = before[2] + (order.Buy ? (long)order.Shares : -(long)order.Shares);
            long nextCash = cash.Value + (order.Buy ? -order.CashDollars : order.CashDollars);
            if (nextCash < 0)
                return StockTradeResult.InsufficientCash;
            if (nextCash > int.MaxValue || nextShares > int.MaxValue)
                return StockTradeResult.InvalidOrder;

            float basis = before[2] == 0 ? 0f : BitConverter.ToSingle(BitConverter.GetBytes(before[1]), 0);
            if (float.IsNaN(basis) || float.IsInfinity(basis) || basis < 0f || (double)basis > int.MaxValue)
                return StockTradeResult.UnverifiedState;
            // GTA adds purchase value and subtracts sale proceeds from the recorded invested amount.
            double subtotal = order.TotalCents / 100d;
            double invested = nextShares == 0 ? 0d : Math.Max(0d, basis + (order.Buy ? subtotal : -subtotal));
            if (invested > int.MaxValue)
                return StockTradeResult.InvalidOrder;
            int[] after = { row, BitConverter.ToInt32(BitConverter.GetBytes((float)invested), 0),
                (int)nextShares, (int)nextCash };

            if (!canTrade())
                return StockTradeResult.Inactive;
            if (!Matches(indices, before) || readCash(order.Player) != before[3])
                return StockTradeResult.Changed;

            try
            {
                WriteFields(indices, after);
                if (Matches(indices, after) && writeCash(order.Player, after[3]) &&
                    readCash(order.Player) == after[3] && Matches(indices, after))
                    return StockTradeResult.Completed;
            }
            catch (Exception)
            {
                // Verify the rollback even if the native write threw after changing the value.
            }

            for (int i = indices.Length - 1; i >= 0; i--)
            {
                try { if (read(indices[i]) != before[i]) write(indices[i], before[i]); }
                catch (Exception) { }
            }
            try
            {
                if (readCash(order.Player) != before[3])
                    writeCash(order.Player, before[3]);
                if (Matches(indices, before) && readCash(order.Player) == before[3])
                    return StockTradeResult.RolledBack;
            }
            catch (Exception) { }
            return StockTradeResult.RollbackFailed;
        }

        private void WriteFields(int[] indices, int[] values)
        {
            for (int i = 0; i < indices.Length; i++)
                write(indices[i], values[i]);
        }

        private bool Matches(int[] indices, int[] values)
        {
            for (int i = 0; i < indices.Length; i++)
                if (read(indices[i]) != values[i])
                    return false;
            return true;
        }
    }
}
