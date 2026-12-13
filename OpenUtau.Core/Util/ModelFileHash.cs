using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using K4os.Hash.xxHash;

namespace OpenUtau.Core.Util {
    /// <summary>
    /// LEO 0.3.83: the XXH64 of a model file without reading the whole file into memory.
    /// DiffSinger used File.ReadAllBytes on every model (often hundreds of MB) only to hash it
    /// and hand the bytes to onnxruntime, which can open the file itself. The value is the same
    /// as XXH64.DigestOf(File.ReadAllBytes(path)), so render caches keyed by it stay valid.
    /// Remembered while the file's size and time stay the same.
    /// </summary>
    public static class ModelFileHash {
        static readonly Dictionary<string, (long length, long ticks, ulong hash)> known = new(StringComparer.Ordinal);
        const int BufferSize = 1 << 20;

        public static ulong Of(string path) {
            var info = new FileInfo(path);
            if (!info.Exists) {
                throw new FileNotFoundException($"Model file not found: {path}", path);
            }
            var key = info.FullName;
            long length = info.Length, ticks = info.LastWriteTimeUtc.Ticks;
            lock (known) {
                if (known.TryGetValue(key, out var k) && k.length == length && k.ticks == ticks) {
                    return k.hash;
                }
            }
            ulong hash = Compute(path);
            lock (known) {
                known[key] = (length, ticks, hash);
            }
            return hash;
        }

        /// <summary>Hashes the file in 1 MB pieces.</summary>
        public static ulong Compute(string path) {
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    bufferSize: 1, FileOptions.SequentialScan);
                var xxh = new XXH64();
                int n;
                while ((n = stream.Read(buffer, 0, BufferSize)) > 0) {
                    xxh.Update(buffer.AsSpan(0, n));
                }
                return xxh.Digest();
            } finally {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
