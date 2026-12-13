using OpenUtau.Plugin.JaToZh;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Classic;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>
    /// Optional check against a real Chinese CVVC voicebank on your PC (never committed): every Japanese
    /// sound, at low/mid/high pitch and in every voice colour, must only ask for samples the voicebank has.
    /// Set JA_TO_ZH_VOICEBANK to the folder that holds the voicebank's character.txt and oto.ini.
    /// Only the voicebank's text files are read (OpenUtau's test mode doesn't open the audio).
    /// </summary>
    public class RealVoicebankTest {
        readonly ITestOutputHelper output;
        public RealVoicebankTest(ITestOutputHelper output) { this.output = output; }

        /// <summary>JA_TO_ZH_VOICEBANK can list several folders separated by ";".</summary>
        public static TheoryData<string> Folders() {
            var data = new TheoryData<string>();
            foreach (var f in (Environment.GetEnvironmentVariable("JA_TO_ZH_VOICEBANK") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
                data.Add(f);
            }
            if (data.Count == 0) {
                data.Add("");
            }
            return data;
        }

        /// <summary>Prints what a short phrase becomes on the voicebank (for a quick look; no assertions).</summary>
        [Theory]
        [MemberData(nameof(Folders))]
        public void ShowsAPhrase(string folder) {
            Assert.SkipUnless(folder != "", "JA_TO_ZH_VOICEBANK is not set");
            var singer = Load(folder);
            var notes = new[] { ("き", 240), ("ひ", 240), ("ひょ", 240), ("ふ", 240), ("は", 240), ("ひん", 480) };
            var phonemes = Phonemize.RunPhonemes(singer, notes);
            output.WriteLine($"{singer.Name}: " + string.Join(" | ", phonemes.Select(p => $"{p.phoneme}@{p.position}")));
        }

        static readonly string[] EnglishWords = (
            "love you the star dream night sing song and heart think world quick cat key see she me day go time light " +
            "right water sweet street string strong spring smile blue green free tree three thank this that with sky " +
            "fly cry hello baby always never forever together heaven fire rain snow ocean dance feel find home phone " +
            "voice yes just little shadow tonight goodbye wonderful promise memory remember believe angel crazy " +
            "everything nothing someone red rose rock read around carry rain cliché don’t self-made").Split(' ');

        [Theory]
        [MemberData(nameof(Folders))]
        public void EveryEnglishWordUsesExistingSamples(string folder) {
            Assert.SkipUnless(folder != "", "JA_TO_ZH_VOICEBANK is not set");
            var singer = Load(folder);
            var colors = new List<string?> { null };
            colors.AddRange(singer.Subbanks.Select(s => s.Color).Where(c => !string.IsNullOrEmpty(c)).Distinct());
            var missing = new SortedDictionary<string, string>();
            int checkedAliases = 0;
            foreach (var color in colors) {
                foreach (var tone in new[] { 50, 62, 74 }) {
                    foreach (var word in EnglishWords) {
                        // The word alone, between words, and spread over extension notes (one per syllable).
                        var phrases = new[] {
                            new[] { (word, 480) },
                            new[] { ("I", 240), (word, 480), ("you", 480) },
                            new[] { (word, 240), ("+", 240), ("+", 240), ("+", 240) },
                        };
                        foreach (var phrase in phrases) {
                            foreach (var alias in Phonemize.RunEnglish(singer, phrase, tone, color)) {
                                checkedAliases++;
                                if (!singer.TryGetOto(alias, out _)) {
                                    missing.TryAdd(alias, $"{string.Join(" ", phrase.Select(n => n.Item1))} (tone {tone}, colour {color ?? "default"})");
                                }
                            }
                        }
                    }
                }
            }
            output.WriteLine($"{singer.Name} English: {EnglishWords.Length} words, {checkedAliases} samples checked, {missing.Count} missing");
            foreach (var (alias, where) in missing.Take(40)) {
                output.WriteLine($"  missing \"{alias}\" in {where}");
            }
            Assert.Empty(missing);
        }

        [Theory]
        [MemberData(nameof(Folders))]
        public void EveryBlendChartSyllableUsesExistingSamples(string folder) {
            Assert.SkipUnless(folder != "", "JA_TO_ZH_VOICEBANK is not set");
            var singer = Load(folder);
            var onsets = "b c d f g h j k l m n p q r s t v w x y z sh ch th ph ng bl br cl cr dr fl fr gl gr pl pr sl sm sn sp st sw tr tw".Split(' ');
            var chart = onsets.SelectMany(c => "aeiou".Select(v => $"{c}{v}.")).Concat("aeiou".Select(v => $"{v}.")).ToList();
            var missing = new SortedDictionary<string, string>();
            int checkedAliases = 0;
            foreach (var tone in new[] { 50, 62, 74 }) {
                foreach (var syllable in chart) {
                    foreach (var phrase in new[] { new[] { (syllable, 480) }, new[] { ("ba.", 240), (syllable, 480), ("bo.", 480) } }) {
                        foreach (var alias in Phonemize.RunEnglish(singer, phrase, tone)) {
                            checkedAliases++;
                            if (!singer.TryGetOto(alias, out _)) {
                                missing.TryAdd(alias, $"{string.Join(" ", phrase.Select(n => n.Item1))} (tone {tone})");
                            }
                        }
                    }
                }
            }
            output.WriteLine($"{singer.Name} blend chart: {chart.Count} syllables, {checkedAliases} samples checked, {missing.Count} missing");
            foreach (var (alias, where) in missing.Take(40)) {
                output.WriteLine($"  missing \"{alias}\" in {where}");
            }
            Assert.Empty(missing);
        }

        [Theory]
        [MemberData(nameof(Folders))]
        public void ShowsAnEnglishPhrase(string folder) {
            Assert.SkipUnless(folder != "", "JA_TO_ZH_VOICEBANK is not set");
            var singer = Load(folder);
            var notes = new[] { ("I", 240), ("love", 480), ("you", 480), ("right", 480), ("dream", 480), ("tree", 480), ("cliché", 480) };
            var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), singer, notes);
            output.WriteLine($"{singer.Name}: " + string.Join(" | ", phonemes.Select(p => $"{p.phoneme}@{p.position}")));
        }

        /// <summary>Prints each word of ZH_WORDS (space-separated) as sung on the voicebank, with its English sounds.</summary>
        [Theory]
        [MemberData(nameof(Folders))]
        public void ShowsWords(string folder) {
            var list = Environment.GetEnvironmentVariable("ZH_WORDS");
            Assert.SkipUnless(folder != "" && !string.IsNullOrEmpty(list), "JA_TO_ZH_VOICEBANK / ZH_WORDS not set");
            var singer = Load(folder);
            var dict = new EnToPinyin.EnglishDictionary();
            foreach (var word in list!.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                var phonemes = Phonemize.RunPhonemes(new EnToZhPhonemizer(), singer, new[] { (word, 480) });
                output.WriteLine($"{word,-10} [{string.Join(" ", dict.Query(word.ToLowerInvariant()) ?? Array.Empty<string>())}]  →  " +
                    string.Join(" | ", phonemes.Select(p => $"{p.phoneme}@{p.position}")));
            }
        }

        static ClassicSinger Load(string folder) {
            VoicebankLoader.IsTest = true;
            var voicebank = new Voicebank { File = Path.Combine(folder, "character.txt"), BasePath = Path.GetDirectoryName(folder)! };
            VoicebankLoader.LoadVoicebank(voicebank);
            var singer = new ClassicSinger(voicebank);
            singer.EnsureLoaded();
            return singer;
        }

        [Theory]
        [MemberData(nameof(Folders))]
        public void EveryJapaneseSoundUsesExistingSamples(string folder) {
            Assert.SkipUnless(folder != "", "JA_TO_ZH_VOICEBANK is not set");
            var singer = Load(folder);

            var colors = new List<string?> { null };
            colors.AddRange(singer.Subbanks.Select(s => s.Color).Where(c => !string.IsNullOrEmpty(c)).Distinct());
            var moras = JaToPinyin.DefaultTable.Keys.ToList();
            var missing = new SortedDictionary<string, string>();
            int checkedAliases = 0;
            foreach (var color in colors) {
                foreach (var tone in new[] { 50, 62, 74 }) {
                    foreach (var mora in moras) {
                        // Alone (start + ending), after a vowel (consonant transition), and with ー / っ / ん.
                        var phrases = new[] {
                            new[] { mora },
                            new[] { mora + "n" },
                            new[] { "a", mora, "a" },
                            new[] { "o", mora, "ー" },
                            new[] { mora, "っ" },
                            new[] { mora, "ん" },
                        };
                        foreach (var phrase in phrases) {
                            foreach (var alias in Phonemize.Run(singer, phrase, tone, color)) {
                                checkedAliases++;
                                if (!singer.TryGetOto(alias, out _)) {
                                    missing.TryAdd(alias, $"{string.Join(" ", phrase)} (tone {tone}, colour {color ?? "default"})");
                                }
                            }
                        }
                    }
                }
            }
            output.WriteLine($"{singer.Name}: colours [{string.Join(", ", colors.Select(c => c ?? "default"))}], {checkedAliases} samples checked, {missing.Count} missing");
            foreach (var (alias, where) in missing.Take(40)) {
                output.WriteLine($"  missing \"{alias}\" in {where}");
            }
            Assert.Empty(missing);
        }
    }
}
