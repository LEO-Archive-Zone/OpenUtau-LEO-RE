using System;
using System.IO;
using System.Linq;
using K4os.Hash.xxHash;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83: DiffSinger models are hashed by streaming and opened by onnxruntime from the
    /// file, instead of being read whole into memory. The hash must stay the same value as before,
    /// because render caches are keyed by it.
    /// </summary>
    public class LeoModelLoadingTest {
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(31)]
        [InlineData(32)]
        [InlineData(1000)]
        [InlineData((1 << 20) - 1)]
        [InlineData(1 << 20)]
        [InlineData((1 << 20) + 7)]
        [InlineData(3 * (1 << 20) + 12345)]
        public void StreamedHashEqualsTheOldWholeFileHash(int size) {
            var path = Path.Combine(Path.GetTempPath(), $"leo-hash-{Guid.NewGuid():N}.bin");
            try {
                var bytes = new byte[size];
                new Random(size).NextBytes(bytes);
                File.WriteAllBytes(path, bytes);
                Assert.Equal(XXH64.DigestOf(bytes), ModelFileHash.Compute(path));
                Assert.Equal(XXH64.DigestOf(bytes), ModelFileHash.Of(path));
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void HashIsComputedAgainWhenTheFileChanges() {
            var path = Path.Combine(Path.GetTempPath(), $"leo-hash-{Guid.NewGuid():N}.bin");
            try {
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
                Assert.Equal(XXH64.DigestOf(new byte[] { 1, 2, 3 }), ModelFileHash.Of(path));
                File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                Assert.Equal(XXH64.DigestOf(new byte[] { 1, 2, 3, 4 }), ModelFileHash.Of(path));
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void MissingModelFileIsReportedAsMissing() {
            var path = Path.Combine(Path.GetTempPath(), $"leo-missing-{Guid.NewGuid():N}.onnx");
            Assert.Throws<FileNotFoundException>(() => ModelFileHash.Of(path));
        }

        [Fact]
        public void ModelOpenedFromItsFileGivesTheSameResultsAsFromMemory() {
            // The small CREPE pitch model that ships inside LEO, written to a folder with
            // non-ASCII characters in its name, like many singer folders.
            var bytes = Analysis.Crepe.Resources.tiny;
            var dir = Directory.CreateTempSubdirectory("leo-モデル-").FullName;
            try {
                var path = Path.Combine(dir, "model.onnx");
                File.WriteAllBytes(path, bytes);
                using var fromMemory = new InferenceSession(bytes);
                using var fromFile = new InferenceSession(path);
                Assert.Equal(fromMemory.InputNames, fromFile.InputNames);
                Assert.Equal(fromMemory.OutputNames, fromFile.OutputNames);

                var name = fromMemory.InputNames[0];
                var meta = fromMemory.InputMetadata[name];
                var dims = meta.Dimensions.Select(d => d < 0 ? 1 : d).ToArray();
                var rnd = new Random(5);
                var data = Enumerable.Range(0, dims.Aggregate(1, (a, b) => a * b))
                    .Select(_ => (float)(rnd.NextDouble() * 2 - 1)).ToArray();
                var input = new DenseTensor<float>(data, dims);
                using var a = fromMemory.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) });
                using var b = fromFile.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) });
                Assert.Equal(a.First().AsTensor<float>().ToArray(), b.First().AsTensor<float>().ToArray());
                Assert.Equal(XXH64.DigestOf(bytes), ModelFileHash.Of(path));
            } finally {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void HashingABigFileUsesLittleMemory() {
            var path = Path.Combine(Path.GetTempPath(), $"leo-hash-{Guid.NewGuid():N}.bin");
            try {
                var bytes = new byte[64 << 20];
                new Random(1).NextBytes(bytes);
                File.WriteAllBytes(path, bytes);
                var expected = XXH64.DigestOf(bytes);
                bytes = null;
                ModelFileHash.Compute(path);
                long before = GC.GetAllocatedBytesForCurrentThread();
                Assert.Equal(expected, ModelFileHash.Compute(path));
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.True(allocated < 1 << 20, $"allocated {allocated} bytes for a 64 MB file");
            } finally {
                File.Delete(path);
            }
        }
    }
}
