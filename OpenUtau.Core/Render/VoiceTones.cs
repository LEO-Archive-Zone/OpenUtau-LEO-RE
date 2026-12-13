using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Core.Render {
    /// <summary>
    /// The Voicebank Sound of the piano keys: the track's singer sings a plain "ah". Every third key is
    /// rendered in the background, starting in the middle or at the key that was clicked. All other
    /// keys play the nearest one that is ready at another speed, so the whole keyboard sings once
    /// there is one key. The renderers keep the results in the cache folder, so they are there at once
    /// the next time.
    /// </summary>
    class VoiceTones {
        const int NoteTicks = 1920; // 2 s at 120 bpm
        const int LeadTicks = 480;
        const int LowestTone = 36;
        const int HighestTone = 84;
        const int ToneStep = 3;
        const int MiddleTone = 60;
        const int WaitMs = 300;
        const float PeakLevel = 0.5f;
        const double ReleaseMs = 90;

        // An "ah" as singers of different kinds call it, the clearest first. "ah" itself is the
        // sound of "cut" in ARPABET, so it comes late.
        static readonly string[] ahPhonemes = {
            "- \u3042", "\u3042", "ja/a", "- a", "a", "zh/a", "- aa", "aa", "en/aa", "- A", "A", "ko/a",
            "_a", "a -", "a-", "- \u30a2", "\u30a2", "- ah", "ah", "en/ah",
        };

        readonly record struct Source(USinger Singer, string Renderer, string Resampler, string Wavtool);

        readonly object lockObj = new object();
        readonly Func<USinger, URenderSettings, int, CancellationTokenSource, ToneSample?> render;
        // Null: rendering this tone failed, do not try again.
        readonly Dictionary<int, ToneSample?> ready = new Dictionary<int, ToneSample?>();
        Source source;
        CancellationTokenSource cancellation = new CancellationTokenSource();
        int focus = MiddleTone;
        bool clicked;

        public VoiceTones() : this(Render) { }

        internal VoiceTones(Func<USinger, URenderSettings, int, CancellationTokenSource, ToneSample?> render) {
            this.render = render;
        }

        internal static IEnumerable<int> RenderedTones =>
            Enumerable.Range(0, (HighestTone - LowestTone) / ToneStep + 1).Select(i => LowestTone + i * ToneStep);

        internal int ReadyCount {
            get {
                lock (lockObj) {
                    return ready.Count;
                }
            }
        }

        /// <summary>Starts to render the keys for the singer of the track, unless that is done or going on.</summary>
        public void Prepare(UTrack? track) {
            lock (lockObj) {
                Use(track);
            }
        }

        /// <summary>The voice for a key, or null if there is none (yet).</summary>
        public IToneVoice? CreateVoice(UTrack? track, int tone) {
            lock (lockObj) {
                if (!Use(track)) {
                    return null;
                }
                focus = tone;
                clicked = !ready.ContainsKey(Nearest(RenderedTones, tone));
                var tones = ready.Where(pair => pair.Value != null).Select(pair => pair.Key).ToArray();
                if (tones.Length == 0) {
                    return null;
                }
                int nearest = Nearest(tones, tone);
                return new SampleVoice(ready[nearest]!, Math.Pow(2, (tone - nearest) / 12.0), 1, ReleaseMs);
            }
        }

        static int Nearest(IEnumerable<int> tones, int tone) => tones.MinBy(t => Math.Abs(t - tone));

        /// <summary>Stops rendering, and forgets the singer.</summary>
        public void Clear() {
            lock (lockObj) {
                Reset();
            }
        }

        bool Use(UTrack? track) {
            if (track?.Singer is not { Found: true } singer || !CanSing(singer)) {
                // Nothing to render for; the keys of the last singer are not wanted any more.
                Reset();
                return false;
            }
            var settings = track.RendererSettings;
            var current = new Source(singer, settings.renderer, settings.resampler, settings.wavtool);
            if (current != source) {
                Reset();
                source = current;
                var settingsCopy = settings.Clone();
                var token = cancellation;
                Task.Run(() => Work(singer, settingsCopy, token));
            }
            return true;
        }

        void Reset() {
            cancellation.Cancel();
            cancellation = new CancellationTokenSource();
            ready.Clear();
            focus = MiddleTone;
            clicked = false;
            source = default;
        }

        /// <summary>The other kinds of singers have no phonemes of their own that could be asked for an "ah".</summary>
        static bool CanSing(USinger singer) =>
            singer.SingerType == USingerType.Classic || singer.SingerType == USingerType.DiffSinger;

        void Work(USinger singer, URenderSettings settings, CancellationTokenSource token) {
            while (true) {
                int tone;
                bool urgent;
                lock (lockObj) {
                    if (token.IsCancellationRequested) {
                        return;
                    }
                    var missing = RenderedTones.Where(t => !ready.ContainsKey(t)).ToArray();
                    if (missing.Length == 0) {
                        return;
                    }
                    tone = Nearest(missing, focus);
                    urgent = clicked || ready.Values.All(sample => sample == null);
                }
                // The song goes first, except for a key that was clicked and the very first one.
                if (PlaybackManager.Inst.PlayingMaster || !urgent && RenderEngine.IsRendering) {
                    token.Token.WaitHandle.WaitOne(WaitMs);
                    continue;
                }
                ToneSample? sample = null;
                try {
                    sample = render(singer, settings, tone, token);
                } catch (Exception e) {
                    if (!token.IsCancellationRequested) {
                        Log.Error(e, $"Failed to render the piano key voice of {singer.Id} at {tone}.");
                    }
                }
                lock (lockObj) {
                    if (token.IsCancellationRequested) {
                        return;
                    }
                    ready[tone] = sample;
                    if (tone == Nearest(RenderedTones, focus)) {
                        clicked = false;
                    }
                }
            }
        }

        internal static ToneSample? Render(USinger singer, URenderSettings settings, int tone, CancellationTokenSource token) {
            singer.EnsureLoaded();
            string? phoneme = FindAh(singer, tone);
            if (phoneme == null) {
                Log.Information($"{singer.Id} has no \"ah\" for the piano keys at {tone}.");
                return null;
            }
            // A project of its own with one note, so nothing of the user's project is touched.
            var project = new UProject();
            Format.Ustx.AddDefaultExpressions(project);
            var track = new UTrack(project) { TrackNo = 0, Singer = singer, RendererSettings = settings };
            project.tracks.Clear();
            project.tracks.Add(track);
            project.timeAxis.BuildSegments(project);
            settings.Validate(track);
            var part = new UVoicePart { trackNo = 0, position = 0, Duration = LeadTicks + NoteTicks * 2 };
            project.parts.Add(part);
            var note = project.CreateNote(tone, LeadTicks, NoteTicks);
            note.vibrato.length = 0;
            note.ExtendedDuration = note.duration;
            part.notes.Add(note);
            var options = new ValidateOptions { SkipPhonemizer = true };
            note.Validate(options, project, track, part);
            note.phonemeIndexes = new[] { 0 };
            var ah = new UPhoneme {
                rawPosition = LeadTicks, position = LeadTicks,
                rawPhoneme = phoneme, phoneme = phoneme,
                index = 0, Parent = note,
            };
            part.phonemes.Add(ah);
            ah.Validate(options, project, track, part, note);
            if (ah.Error) {
                throw new Exception($"Invalid phoneme \"{phoneme}\".", ah.ErrorException);
            }
            var phrase = RenderPhrase.FromPart(project, track, part).FirstOrDefault();
            if (phrase == null) {
                return null;
            }
            var task = phrase.renderer.Render(phrase, new Progress(1, silent: true), 0, token, true);
            task.Wait();
            return token.IsCancellationRequested ? null : Trim(task.Result.samples);
        }

        internal static string? FindAh(USinger singer, int tone) {
            if (singer.SingerType == USingerType.DiffSinger) {
                // Asked for an oto, it has one for everything. This is the list of what it can sing.
                var known = singer.Otos.Select(oto => oto.Alias).ToHashSet();
                return ahPhonemes.FirstOrDefault(known.Contains) ?? known.FirstOrDefault(p => p.EndsWith("/a"));
            }
            foreach (var phoneme in ahPhonemes) {
                if (singer.TryGetMappedOto(phoneme, tone, out var oto)) {
                    return oto.Alias;
                }
            }
            return null;
        }

        /// <summary>Cuts the silence before the voice, so the key answers at once, and evens out the volume.</summary>
        internal static ToneSample? Trim(float[]? samples) {
            float peak = samples == null || samples.Length == 0 ? 0 : samples.Max(Math.Abs);
            if (peak < 1e-4f) {
                return null;
            }
            int start = Math.Max(0, Array.FindIndex(samples!, s => Math.Abs(s) > peak * 0.08f) - 441);
            int end = Array.FindLastIndex(samples!, s => Math.Abs(s) > peak * 0.01f) + 1;
            float gain = PeakLevel / peak;
            return new ToneSample(samples!.Skip(start).Take(end - start).Select(s => s * gain).ToArray(), 1);
        }
    }
}
