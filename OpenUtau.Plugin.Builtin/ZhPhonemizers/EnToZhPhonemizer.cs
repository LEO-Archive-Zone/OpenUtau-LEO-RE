using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using EnglishSyllable = OpenUtau.Plugin.ZhPhonemizers.EnToPinyin.EnglishSyllable;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>
    /// Sings English lyrics with a Chinese (Mandarin) UTAU voicebank of any common style (VCV, CVVC, CV/CVV).
    /// One word per note; a longer word continues on extension notes ("+"), one syllable each. A phonetic hint
    /// in ARPAbet ("[l ah v]") overrides the dictionary. Lyrics become pinyin with <see cref="EnToPinyin"/>;
    /// the singing itself is <see cref="ZhSamplePhonemizer"/>.
    /// </summary>
    [Phonemizer("English to Chinese Phonemizer", "EN to ZH", language: "EN")]
    public class EnToZhPhonemizer : ZhSamplePhonemizer {
        /// <summary>Optional changes ("word = ARPAbet sounds", "vel = ..."), read from the Plugins folder and
        /// then from the voicebank folder.</summary>
        public const string OverridesFileName = "en-to-zh-overrides.txt";
        protected override string OverridesFile => OverridesFileName;

        private EnToPinyin converter = new(_ => true);

        protected override void OnSingerChanged(Func<string, bool> has, List<KeyValuePair<string, string>> overrides) {
            converter = new EnToPinyin(has, overrides);
        }

        protected override void PlanPart(Note[][] groups) {
            var analyses = groups.Select(g => Analyze(g[0])).ToArray();
            // Words on touching notes are linked like words in a phrase ("and I" → an-dai, "just you" → jus' you).
            for (int i = 0; i + 1 < groups.Length; i++) {
                bool touching = groups[i][^1].position + groups[i][^1].duration >= groups[i + 1][0].position;
                if (touching && analyses[i]?.Syllables is { } first && analyses[i + 1]?.Syllables is { } second) {
                    EnToPinyin.Link(first, second);
                }
            }
            for (int i = 0; i < groups.Length; i++) {
                var analysis = analyses[i];
                plans[groups[i][0].position] = analysis == null ? null : analysis.Exact ?? Compose(analysis.Syllables!, groups[i][0]);
            }
        }

        EnToPinyin.Analysis? Analyze(Note note) {
            try {
                return converter.Analyze(note.lyric, note.phoneticHint);
            } catch (Exception e) {
                Serilog.Log.Warning(e, $"EN to ZH: could not convert \"{note.lyric}\"");
                return null;
            }
        }

        SungSyllable[]? Compose(List<EnglishSyllable> syllables, Note note) {
            try {
                return converter.Compose(syllables);
            } catch (Exception e) {
                Serilog.Log.Warning(e, $"EN to ZH: could not convert \"{note.lyric}\"");
                return null;
            }
        }

        protected override SungSyllable[]? PlanNote(Note note) {
            try {
                return converter.Convert(note.lyric, note.phoneticHint);
            } catch (Exception e) {
                // Never lose a note to a conversion problem: log it and sing the lyric as it is.
                Serilog.Log.Warning(e, $"EN to ZH: could not convert \"{note.lyric}\"");
                return null;
            }
        }
    }
}
