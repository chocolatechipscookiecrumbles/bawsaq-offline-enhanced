using System;
using System.IO;
using System.Runtime.Serialization.Json;

namespace BawsaqOffline
{
    internal sealed class SnapshotStore<T> : IDisposable where T : class
    {
        private const long MaxSnapshotBytes = 1024 * 1024;
        private readonly string path;
        private readonly FileStream lease;
        private readonly Func<T> create;
        private readonly Action<T> validate;
        private readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));

        public SnapshotStore(string directory, string name, Func<T> create, Action<T> validate)
        {
            this.create = create;
            this.validate = validate;
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, name + ".json");
            lease = new FileStream(Path.Combine(directory, name + ".lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }

        public T Load()
        {
            FileStream stream;
            try
            {
                stream = File.OpenRead(path);
            }
            catch (FileNotFoundException)
            {
                return create();
            }

            using (stream)
            {
                if (stream.Length == 0 || stream.Length > MaxSnapshotBytes)
                    throw new InvalidDataException("Invalid market snapshot size.");

                var state = serializer.ReadObject(stream) as T;
                if (state == null)
                    throw new InvalidDataException("Missing market snapshot.");
                validate(state);
                return state;
            }
        }

        public void Save(T state)
        {
            validate(state);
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
