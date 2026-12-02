namespace BawsaqOffline
{
    internal enum BrowserAction { None, Previous, Next, Market, Portfolio, Fewer, More, Buy, Sell, Confirm, Close }

    internal struct BrowserButton
    {
        internal const float Top = .920f;
        internal const float Height = .039f;
        internal readonly BrowserAction Action;
        internal readonly float Left;
        internal readonly float Width;
        internal readonly string Label;

        internal BrowserButton(BrowserAction action, float left, float width, string label)
        {
            Action = action;
            Left = left;
            Width = width;
            Label = label;
        }

        internal bool Contains(float x, float y)
        {
            return x >= Left && x < Left + Width && y >= Top && y < Top + Height;
        }
    }

    internal static class StockBrowserControls
    {
        internal static readonly BrowserButton[] Buttons =
        {
            new BrowserButton(BrowserAction.Previous, .042f, .066f, "Previous"),
            new BrowserButton(BrowserAction.Next, .112f, .051f, "Next"),
            new BrowserButton(BrowserAction.Market, .173f, .064f, "Market"),
            new BrowserButton(BrowserAction.Portfolio, .241f, .072f, "Portfolio"),
            new BrowserButton(BrowserAction.Fewer, .328f, .036f, "-"),
            new BrowserButton(BrowserAction.More, .485f, .036f, "+"),
            new BrowserButton(BrowserAction.Buy, .536f, .060f, "Buy"),
            new BrowserButton(BrowserAction.Sell, .600f, .060f, "Sell"),
            new BrowserButton(BrowserAction.Confirm, .664f, .086f, "Confirm"),
            new BrowserButton(BrowserAction.Close, .880f, .078f, "Close")
        };

        internal static BrowserAction Hit(float x, float y)
        {
            foreach (BrowserButton button in Buttons)
                if (button.Contains(x, y))
                    return button.Action;
            return BrowserAction.None;
        }

        internal static int QuantityDirection(BrowserAction action)
        {
            return action == BrowserAction.More ? 1 : action == BrowserAction.Fewer ? -1 : 0;
        }
    }
}
