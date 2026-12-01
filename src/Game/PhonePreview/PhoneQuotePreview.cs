using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;

namespace BawsaqOffline
{
    public sealed class PhoneQuotePreview : Script
    {
        private const int RefreshIntervalMs = 500;
        private static readonly CultureInfo CurrencyCulture = CultureInfo.GetCultureInfo("en-US");
        private static readonly Color ChartColor = Color.FromArgb(255, 113, 210, 174);
        private static readonly Color PanelColor = Color.FromArgb(242, 21, 33, 38);

        private NativeQuoteFeed feed;
        private PhoneQuoteFrame frame;
        private readonly NativeStockPage nativePage;
        private readonly StoryStockTrade trade = new StoryStockTrade(StoryRuntime.ReadStockGlobal,
            StoryRuntime.WriteStockGlobal, player => StoryRuntime.ReadCash((Protagonist)player), StoryRuntime.WriteCash);
        private readonly ShareQuantityInput quantityInput = new ShareQuantityInput();
        private readonly BawsaqLinkHandoff phoneLink = new BawsaqLinkHandoff();
        private string dataDirectory;
        private bool initialized;
        private bool enabled;
        private bool automaticPhoneLink;
        private bool closeRequested;
        private bool confirmRequested;
        private bool portfolioRequested;
        private int selectedCompany;
        private bool buying = true;
        private int quantity = 1;
        private int clockRefreshTime;
        private int quoteRefreshTime;
        private long marketSlot;
        private long quoteSlot;
        private Protagonist framePlayer;
        private StockOrder? pendingOrder;
        private List<int> portfolio;
        private string tradeMessage;

        public PhoneQuotePreview()
        {
            nativePage = new NativeStockPage(RecordMovieResult);
            Tick += OnTick;
            KeyDown += OnKeyDown;
            KeyUp += OnKeyUp;
            Aborted += (sender, args) => Hide();
        }

        private bool Initialize()
        {
            if (initialized)
                return enabled;

            initialized = true;
            // SHVDN shadow-copies the DLL. Filename is the original path in the configured scripts directory.
            string config = Path.ChangeExtension(Filename, ".ini");
            if (!ModConfiguration.TestBuildEnabled(config) || !StoryModeGate.AllowsHostBuild(Game.FileVersion, true))
                return false;

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local))
                return false;

