using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NumSharp;
using OpenUtau.Api;
using OpenUtau.Core.DiffSinger;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83: voice-color (speaker) mixing without NumSharp, and one shared copy of each
    /// DiffSinger dictionary. The mixing must give the same numbers as the old NumSharp code.
    /// </summary>
    public class LeoSpeakerMixAndDictionaryCacheTest {
        // The old code (before 0.3.83), kept here as the reference.
        static float[] OldNumSharpMix(float[,] curves, IList<int> defaultSpk, float[][] embeds, int hidden) {
            int frames = curves.GetLength(0), speakers = curves.GetLength(1);
            var embedsNd = np.zeros<float>(hidden, speakers);
            for (int s = 0; s < speakers; s++) {
                embedsNd[":", s] = np.array(embeds[s]);
            }
            NDArray spkCurves = np.zeros<float>(frames, speakers);
            for (int s = 0; s < speakers; s++) {
                var column = new float[frames];
                for (int f = 0; f < frames; f++) column[f] = curves[f, s];
                spkCurves[":", s] += column;
            }
            foreach (int frameId in Enumerable.Range(0, frames)) {
                var spkSum = spkCurves[frameId, ":"].ToArray<float>().Sum();
                if (spkSum > 1) {
                    spkCurves[frameId, ":"] /= spkSum;
                } else {
                    spkCurves[frameId, defaultSpk[frameId]] += 1 - spkSum;
                }
            }
            return np.dot(spkCurves, embedsNd.T).ToArray<float>();
        }

        static float[] NewMix(float[,] curves, IList<int> defaultSpk, float[][] embeds, int hidden) {
            int frames = curves.GetLength(0), speakers = curves.GetLength(1);
            var weights = new float[frames * speakers];
            for (int f = 0; f < frames; f++)
                for (int s = 0; s < speakers; s++)
                    weights[f * speakers + s] += curves[f, s];
            DiffSingerSpeakerEmbedManager.NormalizeSpeakerWeights(weights, speakers, defaultSpk);
            return DiffSingerSpeakerEmbedManager.MixSpeakerEmbeds(weights, speakers, embeds, hidden);
        }

        static (float[,] curves, int[] defaults, float[][] embeds) RandomCase(int seed, int frames, int speakers, int hidden) {
            var rnd = new Random(seed);
            var curves = new float[frames, speakers];
            for (int f = 0; f < frames; f++) {
                // Mix of frame kinds: no voice color, below 1, exactly 1, above 1.
                int kind = rnd.Next(4);
                for (int s = 0; s < speakers; s++) {
                    curves[f, s] = kind switch {
                        0 => 0f,
                        1 => (float)rnd.NextDouble() * 0.9f / speakers,
                        2 => s == 0 ? 1f : 0f,
                        _ => (float)rnd.NextDouble() * 1.5f,
                    };
                }
            }
            var defaults = Enumerable.Range(0, frames).Select(_ => rnd.Next(speakers)).ToArray();
            var embeds = Enumerable.Range(0, speakers)
                .Select(_ => Enumerable.Range(0, hidden).Select(__ => (float)(rnd.NextDouble() * 4 - 2)).ToArray())
                .ToArray();
            return (curves, defaults, embeds);
        }

        [Theory]
        [InlineData(1, 300, 1, 256)]
        [InlineData(2, 500, 2, 256)]
        [InlineData(3, 800, 3, 256)]
        [InlineData(4, 200, 5, 128)]
        public void MixingGivesTheSameNumbersAsTheOldNumSharpCode(int seed, int frames, int speakers, int hidden) {
            var (curves, defaults, embeds) = RandomCase(seed, frames, speakers, hidden);
            var expected = OldNumSharpMix(curves, defaults, embeds, hidden);
            var actual = NewMix(curves, defaults, embeds, hidden);
            Assert.Equal(expected.Length, actual.Length);
            double maxDiff = 0;
            for (int i = 0; i < expected.Length; i++) {
                maxDiff = Math.Max(maxDiff, Math.Abs(expected[i] - actual[i]));
            }
            // Float rounding only; the values are around -2..2.
            Assert.True(maxDiff < 1e-5, $"largest difference {maxDiff}");
        }

        [Fact]
        public void MixingMakesFarLessGarbageAndIsFaster() {
            const int frames = 3000, speakers = 3, hidden = 256;
            var (curves, defaults, embeds) = RandomCase(7, frames, speakers, hidden);
            OldNumSharpMix(curves, defaults, embeds, hidden);
            NewMix(curves, defaults, embeds, hidden);
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            OldNumSharpMix(curves, defaults, embeds, hidden);
            double oldMs = sw.Elapsed.TotalMilliseconds;
            long oldBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
            a0 = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            NewMix(curves, defaults, embeds, hidden);
            double newMs = sw.Elapsed.TotalMilliseconds;
            long newBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
            var benchDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunaiedit")).FullName;
            File.WriteAllText(Path.Combine(benchDir, "speaker-mix-bench.txt"),
                $"frames {frames}, speakers {speakers}, hidden {hidden}\n" +
                $"old NumSharp: {oldMs:F1} ms, {oldBytes / 1048576.0:F1} MB allocated\n" +
                $"new loops:    {newMs:F1} ms, {newBytes / 1048576.0:F1} MB allocated\n");
            // The new code allocates about the result (frames x hidden floats) plus the weights.
            Assert.True(newBytes < (frames * hidden + frames * speakers) * 4L * 2, $"new allocated {newBytes} bytes");
            Assert.True(newBytes * 5 < oldBytes, $"old {oldBytes}, new {newBytes}");
        }

        [Fact]
        public void SpeakerEmbedFilesAreReadForEachPhone() {
            var dir = Directory.CreateTempSubdirectory("leo-emb-").FullName;
            try {
                const int hidden = 4;
                var names = new[] { "alto", "soft" };
                var values = new[] { new float[] { 1, 2, 3, 4 }, new float[] { -1, 0.5f, 0, 8 } };
                for (int s = 0; s < names.Length; s++) {
                    using var w = new BinaryWriter(File.Create(Path.Combine(dir, names[s] + ".emb")));
                    foreach (var v in values[s]) w.Write(v);
                }
                var config = new DsConfig { speakers = names.ToList(), hiddenSize = hidden };
                var manager = new DiffSingerSpeakerEmbedManager(config, dir);
                var tensor = manager.PhraseSpeakerEmbedByPhone(new[] { "soft", "alto", "soft" });
                Assert.Equal(new[] { 1, 3, hidden }, tensor.Dimensions.ToArray());
                var flat = tensor.ToArray();
                Assert.Equal(values[1].Concat(values[0]).Concat(values[1]).ToArray(), flat);
            } finally {
                Directory.Delete(dir, true);
            }
        }

        const string DictYaml = @"symbols:
- {symbol: a, type: vowel}
- {symbol: k, type: stop}
- {symbol: y, type: semivowel}
- {symbol: SP, type: stop}
entries:
- {grapheme: ka, phonemes: [k, a]}
- {grapheme: ya, phonemes: [y, a]}
";

        [Fact]
        public void DictionaryIsParsedOnceAndMatchesTheOldLoading() {
            var dir = Directory.CreateTempSubdirectory("leo-dict-").FullName;
            try {
                var path = Path.Combine(dir, "dsdict.yaml");
                File.WriteAllText(path, DictYaml);
                // The old way of loading, as the reference.
                var builder = G2pDictionary.NewBuilder().Load(File.ReadAllText(path));
                builder.AddSymbol("SP", true);
                builder.AddSymbol("AP", true);
                var old = builder.Build();

                var first = DsDictionaryCache.Load(path);
                var second = DsDictionaryCache.Load(path);
                Assert.Same(first, second);
                foreach (var g in new[] { "ka", "ya", "x", "" }) {
                    Assert.Equal(old.Query(g), first.Query(g));
                }
                foreach (var s in new[] { "a", "k", "y", "SP", "AP", "zz" }) {
                    Assert.Equal(old.IsValidSymbol(s), first.IsValidSymbol(s));
                    Assert.Equal(old.IsVowel(s), first.IsVowel(s));
                    Assert.Equal(old.IsGlide(s), first.IsGlide(s));
                }
                Assert.True(first.IsVowel("SP"));
                // Queries hand out copies, so a caller can't change the shared dictionary.
                first.Query("ka")[0] = "changed";
                Assert.Equal(new[] { "k", "a" }, second.Query("ka"));

                // An edited file is read again.
                File.WriteAllText(path, DictYaml + "- {grapheme: kaka, phonemes: [k, a, k, a]}\n");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                var edited = DsDictionaryCache.Load(path);
                Assert.NotSame(first, edited);
                Assert.Equal(new[] { "k", "a", "k", "a" }, edited.Query("kaka"));
            } finally {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void SameDictionaryInMainVarianceAndPitchFoldersIsParsedOnce() {
            var dir = Directory.CreateTempSubdirectory("leo-dict-").FullName;
            try {
                var paths = new[] { "", "dsvariance", "dspitch" }.Select(sub => {
                    var folder = Path.Combine(dir, sub);
                    Directory.CreateDirectory(folder);
                    var p = Path.Combine(folder, "dsdict.yaml");
                    File.WriteAllText(p, DictYaml + "- {grapheme: same, phonemes: [a]}\n");
                    return p;
                }).ToArray();
                int before = DsDictionaryCache.ParseCount;
                var loaded = paths.Select(DsDictionaryCache.Load).ToArray();
                Assert.Equal(before + 1, DsDictionaryCache.ParseCount);
                Assert.Same(loaded[0], loaded[1]);
                Assert.Same(loaded[0], loaded[2]);
                // A different file gets its own dictionary.
                var other = Path.Combine(dir, "dsdict-other.yaml");
                File.WriteAllText(other, DictYaml + "- {grapheme: other, phonemes: [k]}\n");
                Assert.NotSame(loaded[0], DsDictionaryCache.Load(other));
                Assert.Null(loaded[0].Query("other"));
                GC.KeepAlive(loaded);
            } finally {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void TracksLoadingAtTheSameTimeShareOneDictionary() {
            var dir = Directory.CreateTempSubdirectory("leo-dict-").FullName;
            try {
                var path = Path.Combine(dir, "dsdict.yaml");
                File.WriteAllText(path, DictYaml);
                var loaded = new G2pDictionary[16];
                Parallel.For(0, loaded.Length, i => loaded[i] = DsDictionaryCache.Load(path));
                Assert.All(loaded, d => Assert.Same(loaded[0], d));
            } finally {
                Directory.Delete(dir, true);
            }
        }

        // ---- Fast copies of huge dictionaries ----

        // A dictionary with the tricky parts: vowels, glides (semivowel and liquid), a symbol
        // defined twice, entries with unknown phonemes (dropped), a repeated grapheme (last wins),
        // graphemes that are the start of others, kana and an emoji (two UTF-16 chars), no phonemes.
        static (string yaml, List<string> graphemes, List<string> symbols) RandomDictionary(int seed, int entries) {
            var rnd = new Random(seed);
            var sb = new System.Text.StringBuilder("symbols:\n");
            var symbols = new List<string>();
            string[] types = { "vowel", "stop", "semivowel", "liquid", "fricative", "nasal" };
            for (int i = 0; i < 60; i++) {
                var s = "p" + i;
                symbols.Add(s);
                sb.Append($"- {{symbol: {s}, type: {types[rnd.Next(types.Length)]}}}\n");
            }
            sb.Append("- {symbol: p3, type: vowel}\n- {symbol: SP, type: stop}\n");
            sb.Append("entries:\n");
            var graphemes = new List<string>();
            string letters = "abcdefghijklmnopqrstuvwxyzかきくけこさしすせそ";
            for (int i = 0; i < entries; i++) {
                int len = 1 + rnd.Next(8);
                var g = new string(Enumerable.Range(0, len).Select(_ => letters[rnd.Next(letters.Length)]).ToArray());
                if (i % 97 == 0) g += "😀";
                graphemes.Add(g);
                var ph = Enumerable.Range(0, rnd.Next(5))
                    .Select(_ => rnd.Next(70) is int k && k < 60 ? "p" + k : "unknown" + k);
                sb.Append($"- {{grapheme: \"{g}\", phonemes: [{string.Join(", ", ph)}]}}\n");
            }
            graphemes.Add(graphemes[5]);
            sb.Append($"- {{grapheme: \"{graphemes[5]}\", phonemes: [p1, p2]}}\n");
            return (sb.ToString(), graphemes, symbols);
        }

        static G2pDictionary ParseOldWay(string yaml) {
            var builder = G2pDictionary.NewBuilder().Load(yaml);
            builder.AddSymbol("SP", true);
            builder.AddSymbol("AP", true);
            return builder.Build();
        }

        static void AssertSameDictionary(G2pDictionary expected, G2pDictionary actual, List<string> graphemes, List<string> symbols) {
            var probes = graphemes
                .Concat(graphemes.Where(g => g.Length > 1).Select(g => g.Substring(0, g.Length - 1)))
                .Concat(new[] { "", "zzzzzz", "notaword", "😀" });
            foreach (var g in probes) {
                Assert.Equal(expected.Query(g), actual.Query(g));
            }
            foreach (var s in symbols.Concat(new[] { "SP", "AP", "unknown1", "" })) {
                Assert.Equal(expected.IsValidSymbol(s), actual.IsValidSymbol(s));
                Assert.Equal(expected.IsVowel(s), actual.IsVowel(s));
                Assert.Equal(expected.IsGlide(s), actual.IsGlide(s));
            }
        }

        [Fact]
        public void FastCopyGivesExactlyTheSameDictionary() {
            var (yaml, graphemes, symbols) = RandomDictionary(11, 3000);
            var parsed = ParseOldWay(yaml);
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true)) {
                parsed.WriteBinary(w);
            }
            ms.Position = 0;
            using var r = new BinaryReader(ms);
            var copy = G2pDictionary.ReadBinary(r);
            Assert.Equal(ms.Length, ms.Position);
            AssertSameDictionary(parsed, copy, graphemes, symbols);
        }

        [Fact]
        public void HugeDictionaryIsParsedOnceThenLoadedFromItsFastCopy() {
            var dir = Directory.CreateTempSubdirectory("leo-dict-fast-").FullName;
            var savedMin = DsDictionaryCache.FastCopyMinBytes;
            try {
                DsDictionaryCache.FastCopyFolder = Path.Combine(dir, "Cache");
                DsDictionaryCache.FastCopyMinBytes = 0;
                var (yaml, graphemes, symbols) = RandomDictionary(12, 2000);
                var path = Path.Combine(dir, "dsdict.yaml");
                File.WriteAllText(path, yaml);
                var expected = ParseOldWay(yaml);

                int parses = DsDictionaryCache.ParseCount;
                CheckAndForget(path, expected, graphemes, symbols);
                Assert.Equal(parses + 1, DsDictionaryCache.ParseCount);
                var copies = Directory.GetFiles(DsDictionaryCache.FastCopyFolder, "*.leodict");
                Assert.Single(copies);
                Assert.Empty(Directory.GetFiles(DsDictionaryCache.FastCopyFolder, "*.tmp"));

                // As after a restart: the dictionary is no longer in memory, so it comes from the copy.
                FreeUnused();
                CheckAndForget(path, expected, graphemes, symbols);
                Assert.Equal(parses + 1, DsDictionaryCache.ParseCount);

                // A damaged copy is ignored: parsed again, and a good copy is written.
                File.WriteAllBytes(copies[0], File.ReadAllBytes(copies[0]).Take(500).ToArray());
                FreeUnused();
                CheckAndForget(path, expected, graphemes, symbols);
                Assert.Equal(parses + 2, DsDictionaryCache.ParseCount);
                FreeUnused();
                CheckAndForget(path, expected, graphemes, symbols);
                Assert.Equal(parses + 2, DsDictionaryCache.ParseCount);

                // An edited dictionary is parsed again and gets its own copy.
                var (yaml2, graphemes2, symbols2) = RandomDictionary(13, 2000);
                File.WriteAllText(path, yaml2);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                FreeUnused();
                CheckAndForget(path, ParseOldWay(yaml2), graphemes2, symbols2);
                Assert.Equal(parses + 3, DsDictionaryCache.ParseCount);
                Assert.Equal(2, Directory.GetFiles(DsDictionaryCache.FastCopyFolder, "*.leodict").Length);
            } finally {
                DsDictionaryCache.FastCopyFolder = null;
                DsDictionaryCache.FastCopyMinBytes = savedMin;
                Directory.Delete(dir, true);
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void CheckAndForget(string path, G2pDictionary expected, List<string> graphemes, List<string> symbols) {
            AssertSameDictionary(expected, DsDictionaryCache.Load(path), graphemes, symbols);
        }

        static void FreeUnused() {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        [Fact]
        public void FastCopyIsMuchFasterThanParsing() {
            var (yaml, _, _) = RandomDictionary(21, 60000);
            var sw = Stopwatch.StartNew();
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            var parsed = ParseOldWay(yaml);
            double parseMs = sw.Elapsed.TotalMilliseconds;
            long parseBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true)) {
                parsed.WriteBinary(w);
            }
            ms.Position = 0;
            sw.Restart();
            a0 = GC.GetAllocatedBytesForCurrentThread();
            using var r = new BinaryReader(ms);
            G2pDictionary.ReadBinary(r);
            double readMs = sw.Elapsed.TotalMilliseconds;
            long readBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
            var benchDir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lunaiedit")).FullName;
            File.WriteAllText(Path.Combine(benchDir, "dict-fast-copy-bench.txt"),
                $"YAML {yaml.Length / 1024} KB, fast copy {ms.Length / 1024} KB\n" +
                $"parse YAML: {parseMs:F0} ms, {parseBytes / 1048576.0:F0} MB allocated\n" +
                $"fast copy:  {readMs:F0} ms, {readBytes / 1048576.0:F0} MB allocated\n");
            Assert.True(readMs * 3 < parseMs, $"parse {parseMs} ms, fast copy {readMs} ms");
            Assert.True(readBytes * 3 < parseBytes, $"parse {parseBytes}, fast copy {readBytes}");
        }

        [Fact]
        public void UnusedDictionaryCanBeFreed() {
            var dir = Directory.CreateTempSubdirectory("leo-dict-").FullName;
            try {
                var path = Path.Combine(dir, "dsdict.yaml");
                File.WriteAllText(path, DictYaml);
                var weak = LoadAndForget(path);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Assert.False(weak.TryGetTarget(out _));
            } finally {
                Directory.Delete(dir, true);
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference<G2pDictionary> LoadAndForget(string path) {
            return new WeakReference<G2pDictionary>(DsDictionaryCache.Load(path));
        }
    }
}
