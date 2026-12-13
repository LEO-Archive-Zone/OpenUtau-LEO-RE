using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NAudio.Vorbis;
using Serilog;

namespace OpenUtau.Core.SignalChain {
    /// <summary>
    /// The recordings of the Classical Piano sound, one every few keys, embedded as
    /// "PianoSamples/{tone}.ogg". See PianoSamples-CREDIT.txt for where they are from.
    /// </summary>
    static class PianoSamples {
        const string Prefix = "OpenUtau.Core.PianoSamples.";
        const double ReleaseMs = 260;
        const float Gain = 1.6f;

        static readonly int[] tones = Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix) && name.EndsWith(".ogg"))
            .Select(name => int.Parse(name.Substring(Prefix.Length, name.Length - Prefix.Length - 4)))
            .OrderBy(tone => tone)
            .ToArray();
        static readonly ConcurrentDictionary<int, Lazy<ToneSample?>> samples = new ConcurrentDictionary<int, Lazy<ToneSample?>>();

        public static IReadOnlyList<int> Tones => tones;

        /// <summary>Null if there is no usable recording.</summary>
        public static IToneVoice? CreateVoice(double tone) {
            if (tones.Length == 0) {
                return null;
            }
            int nearest = Nearest(tone);
            var sample = Load(nearest);
            return sample == null ? null : new SampleVoice(sample, Math.Pow(2, (tone - nearest) / 12), Gain, ReleaseMs);
        }

        internal static int Nearest(double tone) => tones.OrderBy(t => Math.Abs(t - tone)).First();

        /// <summary>Decodes the middle of the keyboard ahead, so the first key press is not late.</summary>
        public static void Preload() => Task.Run(() => {
            foreach (int tone in tones.Where(t => t >= 45 && t <= 84)) {
                Load(tone);
            }
        });

        static ToneSample? Load(int tone) => samples.GetOrAdd(tone, t => new Lazy<ToneSample?>(() => Decode(t))).Value;

        static ToneSample? Decode(int tone) {
            try {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"{Prefix}{tone}.ogg")!;
                using var reader = new VorbisWaveReader(stream);
                var all = new List<float>();
                var buffer = new float[reader.WaveFormat.SampleRate * reader.WaveFormat.Channels];
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0) {
                    all.AddRange(new ArraySegment<float>(buffer, 0, read));
                }
                return new ToneSample(all.ToArray(), reader.WaveFormat.Channels);
            } catch (Exception e) {
                Log.Error(e, $"Failed to load piano sample {tone}.");
                return null;
            }
        }
    }
}
