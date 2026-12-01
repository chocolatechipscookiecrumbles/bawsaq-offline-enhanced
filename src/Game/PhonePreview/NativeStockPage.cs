using System;
using System.Globalization;
using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    // Hosts the installed browser artwork after appinternet has closed. Only rendering calls are made.
    internal sealed class NativeStockPage : IDisposable
    {
        private const string BrowserMovie = "web_browser";
        private const string StockPage = "WWW_BAWSAQ_COM_S_STOCK_VIEW";
        private const int LoadTimeoutMs = 3000;
        private readonly Action<string> report;
        private Scaleform movie;
        private PhoneQuoteFrame quote;
        private int phaseStarted;
        private int websiteRequest;
        private Phase phase;

        private enum Phase { BrowserLoading, PageLoading, VerifyingPage, Displaying }

        internal bool IsActive { get { return movie != null; } }
        internal bool IsDisplaying { get { return IsActive && phase == Phase.Displaying; } }
        internal bool TradingEnabled { get; set; }

        internal NativeStockPage(Action<string> report)
        {
            this.report = report;
        }

        internal void Start(PhoneQuoteFrame snapshot, int now)
        {
            movie = Scaleform.RequestMovie(BrowserMovie);
            if (movie == null)
            {
                report("The original browser parent did not allocate a Scaleform handle.");
                return;
            }

            quote = snapshot;
            phase = Phase.BrowserLoading;
            phaseStarted = now;
            report("The original browser parent allocated a handle after the phone browser closed.");
        }

        internal void Tick(PhoneQuoteFrame snapshot, int now)
        {
            if (movie == null)
                return;

            int elapsed = unchecked(now - phaseStarted);
            switch (phase)
            {
                case Phase.BrowserLoading:
                    if (movie.IsLoaded)
                    {
                        if (!Begin("GO_TO_WEBPAGE"))
                        {
                            Finish("The original browser rejected the page-loading method.");
                            return;
                        }
                        Function.Call(Hash.BEGIN_TEXT_COMMAND_SCALEFORM_STRING, "STRING");
                        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_WEBSITE, StockPage);
                        Function.Call(Hash.END_TEXT_COMMAND_SCALEFORM_STRING);
                        End();
                        phase = Phase.PageLoading;
                        phaseStarted = now;
                        report("The browser accepted a request for the installed stock-detail artwork.");
                    }
                    else if (elapsed >= LoadTimeoutMs)
                        Finish("The original browser parent did not load before the timeout.");
                    break;

                case Phase.PageLoading:
                    if (Function.Call<bool>(Hash.HAS_SCALEFORM_CONTAINER_MOVIE_LOADED_INTO_PARENT, movie.Handle))
                    {
                        if (!Begin("INITIALISE_WEBSITE"))
                        {
                            Finish("The original browser could not initialize the loaded child page.");
                            return;
                        }
                        End();

                        if (!Begin("GET_CURRENT_WEBSITE"))
                        {
                            Finish("The original browser could not identify its loaded child page.");
                            return;
                        }
                        websiteRequest = Function.Call<int>(Hash.END_SCALEFORM_MOVIE_METHOD_RETURN_VALUE);
                        phase = Phase.VerifyingPage;
                        phaseStarted = now;
                    }
                    else if (elapsed >= LoadTimeoutMs)
                        Finish("The browser loaded, but the installed stock-detail container did not finish loading.");
                    break;

                case Phase.VerifyingPage:
                    if (Function.Call<bool>(Hash.IS_SCALEFORM_MOVIE_METHOD_RETURN_VALUE_READY, websiteRequest))
                    {
                        string loaded = Function.Call<string>(Hash.GET_SCALEFORM_MOVIE_METHOD_RETURN_VALUE_STRING,
                            websiteRequest);
                        if (!string.Equals(loaded, StockPage, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(loaded, "WWW_BAWSAQ_COM", StringComparison.OrdinalIgnoreCase))
                        {
                            Finish("The loaded browser page did not identify itself as BAWSAQ.");
                            return;
                        }

                        quote = snapshot;
                        if (!Populate())
                        {
                            Finish("The BAWSAQ container loaded, but a quote or chart method was unavailable.");
                            return;
                        }
                        phase = Phase.Displaying;
                        phaseStarted = now;
                        report("The browser reported BAWSAQ and accepted the local quote and chart calls.");
                    }
                    else if (elapsed >= LoadTimeoutMs)
                        Finish("The original browser did not report which website was loaded.");
                    break;

                case Phase.Displaying:
                    if (!ReferenceEquals(quote, snapshot))
                    {
                        quote = snapshot;
                        if (!Populate())
                        {
                            Finish("The stock-detail display did not accept the updated quote.");
                            return;
                        }
                    }
                    Function.Call(Hash.DRAW_SCALEFORM_MOVIE, movie.Handle, .5f, .47f, .94f, .94f,
                        255, 255, 255, 255, 0);
                    break;
            }
        }

        private bool Populate()
        {
            if (quote.StoryCash.HasValue && Begin("PROXY_FUNCTION"))
            {
                Function.Call(Hash.SCALEFORM_MOVIE_METHOD_ADD_PARAM_INT, 0);
                Function.Call(Hash.SCALEFORM_MOVIE_METHOD_ADD_PARAM_INT, quote.StoryCash.Value);
                End();
            }

            float price = PhoneQuoteFrame.MovieMoney(quote.Cents);
            bool canTrade = TradingEnabled && quote.CanTrade;
            float? storyEffect = quote.NativeState.Multiplier;
            string heading = !storyEffect.HasValue ? "Story effect unavailable" : storyEffect.Value == 1f
                ? "Local quote" : "Story effect x" + storyEffect.Value.ToString("0.00", CultureInfo.InvariantCulture);
            string chartCaption = quote.RecordedSamples == quote.Samples.Length ? "Local base-price history" :
                "Base-price history (" + quote.RecordedSamples + "/" + quote.Samples.Length + " closes)";
            if (!TextSlot(0, "Local market") || !TextSlot(4, heading) ||
                !TextSlot(5, quote.Company.Name) ||
                !NumberSlot(6, price) || !TextSlot(7, "Recorded samples") ||
                !NumberSlot(8, quote.RecordedSamples) || !MoneySlot(9, quote.Change) ||
                !TextSlot(10, quote.DisplayTicker) || !TextSlot(11, chartCaption) ||
                !TextSlot(17, canTrade ? "Buy [B]" : "Read only") ||
                !TextSlot(18, canTrade && quote.NativeState.Shares.Value > 0 ? "Sell [S]" : string.Empty) ||
                !NumberSlot(22, (float)quote.ChangePercent) ||
                !TextSlot(23, "High") || !MoneySlot(24, quote.High) ||
                !TextSlot(25, "Low") || !MoneySlot(26, quote.Low) ||
                !TextSlot(27, "Current price") || !NumberSlot(28, price) ||
                !TextSlot(29, "Average price") || !MoneySlot(30, quote.Average) ||
                !TextSlot(31, "Avg. change") || !MoneySlot(32, quote.Change) ||
                !TextSlot(33, "Recorded samples") || !NumberSlot(34, quote.RecordedSamples))
                return false;

            if (quote.NativeState.Shares.HasValue)
            {
                if (!TextSlot(35, "Owned") || !NumberSlot(36, quote.NativeState.Shares.Value))
                    return false;
            }
            else if (!TextSlot(35, string.Empty) || !TextSlot(36, string.Empty))
                return false;

            // The installed stock-detail container uses slot 37 for chart labels and slot 38 for prices.
            if (!BeginSlot(37))
                return false;
            for (int i = 0; i < quote.Samples.Length; i++)
                PushText((i + 1).ToString(CultureInfo.InvariantCulture));
            PushText("Now");
            PushNumber(1.5f);
            End();

            if (!BeginSlot(38))
                return false;
            foreach (float sample in quote.Samples)
                PushNumber(sample);
            PushNumber(price);
            End();

            if (Begin("UPDATE_TEXT"))
                End();
            return true;
        }

        private bool TextSlot(int index, string value)
        {
            if (!BeginSlot(index))
                return false;
            PushText(value);
            End();
            return true;
        }

        private bool NumberSlot(int index, float value)
        {
            if (!BeginSlot(index))
                return false;
            PushNumber(value);
            End();
            return true;
        }

        private bool MoneySlot(int index, double dollars)
        {
            int cents = (int)Math.Round(dollars * 100d, MidpointRounding.AwayFromZero);
            return NumberSlot(index, PhoneQuoteFrame.MovieMoney(cents));
        }

        private bool BeginSlot(int index)
        {
            if (!Begin("SET_DATA_SLOT"))
                return false;
            Function.Call(Hash.SCALEFORM_MOVIE_METHOD_ADD_PARAM_INT, index);
            return true;
        }

        private bool Begin(string method)
        {
            return Function.Call<bool>(Hash.BEGIN_SCALEFORM_MOVIE_METHOD, movie.Handle, method);
        }

        private static void PushText(string text)
        {
            Function.Call(Hash.BEGIN_TEXT_COMMAND_SCALEFORM_STRING, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.END_TEXT_COMMAND_SCALEFORM_STRING);
        }

        private static void PushNumber(float value)
        {
            Function.Call(Hash.SCALEFORM_MOVIE_METHOD_ADD_PARAM_FLOAT, value);
        }

        private static void End()
        {
            Function.Call(Hash.END_SCALEFORM_MOVIE_METHOD);
        }

        private void Finish(string result)
        {
            report(result);
            Dispose();
        }

        public void Dispose()
        {
            if (movie == null)
                return;

            // OutputArgument accepts INativeValue. A boxed integer is rejected by this SHVDN release.
            Scaleform releasedMovie = movie;
            movie = null;
            quote = null;
            using (var resource = new OutputArgument(releasedMovie))
                Function.Call(Hash.SET_SCALEFORM_MOVIE_AS_NO_LONGER_NEEDED, resource);
        }
    }
}
