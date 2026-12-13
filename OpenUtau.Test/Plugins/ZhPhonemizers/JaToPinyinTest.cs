using OpenUtau.Plugin.JaToZh;
using System.Collections.Generic;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    public class JaToPinyinTest {
        static readonly JaToPinyin Converter = new(TestSyllables.All.Contains);

        static string Convert(string lyric, char? prevVowel = null) => Convert(Converter, lyric, prevVowel);

        static string Convert(JaToPinyin converter, string lyric, char? prevVowel = null) {
            var syllables = converter.Convert(lyric, prevVowel).Syllables;
            return syllables == null ? "(as is)" : string.Join(" ", syllables);
        }

        [Theory]
        // Hiragana, katakana and romaji give the same result.
        [InlineData("か", "ka")]
        [InlineData("カ", "ka")]
        [InlineData("ka", "ka")]
        [InlineData("KA", "ka")]
        // Close matches
        [InlineData("き", "ke>>yi")]
        [InlineData("ぎ", "ge>>yi")]
        [InlineData("し", "xi")]
        [InlineData("ひ", "he>>yi")]
        [InlineData("ひょ", "he>>yo")]
        [InlineData("ひん", "he>>yin")]
        [InlineData("ち", "qi")]
        [InlineData("つ", "cu")]
        [InlineData("ふ", "fu")]
        [InlineData("じ", "ri>>yi")]
        [InlineData("じゃ", "ri>>ya")]
        [InlineData("ら", "la")]
        [InlineData("ね", "ne>>eh")]
        [InlineData("え", "eh")]
        [InlineData("お", "o")]
        [InlineData("を", "o")]
        [InlineData("ゆ", "you")]
        [InlineData("きょ", "ke>>yo")]
        [InlineData("ぎゃ", "ge>>ya")]
        [InlineData("しゅ", "xiu")]
        [InlineData("ちゃ", "qia")]
        // The e row keeps only the consonant of "ke" / "te" / "se" and glides into the pure "eh"; べ has no
        // "be" in Mandarin, so "bei" glides (cut before its "-i"). The o row: only the consonant of "kou", then
        // the pure "o" ("nou" is missing here, so の falls back to "nuo").
        [InlineData("け", "ke>>eh")]
        [InlineData("て", "te>>eh")]
        [InlineData("せ", "se>>eh")]
        [InlineData("べ", "bei>eh")]
        [InlineData("こ", "kou>>o")]
        [InlineData("と", "tou>>o")]
        [InlineData("の", "nuo")]
        [InlineData("ろ", "lou>>o")]
        [InlineData("ほ", "hou>>o")]
        [InlineData("ぼ", "bo")]
        [InlineData("ん", "en")]
        // Two sounds in one note when the syllable doesn't exist
        [InlineData("にゃ", "ni ya")]
        [InlineData("みゃ", "mi ya")]
        [InlineData("りゃ", "li ya")]
        [InlineData("ぴゅ", "pi you")]
        // ん joined to the sound before it when the voicebank has that syllable
        [InlineData("かん", "kan")]
        [InlineData("きん", "ke>>yin")]
        [InlineData("けん", "ke>>en")]
        [InlineData("こん", "kong")]
        [InlineData("ぼん", "bo en")]
        [InlineData("kan", "kan")]
        // Romaji words
        [InlineData("konnichiwa", "kong ni qi wa")]
        [InlineData("kitte", "ke>>yi te>>eh")]
        [InlineData("shi", "xi")]
        [InlineData("si", "xi")]
        [InlineData("tsu", "cu")]
        [InlineData("ti", "ti")]
        // Combined dakuten, ヴ, small kana
        [InlineData("が", "ga")]
        [InlineData("ヴ", "wu")]
        [InlineData("ティ", "ti")]
        [InlineData("ファ", "fa")]
        // っ on its own note = an ending
        [InlineData("っ", "R")]
        [InlineData("cl", "R")]
        // Not Japanese: kept as it is (pinyin-only syllables, breaths, endings, aliases)
        [InlineData("R", "(as is)")]
        [InlineData("-", "(as is)")]
        [InlineData("bre", "(as is)")]
        [InlineData("zhang", "(as is)")]
        [InlineData("a R", "(as is)")]
        [InlineData("你", "(as is)")]
        [InlineData("", "(as is)")]
        public void ConvertsLyric(string lyric, string expected) {
            Assert.Equal(expected, Convert(lyric));
        }

        [Theory]
        [InlineData('a', "a")]
        [InlineData('i', "yi")]
        [InlineData('u', "wu")]
        [InlineData('e', "eh")]
        [InlineData('o', "o")]
        public void LongVowelRepeatsTheVowelBefore(char prevVowel, string expected) {
            Assert.Equal(expected, Convert("ー", prevVowel));
        }

        [Fact]
        public void LongVowelAfterARestIsKeptAsItIs() {
            Assert.Equal("(as is)", Convert("ー"));
        }

        [Fact]
        public void LongVowelInsideALyric() {
            Assert.Equal("ka a", Convert("かー"));
            Assert.Equal("ka a", Convert("ka-"));
        }

        [Fact]
        public void LastVowelIsReportedForTheNextNote() {
            Assert.Equal('o', Converter.Convert("きょ", null).LastVowel);
            Assert.Equal('a', Converter.Convert("かん", null).LastVowel);
        }

        [Fact]
        public void PrefersTheFirstAlternativeWhenTheVoicebankHasIt() {
            // A voicebank without "ke" but with "kei" gets "kei" gliding into "eh".
            var withKei = new JaToPinyin(s => s == "kei" || (s != "ke" && TestSyllables.All.Contains(s)));
            Assert.Equal("kei>eh", Convert(withKei, "け"));
            var withNia = new JaToPinyin(s => s == "nia" || TestSyllables.All.Contains(s));
            Assert.Equal("nia", Convert(withNia, "にゃ"));
        }

        [Fact]
        public void OverridesReplaceTableEntries() {
            var overrides = JaToZhPhonemizer.ParseOverrides(new[] {
                "# comment line",
                "け = kai   # kana key",
                "つ = ci",
                "bad line without equals",
            });
            var converter = new JaToPinyin(TestSyllables.All.Contains, overrides);
            Assert.Equal("kai", Convert(converter, "け"));
            Assert.Equal("kai", Convert(converter, "ke"));
            Assert.Equal("ci", Convert(converter, "tsu"));
            Assert.Equal("ka", Convert(converter, "か"));
        }

        [Fact]
        public void EveryTableEntryUsesSyllablesTheTestVoicebankHasOrHasAFallback() {
            var missing = new List<string>();
            foreach (var (mora, spec) in JaToPinyin.DefaultTable) {
                foreach (var s in Converter.Pick(spec)) {
                    if (!TestSyllables.All.Contains(s.Main) || (s.SlideTo != null && !TestSyllables.All.Contains(s.SlideTo))) {
                        missing.Add($"{mora} → {s}");
                    }
                }
            }
            Assert.Empty(missing);
        }
    }
}
