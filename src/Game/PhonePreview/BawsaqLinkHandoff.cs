namespace BawsaqOffline
{
    internal sealed class BawsaqLinkHandoff
    {
        internal const int WebsiteId = 4;
        private const int CloseTimeoutMs = 1500;
        private bool sawBawsaq;
        private bool attempted;
        private int requestedAt;

        internal bool CloseRequested { get; private set; }

        internal static bool IsMaintenancePage(int websiteId, int pageId)
        {
            // Enhanced 1.0.1013.20 HUD IDs for the BAWSAQ maintenance page.
            return websiteId == WebsiteId && pageId == 15;
        }

        internal bool ObservePage(bool bawsaqRoute, bool mayRequestClose)
        {
            if (!bawsaqRoute)
            {
                if (!CloseRequested)
                    Reset();
                return false;
            }

            sawBawsaq = true;
            if (!mayRequestClose || attempted)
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
            bool openMarket = sawBawsaq;
            Reset();
            return openMarket;
        }

        internal void Reset()
        {
            sawBawsaq = false;
            attempted = false;
            CloseRequested = false;
        }
    }
}
