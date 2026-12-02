namespace BawsaqOffline
{
    internal sealed class BawsaqLinkHandoff
    {
        private const int SettleMs = 120;
        private const int CloseTimeoutMs = 1500;
        private bool sawMaintenance;
        private bool attempted;
        private int firstSeen;
        private int requestedAt;

        internal bool CloseRequested { get; private set; }
        internal bool Attempted { get { return attempted; } }

        internal static bool IsMaintenancePage(int websiteId, int pageId)
        {
            // Enhanced 1.0.1013.20 HUD IDs for the BAWSAQ maintenance page.
            return websiteId == 4 && pageId == 15;
        }

        internal bool ObservePage(bool maintenance, bool mayRequestClose, int now)
        {
            if (!maintenance)
            {
                if (!CloseRequested)
                    Reset();
                return false;
            }

            if (!sawMaintenance)
            {
                sawMaintenance = true;
                firstSeen = now;
            }
            if (!mayRequestClose || attempted || unchecked(now - firstSeen) < SettleMs)
                return false;

            attempted = true;
            return true;
        }

        internal void MarkCloseRequested(int now)
        {
            CloseRequested = true;
            requestedAt = now;
        }

        internal bool ExpireCloseRequest(int now)
        {
            if (!CloseRequested || unchecked(now - requestedAt) < CloseTimeoutMs)
                return false;
            CloseRequested = false;
            return true;
        }

        internal bool BrowserClosed()
        {
            bool openMarket = sawMaintenance;
            Reset();
            return openMarket;
        }

        internal void Reset()
        {
            sawMaintenance = false;
            attempted = false;
            CloseRequested = false;
        }
    }
}
