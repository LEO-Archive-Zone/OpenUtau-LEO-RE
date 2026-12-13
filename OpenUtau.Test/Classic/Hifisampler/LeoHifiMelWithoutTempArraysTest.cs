using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Xunit;

namespace OpenUtau.Classic.Hifisampler {
    /// <summary>
    /// LEO 0.3.83: <see cref="HifiMelSpectrogram.Compute(float[], double)"/> works out each mel
    /// frame straight from the FFT, reading the source with reflected edges, instead of making a
    /// double copy, a reflect-padded copy and a full magnitude row (n_fft/2+1 floats) per frame.
    /// The result must be bit-for-bit the one of the code before (kept below as the reference).
    /// </summary>
    public class LeoHifiMelWithoutTempArraysTest {
        readonly ITestOutputHelper output;

        public LeoHifiMelWithoutTempArraysTest(ITestOutputHelper output) {
            this.output = output;
        }

        const int SampleRate = 44100, NFft = 2048, WinSize = 2048, Hop = 128, NMels = 128;
        const double FMin = 40, FMax = 16000;

        internal static HifiMelSpectrogram Analyzer() => new HifiMelSpectrogram(SampleRate, NFft, WinSize, Hop, FMin, FMax, NMels);

        internal static float[] Voice(int n, int seed) {
            var random = new Random(seed);
            var y = new float[n];
            for (int i = 0; i < n; i++) {
                double t = i / (double)SampleRate;
                double f = 180 + 40 * Math.Sin(2 * Math.PI * 3 * t);
                y[i] = (float)(0.3 * Math.Sin(2 * Math.PI * f * t) + 0.1 * Math.Sin(2 * Math.PI * 3 * f * t)
                    + 0.05 * (random.NextDouble() * 2 - 1));
            }
            return y;
        }

        // ---- The code before LEO 0.3.83, verbatim (HifiMelSpectrogram.Compute + HifiStft.Magnitude). ----

        internal static float[][] OldCompute(float[] y, double keyShift) {
            double factor = Math.Pow(2, keyShift / 12);
            int nfftNew = (int)Math.Round(NFft * factor, MidpointRounding.ToEven);
            int winSizeNew = (int)Math.Round(WinSize * factor, MidpointRounding.ToEven);
            int hop = Hop;

            var x = new double[y.Length];
            for (int i = 0; i < y.Length; i++) {
                x[i] = y[i];
            }
            var padded = HifiArray.ReflectPad(x, (winSizeNew - hop) / 2, (winSizeNew - hop + 1) / 2);
            var spec = OldMagnitude(padded, nfftNew, hop, HifiStft.HannWindow(winSizeNew));

            int size = NFft / 2 + 1;
            double binScale = keyShift != 0 ? (double)WinSize / winSizeNew : 1.0;
            var basis = HifiMelBasis.Get(SampleRate, NFft, NMels, FMin, FMax);
            var mel = new float[spec.Length][];
            Parallel.For(0, spec.Length, m => {
                var row = spec[m];
                int bins = Math.Min(size, row.Length);
                var outRow = new float[NMels];
                for (int b = 0; b < NMels; b++) {
                    var weights = basis[b];
                    double sum = 0;
                    for (int k = 0; k < bins; k++) {
                        sum += weights[k] * (row[k] * binScale);
                    }
                    outRow[b] = (float)sum;
                }
                mel[m] = outRow;
            });
            return mel;
        }

        static float[][] OldMagnitude(double[] x, int nfft, int hop, double[] window) {
            int bins = nfft / 2 + 1;
            int frames = x.Length < nfft ? 0 : 1 + (x.Length - nfft) / hop;
            var paddedWindow = OldPadWindow(window, nfft);
            var result = new float[frames][];
            Parallel.For(0, frames, () => (dft: new HifiRealDft(nfft), frame: new double[nfft], bins: new Complex[nfft / 2 + 1]), (m, _, s) => {
                for (int i = 0; i < nfft; i++) {
                    s.frame[i] = x[m * hop + i] * paddedWindow[i];
                }
                s.dft.Forward(s.frame, s.bins);
                var row = new float[bins];
                for (int k = 0; k < bins; k++) {
                    row[k] = (float)s.bins[k].Magnitude;
                }
                result[m] = row;
                return s;
            }, _ => { });
            return result;
        }

        static double[] OldPadWindow(double[] window, int nfft) {
            if (window.Length == nfft) {
                return window;
            }
            if (window.Length > nfft) {
                throw new ArgumentException($"Window length {window.Length} exceeds n_fft {nfft}.");
            }
            var padded = new double[nfft];
            int left = (nfft - window.Length) / 2;
            Array.Copy(window, 0, padded, left, window.Length);
            return padded;
        }

        // ---------------------------------------------------------------------------------------

