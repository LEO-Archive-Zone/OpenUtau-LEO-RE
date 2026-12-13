using System;
using System.Collections.Generic;

namespace OpenUtau.Core.SignalChain {
    /// <summary>One sounding note, 44.1 kHz stereo.</summary>
    interface IToneVoice {
        /// <summary>Adds the next samples to the buffer. Returns false once the note has died away.</summary>
        bool Mix(float[] buffer, int index, int count);
        /// <summary>The key was let go.</summary>
        void Release();
    }

    /// <summary>Plays the notes of the piano roll keys for every sound except the legacy one.</summary>
    class TonePlayer : ISignalSource {
        const int MaxVoices = 24;

        readonly object lockObj = new object();
        // Held notes have their frequency as the key; released ones have none.
        readonly List<(double? freq, IToneVoice voice)> voices = new List<(double? freq, IToneVoice voice)>();

        internal int VoiceCount {
            get {
                lock (lockObj) {
                    return voices.Count;
                }
            }
        }

        public bool IsReady(int position, int count) => true;

        public int Mix(int position, float[] buffer, int index, int count) {
            lock (lockObj) {
                voices.RemoveAll(v => !v.voice.Mix(buffer, index, count));
            }
            return position + count;
        }

        public void Start(double freq, IToneVoice voice) {
            lock (lockObj) {
                End(freq);
                if (voices.Count >= MaxVoices) {
                    voices.RemoveAt(0);
                }
                voices.Add((freq, voice));
            }
        }

        public void End(double freq) => End(held => held == freq);

        public void EndAll() => End(_ => true);

        void End(Func<double, bool> match) {
            lock (lockObj) {
                for (int i = 0; i < voices.Count; ++i) {
                    if (voices[i].freq is double held && match(held)) {
                        voices[i].voice.Release();
                        voices[i] = (null, voices[i].voice);
                    }
                }
            }
        }
    }
}
