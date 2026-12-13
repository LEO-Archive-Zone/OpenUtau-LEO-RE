using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenUtau.Core.Util;
using WanaKanaNet;
using Xunit;

namespace OpenUtau.Core {
    /// <summary>
    /// LEO 0.3.83: <see cref="KanaRomaji.ToRomaji"/> must give exactly what
    /// <c>WanaKana.ToRomaji(text)</c> gives (singer search terms, lyric edits and
    /// phonemizers depend on it), but without copying the kana table on every call.
    /// </summary>
    public class LeoKanaRomajiTest {
        readonly ITestOutputHelper output;

        public LeoKanaRomajiTest(ITestOutputHelper output) {
            this.output = output;
        }

        static readonly char[] Alphabet = BuildAlphabet();

        static char[] BuildAlphabet() {
            var chars = new List<char>();
            for (char c = 'ぁ'; c <= 'ゖ'; c++) chars.Add(c); // hiragana
            for (char c = 'ァ'; c <= 'ヺ'; c++) chars.Add(c); // katakana
            chars.AddRange("ー・ゝゞヽヾ 　-_'aiueonkstyAIUEON0123456789↑↓。、");
            return chars.ToArray();
        }

        static readonly string[] AliasLike = {
            "", "a", "- か", "a か", "か", "かっ", "っか", "きゃ", "きゃ_", "ん", "ん あ", "んあ", "んや",
            "ヴぁ", "ヴ", "オー", "カー", "カーー", "ーか", "ー", "・", "かR", "か↑", "か2", "か_D4",
            "a ka", "- ka", "n'a", "kya", "ぢゃ", "でぃ", "とぅ", "ふぁ", "ゐ", "ゑ", "ヰ", "ヱ", "っ",
            "っっか", "ゃ", "ぁぃぅぇぉ", "ゔ", "ヵヶ", "ガギグゲゴ", "ぱぴぷぺぽ", "じぃ", "じぇ",
            "息", "吸", "R", "br", "- R", "あいうえお", "アイウエオ", "a い", "i う", "u え", "e お",
            "o ん", "n か", "ーっ", "カッー", "シャー", "チェ", "ティ", "トゥ", "ドゥ", "ファ", "ウィ",
        };

        static string Old(string text) => Run(() => WanaKana.ToRomaji(text));
        static string New(string text) => Run(() => KanaRomaji.ToRomaji(text));

        // The library throws on some odd input (e.g. a long-vowel mark right after a small tsu);
        // callers catch that, so the helper must throw the same kind of error there.
        static string Run(Func<string> convert) {
            try {
                return "ok:" + convert();
            } catch (Exception e) {
                return "error:" + e.GetType().FullName;
            }
        }

        [Fact]
        public void SameAsWanaKanaForAliasLikeText() {
            foreach (var text in AliasLike) {
                Assert.Equal(Old(text), New(text));
            }
        }

        [Fact]
        public void SameAsWanaKanaForEverySingleCharacterAndPair() {
            int count = 0, errors = 0;
            foreach (var a in Alphabet) {
                Assert.Equal(Old(a.ToString()), New(a.ToString()));
                foreach (var b in Alphabet) {
                    var text = new string(new[] { a, b });
                    var expected = Old(text);
                    var actual = New(text);
                    if (expected != actual) {
                        Assert.Fail($"U+{(int)a:X4} U+{(int)b:X4}: expected '{expected}', got '{actual}'");
                    }
                    count++;
                    if (expected.StartsWith("error:")) errors++;
                }
            }
            output.WriteLine($"{count} pairs compared, {errors} throw in both");
        }

        [Fact]
        public void SameAsWanaKanaForRandomLongerText() {
            var random = new Random(83);
            for (int i = 0; i < 20000; i++) {
                int length = random.Next(3, 9);
                var chars = new char[length];
                for (int j = 0; j < length; j++) chars[j] = Alphabet[random.Next(Alphabet.Length)];
                var text = new string(chars);
                Assert.Equal(Old(text), New(text));
            }
        }

        [Fact]
        public void SameResultsWhenManyThreadsConvertAtOnce() {
            var random = new Random(7);
            var texts = Enumerable.Range(0, 4000).Select(_ => {
                var chars = new char[random.Next(1, 6)];
                for (int j = 0; j < chars.Length; j++) chars[j] = Alphabet[random.Next(Alphabet.Length)];
                return new string(chars);
            }).ToArray();
            var expected = texts.Select(Old).ToArray();
            var actual = new string[texts.Length];
            Parallel.For(0, texts.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 },
                i => actual[i] = New(texts[i]));
            Assert.Equal(expected, actual);
            // The shared table must not have been changed by anyone.
            foreach (var text in AliasLike) {
                Assert.Equal(Old(text), New(text));
            }
        }

        [Fact]
        public void ConvertingAliasesMakesLittleGarbage() {
            // Without long-vowel marks: for an inner "ー" the library converts the previous kana
            // with its own default options (a table copy we cannot avoid from outside). Such
            // aliases are rare; they still give the same result, just with the old garbage.
            var plain = AliasLike.Where(a => !a.Contains('ー')).ToArray();
            var aliases = Enumerable.Range(0, 3000)
                .Select(i => plain[i % plain.Length] + (i % 7 == 0 ? "_2" : ""))
                .ToArray();
            // Warm up both (the shared table is built on first use).
            Old("か");
            New("か");

            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var alias in aliases) Old(alias);
            long oldBytes = GC.GetAllocatedBytesForCurrentThread() - before;

