using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GTA.Native;
using GTA.UI;

namespace BawsaqOffline
{
    internal sealed class TradingScreen
    {
        private const int PageSize = 10;
        private static readonly Color Ink = Color.FromArgb(244, 249, 247);
        private static readonly Color Muted = Color.FromArgb(179, 204, 196);
        private static readonly Color Accent = Color.FromArgb(109, 230, 182);
        private static readonly string[] Events =
        {
            "Hotel Assassination", "Vice Assassination", "Bus Assassination"
        };

        private int selected;
        private int quantity = 1;
        private bool eventMenu;
        private int eventSelection;
        private int confirmation = -1;
        private Keys pendingOrder;
        private int pendingPrice;
        private string feedback = "";

        public bool Visible { get; private set; }

        public void Toggle()
        {
            if (Visible)
                Close();
            else
                Visible = true;
        }

        public void Close()
        {
            Visible = false;
            eventMenu = false;
            confirmation = -1;
            pendingOrder = Keys.None;
            feedback = "";
        }

        public void HandleKey(KeyEventArgs args, MarketSession market, Protagonist player)
        {
            Keys key = args.KeyCode;
            if (key == Keys.F10)
            {
                Toggle();
                return;
            }
            if (key == Keys.Escape)
            {
                Close();
                return;
            }
            if (key == Keys.M)
            {
                eventMenu = !eventMenu;
                confirmation = -1;
                pendingOrder = Keys.None;
                feedback = "";
                return;
            }

            if (eventMenu)
            {
                HandleEventKey(key, market);
                return;
            }

            switch (key)
            {
                case Keys.Up: selected = Math.Max(0, selected - 1); break;
                case Keys.Down: selected = Math.Min(Companies.All.Count - 1, selected + 1); break;
                case Keys.PageUp: selected = Math.Max(0, selected - PageSize); break;
                case Keys.PageDown: selected = Math.Min(Companies.All.Count - 1, selected + PageSize); break;
                case Keys.Left: quantity = Math.Max(1, quantity - (args.Shift ? 10 : 1)); break;
                case Keys.Right: quantity = Math.Min(MarketRules.MaxSharesPerCompany, quantity + (args.Shift ? 10 : 1)); break;
                case Keys.B:
                case Keys.S:
                    pendingOrder = key;
                    pendingPrice = market.Price(selected);
                    feedback = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} for {3}. Press Enter.",
                        key == Keys.B ? "Buy" : "Sell", quantity, Companies.All[selected].Ticker,
                        Money((long)pendingPrice * quantity));
                    return;
                case Keys.Enter:
                    ConfirmOrder(market, player);
                    return;
                default:
                    return;
            }
            pendingOrder = Keys.None;
            feedback = "";
        }

        private void ConfirmOrder(MarketSession market, Protagonist player)
        {
            if (pendingOrder == Keys.None)
                return;

            bool buy = pendingOrder == Keys.B;
            pendingOrder = Keys.None;
            if (market.Price(selected) != pendingPrice)
            {
                feedback = "The quote changed. Review the price and place the order again.";
                return;
            }

            string error = market.Trade(player, selected, quantity, buy);
            feedback = error ?? string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}.",
                buy ? "Bought" : "Sold", quantity, Companies.All[selected].Ticker);
        }

        private void HandleEventKey(Keys key, MarketSession market)
        {
            if (key == Keys.Up || key == Keys.Down)
            {
                eventSelection = Math.Max(0, Math.Min(Events.Length - 1, eventSelection + (key == Keys.Up ? -1 : 1)));
                confirmation = -1;
                feedback = "";
            }
            else if (key == Keys.Enter)
            {
                if (market.HasRecorded((StoryEvent)eventSelection))
                    feedback = "This event has already been recorded.";
                else
                {
                    confirmation = eventSelection;
                    feedback = "Press Y to confirm the completed mission.";
                }
            }
            else if (key == Keys.Y && confirmation == eventSelection)
            {
                feedback = market.RecordStoryEvent((StoryEvent)eventSelection) ? "Story event recorded." : "Event unavailable.";
                confirmation = -1;
            }
        }

        public void Draw(MarketSession market, Protagonist player, int? storyCash)
        {
            Box(.14f, .11f, .72f, .78f, Color.FromArgb(239, 13, 26, 25));
            Box(.14f, .11f, .72f, .005f, Accent);
            Text("BAWSAQ Offline", .17f, .14f, .66f, Ink);
            Text(player + "   /   Trading balance " + Money(market.Cash(player)) + "   /   Holdings " +
                Money(market.PositionValue(player)), .17f, .21f, .34f, Muted);
            Text("Story cash " + (storyCash.HasValue ? Money((long)storyCash.Value * 100) : "Unavailable"),
                .62f, .21f, .34f, Muted);

            if (eventMenu)
                DrawEvents(market);
            else
                DrawMarket(market, player);

            Text(feedback, .17f, .78f, .34f, Accent);
            Text(eventMenu ? "Up/Down Select   Enter Choose   Y Confirm   M Market   Esc Close" :
                "Up/Down Select   PgUp/PgDn Page   Left/Right Qty   B Buy   S Sell   M Events   Esc Close",
                .17f, .84f, .30f, Muted);
        }

        private void DrawMarket(MarketSession market, Protagonist player)
        {
            int first = selected / PageSize * PageSize;
            int end = Math.Min(first + PageSize, Companies.All.Count);
            Text("Ticker", .18f, .28f, .30f, Muted);
            Text("Price", .28f, .28f, .30f, Muted);
            Text("Shares", .39f, .28f, .30f, Muted);
            for (int index = first; index < end; index++)
            {
                float y = .32f + (index - first) * .039f;
                Color color = index == selected ? Accent : Ink;
                if (index == selected)
                    Box(.17f, y - .001f, .31f, .036f, Color.FromArgb(255, 32, 62, 53));

                Text(Companies.All[index].Ticker, .18f, y, .35f, color);
                Text(Money(market.Price(index)), .28f, y, .35f, color);
                Text(market.Shares(player, index).ToString(CultureInfo.InvariantCulture), .39f, y, .35f, color);
            }

            Company company = Companies.All[selected];
            Text(company.Name, .51f, .28f, .42f, Ink);
            Text("Quantity " + quantity + "   /   Order " + Money((long)market.Price(selected) * quantity),
                .51f, .34f, .33f, Muted);
            Text("Recent closes", .51f, .41f, .32f, Accent);
            DrawHistory(market.History);
        }

        private void DrawHistory(ReadOnlyCollection<HistoryClose> history)
        {
            if (history.Count == 0)
            {
                Text("Waiting for the first market close.", .51f, .46f, .33f, Muted);
                return;
            }

            for (int row = 0; row < Math.Min(6, history.Count); row++)
            {
                HistoryClose close = history[history.Count - 1 - row];
                float y = .46f + row * .043f;
                Text(close.GameTime.ToString("MMM dd  HH:mm", CultureInfo.InvariantCulture), .51f, y, .33f, Muted);
                Text(Money(close.Price(selected)), .68f, y, .33f, Ink);
            }
        }

        private void DrawEvents(MarketSession market)
        {
            Text("Record a completed mission", .17f, .28f, .42f, Ink);
            Text("These optional entries model Story Mode effects in this exchange.", .17f, .34f, .33f, Muted);
            for (int index = 0; index < Events.Length; index++)
            {
                string status = market.HasRecorded((StoryEvent)index) ? "Recorded" : "Available";
                Text(Events[index] + "   /   " + status, .18f, .43f + index * .06f, .38f,
                    index == eventSelection ? Accent : Ink);
            }
        }

        private static string Money(long cents)
        {
            return (cents / 100m).ToString("C2", CultureInfo.GetCultureInfo("en-US"));
        }

        private static void Text(string content, float x, float y, float scale, Color color)
        {
            new TextElement(content, new PointF(GTA.UI.Screen.ScaledWidth * x, 720 * y), scale, color).ScaledDraw();
        }

        private static void Box(float x, float y, float width, float height, Color color)
        {
            Function.Call(Hash.DRAW_RECT, x + width / 2, y + height / 2, width, height,
                color.R, color.G, color.B, color.A, false);
        }
    }
}
