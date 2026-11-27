# BAWSAQ Offline for GTA V Enhanced

An independent, offline BAWSAQ simulation for PC Story Mode. It has a separate in-game trading screen with 39 companies, trading balances and portfolios for each protagonist, and price history. The MIT license covers this project's source.

## Build and test

On Windows with .NET Framework 4.8, run the following from the project directory. The test suite uses the Windows C# compiler and has no game or package dependencies.

```powershell
.\build.ps1
```

To also compile the in-game adapter, supply the path to a reviewed SHVDN v3 API assembly. The compiler uses it as a reference. The build runs only the standalone test executable and writes its output to `build\`.

```powershell
.\build.ps1 -ShvdnReference 'C:\path\to\ScriptHookVDotNet3.dll'
```

## Development test target

The GTA adapter starts disabled. Its only candidate is Enhanced executable `GTA5_Enhanced.exe` version `1.0.1013.20`. A launcher-verified installation and a trusted Script Hook V and ScriptHookVDotNet Enhanced pairing for that exact build are prerequisites for a runtime smoke test. Script Hook V is a separately supplied runtime. Its public SDK does not establish a source build for the runtime itself.

For an authorized offline smoke test on that pairing, place the locally built `BawsaqOffline.dll` in the host's script-loading directory. Copy `config.ini.example` beside the DLL as `BawsaqOffline.ini` and set `EnableUnverifiedTestBuild=true` for that test. When the adjacent configuration is absent, the adapter reads `%LOCALAPPDATA%\BawsaqOffline\config.ini`. Use a backed-up Story Mode save. Check menu open and close, all three protagonist accounts, a purchase and sale, sleeping across a market close, an older save reload, and a full exit and restart. Confirm that a build mismatch leaves the adapter inactive and exercise Online and transition states through the standalone gate tests.

To roll back the mod, close the game and remove the deployed `BawsaqOffline.dll`. Archive the data directory separately if you want to retain the market. Track loader files independently of the mod.

For the opt-in development test, `BawsaqOffline.startup.log` beside the DLL records the executable build, the active configuration, Story Mode readiness, and whether the host delivered F10. The Local AppData configuration uses `%LOCALAPPDATA%\BawsaqOffline\startup.log`. The file is replaced when the adapter starts and capped at 30 lines per run.

For activation diagnostics, add `-EnableLocalTest` to the adapter build command. This puts a separate DLL in `build\local-test\` with activation opted in at compile time. The exact Enhanced build and Story Mode checks still apply. This build shows a one-time message when the exchange is ready. To disable it, remove its deployed DLL while the game is closed.

## Using the trading screen

- **F10** opens the exchange. **Esc** closes it.
- **Up/Down** select a company and **Page Up/Page Down** move through the roster.
- **Left/Right** change the order quantity. Hold **Shift** to change it by ten.
- **B** previews a buy and **S** previews a sale. **Enter** confirms the order at the previewed price.
- **M** opens the optional story-event screen. Select a mission you have completed, press **Enter**, then **Y** to record it.

The trading balance starts at $10,000 per protagonist and stays within the exchange. Balances and portfolios are shared across that protagonist's Story Mode saves. The native phone browser, vanilla holdings, and player cash are independent of this exchange.

## Simulation and saved data

- Opening quotes are synthetic. Each stock's base price is pulled toward its opening quote every 30 in-game minutes and stays within 15 percent of it.
- Price history stores the most recent 90 closes across all companies. Closes occur at 00:00, 08:00, and 16:00. A backward clock change resets the observed clock and keeps the market state. A forward jump processes up to the most recent 30 in-game days. Repeated in-game dates can appear in history after a save reload.
- The optional event entries simulate BET rising after Hotel, FRT rising and FAC falling after Vice, and VAP falling and recovering after Bus. These are independently modeled approximations. The game adapter has no verified native BAWSAQ event feed or automatic mission-completion signal. An event can be recorded once per market state.
- `%LOCALAPPDATA%\BawsaqOffline\market.json` stores prices, trading accounts, history, and event progress together. The store serializes writers and replaces each snapshot as a unit. A malformed snapshot stops the adapter. To recover the previous snapshot, close the game, preserve the malformed file for inspection, then restore `market.json.bak` as `market.json`.

`src/Market` holds simulated prices and trading rules. `src/Persistence` manages snapshots. `src/Configuration` defines the roster, defaults, and build gate. `src/Game` implements input, UI, and the native adapter. The mod uses local storage and Story Mode scripting calls. The tests cover clock progression, pricing, trades, event behavior, failed saves, serialization, concurrent opens, and build and session gating.

## References

- [Fix BAWSAQ Offline author description](https://www.nexusmods.com/gta5/mods/2750) for the Legacy market cadence and documented mission directions.
- [Enhanced market roster cross-check](https://github.com/JihadJackass/RealismSuite-GTAV/blob/main/src/Profiles.cs) for company identifiers, including the Enhanced BF spelling. The roster uses one BF entry and excludes the LCN's Bean Machine.
- [Enhanced native reference](https://github.com/alloc8or/gta5-nativedb-data/blob/master/natives_gen9.json) and [SHVDN Enhanced source](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced) for the game adapter.
