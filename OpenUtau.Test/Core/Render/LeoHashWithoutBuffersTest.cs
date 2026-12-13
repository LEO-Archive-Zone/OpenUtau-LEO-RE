using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using K4os.Hash.xxHash;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenUtau.Classic;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Pipeline;
using OpenUtau.Core.Render;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83: phrase, resampler-note and DiffSinger tensor-cache fingerprints are hashed as the
    /// bytes are written (<see cref="XxHashStream"/>) instead of through a growing MemoryStream and a
    /// final copy. Render caches on disk are named by these values, so they must not change: the
    /// golden values below were recorded with the code before the change.
    /// (Phrase and phone hashes have their own golden test in PhraseSourceHashTest.)
    /// </summary>
    public class LeoHashWithoutBuffersTest {
        readonly ITestOutputHelper output;

        public LeoHashWithoutBuffersTest(ITestOutputHelper output) {
            this.output = output;
        }

        // ---------- XxHashStream ----------

        [Fact]
        public void HashStreamGivesTheSameValueAsHashingTheBuffer() {
            var rand = new Random(7);
            for (int round = 0; round < 50; round++) {
                using var memory = new MemoryStream();
                using var hashing = new XxHashStream();
                using (var a = new BinaryWriter(memory, System.Text.Encoding.UTF8, leaveOpen: true))
                using (var b = new BinaryWriter(hashing, System.Text.Encoding.UTF8, leaveOpen: true)) {
                    int writes = rand.Next(0, 200);
                    for (int i = 0; i < writes; i++) {
                        switch (rand.Next(7)) {
                            case 0: { var v = rand.NextDouble(); a.Write(v); b.Write(v); break; }
                            case 1: { var v = (float)rand.NextDouble(); a.Write(v); b.Write(v); break; }
                            case 2: { var v = rand.Next(); a.Write(v); b.Write(v); break; }
                            case 3: { var v = (ulong)rand.NextInt64(); a.Write(v); b.Write(v); break; }
                            case 4: { var v = new string('あ', rand.Next(0, 300)) + i; a.Write(v); b.Write(v); break; }
                            case 5: { var v = new byte[rand.Next(0, 5000)]; rand.NextBytes(v); a.Write(v); b.Write(v); break; }
                            default: { var v = rand.Next(2) == 0; a.Write(v); b.Write(v); break; }
                        }
                    }
                }
                Assert.Equal(XXH64.DigestOf(memory.ToArray()), hashing.Digest());
                Assert.Equal(memory.Length, hashing.Length);
            }
        }

        // ---------- resampler notes (UTAU) ----------

        static string ResamplerHashes() {
            // ResamplerItem looks up the resampler by name; the built-in worldline one is enough.
            ToolsManager.Inst.Initialize();
            var (project, track, part) = PhraseSourceHashTest.BuildFixture();
            var phrases = RenderPhrase.FromPart(project, track, part);
            var lines = new List<string>();
            foreach (var phrase in phrases) {
                foreach (var phone in phrase.phones) {
                    // The fixture's dummy oto has no file; a resampler note needs one (made-up name).
                    typeof(Ustx.UOto).GetProperty("File")!.SetValue(phone.oto, "leo-hash-test-a.wav");
                    typeof(Ustx.UOto).GetProperty("Set")!.SetValue(phone.oto, "leo-hash-test-set");
                    lines.Add($"{new ResamplerItem(phrase, phone).hash:x16}");
                }
            }
            return string.Join(" ", lines);
        }

        const string GoldenResamplerHashes = "63638e2b13dcc74b e51bc0070af89467 4bf7cd0bf47f40e3 97d858213965c010";

        [Fact]
        public void ResamplerNoteHashesAreUnchanged() {
            string actual = ResamplerHashes();
            output.WriteLine("resampler: " + actual);
            Assert.Equal(GoldenResamplerHashes, actual);
        }

        // ---------- DiffSinger tensor cache ----------

        static List<NamedOnnxValue> Inputs(int frames) {
            var rand = new Random(frames);
            var f0 = new DenseTensor<float>(new[] { 1, frames });
            for (int i = 0; i < frames; i++) f0[0, i] = (float)(440 * Math.Pow(2, Math.Sin(i * 0.01)));
            var tokens = new DenseTensor<long>(new[] { 1, 37 });
            for (int i = 0; i < 37; i++) tokens[0, i] = rand.Next(0, 90);
            var durs = new DenseTensor<int>(new[] { 1, 37 });
            for (int i = 0; i < 37; i++) durs[0, i] = rand.Next(1, 60);
            var spk = new DenseTensor<float>(new[] { 1, frames, 256 });
            for (int i = 0; i < spk.Length; i++) spk.SetValue(i, (float)(rand.NextDouble() - 0.5));
            var retake = new DenseTensor<bool>(new[] { 1, frames, 4 });
            for (int i = 0; i < retake.Length; i++) retake.SetValue(i, rand.Next(3) == 0);
            var steps = new DenseTensor<double>(new[] { 1 });
            steps[0] = 10;
            var lang = new DenseTensor<byte>(new[] { 1, 37 });
            for (int i = 0; i < 37; i++) lang[0, i] = (byte)rand.Next(0, 4);
            var names = new DenseTensor<string>(new[] { 3 });
            names[0] = "a"; names[1] = "k"; names[2] = "ん";
            return new List<NamedOnnxValue> {
                NamedOnnxValue.CreateFromTensor("f0", f0),
                NamedOnnxValue.CreateFromTensor("tokens", tokens),
                NamedOnnxValue.CreateFromTensor("durations", durs),
                NamedOnnxValue.CreateFromTensor("spk_embed", spk),
                NamedOnnxValue.CreateFromTensor("retake", retake),
                NamedOnnxValue.CreateFromTensor("steps", steps),
                NamedOnnxValue.CreateFromTensor("languages", lang),
                NamedOnnxValue.CreateFromTensor("names", names),
            };
        }

        static readonly MethodInfo serialize = typeof(DiffSingerCache)
            .GetMethod("SerializeNamedOnnxValue", BindingFlags.Static | BindingFlags.NonPublic)!;

        // What Save writes for the values (after its header), as a hash of the bytes.
        static ulong SavedBytesHash(List<NamedOnnxValue> values) {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) {
                foreach (var v in values) {
                    serialize.Invoke(null, new object[] { writer, v });
                }
            }
            return XXH64.DigestOf(stream.ToArray());
        }

        static string CacheHashes() {
            var lines = new List<string>();
            foreach (int frames in new[] { 1, 200, 3000 }) {
                var inputs = Inputs(frames);
                lines.Add($"{new DiffSingerCache(0x1234_5678_9abc_def0UL + (ulong)frames, inputs).Hash:x16}/{SavedBytesHash(inputs):x16}");
            }
            return string.Join(" ", lines);
        }

        const string GoldenCacheHashes =
            "b44dd1d05795e184/78feb889c0cff159 fb289058d718293f/982b0eff93a119c0 152f351493525185/1b65b7021cd2db95";

        [Fact]
        public void TensorCacheHashesAndSavedBytesAreUnchanged() {
            string actual = CacheHashes();
            output.WriteLine("cache: " + actual);
            Assert.Equal(GoldenCacheHashes, actual);
        }

        [Fact]
        public void TensorCacheHashMakesLittleGarbage() {
            var inputs = Inputs(3000);
            new DiffSingerCache(1, inputs);
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            new DiffSingerCache(1, inputs);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
            long tensorBytes = 3000 * 4 + 3000 * 256 * 4 + 3000 * 4;
            output.WriteLine($"tensor data {tensorBytes / 1e6:F2} MB, hashing allocated {bytes / 1e6:F2} MB");
            Assert.True(bytes < tensorBytes / 10, $"allocated {bytes} B for {tensorBytes} B of tensors");
        }
    }
}
