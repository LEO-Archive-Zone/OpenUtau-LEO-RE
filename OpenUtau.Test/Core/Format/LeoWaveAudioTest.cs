using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83: wave audio is read straight into one array (no growing list and extra copies),
    /// a wave part reuses its trimmed copy while the cut and fades are the same, and copying a
    /// wave part shares its audio instead of reading the file again.
    /// </summary>
    public class LeoWaveAudioTest {
        readonly ITestOutputHelper output;

        public LeoWaveAudioTest(ITestOutputHelper output) {
            this.output = output;
        }

        // ---------- the code before LEO 0.3.83, kept here to compare ----------

        static float[] OldGetSamples(ISampleProvider sampleProvider) {
            if (sampleProvider.WaveFormat.SampleRate != 44100) {
                sampleProvider = new WdlResamplingSampleProvider(sampleProvider, 44100);
            }
            List<float> samples = new List<float>();
            float[] buffer = new float[44100];
            int n;
            while ((n = sampleProvider.Read(buffer, 0, buffer.Length)) > 0) {
                samples.AddRange(buffer.Take(n));
            }
            return samples.ToArray();
        }

        static float[] OldGetStereoSamples(WaveStream waveStream) {
            ISampleProvider provider = waveStream.ToSampleProvider();
            if (provider.WaveFormat.SampleRate != 44100) {
                provider = new WdlResamplingSampleProvider(provider, 44100);
            }
            if (provider.WaveFormat.Channels > 2) {
                provider = provider.ToStereo();
            }
            return OldGetSamples(provider);
        }

        static float[] OldTrim(UWavePart part, UProject project) {
            float[] samples = part.Samples;
            int channels = part.channels;
            int sampleRate = part.sampleRate;
            int skipCount = (int)(part.GetSkipMs(project) * sampleRate / 1000) * channels;
            int trimCount = (int)(part.GetTrimMs(project) * sampleRate / 1000) * channels;
            int remainingCount = samples.Length - skipCount - trimCount;
            if (remainingCount <= 0) {
                return new float[0];
            }
            float[] trimmedSamples = new float[remainingCount];
            Array.Copy(samples, skipCount, trimmedSamples, 0, remainingCount);
            int fadeinFrames = (int)(project.timeAxis.MsBetweenTickPos(part.position, part.position + part.fadein) * sampleRate / 1000);
            for (int i = 0; i < fadeinFrames && i * channels < remainingCount; i++) {
                float gain = (float)i / fadeinFrames;
                for (int j = 0; j < channels; j++) {
                    trimmedSamples[i * channels + j] *= gain;
                }
            }
            int fadeoutFrames = (int)(project.timeAxis.MsBetweenTickPos(part.End - part.fadeout, part.End) * sampleRate / 1000);
            for (int i = 0; i < fadeoutFrames && i * channels < remainingCount; i++) {
                float gain = (float)i / fadeoutFrames;
                for (int j = 0; j < channels; j++) {
                    int targetIdx = remainingCount - 1 - (i * channels + (channels - 1 - j));
                    if (targetIdx >= 0) {
                        trimmedSamples[targetIdx] *= gain;
                    }
                }
            }
            return trimmedSamples;
        }

        // ---------- helpers ----------

        static string WriteWav(int sampleRate, int channels, int bits, long frames, string tag) {
            var dir = Path.Combine(Path.GetTempPath(), "leo-wave-test");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{tag}-{Guid.NewGuid():N}.wav");
            var format = bits == 32
                ? WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels)
                : new WaveFormat(sampleRate, bits, channels);
            var rand = new Random(sampleRate + channels * 7 + bits);
            using (var writer = new WaveFileWriter(path, format)) {
                var block = new float[4096 * channels];
                long written = 0;
                while (written < frames) {
                    int count = (int)Math.Min(4096, frames - written);
                    for (int i = 0; i < count; i++) {
                        double t = (written + i) / (double)sampleRate;
                        for (int c = 0; c < channels; c++) {
                            block[i * channels + c] = (float)(0.5 * Math.Sin(2 * Math.PI * (220 + 110 * c) * t) + 0.1 * (rand.NextDouble() - 0.5));
                        }
                    }
                    writer.WriteSamples(block, 0, count * channels);
                    written += count;
                }
            }
            return path;
        }

        static UProject NewProject() {
            var project = new UProject();
            project.timeAxis.BuildSegments(project);
            return project;
        }

        static async Task<UWavePart> LoadPart(string path, UProject project) {
            var part = new UWavePart { trackNo = 0, position = 480 };
            part.FilePath = path;
            part.Load(project);
            await part.Peaks;
            return part;
        }

        // ---------- same samples as before ----------

        [Theory]
        [InlineData(44100, 2, 16, 44100 * 3 + 123)]
        [InlineData(44100, 1, 16, 44100 * 2)]
        [InlineData(44100, 2, 16, 22050)]
        [InlineData(44100, 2, 16, 10)]
        [InlineData(44100, 2, 16, 0)]
        [InlineData(48000, 2, 16, 48000 * 3 + 77)]
        [InlineData(22050, 1, 16, 22050 * 2 + 5)]
        [InlineData(96000, 2, 24, 96000 + 13)]
        [InlineData(32000, 2, 32, 32000 * 2)]
        [InlineData(8000, 1, 16, 8000 + 1)]
        public void StereoSamplesAreTheSameAsBefore(int rate, int channels, int bits, long frames) {
            var path = WriteWav(rate, channels, bits, frames, "same");
            try {
                float[] before, after;
                using (var s = Wave.OpenFile(path)) {
                    before = OldGetStereoSamples(s);
                }
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetStereoSamples(s);
                }
                Assert.Equal(before.Length, after.Length);
                Assert.True(before.AsSpan().SequenceEqual(after), "samples differ");
            } finally {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(44100, 2)]
        [InlineData(48000, 1)]
        [InlineData(24000, 2)]
        [InlineData(44100, 1)]
        [InlineData(96000, 2)]
        public void MonoSamplesAreTheSameAsBefore(int rate, int channels) {
            // The renderers read their cached wav files like this.
            var path = WriteWav(rate, channels, 16, rate * 2 + 321, "mono");
            try {
                float[] before, after;
                using (var s = Wave.OpenFile(path)) {
                    before = OldGetSamples(s.ToSampleProvider().ToMono(1, 0));
                }
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetSamples(s.ToSampleProvider().ToMono(1, 0));
                }
                Assert.True(before.AsSpan().SequenceEqual(after), "samples differ");
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetMonoSamples(s);
                }
                Assert.True(before.AsSpan().SequenceEqual(after), "GetMonoSamples differs");
            } finally {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1000)]
        [InlineData(44100 * 2 * 3)]
        [InlineData(44100 * 2 * 3 + 50)]
        [InlineData(44100 * 2 * 3 - 50)]
        public void WrongSizeGuessesStillGiveTheSameSamples(long guess) {
            var path = WriteWav(44100, 2, 16, 44100 * 3, "guess");
            try {
                float[] before, after;
                using (var s = Wave.OpenFile(path)) {
                    before = OldGetSamples(s.ToSampleProvider());
                }
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetSamples(s.ToSampleProvider(), guess);
                }
                Assert.True(before.AsSpan().SequenceEqual(after), "samples differ");
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void SizeGuessIsExactForUncompressed44kFiles() {
            var path = WriteWav(44100, 2, 16, 44100 * 2 + 9, "exact");
            try {
                using var s = Wave.OpenFile(path);
                Assert.Equal((44100 * 2 + 9) * 2L, Wave.ExpectedSampleCount(s, 2));
            } finally {
                File.Delete(path);
            }
        }

        // ---------- memory ----------

        [Theory]
        [InlineData(44100, 1.05)]
        [InlineData(48000, 1.1)]
        public void ReadingAFileMakesLittleGarbage(int rate, double maxTimesFinal) {
            // 2 minutes of stereo audio.
            var path = WriteWav(rate, 2, 16, rate * 120L, "mem");
            try {
                using (var s = Wave.OpenFile(path)) {
                    Wave.GetStereoSamples(s); // warm up
                }
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                float[] before;
                using (var s = Wave.OpenFile(path)) {
                    before = OldGetStereoSamples(s);
                }
                long oldBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                a0 = GC.GetAllocatedBytesForCurrentThread();
                float[] after;
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetStereoSamples(s);
                }
                long newBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                double finalBytes = after.Length * 4.0;
                output.WriteLine($"{rate} Hz, result {finalBytes / 1e6:F1} MB: before {oldBytes / 1e6:F1} MB ({oldBytes / finalBytes:F2}x), after {newBytes / 1e6:F1} MB ({newBytes / finalBytes:F2}x)");
                Assert.True(newBytes <= finalBytes * maxTimesFinal, $"allocated {newBytes / finalBytes:F2}x the result");
                Assert.True(newBytes < oldBytes, "not less than before");
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void ReadingARenderCacheFileMakesLittleGarbage() {
            // Renderers read their cached 44.1 kHz mono wav files with GetMonoSamples.
            var path = WriteWav(44100, 1, 16, 44100 * 60L, "cachemem");
            try {
                using (var s = Wave.OpenFile(path)) {
                    Wave.GetMonoSamples(s); // warm up
                }
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                using (var s = Wave.OpenFile(path)) {
                    OldGetSamples(s.ToSampleProvider().ToMono(1, 0));
                }
                long oldBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                a0 = GC.GetAllocatedBytesForCurrentThread();
                float[] after;
                using (var s = Wave.OpenFile(path)) {
                    after = Wave.GetMonoSamples(s);
                }
                long newBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                double finalBytes = after.Length * 4.0;
                output.WriteLine($"mono cache file, result {finalBytes / 1e6:F1} MB: before {oldBytes / 1e6:F1} MB ({oldBytes / finalBytes:F2}x), after {newBytes / 1e6:F1} MB ({newBytes / finalBytes:F2}x)");
                Assert.True(newBytes <= finalBytes * 1.05, $"allocated {newBytes / finalBytes:F2}x the result");
            } finally {
                File.Delete(path);
            }
        }

        // ---------- trimmed copy ----------

        [Fact]
        public async Task TrimmedCopyIsTheSameAsBeforeAndReusedWhileNothingChanges() {
            var project = NewProject();
            var path = WriteWav(44100, 2, 16, 44100 * 4, "trim");
            try {
                var part = await LoadPart(path, project);
                part.skip = 240;
                part.trim = 480;
                part.fadein = 120;
                part.fadeout = 240;
                part.Validate(new ValidateOptions(), project, null);
                var original = part.Samples.ToArray();

                var first = part.GetTrimmedSamples(project);
                Assert.True(OldTrim(part, project).AsSpan().SequenceEqual(first.pcm), "trimmed samples differ");
                var second = part.GetTrimmedSamples(project);
                Assert.Same(first.pcm, second.pcm);
                Assert.Equal(first.offsetMs, second.offsetMs);
                Assert.Equal(first.estimatedLengthMs, second.estimatedLengthMs);
                Assert.True(original.AsSpan().SequenceEqual(part.Samples), "the part's audio was changed");

                // Any change to the cut or the fades gives a new, correct copy.
                foreach (Action change in new Action[] {
                    () => part.fadein = 60,
                    () => part.fadeout = 0,
                    () => part.skip = 0,
                    () => { part.trim = 0; part.Validate(new ValidateOptions(), project, null); },
                }) {
                    var old = part.GetTrimmedSamples(project).pcm;
                    change();
                    var now = part.GetTrimmedSamples(project);
                    Assert.NotSame(old, now.pcm);
                    Assert.True(OldTrim(part, project).AsSpan().SequenceEqual(now.pcm), "trimmed samples differ after a change");
                }
                Assert.True(original.AsSpan().SequenceEqual(part.Samples), "the part's audio was changed");
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task MovingThePartKeepsTheCopyButGivesTheNewPlace() {
            var project = NewProject();
            var path = WriteWav(44100, 2, 16, 44100 * 2, "move");
            try {
                var part = await LoadPart(path, project);
                var first = part.GetTrimmedSamples(project);
                part.position += 960;
                part.Validate(new ValidateOptions(), project, null);
                var moved = part.GetTrimmedSamples(project);
                Assert.Same(first.pcm, moved.pcm);
                Assert.Equal(first.offsetMs + 1000, moved.offsetMs, 6);
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public async Task TheCopyIsFreedWhenNothingUsesIt() {
            var project = NewProject();
            var path = WriteWav(44100, 2, 16, 44100 * 2, "free");
            try {
                var part = await LoadPart(path, project);
                var weak = TrimAndForget(part, project);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Assert.False(weak.TryGetTarget(out _), "the part kept its trimmed copy alive");
                var again = part.GetTrimmedSamples(project);
                Assert.True(OldTrim(part, project).AsSpan().SequenceEqual(again.pcm));
            } finally {
                File.Delete(path);
            }
        }

        static WeakReference<float[]> TrimAndForget(UWavePart part, UProject project) {
            return new WeakReference<float[]>(part.GetTrimmedSamples(project).pcm);
        }

        // ---------- copying a part ----------

        [Fact]
        public async Task CopyingAPartSharesItsAudio() {
            var project = DocManager.Inst.Project;
            var path = WriteWav(48000, 2, 16, 48000 * 3, "clone");
            try {
                var part = await LoadPart(path, project);
                part.skip = 100;
                part.trim = 200;
                part.Validate(new ValidateOptions(), project, null);

                var copy = (UWavePart)part.Clone();
                Assert.Same(part.Samples, copy.Samples);
                Assert.Same(part.Peaks, copy.Peaks);
                Assert.NotNull(await copy.Peaks);
                Assert.Equal(part.channels, copy.channels);
                Assert.Equal(part.sampleRate, copy.sampleRate);
                Assert.Equal(part.fileDurationMs, copy.fileDurationMs);

                // Same result as the old way: loading the file again.
                var reloaded = new UWavePart { trackNo = 0 };
                reloaded.FilePath = path;
                reloaded.skip = 100;
                reloaded.trim = 200;
                reloaded.Load(project);
                await reloaded.Peaks;
                Assert.Equal(reloaded.Duration, copy.Duration);
                Assert.True(reloaded.Samples.AsSpan().SequenceEqual(copy.Samples));
            } finally {
                File.Delete(path);
            }
        }

        [Fact]
        public void CopyingAMissingPartStillWorks() {
            var part = new UWavePart { trackNo = 0 };
            part.FilePath = Path.Combine(Path.GetTempPath(), "leo-wave-test", $"missing-{Guid.NewGuid():N}.wav");
            part.Load(DocManager.Inst.Project);
            var copy = (UWavePart)part.Clone();
            Assert.Null(copy.Samples);
            Assert.Equal(part.Duration, copy.Duration);
        }
    }
}
