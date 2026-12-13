using System;
using System.IO;
using NAudio.MediaFoundation;
using NAudio.Wave;
using OpenUtau.Core.Format;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83 uses NLayer 2.0.1 to decode MP3 files instead of 1.15.0. Outside these tests,
    /// 2.0.1 was checked to give exactly the same samples as 1.15.0 on 7 kinds of MP3; these
    /// tests keep the version, the low garbage and the files 1.15.0 could not decode.
    /// The MP3 files are made with Windows' own encoder; without it the tests are skipped.
    /// </summary>
    public class LeoMp3DecodingTest {
        readonly ITestOutputHelper output;

        public LeoMp3DecodingTest(ITestOutputHelper output) {
            this.output = output;
        }

        static string MakeMp3(int seconds, int rate, int channels, int kbps) {
            var dir = Path.Combine(Path.GetTempPath(), "leo-wave-test");
            Directory.CreateDirectory(dir);
            var id = Guid.NewGuid().ToString("N");
            var wav = Path.Combine(dir, $"mp3src-{id}.wav");
            var mp3 = Path.Combine(dir, $"mp3-{id}.mp3");
            var rand = new Random(rate + channels);
            using (var writer = new WaveFileWriter(wav, new WaveFormat(rate, 16, channels))) {
                var block = new float[rate * channels];
                for (int s = 0; s < seconds; s++) {
                    for (int i = 0; i < rate; i++) {
                        double t = (s * rate + i) / (double)rate;
                        for (int c = 0; c < channels; c++) {
                            block[i * channels + c] = (float)(0.4 * Math.Sin(2 * Math.PI * (220 + 110 * c) * t) + 0.05 * (rand.NextDouble() - 0.5));
                        }
                    }
                    writer.WriteSamples(block, 0, block.Length);
                }
            }
            try {
                MediaFoundationApi.Startup();
                using var reader = new WaveFileReader(wav);
                MediaFoundationEncoder.EncodeToMp3(reader, mp3, kbps * 1000);
            } catch (Exception e) {
                Assert.Skip($"Windows MP3 encoder not available: {e.Message}");
            } finally {
                File.Delete(wav);
            }
            return mp3;
        }

        [Fact]
        public void UsesNLayer2() {
            var version = typeof(NLayer.MpegFile).Assembly.GetName().Version;
            Assert.Equal(2, version.Major);
            Assert.Equal(0, version.Minor);
            Assert.Equal(1, version.Build);
        }

        [Theory]
        [InlineData(44100, 2, 192)]
        [InlineData(48000, 2, 320)]
        [InlineData(44100, 1, 128)]
        public void DecodingMakesLittleGarbage(int rate, int channels, int kbps) {
            var path = MakeMp3(60, rate, channels, kbps);
            try {
                var buffer = new float[44100];
                using (var s = Wave.OpenFile(path)) {
                    var p = s.ToSampleProvider();
                    while (p.Read(buffer, 0, buffer.Length) > 0) { } // warm up
                }
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                long decoded = 0;
                using (var s = Wave.OpenFile(path)) {
                    var p = s.ToSampleProvider();
                    int n;
                    while ((n = p.Read(buffer, 0, buffer.Length)) > 0) {
                        decoded += n;
                    }
                }
                long garbage = GC.GetAllocatedBytesForCurrentThread() - a0;
                double audioBytes = decoded * 4.0;
                output.WriteLine($"{rate} Hz {channels} ch {kbps} kbps: audio {audioBytes / 1e6:F1} MB, decoder garbage {garbage / 1e6:F1} MB ({garbage / audioBytes:P1})");
                // NLayer 1.15.0 made about 400-700% of the audio size here; 2.0.1 makes 10-20%.
                Assert.True(garbage < audioBytes * 0.3, $"decoder garbage {garbage / audioBytes:P1} of the audio");
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void Decodes24kStereoFilesThatOldNLayerCrashedOn() {
            var path = MakeMp3(20, 24000, 2, 96);
            try {
                float[] samples;
                using (var s = Wave.OpenFile(path)) {
                    samples = Wave.GetStereoSamples(s);
                }
                // About 20 s at 44.1 kHz stereo, with sound in it.
                Assert.InRange(samples.Length, 44100 * 2 * 19, 44100 * 2 * 21);
                double sum = 0;
                for (int i = 0; i < samples.Length; i++) {
                    sum += samples[i] * samples[i];
                }
                Assert.True(Math.Sqrt(sum / samples.Length) > 0.1, "decoded audio is silent");
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void WavePartLoadsAnMp3() {
            var path = MakeMp3(10, 44100, 2, 192);
            try {
                var project = new Ustx.UProject();
                var part = new Ustx.UWavePart { trackNo = 0 };
                part.FilePath = path;
                part.Load(project);
                var peaks = part.Peaks.GetAwaiter().GetResult();
                Assert.NotNull(peaks);
                Assert.Equal(2, part.channels);
                Assert.InRange(part.Samples.Length, 44100 * 2 * 10, 44100 * 2 * 10 + 1152 * 2 * 3);
            } finally {
                File.Delete(path);
            }
        }
    }
}
