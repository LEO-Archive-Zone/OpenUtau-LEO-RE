using OpenUtau.Plugin.JaToZh;
using System;
using OpenUtau.Api;
using System.Linq;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>The same phonemizer on CVVC, VCV and CV/CVV voicebanks.</summary>
    public class JaToZhPhonemizerTest {
        readonly ITestOutputHelper output;
        public JaToZhPhonemizerTest(ITestOutputHelper output) { this.output = output; }

        string[] Run(TestVoicebank.Style style, params string[] lyrics) {
            using var bank = new TestVoicebank(style);
            var aliases = Phonemize.Run(bank.Singer, lyrics);
            output.WriteLine($"{style}: {string.Join(" | ", aliases)}");
            return aliases;
        }

        string[] Run(TestVoicebank.Style style, params (string, int)[] notes) {
            using var bank = new TestVoicebank(style);
            var aliases = Phonemize.Run(bank.Singer, notes);
            output.WriteLine($"{style}: {string.Join(" | ", aliases)}");
            return aliases;
        }

        // ---------- CVVC ----------

        [Fact]
        public void Cvvc_SingsJapanese() {
            // か き け ん: start sample, consonant transitions, き = the k of "ke" + "yi", け = the k of "ke" +
            // pure "eh", ん joined from that "eh", ending.
            Assert.Equal(
                new[] { "- ka_oM", "a k_oM", "ke_oM", "yi_oM", "i k_oM", "ke_oM", "e eh_oM", "eh en_oM", "en R_oM" },
                Run(TestVoicebank.Style.Cvvc, "か", "き", "け", "ん"));
        }

        [Fact]
        public void Cvvc_KatakanaAndRomajiSingTheSame() {
            var expected = Run(TestVoicebank.Style.Cvvc, "さ", "く", "ら");
            Assert.Equal(expected, Run(TestVoicebank.Style.Cvvc, "サ", "ク", "ラ"));
            Assert.Equal(expected, Run(TestVoicebank.Style.Cvvc, "sa", "ku", "ra"));
            Assert.Equal(new[] { "- sa_oM", "a k_oM", "ku_oM", "u l_oM", "la_oM", "a R_oM" }, expected);
        }

        [Fact]
        public void Cvvc_OGlidesIntoPureO() {
            // こ = "kou" without its final u: glides into "o"; the next note joins from "o".
            Assert.Equal(
                new[] { "- kou_oM", "ou o_oM", "o t_oM", "tou_oM", "ou o_oM", "o R_oM" },
                Run(TestVoicebank.Style.Cvvc, "こ", "と"));
        }

        [Fact]
        public void Cvvc_ShortNotesDontGlide() {
            // A 40-tick note has no time for the glide; the next note joins from "ke" itself.
            Assert.Equal(
                new[] { "- ke_oM", "e k_oM", "ka_oM", "a R_oM" },
                Run(TestVoicebank.Style.Cvvc, ("け", 40), ("か", 240)));
        }

        [Fact]
        public void Cvvc_TwoSyllablesInOneNote() {
            Assert.Equal(new[] { "- ni_oM", "ya_oM", "a R_oM" }, Run(TestVoicebank.Style.Cvvc, "にゃ"));
        }

        [Fact]
        public void Cvvc_LongVowelContinuesTheVowel() {
            Assert.Equal(new[] { "- ka_oM", "a a_oM", "a R_oM" }, Run(TestVoicebank.Style.Cvvc, "か", "ー"));
        }

        [Fact]
        public void Cvvc_PinyinAndEndingsStillWork() {
            Assert.Equal(new[] { "- ka_oM", "a zh_oM", "zhang_oM", "ang R_oM" }, Run(TestVoicebank.Style.Cvvc, "か", "zhang", "R"));
        }

        [Fact]
        public void Cvvc_StopEndsTheSound() {
            Assert.Equal(new[] { "- ka_oM", "a R_oM", "- ta_oM", "a R_oM" }, Run(TestVoicebank.Style.Cvvc, "か", "っ", "た"));
        }

        [Fact]
        public void Cvvc_FastGlideRightAfterTheConsonant() {
            // け: only the consonant of "ke" is heard; the pure "eh" starts 40 ticks in.
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("け", 480) });
            Assert.Equal(new[] { "- ke_oM", "e eh_oM", "eh R_oM" }, phonemes.Select(p => p.phoneme));
            Assert.Equal(new[] { 0, 40, 420 }, phonemes.Select(p => p.position));
        }

        [Fact]
        public void Cvvc_KiUsesThePlainYiAndAnExtraSoftK() {
            // き = the k of "ke", then the plain "yi" (not the "e yi" join, whose "y" hisses like "shi"),
            // with a softer k (velocity 190) than other k sounds (150).
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            // ひ the same way: the h of "he" (shortened) + "yi", not "xi" ("shi"); は keeps its normal h.
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("き", 240), ("け", 240), ("ひ", 240), ("は", 240) });
            string Vel(Phonemizer.Phoneme p) => p.expressions?.FirstOrDefault(e => e.abbr == "vel").value.ToString() ?? "-";
            Assert.Equal(
                new[] { "- ke_oM:190", "yi_oM:-", "i k_oM:-", "ke_oM:150", "e eh_oM:-", "eh h_oM:-", "he_oM:190", "yi_oM:-", "i h_oM:-", "ha_oM:-", "a R_oM:-" },
                phonemes.Select(p => $"{p.phoneme}:{Vel(p)}"));
        }

        [Fact]
        public void Cvvc_NormalGlideALittleLater() {
            // べ: Mandarin has no "be", so "bei" glides into "eh" a little into the note, before its "-i".
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("べ", 480) });
            Assert.Equal(new[] { "- bei_oM", "ei eh_oM", "eh R_oM" }, phonemes.Select(p => p.phoneme));
            Assert.Equal(new[] { 0, 110, 420 }, phonemes.Select(p => p.position));
        }

        [Fact]
        public void Cvvc_SoftensMandarinAspiration() {
            // k / t / p get a higher consonant velocity (shorter puff of air) on their own sample only;
            // other consonants and typed pinyin are left alone.
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("か", 240), ("た", 240), ("な", 240), ("ka", 240), ("kan", 240), ("zhang", 240) });
            string Vel(Phonemizer.Phoneme p) => p.expressions?.FirstOrDefault(e => e.abbr == "vel").value.ToString() ?? "-";
            output.WriteLine(string.Join(" | ", phonemes.Select(p => $"{p.phoneme}:{Vel(p)}")));
            Assert.Equal(
                new[] { "- ka_oM:150", "a t_oM:-", "ta_oM:150", "a n_oM:-", "na_oM:-", "a k_oM:-", "ka_oM:150", "a k_oM:-", "kan_oM:150", "an zh_oM:-", "zhang_oM:-", "ang R_oM:-" },
                phonemes.Select(p => $"{p.phoneme}:{Vel(p)}"));
        }

        [Fact]
        public void OverridesFileInTheVoicebankFolder() {
            // "vel = 100" turns the softer aspiration off; "け = kai" changes a sound for this voicebank only.
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc, "vel = 100" + Environment.NewLine + "け = kai" + Environment.NewLine);
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("か", 240), ("け", 240) });
            Assert.Equal(new[] { "- ka_oM", "a k_oM", "kai_oM", "ai R_oM" }, phonemes.Select(p => p.phoneme));
            Assert.All(phonemes, p => Assert.True(p.expressions == null || p.expressions.Count == 0));
        }

        // ---------- VCV ----------

        [Fact]
        public void Vcv_SingsJapanese() {
            Assert.Equal(
                new[] { "- ka", "a ke", "e yi", "i ke", "e eh", "eh en", "en R" },
                Run(TestVoicebank.Style.Vcv, "か", "き", "け", "ん"));
        }

        [Fact]
        public void Vcv_JoinsFromTheVowelBefore() {
            // さくら: "- sa", "a ku", "u la", ending "a R".
            Assert.Equal(new[] { "- sa", "a ku", "u la", "a R" }, Run(TestVoicebank.Style.Vcv, "さ", "く", "ら"));
            // こ glides into "o", so と joins from "o"; かん → "kan", whose VCV tail is "an".
            Assert.Equal(new[] { "- kou", "ou o", "o tou", "ou o", "o R" }, Run(TestVoicebank.Style.Vcv, "こ", "と"));
            Assert.Equal(new[] { "- kan", "an ka", "a R" }, Run(TestVoicebank.Style.Vcv, "かん", "か"));
        }

        [Fact]
        public void Vcv_StopAndLongVowel() {
            Assert.Equal(new[] { "- ka", "a R", "- ta", "a a", "a R" }, Run(TestVoicebank.Style.Vcv, "か", "っ", "た", "ー"));
        }

        // ---------- CV / CVV ----------

        [Fact]
        public void Cv_SingsJapanese() {
            // Only single syllables: no starts, no transitions, no endings; け glides into the "eh" sample,
            // and ん gets its CVV tail "_en".
            Assert.Equal(new[] { "ka", "ke", "yi", "ke", "eh", "en", "_en" }, Run(TestVoicebank.Style.Cvv, "か", "き", "け", "ん"));
        }

        [Fact]
        public void Cvv_LongNotesGetTheirTailSample() {
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvv);
            var phonemes = Phonemize.RunPhonemes(bank.Singer, new[] { ("かん", 480), ("か", 120) });
            Assert.Equal(new[] { "kan", "_an", "ka" }, phonemes.Select(p => p.phoneme));
            Assert.Equal(360, phonemes[1].position);
        }

        [Fact]
        public void Cvv_JapaneseGetsOnlyNasalTails() {
            // ゆ = "you": no "_ou" tail (Japanese ゆ has no ou glide); typed pinyin ("zhou", not valid
            // romaji) keeps its tail.
            Assert.Equal(new[] { "you" }, Run(TestVoicebank.Style.Cvv, ("ゆ", 480)));
            Assert.Equal(new[] { "zhou", "_ou" }, Run(TestVoicebank.Style.Cvv, ("zhou", 480)));
        }
    }
}
