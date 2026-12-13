using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>English word → pinyin syllables. Notation: "si· ta>er ·t" = lead "si", syllable "ta" gliding
    /// into "er", final consonant t. The test voicebank is a standard Mandarin syllable set.</summary>
    public class EnToPinyinTest {
        readonly ITestOutputHelper output;
        public EnToPinyinTest(ITestOutputHelper output) { this.output = output; }

        static readonly EnToPinyin Converter = new(TestSyllables.All.Contains);

        static string Convert(EnToPinyin converter, string lyric, string? hint = null) {
            var syllables = converter.Convert(lyric, hint);
            return syllables == null ? "(as is)" : string.Join(" | ", syllables.Select(s => s.ToString()));
        }

        [Theory]
        // Exact Mandarin syllables where they sound right
        [InlineData("me", "mi")]
        [InlineData("day", "dei")]
        [InlineData("go", "gou")]
        [InlineData("night", "nai ·t")]
        [InlineData("song", "song")]
        [InlineData("and", "an ·d")]
        [InlineData("she", "xi")]
        [InlineData("the", "de")]
        // Only the consonant of a Mandarin syllable + a vowel sample (as き in JA to ZH)
        [InlineData("key", "ke>>yi")]
        [InlineData("see", "se>>yi")]
        [InlineData("sing", "se>>ying")]
        [InlineData("think", "se>>ying ·k")]
        // Vowels gliding into pure vowels / "er"
        [InlineData("cat", "ka>eh ·t")]
        [InlineData("heart", "ha~er ·t")]
        [InlineData("star", "si· ta~er")]
        [InlineData("world", "wu>er ·l ·d")]
        // Final consonants, clusters, glides
        [InlineData("love", "la ·f")]
        [InlineData("dream", "zhe>>yi ·m")]
        // English r: Mandarin "er" gliding into the vowel (not the buzzy Mandarin r)
        [InlineData("right", "er>ai ·t")]
        [InlineData("red", "er>eh ·d")]
        [InlineData("rock", "er>a ·k")]
        [InlineData("tree", "che>>yi")]
        [InlineData("three", "si· er>yi")]
        [InlineData("quick", "ku>yi ·k")]
        [InlineData("you", "you>>wu")]
        // Several syllables
        [InlineData("beautiful", "bo>>you | te | fei>>e ·l")]
        [InlineData("stupid", "si· tu | pei>>e ·d")]
        [InlineData("about", "e | bao ·t")]
        [InlineData("air", "eh~er")]
        [InlineData("hair", "he>>eh~er")]
        // Not English words: used as they are
        [InlineData("R", "(as is)")]
        [InlineData("-", "(as is)")]
        [InlineData("a R", "(as is)")]
        [InlineData("你", "(as is)")]
        public void ConvertsWord(string word, string expected) {
            Assert.Equal(expected, Convert(Converter, word));
        }

        [Fact]
        public void PhoneticHintWins() {
            Assert.Equal("la ·f", Convert(Converter, "anything", "[l ah1 v]"));
        }

        [Theory]
        // Phonetic hints in X-SAMPA (as UTAU English voicebanks use) or ARPAbet; "@" / "ah0" is the weak "uh".
        [InlineData("[l V v]", "la ·f")]
        [InlineData(@"[k A r\ z]", "ka~er ·s")]
        [InlineData("[D @]", "de")]
        [InlineData("[dh ah0]", "de")]
        [InlineData("[tS i z]", "qi ·s")]
        public void XsampaAndArpabetHints(string hint, string expected) {
            Assert.Equal(expected, Convert(Converter, "anything", hint));
        }

        [Fact]
        public void SoundTableInTheOverridesFile() {
            // "[sound] = ..." changes how an English sound is sung everywhere (X-SAMPA or ARPAbet names).
            var converter = new EnToPinyin(TestSyllables.All.Contains, new[] {
                new KeyValuePair<string, string>("[I]", "ei"),
                new KeyValuePair<string, string>("[r]", "r"),
                new KeyValuePair<string, string>("[{]", "a"),
            });
            Assert.Equal("ei ·t", Convert(converter, "it"));
            Assert.Equal("ra>>ai ·t", Convert(converter, "right"));
            Assert.Equal("ka ·t", Convert(converter, "cat"));
            // Untouched sounds keep their defaults.
            Assert.Equal("la ·f", Convert(converter, "love"));
        }

        [Theory]
        // The consonant-vowel blend chart, marked with a final "." (pure vowels: a, e, i, o, u).
        [InlineData("ba.", "ba")]
        [InlineData("be.", "bei>>eh")]
        [InlineData("bi.", "bi")]
        [InlineData("bo.", "bo")]
        [InlineData("bu.", "bu")]
        [InlineData("ka.", "ka")]
        [InlineData("ke.", "ke>>eh")]
        [InlineData("ki.", "ke>>yi")]
        [InlineData("ko.", "kou>>o")]
        [InlineData("ku.", "ku")]
        [InlineData("si.", "se>>yi")]
        [InlineData("hi.", "he>>yi")]
        [InlineData("ca.", "ka")]
        [InlineData("ce.", "se>>eh")]
        [InlineData("ci.", "se>>yi")]
        [InlineData("sha.", "sha")]
        [InlineData("tra.", "cha")]
        [InlineData("nga.", "na")]
        [InlineData("ro.", "er>o")]
        [InlineData("ye.", "ye")]
        [InlineData("wi.", "wei>>yi")]
        [InlineData("a.", "a")]
        [InlineData("e.", "eh")]
        [InlineData("i.", "yi")]
        [InlineData("o.", "o")]
        [InlineData("u.", "wu")]
        public void BlendChart(string lyric, string expected) {
            Assert.Equal(expected, Convert(Converter, lyric));
        }

        [Fact]
        public void BlendsThatAreWords() {
            // "be" is the English word ("bee") unless it's marked: "be." or the hint "[be]".
            Assert.Equal("bi", Convert(Converter, "be"));
            Assert.Equal("bei>>eh", Convert(Converter, "be."));
            Assert.Equal("bei>>eh", Convert(Converter, "be", "[be]"));
            // A blend that isn't an English word is read from the chart without a marker.
            Assert.Equal("che>>eh", Convert(Converter, "tre"));
            // "blends = all": every blend from the chart, words too.
            var all = new EnToPinyin(TestSyllables.All.Contains, new[] { new KeyValuePair<string, string>("blends", "all") });
            Assert.Equal("bei>>eh", Convert(all, "be"));
            Assert.Equal("gou>>o", Convert(all, "go"));
        }

        [Fact]
        public void VowelLettersAlone() {
            // A E I O U on their own are the letter names; with a marker, the vowel sounds. Lowercase "a" is the word.
            Assert.Equal("ei", Convert(Converter, "A"));
            Assert.Equal("yi", Convert(Converter, "E"));
            Assert.Equal("ai", Convert(Converter, "I"));
            Assert.Equal("ou", Convert(Converter, "O"));
            Assert.Equal("you>>wu", Convert(Converter, "U"));
            Assert.Equal("a", Convert(Converter, "A", "[a]"));
            Assert.Equal("eh", Convert(Converter, "E", "[e]"));
            Assert.Equal("a", Convert(Converter, "A."));
            Assert.Equal("e", Convert(Converter, "a"));
        }

        [Fact]
        public void ChartSyllablesAreReadFromTheChartExceptCommonWords() {
            // Most chart syllables are in the dictionary as names ("bo", "ka", "tre"): they are still read from the
            // chart; only common English words stay English.
            Assert.Equal("bo", Convert(Converter, "bo"));
            Assert.Equal("ke>>yi", Convert(Converter, "ki"));
            Assert.Equal("bi", Convert(Converter, "bi"));
            var chart = "b c d f g h j k l m n p q r s t v w x y z".Split(' ').SelectMany(c => "aeiou".Select(v => $"{c}{v}")).ToList();
            var english = chart.Where(EnToPinyin.CommonWords.Contains).ToList();
            output.WriteLine($"{chart.Count - english.Count} of {chart.Count} chart syllables read from the chart by default; English unless marked: {string.Join(" ", english)}");
        }

        [Fact]
        public void OverridesAddWords() {
            var converter = new EnToPinyin(TestSyllables.All.Contains, new[] {
                new KeyValuePair<string, string>("utau", "uw t aw"),
                new KeyValuePair<string, string>("vel", "130"),
            });
            Assert.Equal("wu | tao", Convert(converter, "utau"));
        }

        [Fact]
        public void PrintsWhichPinyinTheDictionaryKnows() {
            var dict = new EnToPinyin.EnglishDictionary();
            var known = TestSyllables.All.Where(s => s.Length > 2 && dict.Contains(s)).OrderBy(s => s).ToList();
            output.WriteLine($"{known.Count} of {TestSyllables.All.Count(s => s.Length > 2)} pinyin syllables are English dictionary words, e.g. {string.Join(" ", known.Take(25))}");
            Assert.Contains("zhang", known);
            Assert.DoesNotContain("zhua", known);
        }

        [Theory]
        // Accents, curly apostrophes, hyphens and punctuation don't stop a word from being sung.
        [InlineData("cliché", "cliche")]
        [InlineData("café", "cafe")]
        [InlineData("naïve", "naive")]
        [InlineData("résumé", "resume")]
        [InlineData("über", "uber")]
        [InlineData("don’t", "don't")]
        [InlineData("-love", "love")]
        [InlineData("love-", "love")]
        [InlineData("- love", "love")]
        [InlineData("Love!", "love")]
        [InlineData("\"you,\"", "you")]
        public void CleansUpLyrics(string lyric, string sameAs) {
            var expected = Convert(Converter, sameAs);
            Assert.NotEqual("(as is)", expected);
            Assert.Equal(expected, Convert(Converter, lyric));
        }

        [Fact]
        public void SeveralWordsInOneLyric() {
            Assert.Equal($"{Convert(Converter, "self")} | {Convert(Converter, "made")}", Convert(Converter, "self-made"));
            Assert.Equal($"{Convert(Converter, "i")} | {Convert(Converter, "am")}", Convert(Converter, "I am"));
        }

        [Fact]
        public void PrintsACommonWordList() {
            foreach (var word in "time light right water sweet street string strong spring smile blue green free tree three thank this that with sky fly cry hello world baby always never".Split(' ')) {
                output.WriteLine($"{word}: {Convert(Converter, word)}");
            }
        }
    }
}
