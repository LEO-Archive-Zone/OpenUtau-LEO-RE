using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using OpenUtau.Plugin.JaToZh;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    static class Phonemize {
        /// <summary>JA to ZH on one 240-tick note per lyric, back to back; returns the aliases.</summary>
        public static string[] Run(USinger singer, string[] lyrics, int tone = 60, string? color = null) =>
            Run(singer, lyrics.Select(l => (l, 240)).ToArray(), tone, color);

        /// <summary>JA to ZH on notes of the given lengths (ticks); returns the aliases.</summary>
        public static string[] Run(USinger singer, (string lyric, int duration)[] notes, int tone = 60, string? color = null) =>
            RunPhonemes(singer, notes, tone, color).Select(p => p.phoneme).ToArray();

        public static Phonemizer.Phoneme[] RunPhonemes(USinger singer, (string lyric, int duration)[] notes, int tone = 60, string? color = null) =>
            RunPhonemes(new JaToZhPhonemizer(), singer, notes, tone, color);

        /// <summary>EN to ZH; "+" lyrics are extension notes of the word before (as in OpenUtau).</summary>
        public static string[] RunEnglish(USinger singer, (string lyric, int duration)[] notes, int tone = 60, string? color = null) =>
            RunPhonemes(new EnToZhPhonemizer(), singer, notes, tone, color).Select(p => p.phoneme).ToArray();

        public static Phonemizer.Phoneme[] RunPhonemes(Phonemizer phonemizer, USinger singer, (string lyric, int duration)[] notes,
                int tone = 60, string? color = null) {
            var project = new UProject();
            Ustx.AddDefaultExpressions(project);
            var track = project.tracks[0];
            var timeAxis = new TimeAxis();
            timeAxis.BuildSegments(project);

            var groups = new List<List<Phonemizer.Note>>();
            int position = 480;
            foreach (var (lyric, duration) in notes) {
                var attributes = Enumerable.Range(0, 8)
                    .Select(i => new Phonemizer.PhonemeAttributes { index = i, voiceColor = color })
                    .ToArray();
                // "word[hint]" = lyric with a phonetic hint, as typed in OpenUtau.
                string text = lyric, hint = "";
                int bracket = lyric.IndexOf('[');
                if (bracket > 0 && lyric.EndsWith(']')) {
                    text = lyric[..bracket];
                    hint = lyric[(bracket + 1)..^1];
                }
                var note = new Phonemizer.Note {
                    lyric = text, phoneticHint = hint, position = position, duration = duration, tone = tone,
                    phonemeAttributes = color == null ? Array.Empty<Phonemizer.PhonemeAttributes>() : attributes,
                };
                if (lyric.StartsWith('+') && groups.Count > 0) {
                    groups[^1].Add(note);
                } else {
                    groups.Add(new List<Phonemizer.Note> { note });
                }
                position += duration;
            }
            var arrays = groups.Select(g => g.ToArray()).ToArray();

            phonemizer.SetSinger(singer);
            phonemizer.SetTiming(timeAxis);
            phonemizer.SetUp(arrays, project, track);
            var phonemes = new List<Phonemizer.Phoneme>();
            for (int i = 0; i < arrays.Length; i++) {
                var result = phonemizer.Process(arrays[i],
                    i > 0 ? arrays[i - 1][0] : null,
                    i < arrays.Length - 1 ? arrays[i + 1][0] : null,
                    i > 0 ? arrays[i - 1][0] : null,
                    i < arrays.Length - 1 ? arrays[i + 1][0] : null,
                    i > 0 ? arrays[i - 1] : Array.Empty<Phonemizer.Note>());
                phonemes.AddRange(result.phonemes);
            }
            return phonemes.ToArray();
        }
    }
}
