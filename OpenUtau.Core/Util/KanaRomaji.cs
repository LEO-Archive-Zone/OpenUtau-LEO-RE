using System.Collections.Concurrent;
using WanaKanaNet;

namespace OpenUtau.Core.Util {
    /// <summary>
    /// Same results as <c>WanaKana.ToRomaji(text)</c> and <c>WanaKana.ToHiragana(text)</c>,
    /// without the per-call copy of the whole conversion table (see ToHiragana for that side).
    ///
    /// WanaKana-net copies its shared kana-to-romaji trie on every call when
    /// <c>CustomRomajiMapping</c> is not null, and its default is an empty
    /// dictionary, so every default call deep-copies a few thousand nodes only to
    /// add nothing. With null, the shared trie (built once, read-only afterwards)
    /// is used directly. Loading a UTAU singer converts every oto alias, so this
    /// was most of the garbage of a singer load.
    /// </summary>
    public static class KanaRomaji {
        // Read-only after creation; ToRomaji never changes the options it gets.
        static readonly WanaKanaOptions NoCustomMapping = new WanaKanaOptions {
            CustomRomajiMapping = null!,
        };

        public static string ToRomaji(string text) => WanaKana.ToRomaji(text, NoCustomMapping);

        // Romaji -> kana copies the whole romaji table on every call whatever the options
        // (KanaConverters.CreateRomajiToKanaMap clones before looking at them). Phonemizers convert
        // the same few hundred syllables over and over, so the library's own answers are kept:
        // same result by construction, the table is copied once per distinct text.
        const int MaxRemembered = 4096;
        static readonly ConcurrentDictionary<string, string> hiragana = new ConcurrentDictionary<string, string>();

        /// <summary>
        /// <c>WanaKana.ToHiragana(text)</c>, remembered per text (up to <see cref="MaxRemembered"/>
        /// texts, then forgotten all at once). Errors are not remembered: they are thrown again.
        /// </summary>
        public static string ToHiragana(string text) {
            if (hiragana.TryGetValue(text, out var result)) {
                return result;
            }
            result = WanaKana.ToHiragana(text);
            if (hiragana.Count >= MaxRemembered) {
                hiragana.Clear();
            }
            hiragana.TryAdd(text, result);
            return result;
        }
    }
}
