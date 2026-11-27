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
        private readonly string dataDirectory;
        private readonly string diagnosticPath;
        private readonly TradingScreen screen = new TradingScreen();
        private MarketSession market;
        private bool failed;
        private Protagonist player;
        private string lastStatus;
        private int diagnosticLines;

        public OfflineExchange()
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string scriptDirectory = Path.GetDirectoryName(typeof(OfflineExchange).Assembly.Location);
            string adjacentConfig = Path.Combine(scriptDirectory, "BawsaqOffline.ini");
            bool hasAdjacentConfig = File.Exists(adjacentConfig);
            if (!string.IsNullOrEmpty(localData))
                dataDirectory = Path.Combine(localData, "BawsaqOffline");
            if (!hasAdjacentConfig && dataDirectory == null)
                return;

            string config = hasAdjacentConfig ? adjacentConfig : Path.Combine(dataDirectory, "config.ini");
            diagnosticPath = hasAdjacentConfig ? Path.Combine(scriptDirectory, "BawsaqOffline.startup.log") :
                Path.Combine(dataDirectory, "startup.log");

            try
            {
                if (!ModConfiguration.TestBuildEnabled(config))
                {
                    if (hasAdjacentConfig)
                        Diagnostic("Adapter disabled by " + config + ".");
                    return;
                }

                Diagnostic("Adapter constructed. Test configuration: " + config + ".");
                if (dataDirectory == null)
                {
                    Diagnostic("Market inactive because Windows did not provide a Local AppData folder.");
                    return;
                }

                using (Process process = Process.GetCurrentProcess())
                {
                    string executable = process.MainModule.FileName;
                    string reportedVersion = FileVersionInfo.GetVersionInfo(executable).FileVersion;
                    Diagnostic("Process image: " + executable + ". File version: " + reportedVersion + ".");
                    Version version;
                    if (!Version.TryParse(reportedVersion, out version) ||
                        !StoryModeGate.AllowsBuild(Path.GetFileName(executable), version, true))
                    {
                        Diagnostic("Market inactive because the executable or file version is unsupported.");
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                if (hasAdjacentConfig)
                    Diagnostic("Adapter initialization stopped: " + exception.GetType().Name + " " + exception.Message);
                Trace.TraceError("BAWSAQ Offline startup: " + exception.Message);
                return;
            }

            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += (sender, args) => Suspend();
            Diagnostic("Adapter active for GTA V Enhanced " + StoryModeGate.TestBuild + ". Market directory: " +
                dataDirectory + ".");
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
                    screen.Draw(market, player);
                }
            });
        }

        private void OnKeyDown(object sender, KeyEventArgs args)
        {
            if (!screen.Visible && args.KeyCode != Keys.F10)
                return;

            Run(() =>
            {
                bool ready = PrepareMarket();
                if (args.KeyCode == Keys.F10)
                    Diagnostic(ready ? "F10 received in Story Mode." : "F10 received while the market was inactive.");
                if (ready)
                    screen.HandleKey(args, market, player);
            });
        }

        private bool PrepareMarket()
        {
            Protagonist current;
            DateTime clock;
            string reason;
            if (!TryReadStoryPlayer(out current, out reason) || !TryReadClock(out clock, out reason))
            {
                Status(reason);
                Suspend();
                return false;
            }

            if (market == null)
                market = MarketSession.Open(dataDirectory);
            else if (current != player)
                screen.Close();

            player = current;
            market.Observe(clock);
            Status("Market ready in Story Mode.");
            return true;
        }

        private static bool TryReadStoryPlayer(out Protagonist player, out string reason)
        {
            player = Protagonist.Michael;
            bool online = Function.Call<bool>(Hash.NETWORK_IS_GAME_IN_PROGRESS) ||
                Function.Call<bool>(Hash.NETWORK_IS_IN_SESSION) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_ACTIVE) ||
                Function.Call<bool>(Hash.NETWORK_IS_SESSION_STARTED);
            bool transitioning = Function.Call<bool>(Hash.NETWORK_IS_IN_TRANSITION) ||
                Function.Call<bool>(Hash.NETWORK_IS_TRANSITION_STARTED);
            if (online || transitioning)
            {
                reason = "Market suspended by the network session or transition guard.";
                return false;
            }
            bool loading = Function.Call<bool>(Hash.GET_IS_LOADING_SCREEN_ACTIVE) ||
                Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) ||
                !Function.Call<bool>(Hash.IS_SCREEN_FADED_IN) || Game.IsPaused;
            if (loading)
            {
                reason = "Waiting for gameplay to finish loading, resume, or complete a character switch.";
                return false;
            }

            int id = Function.Call<int>(Hash.PLAYER_ID);
            bool ready = Function.Call<bool>(Hash.IS_PLAYER_PLAYING, id);
            int ped = Function.Call<int>(Hash.PLAYER_PED_ID);
            bool protagonist = false;
            if (ped != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, ped))
            {
                var model = (PedHash)Function.Call<int>(Hash.GET_ENTITY_MODEL, ped);
                protagonist = model == PedHash.Michael || model == PedHash.Franklin || model == PedHash.Trevor;
                if (model == PedHash.Franklin)
                    player = Protagonist.Franklin;
                else if (model == PedHash.Trevor)
                    player = Protagonist.Trevor;
            }

            reason = ready ? "Waiting for a supported Story Mode protagonist." : "Waiting for an active player.";
            return StoryModeGate.AllowsSession(ready, protagonist, online, transitioning, loading);
        }

        private static bool TryReadClock(out DateTime time, out string reason)
        {
            time = default(DateTime);
            reason = null;
            int year = Function.Call<int>(Hash.GET_CLOCK_YEAR);
            int month = Function.Call<int>(Hash.GET_CLOCK_MONTH) + 1;
            int day = Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH);
            int hour = Function.Call<int>(Hash.GET_CLOCK_HOURS);
            int minute = Function.Call<int>(Hash.GET_CLOCK_MINUTES);
            if (year < 1 || year > 9999 || month < 1 || month > 12 ||
                day < 1 || day > 31 || hour < 0 || hour > 23 || minute < 0 || minute > 59)
            {
                reason = string.Format("Waiting for a valid game clock. Received {0}/{1}/{2} {3}:{4}.",
                    year, month, day, hour, minute);
                return false;
            }

            time = new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)), hour, minute, 0);
            return true;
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
            if (diagnosticLines >= 30)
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
            if (market == null)
                return;
            market.Dispose();
            market = null;
        }
    }
}
