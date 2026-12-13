using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Plugin.ZhPhonemizers;

// Kept in this namespace so projects saved with JA to ZH v0.2-v0.3 (which store the full class name) still find it.
namespace OpenUtau.Plugin.JaToZh {
    /// <summary>
    /// Sings Japanese lyrics (hiragana, katakana or romaji) with a Chinese (Mandarin) UTAU voicebank of any
    /// common style (VCV, CVVC, CV/CVV). Lyrics become pinyin with <see cref="JaToPinyin"/>; the singing itself
    /// is <see cref="ZhSamplePhonemizer"/>.
    /// </summary>
    [Phonemizer("Japanese to Chinese Phonemizer", "JA to ZH", language: "JA")]
    public class JaToZhPhonemizer : ZhSamplePhonemizer {
        /// <summary>Optional sound changes, read from the Plugins folder and then from the voicebank folder.</summary>
        public const string OverridesFileName = "ja-to-zh-overrides.txt";
        protected override string OverridesFile => OverridesFileName;

        private JaToPinyin converter = new(_ => true);

        protected override void OnSingerChanged(Func<string, bool> has, List<KeyValuePair<string, string>> overrides) {
            converter = new JaToPinyin(has, overrides);
        }

        protected override void PlanPart(Note[][] groups) {
            char? prevVowel = null;
            int prevEnd = int.MinValue;
            foreach (var group in groups) {
                var note = group[0];
                if (note.position > prevEnd) {
                    prevVowel = null; // a ー after a rest has nothing to lengthen
                }
                var result = converter.Convert(note.lyric, prevVowel);
                plans[note.position] = Wrap(result.Syllables);
                prevVowel = result.Syllables != null ? result.LastVowel : null;
                prevEnd = group[^1].position + group[^1].duration;
            }
        }

        protected override SungSyllable[]? PlanNote(Note note) => Wrap(converter.Convert(note.lyric, null).Syllables);

        static SungSyllable[]? Wrap(Syllable[]? syllables) => syllables?.Select(s => new SungSyllable(s)).ToArray();
    }
}
