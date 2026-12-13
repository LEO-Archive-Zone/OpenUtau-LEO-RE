using System.Linq;
using OpenUtau.Api;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>EN to ZH on CVVC, VCV and CV/CVV voicebanks.</summary>
    public class EnToZhPhonemizerTest {
        readonly ITestOutputHelper output;
        public EnToZhPhonemizerTest(ITestOutputHelper output) { this.output = output; }

        string[] Run(TestVoicebank.Style style, params (string, int)[] notes) {
            using var bank = new TestVoicebank(style);
            var aliases = Phonemize.RunEnglish(bank.Singer, notes);
            output.WriteLine($"{style}: {string.Join(" | ", aliases)}");
            return aliases;
        }

        [Fact]
        public void Cvvc_FinalConsonantUsesTheVowelToConsonantSample() {
            // "love": "la", then the bank's "a f" for the v; "you" carries on mid-phrase with the plain "you"
            // (no phrase-start sample, which would add a small break), gliding into the pure "wu", ending.
            Assert.Equal(
                new[] { "- la_oM", "a f_oM", "you_oM", "wu_oM", "u R_oM" },
                Run(TestVoicebank.Style.Cvvc, ("love", 480), ("you", 480)));
        }

        [Fact]
        public void Cvvc_LongWordOnExtensionNotes() {
            // beau-ti-ful on a note and two "+" notes: one syllable each, consonant transitions between them,
            // weak "uh" vowels (Mandarin e) in -ti-ful, final l from "e l".
            Assert.Equal(
                new[] { "- bo_oM", "you_oM", "ou t_oM", "te_oM", "e f_oM", "fei_oM", "ei e_oM", "e l_oM" },
                Run(TestVoicebank.Style.Cvvc, ("beautiful", 240), ("+", 240), ("+", 240)));
        }

        [Fact]
        public void Cvvc_ClusterLeadBeforeTheSyllable() {
            // "star": a short "si" just before the note, then "ta" gliding into "er".
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("star", 480) });
            output.WriteLine(string.Join(" | ", phonemes.Select(p => $"{p.phoneme}@{p.position}")));
            Assert.Equal(new[] { "- si_oM", "ta_oM", "a er_oM", "er R_oM" }, phonemes.Select(p => p.phoneme));
            Assert.Equal(-45, phonemes[0].position);
            Assert.Equal(0, phonemes[1].position);
        }

        [Fact]
        public void Cvvc_SofterAspirationOnEnglishToo() {
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("key", 240), ("time", 240) });
            string Vel(Phonemizer.Phoneme p) => p.expressions?.FirstOrDefault(e => e.abbr == "vel").value.ToString() ?? "-";
            Assert.Equal(
                new[] { "- ke_oM:190", "yi_oM:-", "i t_oM:-", "tai_oM:150", "ai m_oM:-" },
                phonemes.Select(p => $"{p.phoneme}:{Vel(p)}"));
        }

        [Fact]
        public void Cvvc_WordsAreLinked() {
            // "and I": the d moves onto "I" (an-dai). "just you": the t is dropped before a consonant (jus' you).
            // "it's": ts is one sound (c). At the end of a phrase every consonant is kept ("just" + R: s + t).
            Assert.Equal(new[] { "- an_oM", "an d_oM", "dai_oM", "ai R_oM" }, Run(TestVoicebank.Style.Cvvc, ("and", 240), ("I", 240)));
            Assert.Equal(new[] { "- zha_oM", "a s_oM", "you_oM", "wu_oM", "u R_oM" }, Run(TestVoicebank.Style.Cvvc, ("just", 240), ("you", 240)));
            Assert.Equal(new[] { "- yi_oM", "i c_oM" }, Run(TestVoicebank.Style.Cvvc, ("it's", 480)));
            Assert.Equal(new[] { "- zha_oM", "a s_oM", "te_oM" }, Run(TestVoicebank.Style.Cvvc, ("just", 240), ("R", 240)));
        }

        [Fact]
        public void Cvvc_FinalStopsAreShort() {
            // A final t sits 45 ticks before the next word (its closure is silent); an s may take longer (80).
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var t = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("night", 480), ("you", 480) });
            Assert.Equal(480 - 45, t.Single(p => p.phoneme == "ai t_oM").position);
            var s = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("bus", 480), ("you", 480) });
            Assert.Equal(480 - 80, s.Single(p => p.phoneme == "a s_oM").position);
        }

        [Fact]
        public void Cvvc_LateGlideForREndings() {
            // "cars": the "a" is held and the "er" comes only at 60% of the note, then the final s (not "ts").
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("cars", 480) });
            Assert.Equal(new[] { "- ka_oM@0", "a er_oM@288", "er s_oM@400" }, phonemes.Select(p => $"{p.phoneme}@{p.position}"));
        }

        [Fact]
        public void Cvvc_AirKeepsAPureE() {
            // "air": the pure "eh" is held, the "er" comes near the end; "hair": h + pure "eh", then "er".
            Assert.Equal(new[] { "- eh_oM", "eh er_oM", "er R_oM" }, Run(TestVoicebank.Style.Cvvc, ("air", 480)));
            Assert.Equal(new[] { "- he_oM", "e eh_oM", "eh er_oM", "er R_oM" }, Run(TestVoicebank.Style.Cvvc, ("hair", 480)));
        }

        [Fact]
        public void Cvvc_SecondSyllableInsideANoteKeepsItsConsonant() {
            // "hundred" on one note: "han", then the "dr" (Mandarin zh) with its consonant transition and the weak
            // "uh" (Mandarin e), then d.
            Assert.Equal(new[] { "- han_oM", "an zh_oM", "zhe_oM", "e d_oM" }, Run(TestVoicebank.Style.Cvvc, ("hundred", 480)));
        }

        [Fact]
        public void Cvvc_EnglishR() {
            // "right": "er" gliding into "ai" (a vowel join "er ai", as CVVC banks have), final t from "ai t".
            Assert.Equal(new[] { "- er_oM", "er ai_oM", "ai t_oM" }, Run(TestVoicebank.Style.Cvvc, ("right", 480)));
        }

        [Fact]
        public void Cvvc_EndingNoteAfterAFinalConsonantIsSilent() {
            Assert.Equal(new[] { "- la_oM", "a f_oM" }, Run(TestVoicebank.Style.Cvvc, ("love", 480), ("R", 240)));
        }

        [Fact]
        public void TrickyLyricsAreSung() {
            // An accent or a curly apostrophe no longer leaves a silent note with a missing sample.
            using var bank = new TestVoicebank(TestVoicebank.Style.Cvvc);
            foreach (var lyric in new[] { "cliché", "don’t", "self-made", "- love" }) {
                var aliases = Phonemize.RunEnglish(bank.Singer, new[] { (lyric, 480) });
                output.WriteLine($"{lyric}: {string.Join(" | ", aliases)}");
                Assert.All(aliases, a => Assert.True(bank.Singer.TryGetOto(a, out _), $"{lyric}: missing {a}"));
            }
        }

        [Fact]
        public void Vcv_FinalConsonantAsAJoinedShortSyllable() {
            // A VCV bank has no "a f": the v becomes a short, quieter "fu" joined from the vowel ("a fu"), and
            // "you" joins from that "u" ("u you").
            using var bank = new TestVoicebank(TestVoicebank.Style.Vcv);
            var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), bank.Singer, new[] { ("love", 480), ("you", 480) });
            output.WriteLine(string.Join(" | ", phonemes.Select(p => p.phoneme)));
            Assert.Equal(new[] { "- la", "a fu", "u you", "ou wu", "u R" }, phonemes.Select(p => p.phoneme));
            Assert.Equal(70f, phonemes[1].expressions!.Single(e => e.abbr == "vol").value);
        }

        [Fact]
        public void Cv_SingsEnglish() {
            Assert.Equal(new[] { "la", "fu", "you", "wu" }, Run(TestVoicebank.Style.Cvv, ("love", 480), ("you", 480)));
        }

        [Fact]
        public void PinyinLyricsAndHints() {
            // Pinyin the English dictionary doesn't know is sung as it is ("zhua"); one it knows as a name
            // ("zhang") needs a hint, which is sung as that exact syllable.
            Assert.Equal(new[] { "- la_oM", "a f_oM", "zhua_oM", "ua R_oM" },
                Run(TestVoicebank.Style.Cvvc, ("love", 480), ("zhua", 480)));
            Assert.Equal(new[] { "- la_oM", "a f_oM", "zhang_oM", "ang R_oM" },
                Run(TestVoicebank.Style.Cvvc, ("love", 480), ("zhang[zhang]", 480)));
        }
    }
}
