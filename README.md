# BAWSAQ Offline for GTA V Enhanced

An offline BAWSAQ market for GTA V Enhanced on PC in Story Mode. It uses the installed game's original stock-detail renderer, Story Mode cash and save-owned holdings. Select BAWSAQ in the in-game phone to open the local market. The project source is MIT licensed.

Inspired by **Fix BAWSAQ Offline for GTA V Legacy** by omesis-sec. This project adapts its reference prices and market parameters for Enhanced. The MIT attribution is included in [LICENSE](LICENSE). [Legacy project on GitHub](https://github.com/omesis-sec/fix-bawsaq-mod)

The phone link hands off to a local browser instance after GTA's browser closes. Full integration would put the offline feed inside the original browser controller. The interfaces examined for Enhanced `1.0.1013.20` expose the current website and community-history reads. A supported way to register an offline feed with the original controller remains unverified.

## Build and test

On Windows with .NET Framework 4.8, run the following from the project directory. The test suite uses the Windows C# compiler and has no game or package dependencies.

```powershell
.\build.ps1
```

This runs the standalone tests and builds `build\BawsaqOffline.NativeQuotes.dll`. To also compile the earlier F10 adapter, supply the path to a reviewed SHVDN v3 API assembly. The compiler uses it as a reference.

```powershell
.\build.ps1 -ShvdnReference 'C:\path\to\ScriptHookVDotNet3.dll'
```

## Native phone integration

`NativeQuoteFeed` starts with the 39 prices reported for the April 2026 BAWSAQ listing by Fix BAWSAQ Offline. Its local simulation follows the Legacy mod's drifting price anchors and volatility tiers. It advances on the in-game clock every 30 minutes, caps catch-up at 64 steps, and records closes at 00:00, 08:00, and 16:00. The snapshot is `native-quotes-reference.json` with an exclusive writer lock. Earlier synthetic snapshots have their own filename. [Reference listing and simulation parameters](https://github.com/omesis-sec/fix-bawsaq-mod/blob/bcf3d9e9f8b5f90b0edb6fdf74d1f9d5ff77da63/src/BawsaqOffline.cs#L92-L154)

- `TryGetBasePrice` returns the local base price in cents by ticker. `BF` and `BFA` refer to the same company.
- `TryGetClose` returns recorded closes in cents and timestamps, with age zero selecting the newest. `TryGetChartSample` returns five dollar-valued samples in chart order, oldest first. Recorded closes progressively replace the baseline samples calculated from the reference listing's opening price and change.
- `TryGetSummary` accepts the game-calculated display price in cents. It returns high, low, and change from the five-sample average using the Enhanced stock controller's formula. The eventual adapter supplies the game clock on the Story Mode script thread. GTA owns the intended display price, cash, trades, holdings, and mission effects.

Quotes and chart samples also accept the exact build's community stat hashes. The controller uses `SM_PRICE_BFA` for BF, `SM_PRICE_MOL` for Betta, and `SM_PRICE_PKW` for Suburban. [Enhanced community stat names](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/stock_controller.c#L5566-L5722)

### Adapter diagnosis

Enhanced `1.0.1013.20` has separate BAWSAQ and LCN stock-detail pages in the original browser. BAWSAQ's chart calls community history. LCN's chart reads the local stock history ring. The BAWSAQ detail page can include the current displayed price in its chart and average. The controller uses the five historical samples for its average. An adapter should supply base prices and history entries so each game script can calculate its own display values. [Exact-build phone stock detail](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/appinternet.c#L554900-L555051) · [Exact-build stock controller](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/stock_controller.c#L235-L315)

The installed Script Hook V is `3725.0.1013.20` and the installed ScriptHookVDotNet v3 API assembly reports `3.9.0`. The public Enhanced native catalog has website and page ID readers and community stock history reads. A registration interface for offline BAWSAQ or a local price provider could not be verified. This is the open dependency for a native adapter. [Enhanced native catalog](https://github.com/alloc8or/gta5-nativedb-data/blob/master/natives_gen9.json)

### Local Story Mode market

Build the local market against the installed Enhanced scripting assembly. Substitute the path to the API DLL in your game installation.

```powershell
.\build.ps1 -ShvdnReference 'C:\path\to\ScriptHookVDotNet3.dll' -BuildPhonePreview
```

The build stages `BawsaqOffline.PhonePreview.dll` and its opt-in INI in `build\phone-preview\`. With GTA closed, deploy those two files to the configured `scripts` folder. In Story Mode, select the original `www.bawsaq.com` link from the phone. With `EnablePhoneLinkHandoff=true`, the handoff starts as soon as the browser identifies BAWSAQ. The game's browser exits using its normal Story Mode close request, then the local stock page opens. If the handoff times out, close the browser from the maintenance page to open the same local market. With `EnablePhoneLinkHandoff=false`, the original website opens normally and the manual shortcut is available from its maintenance page. [Exact-build browser source](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/appinternet.c)

Use the mouse to select **Previous**, **Next**, **Market**, **Portfolio**, or **Close** in the lower toolbar. Use Left and Right to browse all 39 companies or Page Up and Page Down to skip five. **Backspace** and **Escape** also close the market. Gameplay controls stay blocked through the closing input's release and resume after two neutral frames. The adapter loads Rockstar's original BAWSAQ stock-detail artwork in the installed browser movie and supplies local quotes, chart samples, and summary values from the quote provider. The My Cash header reads the active protagonist's Story Mode balance. The adapter releases the movie when the original browser reopens, Story Mode ends, or the player closes the local browser. `%LOCALAPPDATA%\BawsaqOffline\phone-preview\stock-page-render.txt` records the most recent renderer result. [Stock-detail presentation and chart calls](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/appinternet.c#L554456-L554629)

The feed observes the Story Mode clock even when the phone browser is closed. It stores the base quotes for observed half-hour slots within the most recent 48 in-game hours. Loading a save in a recorded slot restores that slot's quote and shows only the closes available by then. An older or unrecorded rewind starts from the current base quotes. GTA supplies the mission multiplier for the loaded save. The chart reports how many of its five base-price closes have been recorded. A repeated reference price fills the early points until local closes replace them at 00:00, 08:00, and 16:00. The opening quotes come from the Legacy author's reference listing and subsequent moves are simulated locally.

On the exact supported build, the local browser reads the selected stock's saved share count and active stock events from Story Mode state. It checks the stock identity and save-array sizes before using that data. Active game events affect the current quote and the chart's current point. The chart shows the current multiplier during an event. If the game cannot validate the effect, the local base quote remains visible and trading is unavailable for that quote. The game owns event timing and LCN. [Enhanced price modifiers](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/stock_controller.c#L314-L617) · [Enhanced share lookup](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/appinternet.c#L554876-L554896)

To verify the Hotel Assassination, load a separate save from before the mission. As Franklin, note the BET quote and optionally buy one share. Complete the mission in the normal story, then check BET immediately and after each of Franklin's first few six-hour sleeps. Look for a multiplier above 1 and compare against an unaffected quote such as AMU. Check BIL on LCN separately for the reported decline and recovery. Community reports differ on the peak, so check the direction and the rise and fall of the multiplier. [Community stock-market guide](https://gtaforum.org/forums/topic/5-guide-stock-market-assassination-missions-guide/) · [GTABase mission stock guide](https://www.gtabase.com/grand-theft-auto-v/side-missions/gta-5-lester-s-assassinations-guide-how-to-make-2-billion-with-stock-market)

The local browser supports trading on Enhanced `1.0.1013.20` with `EnableLocalTrading=true`. Tap **−/+** or the **Up/Down** keys to adjust by one share. Hold the button or key to accelerate. **Shift** starts at ten and **Ctrl** at a hundred for keyboard input. The buy quantity stops at what the active protagonist can afford at the current price. Select **Sell** or press **S** to cap the quantity at shares owned. After adjusting the quantity, select **Buy** or **Sell** again to preview the new total, then select **Confirm** or press **Enter**. Press **P** to browse the active protagonist's BAWSAQ holdings or return to all 39 stocks.

The order uses the local quote and updates the protagonist's actual Story Mode cash and the game's save-owned portfolio. The adapter rounds buys up and sales down, revalidates the quote, cash and shares at confirmation, and checks that the writes took effect. It trades after the original browser closes and suspends during autosaves and session transitions. Save through GTA after trading. The quote history is stored locally and is shared across Story Mode saves.

On Enhanced `1.0.1013.20`, in-game testing confirmed browsing, buys and sales, holding and cash persistence after restart, the Hotel Assassination's BET boost, base-price restoration on save reload, and the automatic phone handoff. The updated transition and mouse toolbar still need an in-game check. Standalone tests cover quote and order logic, persistence, the game-build and session gates, and the browser routing and mouse hit regions. Check LCN separately, then observe Fruit and Facade after Vice or Vapid after Bus during normal story progression.

To run the local market with trading disabled, close GTA and set `EnableLocalTrading=false`. To remove the local market, close GTA and move its DLL and INI out of `scripts`.

## F10 adapter development test target

The GTA adapter starts disabled. Its only candidate is Enhanced executable `GTA5_Enhanced.exe` version `1.0.1013.20`. A launcher-verified installation and a trusted Script Hook V and ScriptHookVDotNet Enhanced pairing for that exact build are prerequisites for a runtime smoke test. Script Hook V is a separately supplied runtime. Its public SDK does not establish a source build for the runtime itself.

For an authorized offline smoke test on that pairing, place the locally built `BawsaqOffline.dll` in the host's script-loading directory. Copy `config.ini.example` beside the DLL as `BawsaqOffline.ini` and set `EnableUnverifiedTestBuild=true` for that test. When the adjacent configuration is absent, the adapter reads `%LOCALAPPDATA%\BawsaqOffline\config.ini`. Use a backed-up Story Mode save. Check menu open and close, all three protagonist accounts, a purchase and sale, sleeping across a market close, an older save reload, and a full exit and restart. Confirm that a build mismatch leaves the adapter inactive and exercise Online and transition states through the standalone gate tests.

To roll back the mod, close the game and remove the deployed `BawsaqOffline.dll`. Archive the data directory separately if you want to retain the market. Track loader files independently of the mod.

For the opt-in development test, `BawsaqOffline.startup.log` beside the DLL records the executable build, the active configuration, Story Mode readiness, and whether the host delivered F10. The Local AppData configuration uses `%LOCALAPPDATA%\BawsaqOffline\startup.log`. The file is replaced when the adapter starts and capped at 30 lines per run.

For activation diagnostics, add `-EnableLocalTest` to the adapter build command. This puts a separate DLL in `build\local-test\` with activation opted in at compile time. The exact Enhanced build and Story Mode checks still apply. This build shows a one-time message when the exchange is ready. To disable it, remove its deployed DLL while the game is closed.

### Using the archived trading screen

- **F10** opens the exchange. **Esc** closes it.
- **F9** opens the exchange while GTA's in-game internet browser is open, including from the phone. The exchange opens as a separate screen over the browser.
- **Up/Down** select a company and **Page Up/Page Down** move through the roster.
- **Left/Right** change the order quantity. Hold **Shift** to change it by ten.
- **B** previews a buy and **S** previews a sale. **Enter** confirms the order at the previewed price.
- **M** opens the optional story-event screen. Select a mission you have completed, press **Enter**, then **Y** to record it.

The trading balance starts at $10,000 per protagonist and stays within the exchange. The screen also shows the active protagonist's actual Story Mode cash when the game stat is available. Balances and portfolios are shared across that protagonist's Story Mode saves. Cash-backed trades require a supported way to bind the mod's holdings to the loaded save so balances and shares recover together.

### Archived simulation and saved data

- Opening quotes are synthetic. Each stock's base price is pulled toward its opening quote every 30 in-game minutes and stays within 15 percent of it.
- Price history stores the most recent 90 closes across all companies. Closes occur at 00:00, 08:00, and 16:00. A backward clock change resets the observed clock and keeps the market state. A forward jump processes up to the most recent 30 in-game days. Repeated in-game dates can appear in history after a save reload.
- The event model simulates BET rising after Hotel, FRT rising and FAC falling after Vice, and VAP falling and recovering after Bus. The adapter looks for the corresponding mission script, its completion audio, and an increase in the Story Mode completion counter. Detection is conservative and still needs an Enhanced in-game mission test. Use **M** if the adapter misses a completed mission. An event can be recorded once per market state. The mod leaves LCN-related missions and heists to the game's LCN exchange.
- `%LOCALAPPDATA%\BawsaqOffline\market.json` stores prices, trading accounts, history, and event progress together. The store serializes writers and replaces each snapshot as a unit. A malformed snapshot stops the adapter. To recover the previous snapshot, close the game, preserve the malformed file for inspection, then restore `market.json.bak` as `market.json`.

`src/Market` holds simulated prices and trading rules. `src/Persistence` manages snapshots. `src/Configuration` defines the roster, defaults, and build gate. `src/Game` implements input, UI, and the native adapter. The mod uses local storage and Story Mode scripting calls. The tests cover clock progression, pricing, trades, event behavior, failed saves, serialization, concurrent opens, and build and session gating.

## References

- [Fix BAWSAQ Offline author description](https://www.nexusmods.com/gta5/mods/2750) for the Legacy market cadence and documented mission directions.
- [Enhanced market roster cross-check](https://github.com/JihadJackass/RealismSuite-GTAV/blob/main/src/Profiles.cs) for company identifiers, including the Enhanced BF spelling. The roster uses one BF entry and excludes the LCN's Bean Machine.
- [Enhanced native reference](https://github.com/alloc8or/gta5-nativedb-data/blob/master/natives_gen9.json) and [SHVDN Enhanced source](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced) for the game adapter.
- [Enhanced mission completion counter](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/main/scripts/completionpercentage_controller.c#L31113) and [Hotel mission completion audio](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/main/scripts/assassin_valet.c#L7366) for the independent detector.

## Comparison of the archived F10 adapter and Fix BAWSAQ Offline for Legacy

This comparison reflects the archived F10 adapter. The Legacy implementation was cross-checked against its public source. In-game behavior has not been independently tested. [Fix BAWSAQ Offline source](https://github.com/omesis-sec/fix-bawsaq-mod/tree/bcf3d9e9f8b5f90b0edb6fdf74d1f9d5ff77da63)

| Area | Legacy implementation | Archived F10 adapter |
| --- | --- | --- |
| Companies and timing | 39 companies, updates every 30 in-game minutes, three daily history points | Same roster size and timing |
| Prices and history | Historical starting quotes, native chart and derived statistics | Synthetic opening quotes, bounded mean reversion and local close history |
| Trades | Native Story Mode cash and save-owned holdings | Separate per-protagonist trading balances and portfolios, with read-only Story Mode cash displayed |
| Story events | The game supplies native stock modifiers | Independently modeled BAWSAQ assassination effects, conditional detection and manual fallback |
| Phone | Native BAWSAQ site via build-specific changes to its sign-in checks | F9 when the in-game browser is open, with F10 available elsewhere in Story Mode |
