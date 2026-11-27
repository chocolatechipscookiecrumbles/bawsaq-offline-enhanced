# BAWSAQ Offline for GTA V Enhanced

An offline BAWSAQ project for PC Story Mode. The current development target is a local data provider for GTA V Enhanced's own BAWSAQ website. The earlier standalone exchange remains available as an archived development path. The MIT license covers this project's source.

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

`NativeQuoteFeed` exposes current base quotes and recorded closes in integer cents, keyed by ticker. The eventual adapter owns the feed on the Story Mode script thread and supplies the game clock. `TryGetClose` returns the most recently recorded close at age zero and reports missing samples explicitly. The feed uses a separate `native-quotes.json` snapshot with an exclusive writer lock. It stores the price path and history. The game is intended to own transaction handling, cash, holdings, and story modifiers.

The public decompilation for Enhanced `1.0.1013.20` contains the BAWSAQ pages and stock controller. The controller reads community prices and chart samples before applying the game's own price calculation. The provider library has no game dependency and cannot open the phone page on its own. A Story Mode adapter that passes these quotes and samples into the original pages through an offline route is still unverified. [Exact-build phone script](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/appinternet.c) · [Exact-build stock controller](https://github.com/acidlabsdev/gtav-enhanced-scripts/blob/c9635c0ae26b9d960a9e0dfcff25521a796e8056/scripts/stock_controller.c)

The first in-game milestone is the original BAWSAQ stock detail page showing a quote and accumulated chart closes using only local data. After that, check a one-share buy and sell against character cash on a backed-up Story Mode save, verify holdings after a reload and restart, compare a Lester mission's price movement, and verify the adapter remains inactive on unsupported builds and in Online or transitional states.

## F10 adapter development test target

The GTA adapter starts disabled. Its only candidate is Enhanced executable `GTA5_Enhanced.exe` version `1.0.1013.20`. A launcher-verified installation and a trusted Script Hook V and ScriptHookVDotNet Enhanced pairing for that exact build are prerequisites for a runtime smoke test. Script Hook V is a separately supplied runtime. Its public SDK does not establish a source build for the runtime itself.

For an authorized offline smoke test on that pairing, place the locally built `BawsaqOffline.dll` in the host's script-loading directory. Copy `config.ini.example` beside the DLL as `BawsaqOffline.ini` and set `EnableUnverifiedTestBuild=true` for that test. When the adjacent configuration is absent, the adapter reads `%LOCALAPPDATA%\BawsaqOffline\config.ini`. Use a backed-up Story Mode save. Check menu open and close, all three protagonist accounts, a purchase and sale, sleeping across a market close, an older save reload, and a full exit and restart. Confirm that a build mismatch leaves the adapter inactive and exercise Online and transition states through the standalone gate tests.

To roll back the mod, close the game and remove the deployed `BawsaqOffline.dll`. Archive the data directory separately if you want to retain the market. Track loader files independently of the mod.

For the opt-in development test, `BawsaqOffline.startup.log` beside the DLL records the executable build, the active configuration, Story Mode readiness, and whether the host delivered F10. The Local AppData configuration uses `%LOCALAPPDATA%\BawsaqOffline\startup.log`. The file is replaced when the adapter starts and capped at 30 lines per run.

For activation diagnostics, add `-EnableLocalTest` to the adapter build command. This puts a separate DLL in `build\local-test\` with activation opted in at compile time. The exact Enhanced build and Story Mode checks still apply. This build shows a one-time message when the exchange is ready. To disable it, remove its deployed DLL while the game is closed.

## Using the trading screen

- **F10** opens the exchange. **Esc** closes it.
- **F9** opens the exchange while GTA's in-game internet browser is open, including from the phone. The exchange opens as a separate screen over the browser.
- **Up/Down** select a company and **Page Up/Page Down** move through the roster.
- **Left/Right** change the order quantity. Hold **Shift** to change it by ten.
- **B** previews a buy and **S** previews a sale. **Enter** confirms the order at the previewed price.
- **M** opens the optional story-event screen. Select a mission you have completed, press **Enter**, then **Y** to record it.

The trading balance starts at $10,000 per protagonist and stays within the exchange. The screen also shows the active protagonist's actual Story Mode cash when the game stat is available. Balances and portfolios are shared across that protagonist's Story Mode saves. Cash-backed trades require a supported way to bind the mod's holdings to the loaded save so balances and shares recover together.

## Simulation and saved data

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

## Comparison with Fix BAWSAQ Offline for Legacy

The Nexus description and Enhanced source references were available for this comparison. The Legacy archive was inaccessible, so its implementation and behavior remain author-reported.

| Area | Legacy description | This Enhanced project |
| --- | --- | --- |
| Companies and timing | 39 companies, updates every 30 in-game minutes, three daily history points | Same roster size and timing |
| Prices and history | Historical starting quotes, native chart and derived statistics | Synthetic opening quotes, bounded mean reversion and local close history |
| Trades | Native Story Mode cash and save-owned holdings | Separate per-protagonist trading balances and portfolios, with read-only Story Mode cash displayed |
| Story events | The game supplies native stock modifiers | Independently modeled BAWSAQ assassination effects, conditional detection and manual fallback |
| Phone | Native BAWSAQ site via build-specific changes to its sign-in checks | F9 when the in-game browser is open, with F10 available elsewhere in Story Mode |

If the Legacy source becomes available, its license, isolated simulation, chart calculations, data provenance and test vectors are useful review targets. The Enhanced implementation has its own game adapter and storage.
