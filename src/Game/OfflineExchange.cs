using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Native;

namespace BawsaqOffline
{
    public sealed class OfflineExchange : Script
    {
#if BAWSAQ_LOCAL_TEST
        private static readonly bool LocalTestBuild = true;
#else
        private static readonly bool LocalTestBuild = false;
#endif
        private string dataDirectory;
        private string diagnosticPath;
        private readonly TradingScreen screen = new TradingScreen();
        private readonly StoryEventDetector storyEvents = new StoryEventDetector();
        private MarketSession market;
        private bool initialized;
        private bool enabled;
        private bool failed;
        private bool storyPlayerVerified;
        private bool showedReady;
        private Protagonist player;
        private string lastStatus;
        private int diagnosticLines;
        private int lastSignalTime = -250;
        private int? storyCash;
        private bool browserOpen;

        public OfflineExchange()
        {
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += (sender, args) => Suspend();
        }

        private bool Initialize()
        {
            if (initialized)
                return enabled;
            initialized = true;

            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string scriptDirectory = Path.GetDirectoryName(typeof(OfflineExchange).Assembly.Location);
            string adjacentConfig = Path.Combine(scriptDirectory, "BawsaqOffline.ini");
            bool hasAdjacentConfig = File.Exists(adjacentConfig);
            if (!string.IsNullOrEmpty(localData))
                dataDirectory = Path.Combine(localData, "BawsaqOffline");

            string config = hasAdjacentConfig ? adjacentConfig :
                (dataDirectory == null ? null : Path.Combine(dataDirectory, "config.ini"));
            bool testRequested = LocalTestBuild || (config != null && ModConfiguration.TestBuildEnabled(config));
            if (!testRequested)
                return false;

            diagnosticPath = LocalTestBuild || hasAdjacentConfig
                ? Path.Combine(scriptDirectory, "BawsaqOffline.startup.log")
                : Path.Combine(dataDirectory, "startup.log");
            Version hostVersion = Game.FileVersion;
            Diagnostic("First callback received. Scripting host game version: " + hostVersion + ".");
            if (!StoryModeGate.AllowsHostBuild(hostVersion, testRequested))
            {
                Diagnostic("Market inactive because the scripting host reported an unsupported game build.");
                return false;
            }
            if (dataDirectory == null)
            {
                Diagnostic("Market inactive because Windows did not provide a Local AppData folder.");
                return false;
            }
            enabled = true;
            Diagnostic("Accepted GTA V Enhanced " + StoryModeGate.TestBuild + ". Market directory: " + dataDirectory + ".");
            return true;
        }

        private void OnTick(object sender, EventArgs args)
        {
            Run(() =>
            {
                if (!PrepareMarket())
                    return;
                if (screen.Visible)
                {
                    Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
                    screen.Draw(market, player, storyCash);
                }
            });
        }

        private void OnKeyDown(object sender, KeyEventArgs args)
        {
            if (!screen.Visible && args.KeyCode != Keys.F10 && args.KeyCode != Keys.F9)
                return;

            Run(() =>
            {
                bool ready = PrepareMarket();
                if (args.KeyCode == Keys.F10)
                    Diagnostic(ready ? "F10 received in Story Mode." : "F10 received while the market was inactive.");
                if (!ready)
                    return;
                if (args.KeyCode == Keys.F9 && StorySignals.BrowserOpen())
                    screen.Toggle();
                else
                    screen.HandleKey(args, market, player);
            });
        }

        private bool PrepareMarket()
        {
            storyPlayerVerified = false;
            if (!Initialize())
                return false;

            Protagonist current;
            DateTime clock;
            string reason;
            storyPlayerVerified = StoryRuntime.TryReadStoryPlayer(out current, out reason);
            if (!storyPlayerVerified || !StoryRuntime.TryReadClock(out clock, out reason))
            {
                Status(reason);
                Suspend();
                return false;
            }

            if (market == null)
                market = MarketSession.Open(dataDirectory);
            else if (current != player)
            {
                screen.Close();
                storyEvents.Reset();
                lastSignalTime = -250;
            }

            player = current;
            market.Observe(clock);
            ObserveStorySignals(clock);
            Status("Market ready in Story Mode.");
            if (!showedReady && LocalTestBuild)
            {
                GTA.UI.Screen.ShowSubtitle("BAWSAQ Offline ready. Press F10 to trade.", 5000);
                showedReady = true;
            }
            return true;
        }

        private void ObserveStorySignals(DateTime clock)
        {
            int time = Game.GameTime;
            if (time >= lastSignalTime && (long)time - lastSignalTime < 250)
                return;
            lastSignalTime = time;
            storyCash = StorySignals.ReadCash(player);

            bool usingBrowser = StorySignals.BrowserOpen();
            if (!screen.Visible && usingBrowser && !browserOpen)
                GTA.UI.Screen.ShowSubtitle("Press F9 to open BAWSAQ Offline.", 4000);
            browserOpen = usingBrowser;

            StoryEvent? running;
            if (!StorySignals.TryReadMarketMission(out running))
            {
                storyEvents.Reset();
                return;
            }

            StoryEvent? completed = storyEvents.Observe(running, StorySignals.CompletedMissionCount(),
                Function.Call<bool>(Hash.IS_MISSION_COMPLETE_PLAYING), time, clock);
            if (completed.HasValue && market.RecordStoryEvent(completed.Value))
            {
                Diagnostic("Recorded Story Mode stock event: " + completed.Value + ".");
                GTA.UI.Screen.ShowSubtitle("BAWSAQ Offline recorded a Story Mode stock event.", 3500);
            }
        }

        private void Run(Action action)
        {
            if (failed)
                return;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failed = true;
                Suspend();
                Diagnostic("Adapter stopped: " + exception.GetType().Name + " " + exception.Message);
                if (storyPlayerVerified)
                    GTA.UI.Screen.ShowSubtitle("BAWSAQ Offline stopped. Check the startup log.", 5000);
                Trace.TraceError("BAWSAQ Offline stopped: " + exception.Message);
            }
        }

        private void Status(string status)
        {
            if (lastStatus == status)
                return;
            lastStatus = status;
            Diagnostic(status);
        }

        private void Diagnostic(string message)
        {
            if (diagnosticPath == null || diagnosticLines >= 30)
                return;

            string line = DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine;
            try
            {
                if (diagnosticLines == 0)
                    File.WriteAllText(diagnosticPath, line);
                else
                    File.AppendAllText(diagnosticPath, line);
                diagnosticLines++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Suspend()
        {
            screen.Close();
            storyEvents.Reset();
            lastSignalTime = -250;
            storyCash = null;
            browserOpen = false;
            if (market == null)
                return;
            market.Dispose();
            market = null;
        }
    }
}
