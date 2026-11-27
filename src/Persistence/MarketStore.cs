using System;

namespace BawsaqOffline
{
    internal sealed class MarketStore : IDisposable
    {
        private readonly SnapshotStore<MarketState> snapshots;

        public MarketStore(string directory)
        {
            snapshots = new SnapshotStore<MarketState>(directory, "market", MarketState.Create,
                state => state.Validate());
        }

        public MarketState Load()
        {
            return snapshots.Load();
        }

        public void Save(MarketState state)
        {
            snapshots.Save(state);
        }

        public void Dispose()
        {
            snapshots.Dispose();
        }
    }
}
