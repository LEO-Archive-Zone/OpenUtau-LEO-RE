using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>
    /// Turns a Japanese lyric (hiragana, katakana or romaji) into Mandarin pinyin syllables
    /// that a Chinese UTAU voicebank can sing.
    ///
    /// Each Japanese sound ("mora") is looked up in <see cref="DefaultTable"/>. A table value can offer
    /// alternatives, separated by "|": the first one the voicebank has is used. One alternative can be
    /// several syllables separated by spaces, sung one after another in the same note (にゃ → "ni ya"),
    /// and a syllable can end with "&gt;vowel" to glide into that pure vowel ("nei&gt;eh"), or "&gt;&gt;vowel" to keep only
    /// its consonant ("ke&gt;&gt;yi").
    /// </summary>
    public class JaToPinyin {
        /// <summary>Japanese mora (Hepburn romaji) → pinyin. Edit here, or override per user/voicebank
        /// with a ja-to-zh-overrides.txt file (see README).</summary>
        public static readonly IReadOnlyDictionary<string, string> DefaultTable = new Dictionary<string, string> {
            // Vowels
            ["a"] = "a", ["i"] = "yi", ["u"] = "wu", ["e"] = "eh|ei", ["o"] = "o|wo",
            // Mandarin lacks many Japanese sounds, so a syllable with the right consonant is sung and then
            // glides into a pure vowel. ">>" glides right after the consonant (only the consonant is heard):
            //   き = k + i (not "qi" = "chi"), け = k + e (not "kuh-e" or "gay"), こ = k + o (not "kwo"),
            //   じ = the voiced "r" of "ri" + i (Mandarin "ji" is voiceless and sounds like "chi"),
            //   ひ = the h of "he" + i (Mandarin "xi" sounds like "shi").
            // Voicebanks without a pure "eh" get the consonant of "ke" + "ei" (keeps the k instead of "gei").
            // K / G
            ["ka"] = "ka", ["ki"] = "ke>>yi|qi", ["ku"] = "ku", ["ke"] = "ke>>eh|kei>eh|ke>>ei|gei>eh|gei", ["ko"] = "kou>>o|kuo",
            ["ga"] = "ga", ["gi"] = "ge>>yi|ji", ["gu"] = "gu", ["ge"] = "ge>>eh|gei>eh|gei", ["go"] = "gou>>o|guo",
            // S / Z
            ["sa"] = "sa", ["shi"] = "xi", ["su"] = "su", ["se"] = "se>>eh|sei>eh|se>>ei|sai", ["so"] = "sou>>o|suo",
            ["za"] = "za", ["ji"] = "ri>>yi|ji", ["zu"] = "zu", ["ze"] = "ze>>eh|zei>eh|zei", ["zo"] = "zou>>o|zuo",
            // T / D
            ["ta"] = "ta", ["chi"] = "qi", ["tsu"] = "cu|ci", ["te"] = "te>>eh|tei>eh|te>>ei|dei>eh|dei", ["to"] = "tou>>o|tuo",
            ["da"] = "da", ["di"] = "ri>>yi|ji", ["du"] = "zu", ["de"] = "de>>eh|dei>eh|dei", ["do"] = "dou>>o|duo",
            // N
            ["na"] = "na", ["ni"] = "ni", ["nu"] = "nu", ["ne"] = "ne>>eh|nei>eh|nei", ["no"] = "nou>>o|nuo",
            // H / B / P
            ["ha"] = "ha", ["hi"] = "he>>yi|xi", ["fu"] = "fu|hu", ["he"] = "he>>eh|hei>eh|hei", ["ho"] = "hou>>o|huo",
            ["ba"] = "ba", ["bi"] = "bi", ["bu"] = "bu", ["be"] = "bei>eh|bei", ["bo"] = "bo",
            ["pa"] = "pa", ["pi"] = "pi", ["pu"] = "pu", ["pe"] = "pei>eh|pei", ["po"] = "po",
            // M
            ["ma"] = "ma", ["mi"] = "mi", ["mu"] = "mu", ["me"] = "me>>eh|mei>eh|mei", ["mo"] = "mo",
            // Y / R / W
            ["ya"] = "ya", ["yu"] = "you", ["yo"] = "yo|you>>o",
            ["ra"] = "la", ["ri"] = "li", ["ru"] = "lu", ["re"] = "le>>eh|lei>eh|lei", ["ro"] = "lou>>o|luo",
            ["wa"] = "wa", ["wo"] = "o|wo",
            // ん (on its own note)
            ["n"] = "en",
            // Contracted sounds (きゃ etc.)
            ["kya"] = "ke>>ya|qia", ["kyu"] = "ke>>you|qiu", ["kyo"] = "ke>>yo|qiao",
            ["gya"] = "ge>>ya|jia", ["gyu"] = "ge>>you|jiu", ["gyo"] = "ge>>yo|jiao",
            ["sha"] = "xia", ["shu"] = "xiu", ["sho"] = "xiao", ["she"] = "xie",
            ["ja"] = "ri>>ya|jia", ["ju"] = "ri>>you|jiu", ["jo"] = "ri>>yo|jiao", ["je"] = "ri>>eh|jie",
            ["cha"] = "qia", ["chu"] = "qiu", ["cho"] = "qiao", ["che"] = "qie",
            ["nya"] = "nia|ni ya", ["nyu"] = "niu", ["nyo"] = "niao",
            ["hya"] = "he>>ya|xia", ["hyu"] = "he>>you|xiu", ["hyo"] = "he>>yo|xiao",
            ["bya"] = "bia|bi ya", ["byu"] = "biu|bi you", ["byo"] = "biao",
            ["pya"] = "pia|pi ya", ["pyu"] = "piu|pi you", ["pyo"] = "piao",
            ["mya"] = "mia|mi ya", ["myu"] = "miu", ["myo"] = "miao",
            ["rya"] = "lia|li ya", ["ryu"] = "liu", ["ryo"] = "liao",
            // Extended katakana sounds
            ["ti"] = "ti", ["tu"] = "tu", ["dyu"] = "diu",
            ["fa"] = "fa", ["fi"] = "fei", ["fe"] = "fei>eh|fei", ["fo"] = "fo",
            ["tsa"] = "ca", ["tsi"] = "ci", ["tse"] = "ce>>eh|cai", ["tso"] = "cou>>o|cuo",
            ["wi"] = "wei", ["we"] = "wei>eh|wei", ["ye"] = "ye",
            ["va"] = "wa", ["vi"] = "wei", ["vu"] = "wu", ["ve"] = "wei>eh|wei", ["vo"] = "o|wo",
            ["kwa"] = "kua", ["gwa"] = "gua",
        };

        // Long vowel mark ー: the vowel of the sound before it.
        static readonly Dictionary<char, string> LongVowel = new() {
            ['a'] = "a", ['i'] = "yi", ['u'] = "wu", ['e'] = "eh|ei", ['o'] = "o|wo",
        };

        /// <summary>Japanese mora that means "stop the sound here" (っ on its own note).</summary>
        public const string StopMora = "cl";
        public const string LongMora = "-";
        /// <summary>What a stop becomes: an ending, like the lyric "R" in Chinese phonemizers.</summary>
        public const string StopToken = "R";

        readonly Dictionary<string, string> table;
        readonly Func<string, bool> has;

        /// <param name="has">Whether the voicebank has a syllable (used to pick between alternatives).</param>
        /// <param name="overrides">Extra or replacement table entries; keys can be kana or romaji.</param>
        public JaToPinyin(Func<string, bool> has, IEnumerable<KeyValuePair<string, string>>? overrides = null) {
            this.has = has;
            table = new Dictionary<string, string>(DefaultTable);
            if (overrides != null) {
                foreach (var (key, value) in overrides) {
                    var moras = ParseMoras(key);
                    if (moras != null && moras.Count == 1 && !string.IsNullOrWhiteSpace(value)) {
                        table[moras[0]] = value.Trim();
                    }
                }
            }
        }

        public readonly struct Result {
            /// <summary>Pinyin syllables to sing in this note, or null if the lyric isn't Japanese
            /// (then it is used as it is, so pinyin, breaths and aliases still work).</summary>
            public readonly Syllable[]? Syllables;
            /// <summary>The Japanese vowel this note ends on, for a ー on the next note.</summary>
            public readonly char? LastVowel;
            public Result(Syllable[]? syllables, char? lastVowel) { Syllables = syllables; LastVowel = lastVowel; }
        }

        public Result Convert(string lyric, char? prevVowel) {
            var moras = ParseMoras(lyric);
            if (moras == null || moras.Count == 0) {
                return new Result(null, null);
            }
            var syllables = new List<Syllable>();
            char? vowel = prevVowel;
            bool prevWasMora = false;
            foreach (var mora in moras) {
                if (mora == StopMora) {
                    if (moras.Count == 1) {
                        syllables.Add(new Syllable(StopToken));
                    }
                    prevWasMora = false;
                    continue;
                }
                if (mora == LongMora) {
                    if (vowel != null && LongVowel.TryGetValue(vowel.Value, out var longSpec)) {
                        syllables.AddRange(Pick(longSpec));
                    }
                    prevWasMora = false;
                    continue;
                }
                if (mora == "n" && prevWasMora && syllables.Count > 0) {
                    // かん → "kan" when the voicebank has it, else "ka" + "en".
                    var merged = MergeN(syllables[^1]);
                    if (merged != null) {
                        syllables[^1] = merged.Value;
                    } else {
                        syllables.AddRange(Pick(table["n"]));
                    }
                    prevWasMora = false;
                    continue;
                }
                if (!table.TryGetValue(mora, out var spec)) {
                    return new Result(null, null);
                }
                syllables.AddRange(Pick(spec));
                if (mora != "n") {
                    vowel = mora[^1];
                }
                prevWasMora = mora != "n";
            }
            if (syllables.Count == 0) {
                return new Result(null, null); // e.g. ー after a rest: nothing to sing, keep the lyric as it is
            }
            return new Result(syllables.ToArray(), vowel);
        }

        /// <summary>Parses one table value and picks the alternative the voicebank has (see SyllableSpec).</summary>
        internal Syllable[] Pick(string spec) => SyllableSpec.Pick(spec, has);

        /// <summary>Adds ん to a syllable: into its glide target when it has one (き = k + yi → きん = k + yin),
        /// else into the syllable itself (か → kan, こ "kou" → kong). Null if the voicebank lacks the result.</summary>
        Syllable? MergeN(Syllable syllable) {
            if (syllable.SlideTo != null && MergeN(syllable.SlideTo) is string target) {
                return syllable with { SlideTo = target };
            }
            return MergeN(syllable.Main) is string main ? new Syllable(main) : null;
        }

        string? MergeN(string syllable) {
            string? candidate = null;
            if (syllable == "eh") {
                candidate = "en";
            } else if (syllable.EndsWith("ei") || syllable.EndsWith("ai")) {
                candidate = syllable[..^2] + "en";      // gei → gen, sai → sen
            } else if (syllable.EndsWith("uo") || syllable.EndsWith("ou")) {
                candidate = syllable[..^2] + "ong";     // kuo / kou → kong
            } else if (syllable.EndsWith('e')) {
                candidate = syllable + "n";             // ke → ken
            } else if (syllable.EndsWith('a') || syllable.EndsWith('i') || syllable.EndsWith('u')) {
                candidate = syllable + "n";             // ka → kan, qi → qin, ku → kun
            }
            return candidate != null && has(candidate) ? candidate : null;
        }

        // ---------- Lyric → Japanese morae (romaji) ----------

        /// <summary>Splits a lyric into morae in Hepburn romaji ("cl" = っ, "-" = ー, "n" = ん),
        /// or returns null if it isn't Japanese.</summary>
        public static List<string>? ParseMoras(string lyric) {
            if (string.IsNullOrWhiteSpace(lyric)) {
                return null;
            }
            lyric = lyric.Trim().Normalize(NormalizationForm.FormC);
            return IsKana(lyric) ? ParseKana(lyric) : ParseRomaji(lyric);
        }

        static bool IsKana(string s) => s.All(c => (c >= 'ぁ' && c <= 'ゖ') || (c >= 'ァ' && c <= 'ヺ') || c == 'ー');

        static List<string>? ParseKana(string lyric) {
            var hira = new StringBuilder();
            foreach (var c in lyric) {
                // Katakana → hiragana (ヴ → ゔ too); ー stays.
                hira.Append(c >= 'ァ' && c <= 'ヶ' ? (char)(c - 0x60) : c);
            }
            var s = hira.ToString();
            var result = new List<string>();
            int i = 0;
            while (i < s.Length) {
                if (s[i] == 'ー') {
                    result.Add(LongMora);
                    i++;
                    continue;
                }
                if (i + 1 < s.Length && KanaRomaji.TryGetValue(s.Substring(i, 2), out var pair)) {
                    result.Add(pair);
                    i += 2;
                    continue;
                }
                if (KanaRomaji.TryGetValue(s.Substring(i, 1), out var single)) {
                    result.Add(single);
                    i++;
                    continue;
                }
                return null;
            }
            return result;
        }

        static readonly HashSet<string> RomajiMoras = new(
            DefaultTable.Keys.Where(k => k != "n"));

        static List<string>? ParseRomaji(string lyric) {
            var s = lyric.ToLowerInvariant();
            if (!s.All(c => (c >= 'a' && c <= 'z') || c == '-')) {
                return null;
            }
            if (s == "-") {
                return null; // a lone "-" is an ending, as in the Chinese phonemizers (ー is the long vowel)
            }
            if (s == StopMora) {
                return new List<string> { StopMora };
            }
            var result = new List<string>();
            int i = 0;
            while (i < s.Length) {
                char c = s[i];
                if (c == '-') {
                    result.Add(LongMora);
                    i++;
                    continue;
                }
                // ん: "n" before a consonant or at the end. "nn" at the end or before a consonant is one ん;
                // before a vowel ("konnichiwa") the second n starts the next sound.
                if (c == 'n' && (i + 1 == s.Length || (!IsVowel(s[i + 1]) && s[i + 1] != 'y'))) {
                    result.Add("n");
                    bool doubled = i + 1 < s.Length && s[i + 1] == 'n'
                        && (i + 2 == s.Length || (!IsVowel(s[i + 2]) && s[i + 2] != 'y'));
                    i += doubled ? 2 : 1;
                    continue;
                }
                // っ: doubled consonant ("kk", "tch").
                if (i + 1 < s.Length && !IsVowel(c) && (s[i + 1] == c || (c == 't' && s[i + 1] == 'c'))) {
                    result.Add(StopMora);
                    i++;
                    continue;
                }
                string? match = null;
                for (int len = Math.Min(3, s.Length - i); len >= 1; len--) {
                    var part = s.Substring(i, len);
                    if (RomajiMoras.Contains(part) || RomajiAliases.ContainsKey(part)) {
                        match = part;
                        break;
                    }
                }
                if (match == null) {
                    return null;
                }
                result.Add(RomajiAliases.TryGetValue(match, out var canonical) ? canonical : match);
                i += match.Length;
            }
            // A lone stop mora inside a word ("cl" from "kk") isn't a separate lyric.
            return result;
        }

        static bool IsVowel(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';

        // Other common romanizations → the Hepburn spelling used in the table.
        static readonly Dictionary<string, string> RomajiAliases = new() {
            // ("ti"/"tu"/"di"/"du" are read as ティ/トゥ/ディ/ドゥ, not as ち/つ/ぢ/づ.)
            ["si"] = "shi", ["hu"] = "fu", ["zi"] = "ji",
            ["sya"] = "sha", ["syu"] = "shu", ["syo"] = "sho",
            ["tya"] = "cha", ["tyu"] = "chu", ["tyo"] = "cho", ["cya"] = "cha", ["cyu"] = "chu", ["cyo"] = "cho",
            ["zya"] = "ja", ["zyu"] = "ju", ["zyo"] = "jo", ["jya"] = "ja", ["jyu"] = "ju", ["jyo"] = "jo",
            ["dzu"] = "du", ["xn"] = "n",
        };

        static readonly Dictionary<string, string> KanaRomaji = BuildKanaTable();

        static Dictionary<string, string> BuildKanaTable() {
            var t = new Dictionary<string, string>();
            void Row(string kana, params string[] romaji) {
                for (int i = 0; i < kana.Length; i++) {
                    if (romaji[i] != "") {
                        t[kana[i].ToString()] = romaji[i];
                    }
                }
            }
            Row("あいうえお", "a", "i", "u", "e", "o");
            Row("かきくけこ", "ka", "ki", "ku", "ke", "ko");
            Row("がぎぐげご", "ga", "gi", "gu", "ge", "go");
            Row("さしすせそ", "sa", "shi", "su", "se", "so");
            Row("ざじずぜぞ", "za", "ji", "zu", "ze", "zo");
            Row("たちつてと", "ta", "chi", "tsu", "te", "to");
            Row("だぢづでど", "da", "di", "du", "de", "do");
            Row("なにぬねの", "na", "ni", "nu", "ne", "no");
            Row("はひふへほ", "ha", "hi", "fu", "he", "ho");
            Row("ばびぶべぼ", "ba", "bi", "bu", "be", "bo");
            Row("ぱぴぷぺぽ", "pa", "pi", "pu", "pe", "po");
            Row("まみむめも", "ma", "mi", "mu", "me", "mo");
            Row("やゆよ", "ya", "yu", "yo");
            Row("らりるれろ", "ra", "ri", "ru", "re", "ro");
            Row("わゐゑを", "wa", "wi", "we", "wo");
            Row("ん", "n");
            Row("っ", StopMora);
            Row("ゔ", "vu");
            // Small vowels on their own: just the vowel.
            Row("ぁぃぅぇぉゃゅょゎ", "a", "i", "u", "e", "o", "ya", "yu", "yo", "wa");

            void Yoon(string head, string romajiHead) {
                t[head + "ゃ"] = romajiHead + "a";
                t[head + "ゅ"] = romajiHead + "u";
                t[head + "ょ"] = romajiHead + "o";
            }
            Yoon("き", "ky"); Yoon("ぎ", "gy"); Yoon("に", "ny"); Yoon("ひ", "hy");
            Yoon("び", "by"); Yoon("ぴ", "py"); Yoon("み", "my"); Yoon("り", "ry");
            t["しゃ"] = "sha"; t["しゅ"] = "shu"; t["しょ"] = "sho"; t["しぇ"] = "she";
            t["じゃ"] = "ja"; t["じゅ"] = "ju"; t["じょ"] = "jo"; t["じぇ"] = "je";
            t["ちゃ"] = "cha"; t["ちゅ"] = "chu"; t["ちょ"] = "cho"; t["ちぇ"] = "che";
            t["ぢゃ"] = "ja"; t["ぢゅ"] = "ju"; t["ぢょ"] = "jo";
            t["てぃ"] = "ti"; t["とぅ"] = "tu"; t["でぃ"] = "di"; t["どぅ"] = "du"; t["でゅ"] = "dyu";
            t["ふぁ"] = "fa"; t["ふぃ"] = "fi"; t["ふぇ"] = "fe"; t["ふぉ"] = "fo";
            t["つぁ"] = "tsa"; t["つぃ"] = "tsi"; t["つぇ"] = "tse"; t["つぉ"] = "tso";
            t["うぃ"] = "wi"; t["うぇ"] = "we"; t["うぉ"] = "wo"; t["いぇ"] = "ye";
            t["ゔぁ"] = "va"; t["ゔぃ"] = "vi"; t["ゔぇ"] = "ve"; t["ゔぉ"] = "vo";
            t["くぁ"] = "kwa"; t["ぐぁ"] = "gwa";
            return t;
        }
    }
}