            before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var alias in aliases) New(alias);
            long newBytes = GC.GetAllocatedBytesForCurrentThread() - before;

            output.WriteLine($"3000 aliases: library default {oldBytes / 1e6:F2} MB, helper {newBytes / 1e6:F2} MB");
            Assert.True(newBytes * 50 < oldBytes, $"helper {newBytes} B vs default {oldBytes} B");
        }

        // ---- Romaji -> hiragana (EStoJA / KOtoJA / Voicevox EN to JA phonemizers, a->あ helper) ----

        static string OldHiragana(string text) => Run(() => WanaKana.ToHiragana(text));
        static string NewHiragana(string text) => Run(() => KanaRomaji.ToHiragana(text));

        static readonly char[] RomajiAlphabet =
            "abcdefghijklmnopqrstuvwxyzAKNTY'- .,!?0_~ーあア".ToCharArray();

        // Letters where romaji is ambiguous (n, double consonants, small kana, y-glides).
        static readonly char[] TrickyLetters = "aiueonkstyhxlwcj'-".ToCharArray();

        static readonly string[] RomajiLike = {
            "", "a", "ka", "kya", "n", "nn", "n'a", "na", "nya", "kka", "tta", "xtsu", "ltu", "xa",
            "vu", "va", "dhi", "thi", "tsa", "fa", "shi", "chi", "tsu", "ji", "dzu", "wo", "wi", "we",
            "kwa", "gwa", "si", "ti", "tu", "hu", "zi", "di", "du", "jya", "cya", "sha", "she",
            "ou", "oo", "aa", "ka-", "ka~", "Ka", "KA", "kA", "a ka", "ka_2", "r", "l", "br", "x",
            "mba", "nba", "nm", "ng", "ngo", "nnn", "nn a", "kyakyu", "sasisuseso", "tatituteto",
            "ん", "あ", "ア", "カー", "ka.", "ka,", "ka!", "ka?", "ka1", "q", "c", "ce", "cu",
        };

        [Fact]
        public void HiraganaSameAsWanaKanaForRomajiLikeText() {
            foreach (var text in RomajiLike) {
                Assert.Equal(OldHiragana(text), NewHiragana(text));
            }
        }

        [Fact]
        public void HiraganaSameAsWanaKanaForEveryPairAndTrickyTriples() {
            int count = 0, errors = 0;
            void Check(string text) {
                var expected = OldHiragana(text);
                var actual = NewHiragana(text);
                if (expected != actual) {
                    Assert.Fail($"'{text}': expected '{expected}', got '{actual}'");
                }
                count++;
                if (expected.StartsWith("error:")) errors++;
            }
            foreach (var a in RomajiAlphabet) {
                Check(a.ToString());
                foreach (var b in RomajiAlphabet) {
                    Check(new string(new[] { a, b }));
                }
            }
            foreach (var a in TrickyLetters) {
                foreach (var b in TrickyLetters) {
                    foreach (var c in TrickyLetters) {
                        Check(new string(new[] { a, b, c }));
                    }
                }
            }
            output.WriteLine($"{count} strings compared, {errors} throw in both");
        }

        [Fact]
        public void HiraganaSameAsWanaKanaForRandomLongerTextAndThreads() {
            var random = new Random(38);
            var texts = Enumerable.Range(0, 3000).Select(_ => {
                var chars = new char[random.Next(4, 10)];
                for (int j = 0; j < chars.Length; j++) chars[j] = RomajiAlphabet[random.Next(RomajiAlphabet.Length)];
                return new string(chars);
            }).ToArray();
            var expected = texts.Select(OldHiragana).ToArray();
            var actual = new string[texts.Length];
            Parallel.For(0, texts.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 },
                i => actual[i] = NewHiragana(texts[i]));
            Assert.Equal(expected, actual);
            foreach (var text in RomajiLike) {
                Assert.Equal(OldHiragana(text), NewHiragana(text));
            }
        }

        [Fact]
        public void HiraganaMakesLittleGarbage() {
            var syllables = Enumerable.Range(0, 1000).Select(i => RomajiLike[i % RomajiLike.Length]).ToArray();
            // A phonemizer converts the same syllables again and again: after the first time
            // each one is remembered.
            OldHiragana("ka");
            foreach (var text in syllables.Distinct()) NewHiragana(text);
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var text in syllables) OldHiragana(text);
            long oldBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var text in syllables) NewHiragana(text);
            long newBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            output.WriteLine($"1000 syllables to hiragana: library default {oldBytes / 1e6:F2} MB, helper {newBytes / 1e6:F2} MB");
            Assert.True(newBytes * 20 < oldBytes, $"helper {newBytes} B vs default {oldBytes} B");
        }

        [Fact]
        public void HiraganaStaysRightPastTheRememberedLimit() {
            // More distinct texts than are remembered, twice over, then the first ones again.
            var texts = Enumerable.Range(0, 9000).Select(i => "ka" + i).ToArray();
            foreach (var text in texts) {
                Assert.Equal(OldHiragana(text), NewHiragana(text));
            }
            foreach (var text in texts.Take(100).Concat(RomajiLike)) {
                Assert.Equal(OldHiragana(text), NewHiragana(text));
            }
        }
    }
}
