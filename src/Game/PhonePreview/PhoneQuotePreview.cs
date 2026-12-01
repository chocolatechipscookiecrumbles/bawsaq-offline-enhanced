using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using GTA;
using GTA.Native;
using GTA.UI;

namespace BawsaqOffline
{
    public sealed class PhoneQuotePreview : Script
    {
        private static readonly CultureInfo CurrencyCulture = CultureInfo.GetCultureInfo("en-US");
        private static readonly Color ChartColor = Color.FromArgb(255, 113, 210, 174);
        private static readonly Color PanelColor = Color.FromArgb(242, 21, 33, 38);

        private NativeQuoteFeed feed;
        private PhoneQuoteFrame frame;
        private readonly NativeStockPage nativePage;
        private string dataDirectory;
        private bool initialized;
        private bool enabled;
        private bool triedNativePage;
        private int refreshTime;

        public PhoneQuotePreview()
        {
            nativePage = new NativeStockPage(RecordMovieResult);
            Tick += OnTick;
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
            enabled = true;
            return true;
        }

        private void OnTick(object sender, EventArgs args)
        {
            try
            {
                if (!Initialize())
                    return;

                Protagonist protagonist;
                string reason;
                if (!StoryRuntime.TryReadStoryPlayer(out protagonist, out reason))
                {
                    Hide();
                    return;
                }

                int now = Game.GameTime;
                if (!StoryRuntime.BrowserOpen())
                {
                    PhoneQuoteFrame lastQuote = frame;
                    HideQuote();
                    // A second browser movie can use shared UI flags. Wait for the game's browser to exit.
                    if (lastQuote != null && !triedNativePage)
                    {
                        triedNativePage = true;
                        nativePage.Start(lastQuote, now);
                    }
                    nativePage.Tick(now);
                    return;
                }

                nativePage.Dispose();
                int websiteId = Function.Call<int>(Hash.GET_CURRENT_WEBSITE_ID);
                if (!PhoneQuoteFrame.ShouldShow(true, true, websiteId))
                {
                    HideQuote();
                    return;
                }

                if (frame == null || unchecked(now - refreshTime) >= 500)
                {
                    DateTime time;
                    if (!StoryRuntime.TryReadClock(out time, out reason))
                    {
                        Hide();
                        return;
                    }

                    if (feed == null)
                        feed = NativeQuoteFeed.Open(dataDirectory);
                    feed.Observe(time);
                    frame = PhoneQuoteFrame.Read(feed);
                    refreshTime = now;
                }

                if (frame != null)
                {
                    // The original browser draws its fullscreen movie on lower script graphics layers.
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

        private void Hide()
        {
            HideQuote();
            nativePage.Dispose();
        }

        private void HideQuote()
        {
            frame = null;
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
            Text("BAWSAQ local quote preview", left + .015f, top + .014f, .30f, ChartColor);
            Text("AMU  Ammu-Nation", left + .015f, top + .048f, .29f, Color.White);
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
