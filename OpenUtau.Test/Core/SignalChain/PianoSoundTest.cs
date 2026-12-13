using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NAudio.Wave;
using OpenUtau.Classic;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core.SignalChain {
    public class PianoSoundTest {
        const int SampleRate = 44100;

        // Plays in blocks, the way the audio output asks for them.
        static float[] Play(IToneVoice voice, int frames, out bool sounding) {
            var buffer = new float[frames * 2];
            sounding = true;
            for (int i = 0; i < buffer.Length && sounding; i += 1024) {
                sounding = voice.Mix(buffer, i, Math.Min(1024, buffer.Length - i));
            }
            return buffer;
        }

        // By autocorrelation around the expected pitch.
        static double Pitch(float[] mono, double expected) {
            int start = mono.Length / 4;
            int window = Math.Min(8192, mono.Length / 4);
            double Score(double lag) {
                int whole = (int)lag;
                double t = lag - whole;
                double sum = 0;
                for (int i = start; i < start + window; ++i) {
                    sum += mono[i] * (mono[i + whole] * (1 - t) + mono[i + whole + 1] * t);
                }
                return sum;
            }
            // Over several periods, which is more exact than one.
            const int periods = 10;
            double period = SampleRate / expected;
            double best = Enumerable.Range(-60, 121).Select(i => period * Math.Pow(2, i / 1200.0)).MaxBy(p => Score(p * periods));
            return SampleRate / best;
        }

        static float[] Left(float[] stereo) => stereo.Where((_, i) => i % 2 == 0).ToArray();

        static ToneSample Sine(double freq, double seconds) => new ToneSample(
            Enumerable.Range(0, (int)(seconds * SampleRate))
                .Select(i => 0.5f * (float)Math.Sin(2 * Math.PI * freq * i / SampleRate)).ToArray(), 1);

        [Theory]
        [InlineData(24)]
        [InlineData(60)]
        [InlineData(84)]
        [InlineData(107)]
        public void SynthIsInTuneAndDoesNotClip(int tone) {
            double freq = MusicMath.ToneToFreq(tone);
            var voice = new SynthVoice(freq);
            var audio = Play(voice, 2 * SampleRate, out bool sounding);
            Assert.True(sounding);
            Assert.All(audio, s => Assert.True(float.IsFinite(s)));
            Assert.InRange(audio.Max(Math.Abs), 0.2f, 0.5f);
            // The sub oscillator is an octave below.
            double cents = 1200 * Math.Log2(Pitch(Left(audio), freq / 2) / (freq / 2));
            Assert.InRange(cents, -12, 12);
        }

        [Fact]
        public void VoicesDieAwayAfterTheKeyIsLetGo() {
            foreach (IToneVoice voice in new IToneVoice[] { new SynthVoice(440), new SampleVoice(Sine(440, 3), 1, 1, 260) }) {
                Play(voice, 4410, out bool sounding);
                Assert.True(sounding);
                voice.Release();
                var tail = Play(voice, SampleRate, out sounding);
                Assert.False(sounding);
                // No step anywhere: that would be a click.
                var left = Left(tail);
                Assert.True(left.Zip(left.Skip(1), (a, b) => Math.Abs(a - b)).Max() < 0.1f);
            }
        }

        [Fact]
        public void SampleIsPlayedAtAnotherPitchAndEndsByItself() {
            var voice = new SampleVoice(Sine(440, 1), Math.Pow(2, 2 / 12.0), 1, 260);
            var audio = Play(voice, SampleRate, out bool sounding);
            Assert.False(sounding);
            double expected = 440 * Math.Pow(2, 2 / 12.0);
            Assert.InRange(1200 * Math.Log2(Pitch(Left(audio), expected) / expected), -3, 3);
        }

        [Theory]
        [InlineData(45)]
        [InlineData(59)]
        [InlineData(60)]
        [InlineData(61)]
        [InlineData(76)]
        public void PianoIsInTuneAndAnswersAtOnce(int tone) {
            var voice = PianoSamples.CreateVoice(tone);
            Assert.NotNull(voice);
            var audio = Play(voice!, 2 * SampleRate, out bool sounding);
            Assert.True(sounding);
            Assert.InRange(audio.Max(Math.Abs), 0.2f, 0.7f);
            Assert.True(audio.Take(SampleRate / 50 * 2).Max(Math.Abs) > 0.02f);
            double freq = MusicMath.ToneToFreq(tone);
            Assert.InRange(1200 * Math.Log2(Pitch(Left(audio), freq) / freq), -15, 15);
        }

        [Fact]
        public void PianoHasARecordingNearEveryKey() {
            Assert.Equal(30, PianoSamples.Tones.Count);
            foreach (int tone in Enumerable.Range(21, 88)) {
                Assert.InRange(Math.Abs(PianoSamples.Nearest(tone) - tone), 0, 1);
                Assert.NotNull(PianoSamples.CreateVoice(tone));
            }
        }

        [Fact]
        public void PlayerKeepsHeldNotesAndLimitsVoices() {
            var player = new TonePlayer();
            var buffer = new float[2048];
            for (int i = 0; i < 40; ++i) {
                player.Start(200 + i, new SynthVoice(200 + i));
            }
            Assert.Equal(24, player.VoiceCount);
            player.EndAll();
            player.Start(440, new SynthVoice(440));
            for (int i = 0; i < 40; ++i) {
                player.Mix(0, buffer, 0, buffer.Length);
            }
            Assert.Equal(1, player.VoiceCount);
            player.End(440);
            for (int i = 0; i < 40; ++i) {
                player.Mix(0, buffer, 0, buffer.Length);
            }
            Assert.Equal(0, player.VoiceCount);
        }

        [Fact]
        public void FallbackIsTheSoundChosenBeforeTheVoice() {
            int sound = Preferences.Default.PianoSound;
            int fallback = Preferences.Default.PianoSoundFallback;
            try {
                PianoSounds.Select(PianoSound.ModernSynth);
                PianoSounds.Select(PianoSound.VoicebankSound);
                PianoSounds.Select(PianoSound.VoicebankSound);
                Assert.Equal(PianoSound.VoicebankSound, PianoSounds.Selected);
                Assert.Equal(PianoSound.ModernSynth, PianoSounds.Fallback);
                Preferences.Default.PianoSound = 99;
                Preferences.Default.PianoSoundFallback = (int)PianoSound.VoicebankSound;
                Assert.Equal(PianoSound.Legacy, PianoSounds.Selected);
                Assert.Equal(PianoSound.Legacy, PianoSounds.Fallback);
            } finally {
                Preferences.Default.PianoSound = sound;
                Preferences.Default.PianoSoundFallback = fallback;
            }
        }

        [Fact]
        public void TrimRemovesSilenceAndEvensOutTheVolume() {
            var voice = Sine(440, 1).Samples.Select(s => s * 0.1f);
            var trimmed = VoiceTones.Trim(new float[20000].Concat(voice).Concat(new float[9000]).ToArray())!;
            Assert.InRange(trimmed.Frames, SampleRate - 100, SampleRate + 500);
            Assert.Equal(0.5f, trimmed.Samples.Max(Math.Abs), 3);
            Assert.Null(VoiceTones.Trim(new float[1000]));
            Assert.Null(VoiceTones.Trim(Array.Empty<float>()));
            Assert.Null(VoiceTones.Trim(null));
        }

        static double SpeedOf(IToneVoice voice) =>
            (double)typeof(SampleVoice).GetField("speed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(voice)!;

        static void WaitFor(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, 5000));

        class FoundSinger : FakeDiffSinger {
            public override string Id { get; }
            public FoundSinger(string id) : base(new[] { "a" }) => (Id, found) = (id, true);
        }

        [Fact]
        public void TheWholePianoSingsOnceThereIsOneKey() {
            var rendered = new List<int>();
            using var next = new SemaphoreSlim(0);
            var voices = new VoiceTones((singer, settings, tone, token) => {
                next.Wait();
                lock (rendered) {
                    rendered.Add(tone);
                }
                return Sine(440, 0.1);
            });
            var track = new UTrack(new UProject()) { Singer = new FoundSinger("one"), RendererSettings = new URenderSettings { renderer = Renderers.DIFFSINGER } };
            // Starts before any key is clicked.
            voices.Prepare(track);
            Assert.Null(voices.CreateVoice(track, 60));
            next.Release();
            WaitFor(() => voices.ReadyCount == 1);
            foreach (int tone in Enumerable.Range(0, 132)) {
                Assert.Equal(Math.Pow(2, (tone - 60) / 12.0), SpeedOf(voices.CreateVoice(track, tone)!), 9);
            }
            // One key was already being rendered; after that the clicked one comes first.
            voices.CreateVoice(track, 80);
            next.Release(2);
            WaitFor(() => voices.ReadyCount == 3);
            Assert.Equal(60, rendered[0]);
            Assert.Equal(81, rendered[2]);
            voices.Prepare(track);
            next.Release(100);
            WaitFor(() => voices.ReadyCount == VoiceTones.RenderedTones.Count());
            Assert.Equal(VoiceTones.RenderedTones, rendered.OrderBy(t => t));
            foreach (int tone in Enumerable.Range(36, 49)) {
                Assert.InRange(SpeedOf(voices.CreateVoice(track, tone)!), Math.Pow(2, -1.01 / 12), Math.Pow(2, 1.01 / 12));
            }
            // Another singer starts over.
            track.Singer = new FoundSinger("two");
            voices.CreateVoice(track, 60);
            WaitFor(() => voices.ReadyCount == VoiceTones.RenderedTones.Count());
            Assert.Equal(2 * VoiceTones.RenderedTones.Count(), rendered.Count);
            voices.Clear();
            Assert.Equal(0, voices.ReadyCount);
            Assert.Null(voices.CreateVoice(null, 60));
        }

        // Like the real one, it has an oto for everything.
        class FakeDiffSinger : USinger {
            public override USingerType SingerType => USingerType.DiffSinger;
            public override IList<UOto> Otos { get; }
            public FakeDiffSinger(string[] phonemes) => Otos = phonemes.Select(UOto.OfDummy).ToList();
            public override bool TryGetOto(string phoneme, out UOto oto) {
                oto = UOto.OfDummy(phoneme);
                return true;
            }
        }

        [Theory]
        [InlineData("a", "SP", "a", "ah")]
        [InlineData("ja/a", "en/aa", "en/ah", "ja/a", "ko/a")]
        [InlineData("th/a", "SP", "th/k", "th/a")]
        [InlineData(null, "SP", "k")]
        public void DiffSingerAhIsOneItKnows(string? expected, params string[] phonemes) =>
            Assert.Equal(expected, VoiceTones.FindAh(new FakeDiffSinger(phonemes), 60));

        // With a suffix: a bank with several pitches.
        [Theory]
        [InlineData("あ", "", 60)]
        [InlineData("- a", "", 67)]
        [InlineData("- あ", "_C4", 62)]
        public void ClassicSingerSingsAh(string alias, string suffix, int tone) {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            ToolsManager.Inst.Initialize();
            string dir = Path.Combine(Path.GetTempPath(), "lunai-voice-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try {
                // A buzz stands in for the voice.
                using (var writer = new WaveFileWriter(Path.Combine(dir, "v.wav"), new WaveFormat(SampleRate, 16, 1))) {
                    for (int i = 0; i < SampleRate * 2; ++i) {
                        double t = 2 * Math.PI * 262 * i / SampleRate;
                        writer.WriteSample((float)(0.1 * Enumerable.Range(1, 12).Sum(h => Math.Sin(h * t) / h)));
                    }
                }
                var shiftJis = Encoding.GetEncoding("shift_jis");
                File.WriteAllText(Path.Combine(dir, "character.txt"), "name=Buzz", shiftJis);
                File.WriteAllText(Path.Combine(dir, "oto.ini"), $"v.wav={alias}{suffix},100,200,-1500,50,20", shiftJis);
                if (suffix.Length > 0) {
                    File.WriteAllLines(Path.Combine(dir, "prefix.map"), Enumerable.Range(24, 84)
                        .Select(t => $"{MusicMath.GetToneName(t)}		{suffix}"), shiftJis);
                }
                var voicebank = new Voicebank { File = Path.Combine(dir, "character.txt"), BasePath = Path.GetTempPath() };
                VoicebankLoader.LoadVoicebank(voicebank);
                var settings = new URenderSettings { renderer = Renderers.WORLDLINE_R };
                var sample = VoiceTones.Render(new ClassicSinger(voicebank), settings, tone, new CancellationTokenSource());
                Assert.NotNull(sample);
                Assert.InRange(sample!.Frames, 1.7 * SampleRate, 2.5 * SampleRate);
                double freq = MusicMath.ToneToFreq(tone);
                Assert.InRange(1200 * Math.Log2(Pitch(sample.Samples, freq) / freq), -10, 10);
            } finally {
                Directory.Delete(dir, true);
            }
        }
    }
}
