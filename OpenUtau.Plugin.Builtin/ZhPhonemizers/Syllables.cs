using System;
using System.Linq;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>One sung pinyin syllable, optionally gliding into a pure vowel: "ke>eh" sings "ke", then
    /// slides into "eh" a little into the note (the Mandarin vowel colour fades into the target one);
    /// "ke>>yi" slides right after the consonant, so only the consonant of "ke" is heard (k + i = "ki");
    /// "ka~er" holds "ka" and glides into "er" only near the end ("car", "boy").</summary>
    public readonly record struct Syllable(string Main, string? SlideTo = null, bool Fast = false, bool Late = false) {
        public override string ToString() => SlideTo == null ? Main : $"{Main}{(Fast ? ">>" : Late ? "~" : ">")}{SlideTo}";
    }

    /// <summary>
    /// A syllable as sung in a note, with the consonants Mandarin can't attach to it:
    /// <see cref="Leads"/> are short syllables sung just before it for consonant clusters ("street": "si" before
    /// "t..."), <see cref="Codas"/> are final consonants as pinyin consonant names ("love": "f"). A coda is sung
    /// with the voicebank's vowel-to-consonant sample ("a f") when it has one, else as a short quiet syllable.
    /// </summary>
    public sealed record SungSyllable(Syllable Syllable, string[] Leads, string[] Codas) {
        public SungSyllable(Syllable syllable) : this(syllable, Array.Empty<string>(), Array.Empty<string>()) { }
        /// <summary>A second, late glide after the syllable's own one ("air": pure "eh" held, then "er" near the end).</summary>
        public string? EndGlide { get; init; }
        public override string ToString() {
            var leads = Leads.Length > 0 ? string.Join(" ", Leads.Select(l => l + "·")) + " " : "";
            var codas = Codas.Length > 0 ? " " + string.Join(" ", Codas.Select(c => "·" + c)) : "";
            return leads + Syllable + (EndGlide != null ? "~" + EndGlide : "") + codas;
        }
    }

    /// <summary>
    /// The syntax of the sound tables and overrides files:
    ///   "a|b" = a if the voicebank has it, else b;  "a b" = a then b;
    ///   "a>v" = a gliding into vowel v;  "a>>v" = only the consonant of a, then v;  "a~v" = a held, v near the end.
    /// </summary>
    public static class SyllableSpec {
        /// <summary>Picks the first alternative whose syllables (and glide vowels) the voicebank all has,
        /// or the first alternative if it has none of them.</summary>
        public static Syllable[] Pick(string spec, Func<string, bool> has) {
            var alternatives = spec.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(alt => alt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray())
                .Where(alt => alt.Length > 0)
                .ToArray();
            if (alternatives.Length == 0) {
                return Array.Empty<Syllable>();
            }
            return alternatives.FirstOrDefault(alt => alt.All(s => has(s.Main) && (s.SlideTo == null || has(s.SlideTo))))
                ?? alternatives[0];
        }

        public static Syllable Parse(string text) {
            int late = text.IndexOf('~');
            if (late > 0 && late < text.Length - 1) {
                return new Syllable(text[..late], text[(late + 1)..], Late: true);
            }
            int i = text.IndexOf('>');
            if (i <= 0) {
                return new Syllable(text.Trim('>', '~'));
            }
            bool fast = i + 1 < text.Length && text[i + 1] == '>';
            string target = text[(i + (fast ? 2 : 1))..];
            return target.Length > 0 ? new Syllable(text[..i], target, fast) : new Syllable(text[..i]);
        }
    }
}