        static void AssertBitIdentical(float[][] expected, float[][] actual, string what) {
            Assert.True(expected.Length == actual.Length, $"{what}: {expected.Length} frames expected, got {actual.Length}");
            for (int m = 0; m < expected.Length; m++) {
                Assert.True(expected[m].Length == actual[m].Length, $"{what}: frame {m} length");
                for (int b = 0; b < expected[m].Length; b++) {
                    if (BitConverter.SingleToInt32Bits(expected[m][b]) != BitConverter.SingleToInt32Bits(actual[m][b])) {
                        Assert.Fail($"{what}: frame {m} mel {b}: expected {expected[m][b]:R}, got {actual[m][b]:R}");
                    }
                }
            }
        }

        public static IEnumerable<object[]> Cases() {
            // Lengths around the hop and the window; key shifts with power-of-two, odd and
            // Bluestein FFT sizes, up and down.
            foreach (int n in new[] { 1, 2, 50, 127, 128, 129, 1000, 1920, 2047, 2048, 2049, 5000, 44100 }) {
                foreach (double shift in new[] { 0.0, 0.84, -1.2, 3.6, -12.0, 12.0 }) {
                    yield return new object[] { n, shift };
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void SameAsBeforeForOneKeyShift(int length, double keyShift) {
            var y = Voice(length, length);
            AssertBitIdentical(OldCompute(y, keyShift), Analyzer().Compute(y, keyShift), $"n={length} shift={keyShift}");
        }

        [Fact]
        public void SameAsBeforeForPerFrameKeyShifts() {
            // Per-frame shifts were already computed frame by frame; the constant case goes
            // through the one-shift analysis.
            var y = Voice(30000, 3);
            int frames = HifiMelSpectrogram.FrameCount(y.Length, Hop);
            var constant = Enumerable.Repeat(-2.4, frames).ToArray();
            AssertBitIdentical(OldCompute(y, -2.4), Analyzer().Compute(y, constant), "constant curve");

            // A varying curve: each frame must equal the one-shift analysis at that frame's shift.
            var curve = Enumerable.Range(0, frames).Select(m => m < frames / 2 ? 0.0 : 3.6).ToArray();
            var mel = Analyzer().Compute(y, curve);
            var low = OldCompute(y, 0.0);
            var high = OldCompute(y, 3.6);
            for (int m = 0; m < frames; m++) {
                var expected = curve[m] == 0 ? low[m] : high[m];
                AssertBitIdentical(new[] { expected }, new[] { mel[m] }, $"curve frame {m}");
            }
        }

        [Fact]
        public void EmptySourceStillThrows() {
            Assert.Throws<ArgumentException>(() => OldCompute(Array.Empty<float>(), 0));
            Assert.Throws<ArgumentException>(() => Analyzer().Compute(Array.Empty<float>(), 0));
        }
    }

    [CollectionDefinition(nameof(LeoHifiMelGarbageCollection), DisableParallelization = true)]
    public class LeoHifiMelGarbageCollection { }

    /// <summary>Counts the whole process's allocations, so it runs with no other test alongside.</summary>
    [Collection(nameof(LeoHifiMelGarbageCollection))]
    public class LeoHifiMelGarbageTest {
        readonly ITestOutputHelper output;

        public LeoHifiMelGarbageTest(ITestOutputHelper output) {
            this.output = output;
        }

        [Fact]
        public void MakesFarLessGarbageThanBefore() {
            var y = LeoHifiMelWithoutTempArraysTest.Voice(44100 * 5, 9);
            LeoHifiMelWithoutTempArraysTest.OldCompute(y, 0);
            LeoHifiMelWithoutTempArraysTest.Analyzer().Compute(y, 0);
            // Parallel.For uses other threads, so this measures the whole process (this collection
            // runs alone) a few times and keeps the smallest.
            long Measure(Func<float[][]> compute) {
                long best = long.MaxValue;
                for (int i = 0; i < 3; i++) {
                    long before = GC.GetTotalAllocatedBytes(true);
                    compute();
                    best = Math.Min(best, GC.GetTotalAllocatedBytes(true) - before);
                }
                return best;
            }
            long oldBytes = Measure(() => LeoHifiMelWithoutTempArraysTest.OldCompute(y, 0));
            long newBytes = Measure(() => LeoHifiMelWithoutTempArraysTest.Analyzer().Compute(y, 0));
            int frames = HifiMelSpectrogram.FrameCount(y.Length, 128);
            long resultBytes = frames * (128 * 4L + 24);
            output.WriteLine($"5 s source: before {oldBytes / 1e6:F2} MB, now {newBytes / 1e6:F2} MB, the mel itself {resultBytes / 1e6:F2} MB");
            Assert.True(newBytes * 4 < oldBytes, $"now {newBytes} B vs before {oldBytes} B");
        }
    }
}