            dataDirectory = Path.Combine(local, "BawsaqOffline", "phone-preview");
            nativePage.TradingEnabled = ModConfiguration.Enabled(config, "EnableLocalTrading");
            automaticPhoneLink = ModConfiguration.Enabled(config, "EnablePhoneLinkHandoff");
            enabled = true;
            return true;
        }

        private void OnTick(object sender, EventArgs args)
        {
            try
            {
                if (!Initialize())
                    return;

                if (closeRequested)
                {
                    closeRequested = false;
                    CloseMarket();
                }

                Protagonist protagonist;
                string reason;
                if (!StoryRuntime.TryReadStoryPlayer(out protagonist, out reason))
                {
                    Hide();
                    return;
                }

                int now = Game.GameTime;
                if (!ObserveMarket(now))
                {
                    Hide();
                    return;
                }

                if (!StoryRuntime.BrowserOpen())
                {
                    // Both browser instances can use shared UI flags. Wait for appinternet to finish.
                    if (phoneLink.BrowserClosed() && RefreshQuote(protagonist, now))
                        nativePage.Start(frame, now);

                    if (nativePage.IsActive)
                    {
                        if (framePlayer != protagonist)
                        {
                            portfolioRequested = false;
                            portfolio = null;
                            ResetQuantity();
                        }
                        if (!RefreshQuote(protagonist, now))
                        {
                            Hide();
                            return;
                        }

                        if (portfolioRequested)
                        {
                            portfolioRequested = false;
                            CancelOrder();
                            if (portfolio == null)
                                LoadPortfolio(protagonist);
                            else
                                portfolio = null;
                        }

                        if (confirmRequested)
                            ConfirmOrder(protagonist, now);

                        if (frame == null && !RefreshQuote(protagonist, now))
                            return;
                        AdjustQuantity(nativePage.TradingEnabled ? quantityInput.Repeat(Environment.TickCount) : 0);
                        nativePage.Tick(frame, now);
                    }

                    if (nativePage.IsDisplaying)
                    {
                        Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
                        DrawControls();
                    }
                    else if (!nativePage.IsActive)
                        frame = null;

                    return;
                }

                if (nativePage.IsActive)
                    CloseMarket();
                ObserveBrowser(protagonist, now);
            }
            catch (Exception error)
            {
                enabled = false;
                Hide();
                if (dataDirectory != null && Directory.Exists(dataDirectory))
                    RecordMovieResult("The phone preview stopped: " + error.Message);
                else
                    Trace.TraceError("BAWSAQ phone preview stopped: " + error.Message);
            }
        }

        private void ObserveBrowser(Protagonist player, int now)
        {
            int website = Function.Call<int>(Hash.GET_CURRENT_WEBSITE_ID);
            bool maintenance = website == 4 &&
                BawsaqLinkHandoff.IsMaintenancePage(website, Function.Call<int>(Hash.GET_CURRENT_WEBPAGE_ID));
            if (phoneLink.ExpireCloseRequest(now))
            {
                StoryRuntime.SetStoryBrowserCloseRequest(false);
                RecordMovieResult("Automatic handoff timed out. The regular browser close can still open the local market.");
            }

            bool mayRequest = automaticPhoneLink && maintenance && !Function.Call<bool>(Hash.IS_WARNING_MESSAGE_ACTIVE);
            bool request = phoneLink.ObservePage(maintenance, mayRequest, now);
            if (!maintenance)
            {
                if (!phoneLink.CloseRequested)
                    frame = null;
                return;
            }
            if (!RefreshQuote(player, now))
                return;

            if (request && StoryRuntime.SetStoryBrowserCloseRequest(true))
            {
                phoneLink.MarkCloseRequested(now);
                return;
            }
            if (phoneLink.CloseRequested)
                return;

            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, 7);
            try
            {
                Draw(frame);
            }
            finally
            {
                Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, 0);
            }
        }

        private bool ObserveMarket(int now, bool force = false)
        {
            if (!force && feed != null && unchecked(now - clockRefreshTime) < RefreshIntervalMs)
                return true;

            DateTime time;
            string reason;
            if (!StoryRuntime.TryReadClock(out time, out reason))
                return false;

            if (feed == null)
                feed = NativeQuoteFeed.Open(dataDirectory);
            feed.Observe(time);
            marketSlot = time.Ticks / QuoteSeries.TicksPerSlot;
            clockRefreshTime = now;
            return true;
        }

        private bool RefreshQuote(Protagonist player, int now, bool force = false)
        {
            if (force && !ObserveMarket(now, true))
                return false;
            if (!force && frame != null && framePlayer == player && quoteSlot == marketSlot &&
                unchecked(now - quoteRefreshTime) < RefreshIntervalMs)
                return true;

            int? cash = StoryRuntime.ReadCash(player);
            var nativeState = EnhancedStockState.Read(StoryRuntime.ReadStockGlobal, selectedCompany, (int)player);
            if (frame == null || framePlayer != player || quoteSlot != marketSlot || frame.StoryCash != cash ||
                frame.NativeState.Shares != nativeState.Shares || frame.NativeState.Multiplier != nativeState.Multiplier)
            {
                frame = PhoneQuoteFrame.Read(feed, selectedCompany, cash, nativeState);
                framePlayer = player;
                quoteSlot = marketSlot;
            }
            quoteRefreshTime = now;
            return frame != null;
        }

        private void OnKeyDown(object sender, KeyEventArgs args)
        {
            if (!nativePage.IsDisplaying)
                return;

            int step;
            switch (args.KeyCode)
            {
                case Keys.Escape:
                case Keys.Back:
                    closeRequested = true;
                    return;
                case Keys.P:
                    portfolioRequested = true;
                    return;
                case Keys.B:
                case Keys.S:
                    PreviewOrder(args.KeyCode == Keys.B);
                    return;
                case Keys.Enter:
                    confirmRequested = pendingOrder.HasValue;
                    return;
                case Keys.Up:
                case Keys.Down:
                    if (!nativePage.TradingEnabled)
                        return;
                    int direction = args.KeyCode == Keys.Up ? 1 : -1;
                    int increment = args.Control ? 100 : args.Shift ? 10 : 1;
                    int delta = quantityInput.Press(direction, increment, Environment.TickCount);
                    if (delta != 0)
                        AdjustQuantity(delta);
                    return;
                case Keys.Left:
                    step = -1;
                    break;
                case Keys.Right:
                    step = 1;
                    break;
                case Keys.PageUp:
                    step = -5;
                    break;
                case Keys.PageDown:
                    step = 5;
                    break;
                default:
                    return;
            }

            ResetQuantity();
            if (portfolio == null)
                selectedCompany = PhoneQuoteFrame.StepCompany(selectedCompany, step);
            else
            {
                int slot = portfolio.IndexOf(selectedCompany);
                selectedCompany = portfolio[((slot + step) % portfolio.Count + portfolio.Count) % portfolio.Count];
            }
            frame = null;
        }

        private void OnKeyUp(object sender, KeyEventArgs args)
        {
            if (args.KeyCode == Keys.Up)
                quantityInput.Release(1);
            else if (args.KeyCode == Keys.Down)
                quantityInput.Release(-1);
        }

        private int QuantityLimit()
        {
            if (frame == null || !frame.CanTrade)
                return 0;
            int owned = frame.NativeState.Shares.Value;
            return buying ? StockOrder.MaxBuyShares(frame.StoryCash.Value, frame.Cents, owned) : owned;
        }

        private void AdjustQuantity(int delta)
        {
            int adjusted = ShareQuantityInput.Limit(quantity, delta, QuantityLimit());
            if (quantity != adjusted)
            {
                quantity = adjusted;
                // Refreshing a cap can change the quantity without user input.
                if (pendingOrder.HasValue)
                    CancelOrder();
                else if (delta != 0)
                    tradeMessage = null;
            }
        }

        private void ResetQuantity()
        {
            buying = true;
            quantity = 1;
            quantityInput.Stop();
            CancelOrder();
        }

        private void PreviewOrder(bool buy)
        {
            CancelOrder();
            quantityInput.Stop();
            if (!nativePage.TradingEnabled)
            {
                tradeMessage = "Trading is disabled for this session.";
                return;
            }
            if (frame == null || !frame.CanTrade)
            {
                tradeMessage = "GTA's cash, portfolio, or stock event state is unavailable.";
                return;
            }

            buying = buy;
            AdjustQuantity(0);
            if (quantity == 0)
            {
                tradeMessage = buy ? "You cannot afford one share." : "You do not own any shares.";
                return;
            }

            var order = new StockOrder(selectedCompany, (int)framePlayer, quantity, frame.Cents, buy,
                frame.StoryCash.Value, frame.NativeState.Shares.Value);
            if (order.CashDollars < 1 || order.CashDollars > int.MaxValue)
                tradeMessage = "This total is outside the game's cash range.";
            else
            {
                pendingOrder = order;
                tradeMessage = (buy ? "Buy " : "Sell ") + order.Shares + " " + frame.DisplayTicker + " for " +
                    order.CashDollars.ToString("C0", CurrencyCulture) + "   Enter confirms";
            }
        }

        private void CancelOrder()
        {
            pendingOrder = null;
            confirmRequested = false;
            tradeMessage = null;
        }

        private void ConfirmOrder(Protagonist player, int now)
        {
            StockOrder? requested = pendingOrder;
            CancelOrder();
            if (!nativePage.TradingEnabled || !requested.HasValue)
                return;
            StockOrder order = requested.Value;
            if (!RefreshQuote(player, now, true) || !frame.CanTrade ||
                (int)player != order.Player || selectedCompany != order.Company ||
                frame.Cents != order.PriceCents)
            {
                tradeMessage = "The quote or character changed. Review the order again.";
                return;
            }

            StockTradeResult result = trade.Execute(order, () => StoryRuntime.AllowsStockTrade(order.Player));
            switch (result)
            {
                case StockTradeResult.Completed:
                    if (portfolio != null)
                        LoadPortfolio(player);
                    tradeMessage = (order.Buy ? "Bought " : "Sold ") + order.Shares + " shares for " +
                        order.CashDollars.ToString("C0", CurrencyCulture) + ". Save through GTA to keep the trade.";
                    frame = null;
                    break;
                case StockTradeResult.RollbackFailed:
                    nativePage.TradingEnabled = false;
                    tradeMessage = "Trade stopped. Reload your last save before saving again.";
                    RecordMovieResult(tradeMessage);
                    frame = null;
                    break;
                case StockTradeResult.Inactive:
                    tradeMessage = "Trade unavailable during a save or session change.";
                    break;
                case StockTradeResult.UnverifiedState:
                    tradeMessage = "GTA's cash and portfolio state did not validate.";
                    break;
                case StockTradeResult.Changed:
                    tradeMessage = "Cash or holdings changed. Review the order again.";
                    break;
                case StockTradeResult.InsufficientCash:
                    tradeMessage = "Insufficient Story Mode cash.";
                    break;
                case StockTradeResult.InsufficientShares:
                    tradeMessage = "You do not own that many shares.";
                    break;
                case StockTradeResult.PortfolioFull:
                    tradeMessage = "GTA's portfolio has no free stock slots.";
                    break;
                case StockTradeResult.RolledBack:
                    tradeMessage = "The trade failed. Cash and holdings were restored.";
                    break;
                default:
                    tradeMessage = "This order is outside the game's limits.";
                    break;
            }
        }

        private void LoadPortfolio(Protagonist player)
        {
            portfolio = EnhancedStockState.ReadPortfolio(StoryRuntime.ReadStockGlobal, (int)player);
            if (portfolio == null)
            {
                tradeMessage = "GTA's portfolio is unavailable.";
                return;
            }
            if (portfolio.Count == 0)
            {
                portfolio = null;
                tradeMessage = "No BAWSAQ holdings for this character.";
                return;
            }

            if (!portfolio.Contains(selectedCompany))
            {
                selectedCompany = portfolio[0];
                ResetQuantity();
                frame = null;
            }
        }

        private void RecordMovieResult(string result)
        {
            Trace.TraceInformation("BAWSAQ phone preview: " + result);
            try
            {
                File.WriteAllText(Path.Combine(dataDirectory, "stock-page-render.txt"), result + Environment.NewLine);
            }
            catch (IOException)
            {
                // Trace still records the probe when the log directory is unavailable.
            }
            catch (UnauthorizedAccessException)
            {
                // Trace still records the probe when the log directory is read-only.
            }
        }

        private void CloseMarket()
        {
            phoneLink.Reset();
            portfolioRequested = false;
            portfolio = null;
            ResetQuantity();
            frame = null;
            nativePage.Dispose();
        }

        private void Hide()
        {
            CloseMarket();
            if (feed != null)
            {
                feed.Dispose();
                feed = null;
            }
        }

        private static void Draw(PhoneQuoteFrame view)
        {
            const float left = .675f;
            const float top = .65f;
            Box(left, top, .29f, .255f, PanelColor);
            Text("Close browser to view the local market", left + .015f, top + .014f, .27f, ChartColor);
            Text(view.DisplayTicker + "  " + view.Company.Name, left + .015f, top + .048f, .29f, Color.White);
            Text((view.Cents / 100m).ToString("C2", CurrencyCulture), left + .015f, top + .081f, .43f, Color.White);

            float high = view.Samples[0];
            float low = high;
            foreach (float sample in view.Samples)
            {
                high = Math.Max(high, sample);
                low = Math.Min(low, sample);
            }

            const float bottom = top + .214f;
            float range = Math.Max(.01f, high - low);
            for (int index = 0; index < view.Samples.Length; index++)
            {
                float height = .018f + (view.Samples[index] - low) / range * .054f;
                Box(left + .017f + .052f * index, bottom - height, .037f, height, ChartColor);
            }

            Text("Oldest", left + .015f, bottom + .006f, .23f, Color.LightGray);
            Text("Latest", left + .225f, bottom + .006f, .23f, Color.LightGray);
        }

        private void DrawControls()
        {
            Box(.14f, .91f, .72f, .076f, PanelColor);
            int shown = portfolio == null ? selectedCompany + 1 : portfolio.IndexOf(selectedCompany) + 1;
            int count = portfolio == null ? Companies.All.Count : portfolio.Count;
            string section = portfolio == null ? "Market" : "Portfolio";
            Text(section + " " + shown + " / " + count +
                "   Left/Right Browse   PgUp/PgDn Skip five   P Market/Portfolio   Backspace Close",
                .16f, .92f, .29f, Color.White);
            string controls = nativePage.TradingEnabled
                ? (buying ? "Buy " : "Sell ") + quantity.ToString("N0", CurrencyCulture) + " / " +
                    QuantityLimit().ToString("N0", CurrencyCulture) + " shares   Hold Up/Down   B Buy   S Sell"
                : "Read-only quotes";
            Text(tradeMessage ?? controls, .16f, .953f, .29f, ChartColor);
        }

        private static void Text(string text, float x, float y, float size, Color color)
        {
            new TextElement(text, new PointF(GTA.UI.Screen.ScaledWidth * x, 720 * y), size, color).ScaledDraw();
        }

        private static void Box(float x, float y, float width, float height, Color color)
        {
            Function.Call(Hash.DRAW_RECT, x + width / 2, y + height / 2, width, height,
                color.R, color.G, color.B, color.A, false);
        }
    }
}
