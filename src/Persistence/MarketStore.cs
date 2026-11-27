using System;
using System.IO;
using System.Runtime.Serialization.Json;

namespace BawsaqOffline
{
    internal sealed class MarketStore : IDisposable
    {
        private const long MaxSnapshotBytes = 1024 * 1024;
        private readonly string path;
        private readonly FileStream lease;
        private readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(MarketState));

        public MarketStore(string directory)
        {
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "market.json");
            lease = new FileStream(Path.Combine(directory, "market.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }

        public MarketState Load()
        {
            FileStream stream;
            try
            {
                stream = File.OpenRead(path);
            }
            catch (FileNotFoundException)
            {
                return MarketState.Create();
            }

            using (stream)
            {
                if (stream.Length == 0 || stream.Length > MaxSnapshotBytes)
                    throw new InvalidDataException("Invalid market snapshot size.");

                var state = serializer.ReadObject(stream) as MarketState;
                if (state == null)
                    throw new InvalidDataException("Missing market snapshot.");
                state.Validate();
                return state;
            }
        }

        public void Save(MarketState state)
        {
            state.Validate();
            string staging = path + ".tmp";

            try
            {
                using (var stream = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    serializer.WriteObject(stream, state);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(staging, path, path + ".bak");
                else
                    File.Move(staging, path);
            }
            finally
            {
                if (File.Exists(staging))
                    File.Delete(staging);
            }
        }

        public void Dispose()
        {
            lease.Dispose();
        }
    }
}
