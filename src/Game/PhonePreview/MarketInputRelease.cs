namespace BawsaqOffline
{
    internal sealed class MarketInputRelease
    {
        private const int NeutralFramesRequired = 2;
        private int neutralFrames;

        internal bool IsActive { get; private set; }

        internal void Begin()
        {
            IsActive = true;
            neutralFrames = 0;
        }

        internal void Observe(bool inputHeld)
        {
            if (!IsActive)
                return;
            neutralFrames = inputHeld ? 0 : neutralFrames + 1;
            if (neutralFrames >= NeutralFramesRequired)
                Reset();
        }

        internal void Reset()
        {
            IsActive = false;
            neutralFrames = 0;
        }
    }
}
