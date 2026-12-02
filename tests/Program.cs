using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using BawsaqOffline;

internal static class Program
{
    private static readonly DateTime Midnight = new DateTime(2026, 1, 2);
    private static readonly int Bet = Companies.IndexOf("BET");
    private static readonly int Fruit = Companies.IndexOf("FRT");
    private static readonly int Facade = Companies.IndexOf("FAC");
    private static readonly int Vapid = Companies.IndexOf("VAP");

    private static int Main()
    {
        Action[] tests =
        {
            CompanyRoster, PriceBoundsAndReversion, TradingAndBalanceLimits, CloseScheduleAndClockRewind,
            SleepAndCatchUpLimit, MissionMovements, StoryMissionDetection, SnapshotRoundTrip, FailedSaveKeepsTradeUncommitted,
            InvalidSnapshotAndConcurrentOpen, BuildAndSessionSafety, NativeQuotesAndHistory,
            NativeMarketCatchUp, NativeQuoteSaveReload, NativeLegacyQuoteHistory, NativeQuoteSnapshotFailure,
            NativePhonePreview, NativePhoneLink, NativeBrowserMouseTargets, NativeMarketInputRelease,
            NativeStoryStockReads, NativeStoryEventQuotes,
            NativeStoryStockOrders, NativeStoryStockRollback, ShareQuantityHoldAndLimits
        };
        int failures = 0;
        foreach (Action test in tests)
        {
            try
            {
                test();
                Console.WriteLine("PASS " + test.Method.Name);
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + error);
            }
        }
        Console.WriteLine((tests.Length - failures) + "/" + tests.Length + " tests passed.");
        return failures == 0 ? 0 : 1;
    }

    private static void CompanyRoster()
    {
        const string expected = "AMU BDG BET BF BIN BLE BRU BTR CNT CRE DGP EYE FAC FRT GOT HAL HVY LSC LST LTD " +
            "MAI PIS PMP PON RON SHK SHR SHT SPU SUB TNK UMA VAP VOM WAP WIW WIZ WZL ZIT";
        Equal(expected, string.Join(" ", Companies.All.Select(company => company.Ticker)));
        Equal(39, Companies.All.Count);
        Equal(-1, Companies.IndexOf("BEN"));
    }

    private static void PriceBoundsAndReversion()
    {
        var high = MarketState.Create();
        var low = MarketState.Create();
        for (int company = 0; company < Companies.All.Count; company++)
        {
            high.Offsets[company] = MarketRules.BaseBandBasisPoints;
            low.Offsets[company] = -MarketRules.BaseBandBasisPoints;
        }
        Market.Observe(high, Midnight);
        Market.Observe(low, Midnight);

        for (int step = 1; step <= 2000; step++)
        {
            DateTime time = Midnight.AddMinutes(step * MarketRules.MinutesPerStep);
            Market.Observe(high, time);
            Market.Observe(low, time);
            for (int company = 0; company < Companies.All.Count; company++)
            {
                int anchor = Companies.All[company].OpeningCents;
                int price = Market.BasePrice(high, company);
                True(price >= (int)Math.Round(anchor * .85) && price <= (int)Math.Round(anchor * 1.15),
                    "Base price left its hard band.");
            }
        }
        Equal(high.RandomState, low.RandomState);
        for (int company = 0; company < Companies.All.Count; company++)
            True(Math.Abs(high.Offsets[company] - low.Offsets[company]) <= 10, "Prices did not revert.");
        Equal(MarketRules.HistoryLimit, high.History.Count);
    }

    private static void TradingAndBalanceLimits()
    {
        var state = MarketState.Create();
        int price = Market.Price(state, Bet);
        Equal(null, Market.Trade(state, Protagonist.Michael, Bet, 2, true));
        Equal(MarketRules.StartingCashCents - 2 * price, state.Accounts[0].Cash);
        Equal(MarketRules.StartingCashCents, state.Accounts[1].Cash);
        Equal(2, state.Accounts[0].Shares[Bet]);
        Equal(price, Market.Price(state, Bet));
        Equal(null, Market.Trade(state, Protagonist.Michael, Bet, 1, false));
        Equal(MarketRules.StartingCashCents - price, state.Accounts[0].Cash);
        Equal(1, state.Accounts[0].Shares[Bet]);
        True(Market.Trade(state, Protagonist.Michael, Bet, 2, false) != null, "Allowed an uncovered sale.");
        True(Market.Trade(state, Protagonist.Michael, Bet, 1000000, true) != null, "Allowed insufficient funds.");
        True(Market.Trade(state, Protagonist.Michael, Bet, -1, true) != null, "Allowed a negative buy.");
        True(Market.Trade(state, Protagonist.Michael, -1, 1, true) != null, "Allowed an unknown ticker.");
        True(Market.Trade(state, (Protagonist)3, Bet, 1, true) != null, "Allowed an invalid protagonist.");
        Equal(price, Market.Price(state, Bet));

        state.Accounts[0].Cash = MarketRules.MaxCashCents;
        True(Market.Trade(state, Protagonist.Michael, Bet, 1, false) != null, "Allowed balance overflow.");
        Equal(1, state.Accounts[0].Shares[Bet]);
    }

    private static void CloseScheduleAndClockRewind()
    {
        var state = MarketState.Create();
        Market.Observe(state, Midnight.AddMinutes(-10));
        Market.Observe(state, Midnight.AddHours(17));
        Equal(new[] { Midnight, Midnight.AddHours(8), Midnight.AddHours(16) },
            state.History.Select(close => close.GameTime).ToArray());
        long sequence = state.Sequence;
        True(!Market.Observe(state, Midnight.AddHours(17).AddMinutes(29)), "Duplicate clock slot advanced.");
        Market.Observe(state, Midnight.AddHours(7));
        Equal(sequence, state.Sequence);
        Equal(3, state.History.Count);
        Market.Observe(state, Midnight.AddHours(8));
        Equal(sequence + 2, state.Sequence);
        Equal(4, state.History.Count);
        Equal(Midnight.AddHours(8), state.History.Last().GameTime);
        state.Validate();
    }

    private static void SleepAndCatchUpLimit()
    {
        var jump = MarketState.Create();
        var incremental = MarketState.Create();
        Market.Observe(jump, Midnight);
        Market.Observe(incremental, Midnight);
        Market.Observe(jump, Midnight.AddHours(12));
        for (int step = 1; step <= 24; step++)
            Market.Observe(incremental, Midnight.AddMinutes(step * 30));

        Equal(incremental.Offsets, jump.Offsets);
        Equal(24L, jump.Sequence);
        Equal(Midnight.AddHours(8), jump.History.Single().GameTime);
        Market.Observe(jump, Midnight.AddYears(10));
        Equal(24L + MarketRules.MaxCatchUpSteps, jump.Sequence);
        Equal(Midnight.AddYears(10), jump.History.Last().GameTime);
    }

    private static void MissionMovements()
    {
        InDirectory(path =>
        {
            using (var market = MarketSession.Open(path))
            {
                True(!market.RecordStoryEvent(StoryEvent.Hotel), "Recorded a mission before the clock started.");
                market.Observe(Midnight);
                True(market.RecordStoryEvent(StoryEvent.Hotel), "Missed Hotel.");
                True(market.RecordStoryEvent(StoryEvent.Vice), "Missed Vice.");
                True(market.RecordStoryEvent(StoryEvent.Bus), "Missed Bus.");
                True(!market.RecordStoryEvent(StoryEvent.Bus), "Replayed a mission.");
                Equal((market.BasePrice(Vapid) + 1) / 2, market.Price(Vapid));
                market.Observe(Midnight.AddHours(8));
                True(market.Price(Fruit) > market.BasePrice(Fruit), "Fruit failed to rise.");
                True(market.Price(Facade) < market.BasePrice(Facade), "Facade failed to fall.");
                True(market.Price(Vapid) > market.BasePrice(Vapid) / 2, "Vapid failed to start recovering.");
                Equal(market.Price(Fruit), market.History.Single().Price(Fruit));
                market.Observe(Midnight.AddHours(16));
                Equal((market.BasePrice(Bet) * 3 + 1) / 2, market.Price(Bet));
                market.Observe(Midnight.AddDays(5));
                foreach (int company in new[] { Bet, Fruit, Facade, Vapid })
                    Equal(market.BasePrice(company), market.Price(company));
            }
        });
    }

    private static void SnapshotRoundTrip()
    {
        InDirectory(path =>
        {
            int price;
            long balance;
            int latestClose;
            using (var market = MarketSession.Open(path))
            {
                market.Observe(Midnight);
                market.Observe(Midnight.AddHours(8));
                Equal(null, market.Trade(Protagonist.Franklin, Bet, 3, true));
                True(market.RecordStoryEvent(StoryEvent.Hotel), "Missed the event.");
                price = market.Price(Bet);
                balance = market.Cash(Protagonist.Franklin);
                latestClose = market.History.Single().Price(Bet);
            }

            using (var market = MarketSession.Open(path))
            {
                Equal(price, market.Price(Bet));
                Equal(balance, market.Cash(Protagonist.Franklin));
                Equal(3, market.Shares(Protagonist.Franklin, Bet));
                Equal(3L * price, market.PositionValue(Protagonist.Franklin));
                Equal(latestClose, market.History.Single().Price(Bet));
                True(!market.RecordStoryEvent(StoryEvent.Hotel), "Duplicate event after restart.");
                market.Observe(Midnight.AddHours(-1));
                market.Observe(Midnight);
                Equal(2, market.History.Count);
                Equal(null, market.Trade(Protagonist.Franklin, Bet, 1, false));
            }
            True(File.Exists(Path.Combine(path, "market.json.bak")), "Previous snapshot missing.");
        });
    }

    private static void StoryMissionDetection()
    {
        foreach (StoryEvent mission in new[] { StoryEvent.Hotel, StoryEvent.Vice, StoryEvent.Bus })
        {
            var detector = new StoryEventDetector();
            Equal(null, detector.Observe(mission, 10, false, 1000, Midnight));
            Equal(null, detector.Observe(mission, 10, true, 2000, Midnight));
            Equal((StoryEvent?)mission, detector.Observe(null, 11, false, 3500, Midnight));
            Equal(null, detector.Observe(null, 11, false, 4000, Midnight));
        }

        var replay = new StoryEventDetector();
        replay.Observe(StoryEvent.Hotel, 10, false, 1000, Midnight);
        replay.Observe(StoryEvent.Hotel, 10, true, 2000, Midnight);
        Equal(null, replay.Observe(null, 10, false, 3000, Midnight));
        Equal(null, replay.Observe(null, 11, false, 13000, Midnight));

        var failed = new StoryEventDetector();
        failed.Observe(StoryEvent.Bus, 10, false, 1000, Midnight);
        Equal(null, failed.Observe(null, 11, false, 2000, Midnight));

        var resuming = new StoryEventDetector();
        resuming.Observe(StoryEvent.Vice, 10, false, 1000, Midnight);
        resuming.Observe(StoryEvent.Vice, 10, true, 2000, Midnight);
        Equal(null, resuming.Observe(null, 11, false, 2500, Midnight.AddHours(-1)));
        Equal(null, resuming.Observe(null, 12, true, 3000, Midnight));

        var skippedProgress = new StoryEventDetector();
        skippedProgress.Observe(StoryEvent.Bus, 10, false, 1000, Midnight);
        Equal(null, skippedProgress.Observe(StoryEvent.Bus, 12, true, 2000, Midnight));
        Equal(null, skippedProgress.Observe(null, null, false, 2500, Midnight));
    }

    private static void FailedSaveKeepsTradeUncommitted()
    {
        InDirectory(path =>
        {
            using (var market = MarketSession.Open(path))
            {
                market.Observe(Midnight);
                string staging = Path.Combine(path, "market.json.tmp");
                Directory.CreateDirectory(staging);
                try
                {
                    Throws<UnauthorizedAccessException>(() => market.Trade(Protagonist.Trevor, Bet, 1, true));
                    Equal(MarketRules.StartingCashCents, market.Cash(Protagonist.Trevor));
                    Equal(0, market.Shares(Protagonist.Trevor, Bet));
                }
                finally
                {
                    Directory.Delete(staging);
                }
            }

            using (var market = MarketSession.Open(path))
                Equal(0, market.Shares(Protagonist.Trevor, Bet));
        });
    }

    private static void InvalidSnapshotAndConcurrentOpen()
    {
        InDirectory(path =>
        {
            using (var market = MarketSession.Open(path))
                Throws<IOException>(() => MarketSession.Open(path));

            string file = Path.Combine(path, "market.json");
            File.WriteAllText(file, "{ broken json");
            Throws<SerializationException>(() => MarketSession.Open(path));
            Equal("{ broken json", File.ReadAllText(file));
            File.Delete(file);
            using (var market = MarketSession.Open(path))
                Equal(MarketRules.StartingCashCents, market.Cash(Protagonist.Trevor));
        });
    }

    private static void BuildAndSessionSafety()
    {
        var tested = new Version(2, 0, 1013, 20);
        True(StoryModeGate.AllowsHostBuild(tested, true), "Expected development target.");
        True(!StoryModeGate.AllowsHostBuild(tested, false), "Test target must be opt-in.");
        True(!StoryModeGate.AllowsHostBuild(StoryModeGate.TestBuild, true), "Allowed an unmarked edition.");
        True(!StoryModeGate.AllowsHostBuild(null, true), "Allowed an unknown game build.");
        True(!StoryModeGate.AllowsHostBuild(new Version(2, 0, 1158, 13), true),
            "Allowed an unsupported build.");

        for (int signals = 0; signals < 32; signals++)
        {
            bool actual = StoryModeGate.AllowsSession((signals & 1) != 0, (signals & 2) != 0,
                (signals & 4) != 0, (signals & 8) != 0, (signals & 16) != 0);
            Equal(signals == 3, actual);
        }
    }

    private static void NativeQuotesAndHistory()
    {
        InDirectory(path =>
        {
            const string ticker = "FRT";
            const float seededClose = 12.2008f;
            int latestPrice;
            DateTime closeTime;
            int cents;
            float sample;
            string oldSnapshot = Path.Combine(path, "native-quotes.json");
            File.WriteAllText(oldSnapshot, "previous synthetic snapshot");
            using (var feed = NativeQuoteFeed.Open(path))
            {
                DateTime start = Midnight.AddMinutes(-30);
                DateTime end = Midnight.AddHours(16);
                feed.Observe(start);
                True(!feed.TryGetClose(ticker, 0, out closeTime, out cents), "Returned unrecorded history.");

                foreach (Company company in Companies.All)
                {
                    True(feed.TryGetBasePrice(company.Ticker, out cents), "Missing opening quote.");
                    True(cents > 0, "Invalid opening quote.");
                }
                True(feed.TryGetBasePrice("amu", out cents), "Lookup did not accept lowercase ticker.");
                Equal(78148, cents);
                True(feed.TryGetBasePrice("DGP", out cents), "Missing high-priced reference stock.");
                Equal(375154, cents);
                True(feed.TryGetBasePrice("BFA", out cents), "Missing Legacy alias for BF.");
                Equal(21027, cents);
                True(feed.TryGetBasePrice(ticker, out cents), "Missing Fruit opening quote.");
                Equal(1231, cents);
                True(feed.TryGetBasePrice(0x16A5A694u, out cents), "Missing BF stat hash.");
                Equal(21027, cents);
                True(feed.TryGetBasePrice(0xE57E6045u, out cents), "Missing Betta stat hash.");
                Equal(58398, cents);
                True(feed.TryGetBasePrice(0x2FD3ED4Du, out cents), "Missing Suburban stat hash.");
                Equal(387809, cents);
                True(!feed.TryGetBasePrice(0u, out cents), "Accepted an unknown stat hash.");

                for (int index = 0; index < NativeQuoteFeed.ChartSampleCount; index++)
                {
                    True(feed.TryGetChartSample(ticker, index, out sample), "Missing initial chart sample.");
                    Near(seededClose, sample);
                }

                NativeQuoteSummary summary;
                True(feed.TryGetSummary(ticker, 1231, out summary), "Missing summary.");
                Near(12.31f, summary.High);
                Near(seededClose, summary.Low);
                Near(.1092f, summary.AverageChange);
                Near(.1092f / seededClose * 100f, summary.AverageChangePercent);
                True(feed.TryGetSummary(ticker, 1500, out summary), "Rejected game-adjusted price.");
                Near(15f, summary.High);
                Near(15f - seededClose, summary.AverageChange);
                True(feed.TryGetSummary(ticker, 1000, out summary), "Rejected downward game price.");
                Near(10f, summary.Low);
                Near(12.31f, summary.High);
                True(!feed.TryGetSummary(ticker, 0, out summary), "Accepted an invalid game price.");

                feed.Observe(end);
                True(feed.TryGetBasePrice(ticker, out latestPrice), "Lost quote after advancing.");
                for (int age = 0; age < 3; age++)
                {
                    True(feed.TryGetClose(ticker, age, out closeTime, out cents), "Missing daily close.");
                    Equal(end.AddHours(-8 * age), closeTime);
                    int index = NativeQuoteFeed.ChartSampleCount - 1 - age;
                    True(feed.TryGetChartSample(ticker, index, out sample), "Missing recorded chart sample.");
                    Near(cents / 100f, sample);
                    if (age == 0)
                        Equal(latestPrice, cents);
                }

                True(feed.TryGetChartSample(ticker, 1, out sample), "Lost older seeded chart sample.");
                Near(seededClose, sample);
                True(feed.TryGetChartSample(0xBFA67171u, 4, out sample), "Missing Fruit chart by stat hash.");
                Near(latestPrice / 100f, sample);
                True(!feed.TryGetChartSample(0u, 0, out sample), "Returned a chart for an unknown stat hash.");
                True(!feed.TryGetChartSample(ticker, 5, out sample), "Accepted an out-of-range chart index.");
                True(!feed.TryGetClose(ticker, 3, out closeTime, out cents), "Returned history before first sample.");
                True(!feed.TryGetClose(ticker, -1, out closeTime, out cents), "Accepted negative history age.");
                True(!feed.TryGetBasePrice("LCN", out cents), "Returned a quote for an unknown company.");
                feed.Observe(end.AddMinutes(29));
                feed.Observe(end.AddHours(-1));
                True(feed.TryGetClose(ticker, 0, out closeTime, out cents), "Lost a close after save-clock rewind.");
                Equal(end.AddHours(-8), closeTime);
                feed.Observe(end);
                True(feed.TryGetBasePrice(ticker, out cents), "Lost quote after returning to a known slot.");
                Equal(latestPrice, cents);
            }

            using (var feed = NativeQuoteFeed.Open(path))
            {
                for (int age = 0; age < 3; age++)
                {
                    True(feed.TryGetClose(ticker, age, out closeTime, out cents), "Lost history on reopen.");
                    Equal(Midnight.AddHours(16 - 8 * age), closeTime);
                    if (age == 0)
                        Equal(latestPrice, cents);
                }
                for (int day = 1; day <= 31; day++)
                    feed.Observe(Midnight.AddDays(day));
                True(feed.TryGetClose(ticker, MarketRules.HistoryLimit - 1, out closeTime, out cents),
                    "Dropped a retained close.");
                True(!feed.TryGetClose(ticker, MarketRules.HistoryLimit, out closeTime, out cents),
                    "Exceeded the history cap.");
            }

            Equal("previous synthetic snapshot", File.ReadAllText(oldSnapshot));
            True(!File.Exists(Path.Combine(path, "market.json")), "A trading snapshot was created.");
            string snapshot = File.ReadAllText(Path.Combine(path, "native-quotes-reference.json"));
            True(!snapshot.Contains("Accounts") && !snapshot.Contains("EventStarts"), "Stored fallback state.");
        });
    }

    private static void NativeMarketCatchUp()
    {
        InDirectory(jumpPath => InDirectory(stepPath =>
        {
            DateTime target = Midnight.AddYears(1);
            using (var jump = NativeQuoteFeed.Open(jumpPath))
            using (var step = NativeQuoteFeed.Open(stepPath))
            {
                jump.Observe(Midnight);
                jump.Observe(target);
                step.Observe(target.AddHours(-32));
                for (int slot = 1; slot <= 64; slot++)
                    step.Observe(target.AddHours(-32).AddMinutes(slot * 30));

                DateTime time;
                int cents;
                True(jump.TryGetClose("BET", 3, out time, out cents), "Missing catch-up close.");
                Equal(target.AddHours(-24), time);
                True(!jump.TryGetClose("BET", 4, out time, out cents), "Catch-up exceeded 32 hours.");
            }

            using (var jump = NativeQuoteFeed.Open(jumpPath))
            using (var step = NativeQuoteFeed.Open(stepPath))
            {
                jump.Observe(target.AddHours(8));
                step.Observe(target.AddHours(8));
                bool moved = false;
                foreach (Company company in Companies.All)
                {
                    int catchUpPrice, incrementalPrice;
                    True(jump.TryGetBasePrice(company.Ticker, out catchUpPrice), "Missing catch-up quote.");
                    True(step.TryGetBasePrice(company.Ticker, out incrementalPrice), "Missing incremental quote.");
                    Equal(incrementalPrice, catchUpPrice);
                    NativeQuoteMarket.Reference entry = NativeQuoteMarket.ForCompany(Companies.IndexOf(company.Ticker));
                    moved |= catchUpPrice != entry.OpeningCents;
                    True(catchUpPrice >= entry.MinimumCents && catchUpPrice <= entry.MaximumCents,
                        "Native quote exceeded its reference bounds.");
                }
                True(moved, "Reference quotes did not move.");
            }
        }));
    }

    private static void NativeQuoteSaveReload()
    {
        InDirectory(path =>
        {
            DateTime firstSave = Midnight.AddHours(7.5);
            DateTime secondSave = firstSave.AddHours(40);
            const string stock = "BET";
            int firstPrice, secondPrice;
            using (var feed = NativeQuoteFeed.Open(path))
            {
                feed.Observe(Midnight.AddMinutes(-30));
                feed.Observe(firstSave);
                True(feed.TryGetBasePrice(stock, out firstPrice), "Missing first-save price.");
                for (DateTime time = firstSave.AddHours(8); time <= secondSave; time = time.AddHours(8))
                    feed.Observe(time);
                True(feed.TryGetBasePrice(stock, out secondPrice), "Missing later-save price.");
                True(firstPrice != secondPrice, "Fixture did not move the stock.");
            }

            using (var feed = NativeQuoteFeed.Open(path))
            {
                int cents;
                DateTime closeTime;
                for (int reload = 0; reload < 3; reload++)
                {
                    feed.Observe(firstSave);
                    True(feed.TryGetBasePrice(stock, out cents), "Missing reloaded earlier quote.");
                    Equal(firstPrice, cents);
                    True(feed.TryGetClose(stock, 0, out closeTime, out cents), "Missing earlier close.");
                    Equal(Midnight, closeTime);

                    feed.Observe(secondSave);
                    True(feed.TryGetBasePrice(stock, out cents), "Missing reloaded later quote.");
                    Equal(secondPrice, cents);
                    for (int age = 0; age < 6; age++)
                    {
                        True(feed.TryGetClose(stock, age, out closeTime, out cents), "Missing recorded close.");
                        Equal(Midnight.AddHours(40 - 8 * age), closeTime);
                    }
                    True(!feed.TryGetClose(stock, 6, out closeTime, out cents), "A replay duplicated a close.");
                }

                feed.Observe(Midnight.AddDays(-3));
                True(!feed.TryGetClose(stock, 0, out closeTime, out cents), "A far rewind exposed future closes.");
                True(feed.TryGetBasePrice(stock, out cents), "An unobserved older slot lost its quote.");
                Equal(secondPrice, cents);
            }
        });
    }

    private static void NativeLegacyQuoteHistory()
    {
        InDirectory(path =>
        {
            long midnightSlot = Midnight.Ticks / QuoteSeries.TicksPerSlot;
            long morningSlot = midnightSlot + MarketRules.HistoryEverySteps;
            var prices = new int[Companies.All.Count];
            var anchors = new string[prices.Length];
            for (int company = 0; company < prices.Length; company++)
            {
                NativeQuoteMarket.Reference reference = NativeQuoteMarket.ForCompany(company);
                prices[company] = reference.OpeningCents;
                anchors[company] = reference.OpeningDollars.ToString("R", CultureInfo.InvariantCulture);
            }
            string opening = string.Join(",", prices);
            prices[Bet] += 50;
            string repeated = string.Join(",", prices);
            string json = "{\"Version\":1,\"ObservedSlot\":" + midnightSlot +
                ",\"RandomState\":1,\"Prices\":[" + repeated + "],\"Anchors\":[" + string.Join(",", anchors) +
                "],\"Closes\":[{\"Slot\":" + midnightSlot + ",\"Prices\":[" + opening +
                "]},{\"Slot\":" + morningSlot + ",\"Prices\":[" + opening +
                "]},{\"Slot\":" + midnightSlot + ",\"Prices\":[" + repeated + "]}]}";
            File.WriteAllText(Path.Combine(path, "native-quotes-reference.json"), json);

            using (var feed = NativeQuoteFeed.Open(path))
            {
                DateTime closeTime;
                int cents;
                True(feed.TryGetClose("BET", 0, out closeTime, out cents), "Lost the legacy close.");
                Equal(Midnight, closeTime);
                Equal(prices[Bet], cents);
                True(!feed.TryGetClose("BET", 1, out closeTime, out cents), "A legacy close was duplicated.");
                feed.Observe(Midnight.AddHours(8));
                True(feed.TryGetClose("BET", 0, out closeTime, out cents), "The migrated feed missed its next close.");
                Equal(Midnight.AddHours(8), closeTime);
            }
        });
    }

    private static void NativeQuoteSnapshotFailure()
    {
        InDirectory(path =>
        {
            string snapshot = Path.Combine(path, "native-quotes-reference.json");
            string staging = snapshot + ".tmp";
            using (var feed = NativeQuoteFeed.Open(path))
            {
                feed.Observe(Midnight);
                Throws<IOException>(() => NativeQuoteFeed.Open(path));
                Directory.CreateDirectory(staging);
                try
                {
                    Throws<UnauthorizedAccessException>(() => feed.Observe(Midnight.AddHours(8)));
                    DateTime time;
                    int cents;
                    True(!feed.TryGetClose("BET", 0, out time, out cents), "Published an unsaved close.");
                }
                finally
                {
                    Directory.Delete(staging);
                }
                feed.Observe(Midnight.AddHours(8));
            }

            File.WriteAllText(snapshot, "{ broken json");
            Throws<SerializationException>(() => NativeQuoteFeed.Open(path));
            Equal("{ broken json", File.ReadAllText(snapshot));
        });
    }

    private static void NativePhonePreview()
    {
        Equal(38, PhoneQuoteFrame.StepCompany(0, -1));
        Equal(0, PhoneQuoteFrame.StepCompany(38, 1));
        Equal(4, PhoneQuoteFrame.StepCompany(38, 5));
        Equal(34, PhoneQuoteFrame.StepCompany(0, -5));

        InDirectory(path =>
        {
            using (var feed = NativeQuoteFeed.Open(path))
            {
                var opening = PhoneQuoteFrame.Read(feed, 0, 1234567);
                Equal(78148, opening.Cents);
                Equal(1234567, opening.StoryCash.Value);
                Equal(5, opening.Samples.Length);
                Equal(0, opening.RecordedSamples);
                True(!opening.CanTrade, "Allowed trading at a quote with unknown native state.");
                True(opening.High >= opening.Average && opening.Average >= opening.Low,
                    "Native detail statistics are out of order.");
                double expectedAverage = (opening.Samples.Sum(sample => (double)sample) + 781.48d) / 6d;
                True(Math.Abs(opening.Average - expectedAverage) < .000001d, "The average must include the live quote.");
                True(opening.Change < 0d && opening.ChangePercent < 0d, "The opening change should be negative.");
                Equal(78148, (int)Math.Floor((double)PhoneQuoteFrame.MovieMoney(78148) * 100d));
                Equal(-13, (int)Math.Floor((double)PhoneQuoteFrame.MovieMoney(-13) * 100d));
                for (int company = 0; company < Companies.All.Count; company++)
                {
                    var companyFrame = PhoneQuoteFrame.Read(feed, company, null);
                    Equal(Companies.All[company], companyFrame.Company);
                    Equal(5, companyFrame.Samples.Length);
                    Equal(Companies.All[company].Ticker == "BF" ? "BFA" : Companies.All[company].Ticker,
                        companyFrame.DisplayTicker);
                    True(!companyFrame.StoryCash.HasValue, "Unavailable cash was replaced with a fictional balance.");
                    int highest = NativeQuoteMarket.ForCompany(company).MaximumCents;
                    Equal(highest, (int)Math.Floor((double)PhoneQuoteFrame.MovieMoney(highest) * 100d));
                }
                feed.Observe(Midnight);
                feed.Observe(Midnight.AddHours(24));
                Equal(null, PhoneQuoteFrame.Read(feed, -1, null));
                Equal(null, PhoneQuoteFrame.Read(feed, Companies.All.Count, null));
                var updated = PhoneQuoteFrame.Read(feed, 0, 1234567);
                True(updated.Cents != opening.Cents, "The preview continued showing the opening quote.");
                Equal(3, updated.RecordedSamples);
                for (int age = 0; age < 3; age++)
                {
                    DateTime time;
                    int cents;
                    True(feed.TryGetClose("AMU", age, out time, out cents), "Preview test missed a closing sample.");
                    Near(cents / 100f, updated.Samples[updated.Samples.Length - 1 - age]);
                }
                feed.Observe(Midnight.AddHours(40));
                var fullHistory = PhoneQuoteFrame.Read(feed, 0, 1234567);
                Equal(5, fullHistory.RecordedSamples);
                True(fullHistory.Samples.Distinct().Count() > 1, "Five recorded closes did not replace the baseline.");
            }
        });
    }

    private static void NativePhoneLink()
    {
        True(BawsaqLinkHandoff.IsMaintenancePage(4, 15), "BAWSAQ maintenance did not match.");
        True(!BawsaqLinkHandoff.IsMaintenancePage(4, 1), "A regular BAWSAQ page matched.");
        True(!BawsaqLinkHandoff.IsMaintenancePage(7, 15), "An LCN page matched.");
        True(!BawsaqLinkHandoff.IsMaintenancePage(0, 15), "An unknown website matched.");

        var link = new BawsaqLinkHandoff();
        True(!link.BrowserClosed(), "Opened the local market with no BAWSAQ visit.");
        True(link.ObservePage(true, true), "A recognized BAWSAQ link skipped immediate automatic close.");
        link.MarkCloseRequested(1120);
        True(!link.ObservePage(true, true), "The same visit requested a second close.");
        True(!link.ObservePage(false, false), "A transition to a blank page requested a close.");
        True(link.BrowserClosed(), "Native browser cleanup dropped the pending handoff.");
        True(!link.BrowserClosed(), "Opened the local market twice for the same visit.");

        True(!link.ObservePage(true, false), "Disabled automatic close made a request.");
        True(!link.ObservePage(true, false), "Disabled automatic close made a delayed request.");
        True(link.BrowserClosed(), "Disabling automatic close broke the manual shortcut.");

        link.ObservePage(true, false);
        link.ObservePage(false, false);
        True(!link.BrowserClosed(), "Navigating away opened the offline market.");

        True(link.ObservePage(true, true), "Could not rearm after leaving maintenance.");
        link.MarkCloseRequested(4120);
        True(!link.ExpireCloseRequest(5619), "Close request expired too early.");
        True(link.ExpireCloseRequest(5620), "Close request did not expire.");
        True(!link.ObservePage(true, true), "An expired close request retried itself.");
        True(link.BrowserClosed(), "A timed-out request broke the manual shortcut.");
        link.ObservePage(true, false);
        link.Reset();
        True(!link.BrowserClosed(), "A session reset left a pending handoff.");
    }

    private static void NativeMarketInputRelease()
    {
        var release = new MarketInputRelease();
        True(!release.IsActive, "Input was blocked before the market closed.");
        release.Begin();
        for (int frame = 0; frame < 180; frame++)
        {
            release.Observe(true);
            True(release.IsActive, "A held close click leaked back to gameplay.");
        }
        release.Observe(false);
        True(release.IsActive, "The button-release frame reached gameplay.");
        release.Observe(true);
        release.Observe(false);
        True(release.IsActive, "A second press did not reset the release delay.");
        release.Observe(false);
        True(!release.IsActive, "Gameplay input stayed blocked after both neutral frames.");
        release.Begin();
        release.Reset();
        True(!release.IsActive, "Input stayed blocked after a Story Mode session reset.");
    }

    private static void NativeBrowserMouseTargets()
    {
        float y = BrowserButton.Top + BrowserButton.Height / 2;
        float previousRight = 0;
        foreach (BrowserButton button in StockBrowserControls.Buttons)
        {
            True(button.Left >= previousRight && button.Left + button.Width <= 1f, "Overlapping browser controls.");
            Equal(button.Action, StockBrowserControls.Hit(button.Left + button.Width / 2, y));
            Equal(BrowserAction.None, StockBrowserControls.Hit(button.Left, BrowserButton.Top - .01f));
            previousRight = button.Left + button.Width;
        }
        Equal(BrowserAction.None, StockBrowserControls.Hit(.8f, y));
        Equal(BrowserAction.None, StockBrowserControls.Hit(float.NaN, y));
        Equal(BrowserAction.None, StockBrowserControls.Hit(.7f, 1f));
        Equal(-1, StockBrowserControls.QuantityDirection(BrowserAction.Fewer));
        Equal(1, StockBrowserControls.QuantityDirection(BrowserAction.More));
        Equal(0, StockBrowserControls.QuantityDirection(BrowserAction.Confirm));
    }

    private static void NativeStoryStockReads()
    {
        const int stocks = 57326, stats = 60207, saved = 114931 + 20571;
        const int bettaRow = 43, bettaStat = 32;
        const int positivePulse = (1 << 0) | (1 << 4) | (1 << 16);
        int row = stocks + 1 + bettaRow * 36;
        var globals = new Dictionary<int, int>
        {
            { stocks, 80 }, { stats, 39 }, { row + 8, 1 }, { row + 35, bettaStat },
            { stats + 1 + bettaStat * 7, unchecked((int)0xE57E6045u) },
            { saved, 10 }, { saved + 22, 10 }, { saved + 3, bettaRow }, { saved + 25, 12 },
            { saved + 33, 10 }, { saved + 55, 10 },
            { saved + 442, 1 }, { saved + 443, 8 }, { saved + 452, 8 }, { saved + 461, 8 },
            { saved + 444, bettaRow }, { saved + 453, 3 }, { saved + 462, positivePulse }
        };
        Func<int, int?> read = index =>
        {
            int value;
            return globals.TryGetValue(index, out value) ? value : 0;
        };
        EnhancedStockState state = EnhancedStockState.Read(read, Bet, 0);
        Equal((int?)12, state.Shares);
        Equal((float?)1.5f, state.Multiplier);
        Equal((int?)0, EnhancedStockState.Read(read, Bet, 1).Shares);
        Equal(null, EnhancedStockState.Read(read, Fruit, 0).Shares);

        InDirectory(path =>
        {
            using (var feed = NativeQuoteFeed.Open(path))
            {
                var adjusted = PhoneQuoteFrame.Read(feed, Bet, 10000, state);
                Equal(87597, adjusted.Cents);
                int baseCents;
                True(feed.TryGetBasePrice("BET", out baseCents), "Missing Betta base quote.");
                Equal(58398, baseCents);
                Equal((int?)12, adjusted.NativeState.Shares);
            }
        });

        globals[saved + 462] &= ~1;
        Equal((float?)0.5f, EnhancedStockState.Read(read, Bet, 0).Multiplier);
        globals[saved + 442] = 0;
        Equal((float?)1f, EnhancedStockState.Read(read, Bet, 0).Multiplier);
        globals[saved + 443] = 7;
        Equal((float?)1f, EnhancedStockState.Read(read, Bet, 0).Multiplier);
        globals[saved + 442] = 1;
        state = EnhancedStockState.Read(read, Bet, 0);
        Equal(null, state.Multiplier);
        Equal((int?)12, state.Shares);
        globals[stocks] = 79;
        Equal(null, EnhancedStockState.Read(read, Bet, 0).Shares);

        const int halfChange = (1 << 0) | (1 << 5) | (1 << 16);
        Near(1.25f, EnhancedStockState.EventMultiplier(9, halfChange | (1 << 6) | (1 << 8), false));
        Near(1.25f, EnhancedStockState.EventMultiplier(3, halfChange | (1 << 11) | (1 << 13), false));
        Near(1f, EnhancedStockState.EventMultiplier(0, halfChange, false));
        Near(1f, EnhancedStockState.EventMultiplier(9, halfChange | (1 << 1), true));
        Near(2f, EnhancedStockState.LimitGain(1.5f, 699999999));
        Near(1.5f, EnhancedStockState.LimitGain(1.5f, 700000000));
        Near(1.25f, EnhancedStockState.LimitGain(1.5f, 850000000));
        Near(1f, EnhancedStockState.LimitGain(1.5f, 1000000000));
    }

    private static void NativeStoryEventQuotes()
    {
        const int stocks = 57326, stats = 60207, saved = 114931 + 20571;
        const int positive = 1, magnitudeHalf = 1 << 16, durationThreeTicks = 1 << 3;
        int[] companies = { Bet, Fruit, Facade, Vapid, Companies.IndexOf("TNK") };
        int[] rows = { 43, 15, 12, 36, 33 };
        int[] statSlots = { 32, 12, 11, 26, 23 };
        uint[] hashes = { 0xE57E6045u, 0xBFA67171u, 0x9FDF3EEBu, 0x52ABB392u, 0x630CF477u };
        var globals = new Dictionary<int, int>
        {
            { stocks, 80 }, { stats, 39 }, { saved, 10 }, { saved + 22, 10 },
            { saved + 442, companies.Length }, { saved + 443, 8 }, { saved + 452, 8 }, { saved + 461, 8 }
        };
        for (int i = 0; i < companies.Length; i++)
        {
            int stock = stocks + 1 + rows[i] * 36;
            globals[stock + 8] = 1;
            globals[stock + 35] = statSlots[i];
            globals[stats + 1 + statSlots[i] * 7] = unchecked((int)hashes[i]);
            globals[saved + 444 + i] = rows[i];
            globals[saved + 453 + i] = 3;
            // Exercise the directions reported for Hotel, Vice, Bus and Hitch Lift with fixture magnitudes.
            bool rises = i == 0 || i == 1 || i == 4;
            globals[saved + 462 + i] = durationThreeTicks | magnitudeHalf | (rises ? positive : 0);
        }

        var read = ReadStoryGlobals(globals);
        InDirectory(path =>
        {
            using (var feed = NativeQuoteFeed.Open(path))
            {
                feed.Observe(Midnight);
                feed.Observe(Midnight.AddHours(8));
                for (int i = 0; i < companies.Length; i++)
                {
                    int company = companies[i];
                    string ticker = Companies.All[company].Ticker;
                    int baseCents;
                    True(feed.TryGetBasePrice(ticker, out baseCents), "Missing base quote for " + ticker);
                    var active = PhoneQuoteFrame.Read(feed, company, 10000, EnhancedStockState.Read(read, company, 0));
                    True(active.CanTrade, "An active event prevented a verified local quote for " + ticker);
                    double expectedMultiplier = i == 0 || i == 1 || i == 4 ? 1.5d : .5d;
                    Equal((int)Math.Floor(baseCents * expectedMultiplier), active.Cents);
                    Equal(1, active.RecordedSamples);
                    Near(baseCents / 100f, active.Samples[4]);

                    globals[saved + 453 + i] = 0;
                    var expired = PhoneQuoteFrame.Read(feed, company, 10000, EnhancedStockState.Read(read, company, 0));
                    Equal(baseCents, expired.Cents);
                    Equal(active.Samples, expired.Samples);
                }
            }
        });
    }

    private static Dictionary<int, int> EmptyStoryPortfolio()
    {
        const int stocks = 57326, stats = 60207, saved = 114931 + 20571, cash = 62201;
        const int bettaRow = 43, bettaStat = 32;
        int row = stocks + 1 + bettaRow * 36;
        return new Dictionary<int, int>
        {
            { stocks, 80 }, { stats, 39 }, { row + 8, 1 }, { row + 35, bettaStat },
            { stats + 1 + bettaStat * 7, unchecked((int)0xE57E6045u) },
            { saved, 10 }, { saved + 11, 10 }, { saved + 22, 10 },
            { cash, 3 }, { cash + 1, 1000 },
            { saved + 34, 27 }, { saved + 56, 2 }
        };
    }

    private static Func<int, int?> ReadStoryGlobals(Dictionary<int, int> globals)
    {
        return index =>
        {
            int value;
            return globals.TryGetValue(index, out value) ? value : 0;
        };
    }

    private static void NativeStoryStockOrders()
    {
        const int saved = 114931 + 20571, cashCache = 62202;
        var globals = EmptyStoryPortfolio();
        var read = ReadStoryGlobals(globals);
        int cashStat = 1000;
        var adapter = new StoryStockTrade(read, (index, value) => globals[index] = value,
            player => cashStat, (player, value) => { cashStat = value; return true; });
        var buy = new StockOrder(Bet, 0, 1, 58398, true, 1000, 0);

        Equal(StockTradeResult.Inactive, adapter.Execute(buy, () => false));
        Equal(StockTradeResult.InsufficientCash, adapter.Execute(
            new StockOrder(Bet, 0, 2, 58398, true, 1000, 0), () => true));
        globals[cashCache] = 999;
        Equal(StockTradeResult.UnverifiedState, adapter.Execute(buy, () => true));
        globals[cashCache] = 1000;
        Equal(0, EnhancedStockState.ReadPortfolio(read, 0).Count);

        Equal(StockTradeResult.Completed, adapter.Execute(buy, () => true));
        Equal(416, cashStat);
        Equal(416, globals[cashCache]);
        Equal(43, globals[saved + 1]);
        Equal(1, globals[saved + 23]);
        Near(583.98f, BitConverter.ToSingle(BitConverter.GetBytes(globals[saved + 12]), 0));
        Equal(new[] { Bet }, EnhancedStockState.ReadPortfolio(read, 0).ToArray());
        Equal(StockTradeResult.Changed, adapter.Execute(buy, () => true));
        Equal(StockTradeResult.InsufficientShares, adapter.Execute(
            new StockOrder(Bet, 0, 2, 58398, false, 416, 1), () => true));
        Equal(StockTradeResult.Completed, adapter.Execute(
            new StockOrder(Bet, 0, 1, 58398, false, 416, 1), () => true));
        Equal(999, cashStat);
        Equal(999, globals[cashCache]);
        Equal(0, globals[saved + 23]);
        Equal(0, globals[saved + 12]);
        Equal(0, EnhancedStockState.ReadPortfolio(read, 0).Count);
        Equal(27, globals[saved + 34]);
        Equal(2, globals[saved + 56]);

        for (int slot = 0; slot < 10; slot++)
        {
            globals[saved + 1 + slot] = slot;
            globals[saved + 23 + slot] = 1;
        }
        Equal(StockTradeResult.PortfolioFull, adapter.Execute(
            new StockOrder(Bet, 0, 1, 58398, true, 999, 0), () => true));
        Equal(0, EnhancedStockState.ReadPortfolio(read, 0).Count);
        Equal(999, cashStat);
    }

    private static void NativeStoryStockRollback()
    {
        const int saved = 114931 + 20571, cashCache = 62202;
        var globals = EmptyStoryPortfolio();
        var read = ReadStoryGlobals(globals);
        int cashStat = 1000;
        var buy = new StockOrder(Bet, 0, 1, 58398, true, 1000, 0);
        bool failWhileWritingShares = true;
        bool failToRestoreCash = false;
        var adapter = new StoryStockTrade(read, (index, value) =>
        {
            globals[index] = value;
            if (failWhileWritingShares && index == saved + 23 && value == 1)
                throw new InvalidOperationException("Simulated interrupted native write.");
        }, player => cashStat, (player, value) =>
        {
            if (!(failToRestoreCash && value == 1000))
                cashStat = value;
            return false;
        });

        Equal(StockTradeResult.RolledBack, adapter.Execute(buy, () => true));
        failWhileWritingShares = false;
        Equal(StockTradeResult.RolledBack, adapter.Execute(buy, () => true));
        Equal(1000, cashStat);
        Equal(1000, globals[cashCache]);
        Equal(0, globals[saved + 1]);
        Equal(0, globals[saved + 12]);
        Equal(0, globals[saved + 23]);
        failToRestoreCash = true;
        Equal(StockTradeResult.RollbackFailed, adapter.Execute(buy, () => true));
        Equal(1000, globals[cashCache]);
        Equal(0, globals[saved + 23]);
    }

    private static void ShareQuantityHoldAndLimits()
    {
        var input = new ShareQuantityInput();
        Equal(1, input.Press(1, 1, 0));
        Equal(0, input.Press(1, 1, 180));
        Equal(0, input.Repeat(319));
        Equal(1, input.Repeat(320));
        Equal(0, input.Repeat(404));
        Equal(5, input.Repeat(550));
        Equal(25, input.Repeat(1000));
        Equal(100, input.Repeat(1600));
        Equal(500, input.Repeat(2500));
        input.Release(1);
        Equal(0, input.Repeat(3000));
        Equal(-10, input.Press(-1, 10, 3000));
        Equal(-10, input.Repeat(3320));
        Equal(-500, input.Repeat(5500));
        input.Stop();
        Equal(0, input.Repeat(6000));

        int start = int.MaxValue - 100;
        Equal(1, input.Press(1, 1, start));
        Equal(0, input.Repeat(unchecked(start + 319)));
        Equal(1, input.Repeat(unchecked(start + 320)));

        int affordable = StockOrder.MaxBuyShares(3, 101, 0);
        Equal(2, affordable);
        Equal(3L, new StockOrder(Bet, 0, affordable, 101, true, 3, 0).CashDollars);
        Equal(4L, new StockOrder(Bet, 0, affordable + 1, 101, true, 3, 0).CashDollars);
        Equal(1, StockOrder.MaxBuyShares(1000, 58398, 0));
        Equal(0, StockOrder.MaxBuyShares(583, 58398, 0));
        Equal(1, StockOrder.MaxBuyShares(int.MaxValue, 1, int.MaxValue - 1));
        Equal(0, StockOrder.MaxBuyShares(0, 1, 0));
        Equal(affordable, ShareQuantityInput.Limit(1, 500, affordable));
        Equal(1, ShareQuantityInput.Limit(2, -500, affordable));
        Equal(0, ShareQuantityInput.Limit(1, 500, 0));
        Equal(1, ShareQuantityInput.Limit(2, 0, 1));
        Equal(int.MaxValue, ShareQuantityInput.Limit(int.MaxValue, 500, int.MaxValue));
        Equal(9, ShareQuantityInput.Limit(1, 500, 9));
    }

    private static void InDirectory(Action<string> test)
    {
        string path = Path.Combine(Path.GetTempPath(), "BawsaqOffline.Tests." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            test(path);
        }
        finally
        {
            foreach (string file in Directory.GetFiles(path))
                File.Delete(file);
            Directory.Delete(path);
        }
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (expected is Array && actual is Array)
        {
            if (((Array)(object)expected).Cast<object>().SequenceEqual(((Array)(object)actual).Cast<object>()))
                return;
        }
        else if (EqualityComparer<T>.Default.Equals(expected, actual))
        {
            return;
        }
        throw new InvalidOperationException("Expected " + expected + ", got " + actual);
    }

    private static void True(bool result, string message)
    {
        if (!result)
            throw new InvalidOperationException(message);
    }

    private static void Near(float expected, float actual)
    {
        True(Math.Abs(expected - actual) <= .00001f, "Expected " + expected + ", got " + actual);
    }
}
