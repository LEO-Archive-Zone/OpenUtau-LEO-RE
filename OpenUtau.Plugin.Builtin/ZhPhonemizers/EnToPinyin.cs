using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenUtau.Api;
using OpenUtau.Core.G2p;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>
    /// Turns an English lyric into Mandarin pinyin syllables a Chinese UTAU voicebank can sing.
    ///
    ///   0. the lyric is cleaned up: accents removed ("cliché"), curly apostrophes made straight, split at spaces and
    ///      hyphens ("self-made" = two words sung one after another);
    ///   1. word → English sounds (ARPAbet) from OpenUtau's English dictionary (CMUdict + a predictor for unknown
    ///      words), or from a phonetic hint "[l ah v]", or from the user's word list in the overrides file
    ///      (a hint that isn't ARPAbet, like "[zhang]", is sung as that exact syllable);
    ///   2. sounds → syllables (one per vowel; consonants between vowels go to the next syllable when they can
    ///      start an English syllable: "a-stray", "sis-ter");
    ///   3. each syllable → a pinyin syllable with the right consonant, using the same tricks as JA to ZH: the
    ///      exact syllable when Mandarin has it ("me" → mi), else only the consonant of a Mandarin syllable plus a
    ///      vowel sample ("key" → k of "ke" + "yi", not "qi" = "chi"); consonants Mandarin can't put before the
    ///      syllable become short leads ("street": "si" before it), final consonants become codas ("love": f).
    /// </summary>
    public class EnToPinyin {
        static readonly HashSet<string> Vowels = new() { "aa", "ae", "ah", "ax", "ao", "aw", "ay", "eh", "er", "ey", "ih", "iy", "ow", "oy", "uh", "uw" };

        /// <summary>X-SAMPA (as used by UTAU English voicebanks) → the ARPAbet names used inside ("ax" = schwa).</summary>
        public static readonly IReadOnlyDictionary<string, string> Xsampa = new Dictionary<string, string> {
            ["i"] = "iy", ["I"] = "ih", ["e"] = "ey", ["eI"] = "ey", ["E"] = "eh", ["{"] = "ae", ["a"] = "aa", ["A"] = "aa",
            ["Q"] = "aa", ["V"] = "ah", ["@"] = "ax", ["O"] = "ao", ["o"] = "ow", ["oU"] = "ow", ["@U"] = "ow", ["U"] = "uh",
            ["u"] = "uw", ["aI"] = "ay", ["aU"] = "aw", ["OI"] = "oy", ["3`"] = "er", ["@`"] = "er", ["3"] = "er",
            ["r\\"] = "r", ["T"] = "th", ["D"] = "dh", ["S"] = "sh", ["Z"] = "zh", ["tS"] = "ch", ["dZ"] = "jh",
            ["N"] = "ng", ["j"] = "y", ["h"] = "hh",
        };

        /// <summary>Glide speed in the sound table: ">" normal, ">>" fast (only the consonant), "~" late.</summary>
        public enum Glide { Normal, Fast, Late }

        /// <summary>In consonant lists: English r as Mandarin "er" gliding into the vowel.</summary>
        const string ErGlide = "~er";
        static readonly HashSet<string> Consonants = new() {
            "b", "ch", "d", "dh", "f", "g", "hh", "jh", "k", "l", "m", "n", "ng", "p", "r", "s", "sh", "t", "th", "v", "w", "y", "z", "zh",
        };
        /// <summary>Unstressed words whose "ah" is a schwa: sung with Mandarin "e" ("the" → de), not "a".</summary>
        static readonly HashSet<string> SchwaWords = new() { "the", "a", "an", "of", "from", "was", "what", "does", "us", "but" };
        /// <summary>Two- and three-consonant clusters that can start an English syllable.</summary>
        static readonly HashSet<string> Onsets = new() {
            "p l", "p r", "b l", "b r", "t r", "d r", "k l", "k r", "g l", "g r", "f l", "f r", "th r", "sh r",
            "s l", "s m", "s n", "s p", "s t", "s k", "s w", "t w", "d w", "k w", "g w",
            "p y", "b y", "k y", "g y", "m y", "f y", "v y", "hh y", "n y",
            "s t r", "s p r", "s k r", "s p l", "s k w", "s k y",
        };

        static readonly object G2pLock = new();
        static EnglishDictionary? g2p;

        /// <summary>OpenUtau's English G2P, which can also tell whether a word is in the dictionary itself
        /// (not just guessed by the predictor).</summary>
        internal sealed class EnglishDictionary : ArpabetG2p {
            public bool Contains(string word) => Dict.Query(word) != null;
        }

        readonly Func<string, bool> has;
        readonly Dictionary<string, string[]> words = new();
        readonly Dictionary<string, (string final, string? slide, Glide glide)[]> vowelTable = new();
        readonly Dictionary<string, string[]> consonantTable = new();

        /// <param name="has">Whether the voicebank has a syllable.</param>
        /// <param name="overrides">"word = sounds" lines add or replace dictionary words ("openutau = ow p ah n uw t aw",
        /// ARPAbet or X-SAMPA); "[sound] = ..." lines change how an English sound is sung ("[{] = a>eh", "[r] = er").</param>
        public EnToPinyin(Func<string, bool> has, IEnumerable<KeyValuePair<string, string>>? overrides = null) {
            this.has = has;
            foreach (var (key, value) in overrides ?? Enumerable.Empty<KeyValuePair<string, string>>()) {
                if (key.Equals("blends", StringComparison.OrdinalIgnoreCase)) {
                    blendMode = value.Trim().ToLowerInvariant() switch {
                        "all" => BlendMode.All, "off" => BlendMode.Off, _ => BlendMode.Auto,
                    };
                    continue;
                }
                if (key.StartsWith('[') && key.EndsWith(']')) {
                    var sound = ToArpa(key[1..^1].Trim());
                    if (sound != null && Vowels.Contains(sound)) {
                        vowelTable[sound] = ParseFinals(value);
                    } else if (sound != null && Consonants.Contains(sound)) {
                        consonantTable[sound] = value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Select(v => v == "er" ? ErGlide : v).ToArray();
                    }
                    continue;
                }
                var word = NormalizeWord(key);
                var phones = ParsePhones(value);
                if (word != null && phones != null) {
                    words[word] = phones;
                }
            }
        }

        /// <summary>One English syllable: consonants before the vowel, the vowel, consonants after it.</summary>
        public sealed record EnglishSyllable(string[] Onset, string Vowel, string[] Coda, bool Schwa);

        /// <summary>A lyric analysed: English syllables to sing, or an exact syllable (pinyin hint), or neither
        /// (null: not English, used as it is).</summary>
        public sealed record Analysis(List<EnglishSyllable>? Syllables, SungSyllable[]? Exact);

        /// <summary>The syllables to sing, or null if the lyric isn't an English word (then it's used as it is,
        /// so pinyin aliases, breaths and "R" still work).</summary>
        public SungSyllable[]? Convert(string lyric, string? phoneticHint = null) {
            var analysis = Analyze(lyric, phoneticHint);
            return analysis == null ? null : analysis.Exact ?? Compose(analysis.Syllables!);
        }

        public Analysis? Analyze(string lyric, string? phoneticHint = null) {
            if (!string.IsNullOrWhiteSpace(phoneticHint)) {
                // A blend as the hint ("be[be]", "A[a]"): read it from the blend chart.
                var hintText = phoneticHint.Trim('[', ']', ' ');
                if (hintText.All(char.IsLetter) && Blend(hintText.ToLowerInvariant()) is EnglishSyllable hintedBlend) {
                    return new Analysis(new List<EnglishSyllable> { hintedBlend }, null);
                }
                var hinted = ParsePhones(phoneticHint);
                if (hinted == null) {
                    // Not ARPAbet: the hint is the exact syllable or sample to sing ("[zhang]").
                    var exact = phoneticHint.Trim('[', ']', ' ');
                    return exact.Length > 0 ? new Analysis(null, new[] { new SungSyllable(new Syllable(exact)) }) : null;
                }
                return new Analysis(Syllabify(hinted, false), null); // a hint says exactly which vowels are weak
            }
            var lyricWords = SplitWords(lyric);
            if (lyricWords.Count == 0 || (lyric.Trim().Contains(' ') && has(lyric.Trim()))) {
                return null; // no letters, or a sample name of the voicebank with a space ("a R")
            }
            // Single consonant letters are aliases or endings ("R", "a R"); single vowels are letters / words.
            if (lyricWords.Any(w => w.Length == 1 && !"aeiou".Contains(w[0]))) {
                return null;
            }
            if (lyricWords.Count == 1) {
                var word = lyricWords[0];
                string trimmed = lyric.Trim();
                // The blend chart (ba be bi bo bu...): a blend marked with a final "." ("be."), any blend that isn't
                // a common English word ("bi", "ke", "bo"), or every blend with "blends = all". (Most chart
                // syllables are in the dictionary as names or abbreviations, so the dictionary can't decide.)
                if (Blend(word) is EnglishSyllable blend) {
                    bool marked = trimmed.EndsWith('.');
                    bool isWord = words.ContainsKey(word) || CommonWords.Contains(word);
                    if (marked || blendMode == BlendMode.All || (blendMode == BlendMode.Auto && !isWord)) {
                        return new Analysis(new List<EnglishSyllable> { blend }, null);
                    }
                }
                // A E I O U on their own (capital, or e / o / u): the letter names. Lowercase "a" is the word "a".
                if (word.Length == 1 && (trimmed.Length == 1 && char.IsUpper(trimmed[0]) || word != "a" && word != "i")) {
                    return new Analysis(Syllabify(LetterNames[word], false), null);
                }
                if (!words.ContainsKey(word)) {
                    // A lyric the voicebank has as a sample and the dictionary doesn't know is pinyin or an alias
                    // ("zhua", "bre"): keep it. Real English words ("me", "she") are still sung as English.
                    var (_, known) = Lookup(word);
                    if (!known && has(word)) {
                        return null;
                    }
                }
            }
            // Several words in one lyric ("self-made", "I am") are sung one after another, linked like words in
            // a phrase.
            var syllables = new List<EnglishSyllable>();
            foreach (var word in lyricWords) {
                var phones = words.TryGetValue(word, out var custom) ? custom : Lookup(word).phones;
                if (phones != null && phones.Any(Vowels.Contains)) {
                    var next = MarkWeakVowels(Syllabify(phones, SchwaWords.Contains(word)));
                    if (syllables.Count > 0) {
                        Link(syllables, next);
                    }
                    syllables.AddRange(next);
                }
            }
            return syllables.Count > 0 ? new Analysis(syllables, null) : null;
        }

        /// <summary>
        /// The dictionary has no stress marks, so "ah" can be a full "a" (love, but) or the weak "uh" (about).
        /// In longer words, "ah" is weak outside the first syllable ("stu-pid" = stu-pəd, "hun-dred" = hun-drəd),
        /// and in a first syllable that starts with it ("a-bout", "a-gain").
        /// </summary>
        static List<EnglishSyllable> MarkWeakVowels(List<EnglishSyllable> syllables) {
            if (syllables.Count < 2) {
                return syllables;
            }
            for (int i = 0; i < syllables.Count; i++) {
                var s = syllables[i];
                if (s.Vowel == "ah" && (i > 0 || s.Onset.Length == 0)) {
                    syllables[i] = s with { Vowel = "ax" };
                }
            }
            return syllables;
        }

        /// <summary>When lyrics are read from the blend chart (see <see cref="Blend"/>): "blends = ..." in the overrides
        /// file. Auto: every blend except common English words (<see cref="CommonWords"/>); All: every blend
        /// ("be" = be, not "bee"); Off: only marked ones ("be.", "be[be]").</summary>
        public enum BlendMode { Auto, All, Off }
        readonly BlendMode blendMode = BlendMode.Auto;

        /// <summary>Blend-shaped lyrics that are everyday English words: sung as English unless marked ("be.").</summary>
        public static readonly IReadOnlySet<string> CommonWords = new HashSet<string> {
            "a", "i", "o", "e", "u", "the", "be", "me", "we", "he", "she", "go", "no", "so", "do", "to", "who", "two",
            "hi", "oh", "ya", "yo", "ma", "pa", "la", "ha", "thru",
        };

        static readonly Dictionary<string, string[]> LetterNames = new() {
            ["a"] = new[] { "ey" }, ["e"] = new[] { "iy" }, ["i"] = new[] { "ay" }, ["o"] = new[] { "ow" }, ["u"] = new[] { "y", "uw" },
        };

        /// <summary>
        /// The consonant-vowel blend chart: consonant letters (none, one, or a cluster like bl, tr, sh, ch) + ONE vowel
        /// letter, read with pure vowels: a = a, e = e, i = i, o = o, u = u ("ba be bi bo bu", "ka ke ki ko ku",
        /// "sha she shi", "tra tre tri"). c is s before e / i ("ce ci"), else k; g is always hard; ng is n.
        /// Null if the text isn't a blend.
        /// </summary>
        public static EnglishSyllable? Blend(string text) {
            if (text.Length == 0 || text.Length > 4 || !"aeiou".Contains(text[^1])) {
                return null;
            }
            string vowelLetter = text[^1..];
            string letters = text[..^1];
            if (letters.Any(c => "aeiou".Contains(c) || c < 'a' || c > 'z')) {
                return null;
            }
            var onset = new List<string>();
            int i = 0;
            while (i < letters.Length) {
                string two = i + 1 < letters.Length ? letters.Substring(i, 2) : "";
                string? digraph = two switch {
                    "sh" => "sh", "ch" => "ch", "th" => "th", "ph" => "f", "ng" => "ng", "wh" => "w", "kn" => "n", "gh" => "g",
                    _ => null,
                };
                if (digraph != null) {
                    onset.Add(digraph);
                    i += 2;
                    continue;
                }
                char c = letters[i];
                onset.Add(c switch {
                    'c' => i + 1 == letters.Length && vowelLetter is "e" or "i" ? "s" : "k",
                    'h' => "hh", 'j' => "jh", 'q' => "k", 'x' => "s", 'y' => "y",
                    _ => c.ToString(),
                });
                i++;
            }
            if (onset.Count > 3 || onset.Any(c => !Consonants.Contains(c))) {
                return null;
            }
            string vowel = vowelLetter switch { "a" => "aa", "e" => "eh", "i" => "iy", "o" => "ao", _ => "uw" };
            return new EnglishSyllable(onset.ToArray(), vowel, Array.Empty<string>(), false);
        }

        public SungSyllable[] Compose(IEnumerable<EnglishSyllable> syllables) =>
            syllables.Select(s => Compose(s.Onset, s.Vowel, s.Coda, s.Schwa)).ToArray();

        static readonly HashSet<string> StopConsonants = new() { "t", "d", "k", "g", "p", "b" };

        /// <summary>
        /// Joins two words sung one after another (touching notes), the way singers link English:
        ///   - a final consonant moves onto a following vowel: "and I" → an-dai, "arms out" → arm-zout;
        ///   - a final t / d after another consonant is dropped before a consonant: "just you" → jus' you,
        ///     "and guess" → an' guess, "don't wanna" → don' wanna.
        /// </summary>
        public static void Link(List<EnglishSyllable> first, List<EnglishSyllable> second) {
            if (first.Count == 0 || second.Count == 0) {
                return;
            }
            var last = first[^1];
            var next = second[0];
            if (last.Coda.Length == 0) {
                return;
            }
            string final = last.Coda[^1];
            if (next.Onset.Length == 0) {
                if (final is "ng" or "r" or "hh" or "w" or "y") {
                    return;
                }
                first[^1] = last with { Coda = last.Coda[..^1] };
                second[0] = next with { Onset = new[] { final == "z" ? "s" : final } };
            } else if (last.Coda.Length >= 2 && final is "t" or "d" && !StopConsonants.Contains(last.Coda[^2])) {
                first[^1] = last with { Coda = last.Coda[..^1] };
            }
        }

        // ---------- Words and sounds ----------

        /// <summary>The English words in a lyric: accents removed ("cliché" → cliche), curly apostrophes made
        /// straight ("don’t"), split at spaces and hyphens ("self-made", "- love"), punctuation dropped. Empty for
        /// a lone "-" (an ending) or a lyric without letters.</summary>
        internal static List<string> SplitWords(string lyric) {
            var result = new List<string>();
            if (lyric.Trim() == "-") {
                return result;
            }
            var text = new StringBuilder();
            foreach (char c in lyric.Normalize(NormalizationForm.FormD)) {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) {
                    continue; // the accent of é, ï, ü...
                }
                text.Append(char.ToLowerInvariant(c) switch {
                    '’' or '‘' or 'ʼ' or '`' or '´' => "'",
                    'æ' => "ae", 'œ' => "oe", 'ß' => "ss", 'ø' => "o", 'đ' => "d", 'ł' => "l", 'ı' => "i",
                    '-' or '–' or '—' or '/' or '_' or '~' => " ",
                    char other => other.ToString(),
                });
            }
            foreach (var part in text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                var word = new string(part.Where(c => (c >= 'a' && c <= 'z') || c == '\'').ToArray()).Trim('\'');
                if (word.Any(char.IsLetter)) {
                    result.Add(word);
                }
            }
            return result;
        }

        /// <summary>A word for the user's word list (overrides file).</summary>
        static string? NormalizeWord(string lyric) {
            var split = SplitWords(lyric);
            return split.Count == 1 ? split[0] : null;
        }

        /// <summary>Sounds written in ARPAbet ("l ah v", stress digits allowed: "ah0" = schwa) or X-SAMPA ("l V v"),
        /// or null if it isn't a list of sounds.</summary>
        static string[]? ParsePhones(string text) {
            var phones = text.Trim('[', ']', ' ')
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(ToArpa)
                .ToArray();
            return phones.Length > 0 && phones.All(p => p != null) ? phones.Select(p => p!).ToArray() : null;
        }

        static string? ToArpa(string token) {
            if (Xsampa.TryGetValue(token, out var arpa)) {
                return arpa;
            }
            var lower = token.ToLowerInvariant();
            if (lower is "ah0" or "ax" or "ax0") {
                return "ax";
            }
            lower = lower.TrimEnd('0', '1', '2');
            return Vowels.Contains(lower) || Consonants.Contains(lower) ? lower : null;
        }

        /// <summary>"a>eh|a" → Mandarin finals with their glides (">" normal, ">>" fast, "~" late).</summary>
        static (string final, string? slide, Glide glide)[] ParseFinals(string spec) {
            return spec.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(SyllableSpec.Parse)
                .Select(s => (s.Main, s.SlideTo, s.Fast ? Glide.Fast : s.Late ? Glide.Late : Glide.Normal))
                .ToArray();
        }

        static (string[]? phones, bool inDictionary) Lookup(string word) {
            lock (G2pLock) {
                try {
                    g2p ??= new EnglishDictionary();
                    return (g2p.Query(word), g2p.Contains(word));
                } catch (Exception e) {
                    Serilog.Log.Warning(e, $"EN to ZH: no pronunciation for \"{word}\"");
                    return (null, false);
                }
            }
        }

        /// <summary>One vowel per syllable; consonants between two vowels go to the next syllable as far as they
        /// can start an English syllable ("ex-tra": "k s t r" → coda "k s"? no: "s t r" is an onset → "k" + "s t r").</summary>
        static List<EnglishSyllable> Syllabify(string[] phones, bool schwa) =>
            Syllabify(phones).Select(s => new EnglishSyllable(s.onset, s.vowel, s.coda, schwa)).ToList();

        static List<(string[] onset, string vowel, string[] coda)> Syllabify(string[] phones) {
            var nuclei = phones.Select((p, i) => (p, i)).Where(t => Vowels.Contains(t.p)).Select(t => t.i).ToList();
            var result = new List<(string[] onset, string vowel, string[] coda)>();
            int onsetStart = 0;
            for (int n = 0; n < nuclei.Count; n++) {
                int v = nuclei[n];
                var onset = phones[onsetStart..v];
                string[] coda;
                if (n + 1 < nuclei.Count) {
                    var between = phones[(v + 1)..nuclei[n + 1]];
                    int take = 0;
                    for (int k = Math.Min(3, between.Length); k >= 1; k--) {
                        var tail = between[^k..];
                        if (k == 1 ? tail[0] != "ng" : Onsets.Contains(string.Join(" ", tail))) {
                            take = k;
                            break;
                        }
                    }
                    coda = between[..^take];
                    onsetStart = nuclei[n + 1] - take;
                } else {
                    coda = phones[(v + 1)..];
                }
                result.Add((onset, phones[v], coda));
            }
            return result;
        }

        // ---------- One syllable → pinyin ----------

        SungSyllable Compose(string[] onset, string vowel, string[] coda, bool schwa) {
            if (schwa && vowel == "ah") {
                vowel = "ax";
            }
            var codas = coda.ToList();
            // Nasal endings Mandarin has ("-n", "-ng") join the syllable: "sing" → s + ing, "man" → man.
            string? nasal = null;
            if (codas.Count > 0 && (codas[0] == "n" || codas[0] == "ng") && Finals(vowel, codas[0]) != null) {
                nasal = codas[0];
                codas.RemoveAt(0);
            }
            // An "r" after the vowel ("car", "for") becomes a late glide into Mandarin "er" (EndGlide, below).
            bool rColoured = vowel != "er" && codas.Count > 0 && codas[0] == "r";
            if (rColoured || (vowel == "er" && codas.Count > 0 && codas[0] == "r")) {
                codas.RemoveAt(0);
            }

            // Consonants before the vowel: the last one starts the syllable; w / y after a consonant are glides
            // ("quick" k+w, "cute" k+y); "tr" / "dr" are Mandarin ch / zh; the rest are leads.
            var leads = new List<string>();
            string? medial = null;
            string main = "";
            var onsetList = onset.ToList();
            if (onsetList.Count > 0) {
                main = onsetList[^1];
                onsetList.RemoveAt(onsetList.Count - 1);
                if ((main == "w" || main == "y") && onsetList.Count > 0) {
                    medial = main;
                    main = onsetList[^1];
                    onsetList.RemoveAt(onsetList.Count - 1);
                } else if (main == "r" && onsetList.Count > 0 && onsetList[^1] is "t" or "d") {
                    main = onsetList[^1] == "t" ? "tr" : "dr";
                    onsetList.RemoveAt(onsetList.Count - 1);
                }
                leads.AddRange(onsetList.Select(LeadSyllable));
            }

            var finals = Finals(vowel, nasal) ?? Finals(vowel, null)!;
            var initials = Initials(main, vowel);
            var alternatives = new List<string>();
            if (initials.Contains(ErGlide) && medial == null) {
                // English r: Mandarin "r" is a buzzy "zh"-like sound; "er" gliding into the vowel is much closer
                // ("right" = er → ai, "red" = er → eh).
                var (final, slide, glide) = finals[0];
                string? target = glide == Glide.Fast && slide != null ? slide : Target(final);
                if (target != null && target != "er") {
                    alternatives.Add($"er>{target}");
                }
            }
            foreach (var initial in initials.Where(i => i != ErGlide)) {
                foreach (var (final, slide, glide) in finals) {
                    // The exact syllable, when Mandarin has it and it sounds right.
                    if (medial != "y" && Spell(initial, medial, final) is string spelled) {
                        alternatives.Add(WithSlide(spelled, slide, glide));
                    }
                    // Only the consonant of a Mandarin syllable (one whose vowel is close), then a vowel sample:
                    // "key" = k of "ke" + "yi", "fine" = f of "fa" + "ai". Not for finals whose own glide matters
                    // ("e>er" of "world"): that glide would be lost.
                    if (slide != null && glide != Glide.Fast) {
                        continue;
                    }
                    string? target = medial == "y" ? YTarget(final) : Target(slide ?? final);
                    if (target != null) {
                        foreach (var carrier in Carriers(initial, medial, target)) {
                            alternatives.Add(WithSlide(carrier, target, medial == "w" ? Glide.Normal : Glide.Fast));
                        }
                    }
                }
            }
            var picked = alternatives.Count > 0
                ? SyllableSpec.Pick(string.Join("|", alternatives.Distinct()), has)[0]
                : new Syllable(Target(finals[0].final) ?? "a");
            var codaNames = codas.Select(CodaName).Where(c => c != null).Select(c => c!).ToList();
            // "ts" / "dz" at the end are one Mandarin sound (c), not t + an extra "si" syllable: "it's" = yi + c.
            if (codaNames.Count >= 2 && codaNames[^2] is "t" or "d" && codaNames[^1] == "s") {
                codaNames.RemoveRange(codaNames.Count - 2, 2);
                codaNames.Add("c");
            }
            // An "r" after the vowel ("car", "air", "fire") is a late glide into Mandarin "er", after the vowel's own
            // glide: "air" = pure "eh" held, then "er" near the end.
            return new SungSyllable(picked, leads.ToArray(), codaNames.ToArray()) {
                EndGlide = rColoured && picked.Main != "er" && picked.SlideTo != "er" ? "er" : null,
            };
        }

        static string WithSlide(string syllable, string? slide, Glide glide) =>
            slide == null ? syllable : $"{syllable}{glide switch { Glide.Fast => ">>", Glide.Late => "~", _ => ">" }}{slide}";

        /// <summary>The default sound table for English vowels without a nasal ending (what "[sound] = ..." lines
        /// replace), as written in the overrides file.</summary>
        public static readonly IReadOnlyDictionary<string, string> DefaultVowels = new Dictionary<string, string> {
            ["iy"] = "i", ["ih"] = "i", ["ey"] = "ei", ["eh"] = "eh|e>>eh|ei>eh|ei|e", ["ae"] = "a>eh", ["aa"] = "a",
            ["ah"] = "a", ["ax"] = "e|a", ["ao"] = "o|ou>>o|uo", ["ow"] = "ou|o~wu", ["uh"] = "u", ["uw"] = "u",
            ["ay"] = "ai", ["aw"] = "ao", ["oy"] = "o~yi|ou~yi|uo~yi", ["er"] = "e>er|u>er",
        };

        /// <summary>Mandarin finals for an English vowel (plus a nasal ending), most natural first; each may glide
        /// into a pure vowel. Null if this vowel + nasal doesn't join into one Mandarin final.</summary>
        (string final, string? slide, Glide glide)[]? Finals(string vowel, string? nasal) {
            if (nasal == null) {
                if (vowelTable.TryGetValue(vowel, out var custom)) {
                    return custom;
                }
                return DefaultVowels.TryGetValue(vowel, out var spec) ? ParseFinals(spec) : null;
            }
            (string, string?, Glide) F(string final) => (final, null, Glide.Normal);
            return (vowel, nasal) switch {
                ("iy" or "ih", "n") => new[] { F("in") },
                ("iy" or "ih", "ng") => new[] { F("ing") },
                ("eh", "n") => new[] { F("en") },
                ("eh", "ng") => new[] { F("eng") },
                ("ae" or "aa" or "ah", "n") => new[] { F("an") },
                ("ae" or "aa" or "ah", "ng") => new[] { F("ang") },
                ("ax", "n") => new[] { F("en") },
                ("ax", "ng") => new[] { F("eng") },
                ("ao", "ng") => new[] { F("ong"), F("ang") },
                ("uh" or "uw", "n") => new[] { F("un") },
                ("uh" or "uw", "ng") => new[] { F("ong") },
                _ => null,
            };
        }

        /// <summary>Pinyin initials for an English consonant, best first (before "i" sounds, sh/ch/j use the
        /// Mandarin palatals x/q/j, which are real "i" syllables). "tr" / "dr" are Mandarin ch / zh.</summary>
        string[] Initials(string consonant, string vowel) {
            if (consonantTable.TryGetValue(consonant, out var custom)) {
                return custom;
            }
            bool iVowel = vowel is "iy" or "ih";
            return consonant switch {
                "" => new[] { "" },
                "b" => new[] { "b" }, "p" => new[] { "p" }, "m" => new[] { "m" }, "f" => new[] { "f" },
                "v" => new[] { "w", "f" }, "th" => new[] { "s", "f" }, "dh" => new[] { "d", "z" },
                "t" => new[] { "t" }, "d" => new[] { "d" }, "n" => new[] { "n" }, "l" => new[] { "l" },
                "s" => new[] { "s" }, "z" => new[] { "z", "s" },
                "sh" => iVowel ? new[] { "x", "sh" } : new[] { "sh", "x" },
                "ch" => iVowel ? new[] { "q", "ch" } : new[] { "ch", "q" },
                "jh" => iVowel ? new[] { "j", "zh" } : new[] { "zh", "j" },
                "tr" => new[] { "ch" }, "dr" => new[] { "zh" },
                "zh" => new[] { "r" },
                "k" => new[] { "k" }, "g" => new[] { "g" }, "hh" => new[] { "h" },
                "w" => new[] { "w" }, "y" => new[] { "y" }, "r" => new[] { ErGlide, "r" }, "ng" => new[] { "n" },
                _ => new[] { "" },
            };
        }

        /// <summary>Pinyin spelling of initial (+ w glide) + final, or null if Mandarin can't spell it or it would
        /// sound wrong (zi/si/shi/ri have a buzzing vowel, not "i"; ju/qu/xu/yu are "ü", not "u").</summary>
        static string? Spell(string initial, string? medial, string final) {
            if (medial == "w") {
                string? withU = final switch {
                    "a" => "ua", "o" => "uo", "ai" => "uai", "ei" => "ui", "an" => "uan", "en" => "un", "ang" => "uang",
                    _ => null,
                };
                return withU == null || initial is "" or "w" or "y" or "b" or "p" or "m" or "f" or "j" or "q" or "x"
                    ? null : initial + withU;
            }
            bool iFinal = final is "i" or "in" or "ing";
            bool uFinal = final is "u" or "un";
            if (iFinal && initial is "z" or "c" or "s" or "zh" or "ch" or "sh" or "r") {
                return null;
            }
            if (uFinal && initial is "j" or "q" or "x" or "y") {
                return null;
            }
            switch (initial) {
                case "":
                    return final switch {
                        "i" => "yi", "u" => "wu", "in" => "yin", "ing" => "ying", "un" => "wen", "ong" => null,
                        _ => final,
                    };
                case "y":
                    return final switch {
                        "i" => "yi", "in" => "yin", "ing" => "ying", "a" => "ya", "o" => "yo", "ou" => "you", "ao" => "yao",
                        "ang" => "yang", "ong" => "yong", "eh" => "ye", "e" => "ye",
                        _ => null,
                    };
                case "w":
                    return final switch {
                        "u" => "wu", "o" => "wo", "a" => "wa", "ai" => "wai", "ei" => "wei", "an" => "wan", "en" => "wen",
                        "ang" => "wang", "eng" => "weng",
                        _ => null,
                    };
                default:
                    if (final == "o" && initial is not ("b" or "p" or "m" or "f")) {
                        return null; // Mandarin spells it "uo" (with a w sound): listed separately
                    }
                    return initial + final;
            }
        }

        /// <summary>Mandarin syllables whose consonant can carry a vowel sample, those whose own vowel is closest
        /// to the target first ("fine": "fa" before "fei"), so the glide is short and clean.</summary>
        static IEnumerable<string> Carriers(string initial, string? medial, string target) {
            if (initial == "") {
                yield break;
            }
            if (medial == "w") {
                yield return initial + "u";
                yield break;
            }
            string[] order = target switch {
                "a" or "ai" or "ao" or "an" or "ang" or "ya" or "yao" or "yan" or "yang" => new[] { "a", "ai", "an", "e", "ei", "u", "ou", "o", "i" },
                "o" or "ou" or "wo" or "yo" or "you" or "yong" => new[] { "ou", "o", "uo", "u", "e", "a", "ei", "ai", "i" },
                "wu" or "wen" => new[] { "u", "ou", "o", "e", "a", "ei", "ai", "i" },
                "yi" or "yin" or "ying" => new[] { "i", "e", "ei", "a", "u", "ou", "o", "ai" },
                _ => new[] { "e", "ei", "en", "a", "u", "ou", "o", "ai", "i" },
            };
            foreach (var final in order) {
                if (Spell(initial, null, final) is string carrier) {
                    yield return carrier;
                }
            }
        }

        /// <summary>The vowel sample for a final (what a carrier glides into).</summary>
        static string? Target(string final) => final switch {
            "i" => "yi", "u" => "wu", "in" => "yin", "ing" => "ying", "un" => "wen", "ong" => null,
            _ => final,
        };

        /// <summary>The vowel sample after a "y" glide ("cute": k + "you").</summary>
        static string? YTarget(string final) => final switch {
            "i" => "yi", "u" => "you", "a" => "ya", "o" => "yo", "ou" => "you", "eh" or "e" or "ei" => "ye",
            "ao" => "yao", "an" => "yan", "ang" => "yang", "ong" => "yong", "in" => "yin", "ing" => "ying",
            _ => null,
        };

        /// <summary>A consonant in a cluster before the syllable, sung as a short syllable.</summary>
        string LeadSyllable(string consonant) {
            string spec = consonant switch {
                "p" => "pu", "b" => "bu", "t" => "te", "d" => "de", "k" => "ke", "g" => "ge", "f" or "v" => "fu",
                "th" => "si|se", "dh" => "de", "s" => "si|se", "z" => "zi|ze", "sh" => "shi|xi", "zh" => "ri",
                "ch" => "chi|qi", "jh" => "zhi|ji", "m" => "mu", "n" => "ne", "l" => "le", "r" => "er|re",
                "hh" => "he", "w" => "wu", "y" => "yi", "ng" => "en",
                _ => "e",
            };
            return SyllableSpec.Pick(spec, has)[0].Main;
        }

        /// <summary>A final consonant as a pinyin consonant name, or null if it isn't sung. English final z and
        /// "th" are sung as s (Mandarin z is "ts"), v as f.</summary>
        static string? CodaName(string consonant) => consonant switch {
            "v" => "f", "th" or "dh" or "z" => "s", "jh" => "zh", "zh" => "sh", "hh" or "w" or "y" => null,
            _ => consonant,
        };
    }
}
