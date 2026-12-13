using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUtau.Core.Render {
    /// <summary>Per-phrase rendered audio used for incremental piano-roll waveform display.</summary>
    public static class PhraseWaveformCache {
        public const double FadeDurationMs = 220;

        public readonly struct Entry {
            public readonly int TrackNo;
            public readonly double PosMs;
            public readonly float[] Samples;
            public readonly DateTime RenderTime;
            public readonly DateTime? FadeOutSince;

            internal Entry(CacheEntry entry) {
                TrackNo = entry.TrackNo;
                PosMs = entry.PosMs;
                Samples = entry.Samples;
                RenderTime = entry.RenderTime;
                FadeOutSince = entry.FadeOutSince;
            }
        }

        internal sealed class CacheEntry {
            public int TrackNo;
            public double PosMs;
            public float[] Samples = Array.Empty<float>();
            public DateTime RenderTime;
            public DateTime? FadeOutSince;
        }

        /// <summary>
        /// Where a phrase is drawn. The hash alone is not enough: it does not include the position,
        /// so a repeated phrase, or the same phrase on two tracks, would share one entry.
        /// </summary>
        public readonly record struct Key(int TrackNo, ulong PhraseHash, long PosUs) {
            public static Key Of(int trackNo, ulong phraseHash, double posMs) =>
                new Key(trackNo, phraseHash, (long)Math.Round(posMs * 1000));
        }

        // Renders write from worker threads while the piano roll reads on the UI thread.
        static readonly object lockObj = new object();
        static readonly Dictionary<Key, CacheEntry> entries = new Dictionary<Key, CacheEntry>();

        public static event Action? Changed;

        public static void Clear() {
            lock (lockObj) {
                entries.Clear();
            }
            Changed?.Invoke();
        }

        /// <summary>
        /// Fade out the cached phrases that are no longer in the project. <paramref name="current"/>
        /// must hold every phrase of the tracks <paramref name="coversTrack"/> accepts, across all
        /// of their parts; other tracks are left alone.
        /// </summary>
        public static void RetainOnly(Func<int, bool> coversTrack, IEnumerable<Key> current) {
            var keep = current.ToHashSet();
            bool anyChanged = false;
            lock (lockObj) {
                foreach (var pair in entries) {
                    if (pair.Value.FadeOutSince.HasValue || keep.Contains(pair.Key) || !coversTrack(pair.Key.TrackNo)) {
                        continue;
                    }
                    pair.Value.FadeOutSince = DateTime.Now;
                    anyChanged = true;
                }
                anyChanged |= PurgeCompletedFadeOuts();
            }
            if (anyChanged) {
                Changed?.Invoke();
            }
        }

        public static void Put(int trackNo, ulong phraseHash, double posMs, float[] samples) {
            var key = Key.Of(trackNo, phraseHash, posMs);
            lock (lockObj) {
                entries[key] = new CacheEntry {
                    TrackNo = trackNo,
                    PosMs = posMs,
                    Samples = samples,
                    RenderTime = entries.TryGetValue(key, out var old) ? old.RenderTime : DateTime.Now,
                    FadeOutSince = null,
                };
            }
            Changed?.Invoke();
        }

        public static IReadOnlyList<Entry> GetForTrack(int trackNo) {
            lock (lockObj) {
                PurgeCompletedFadeOuts();
                return entries.Values
                    .Where(entry => entry.TrackNo == trackNo)
                    .Select(entry => new Entry(entry))
                    .ToArray();
            }
        }

        public static float GetVisualScale(in Entry entry, ref bool needsAnotherFrame) {
            if (entry.FadeOutSince.HasValue) {
                double fadeOutAge = (DateTime.Now - entry.FadeOutSince.Value).TotalMilliseconds;
                double fadeOutProgress = Math.Clamp(fadeOutAge / FadeDurationMs, 0.0, 1.0);
                if (fadeOutProgress < 1.0) {
                    needsAnotherFrame = true;
                }
                return 1.0f - EaseOutCubic((float)fadeOutProgress);
            }
            double fadeInAge = (DateTime.Now - entry.RenderTime).TotalMilliseconds;
            double fadeInProgress = Math.Clamp(fadeInAge / FadeDurationMs, 0.0, 1.0);
            if (fadeInProgress < 1.0) {
                needsAnotherFrame = true;
            }
            return EaseOutCubic((float)fadeInProgress);
        }

        // Call with lockObj held.
        static bool PurgeCompletedFadeOuts() {
            var now = DateTime.Now;
            var removeKeys = entries
                .Where(pair => pair.Value.FadeOutSince.HasValue
                    && (now - pair.Value.FadeOutSince.Value).TotalMilliseconds >= FadeDurationMs)
                .Select(pair => pair.Key)
                .ToArray();
            foreach (var key in removeKeys) {
                entries.Remove(key);
            }
            return removeKeys.Length > 0;
        }

        static float EaseOutCubic(float t) {
            return 1.0f - (float)Math.Pow(1.0 - t, 3);
        }
    }
}
