using OpenUtau.Plugin.JaToZh;
using System;
using System.IO;
using System.Linq;
using System.Text;
using OpenUtau.Classic;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>
    /// Made-up Chinese voicebanks in the three common styles, written to a temp folder (no audio needed):
    ///   CVVC: "- ka", "ka", "a k", "a R", a presamp.ini and a "_oM" suffix from prefix.map (like many real ones);
    ///   VCV (Tsuro / 樗儿 style): "- ka", "ang ka", "ang R";
    ///   CVV: "ka" plus tail samples "_ang", "_en2"...
    /// </summary>
    sealed class TestVoicebank : IDisposable {
        public enum Style { Cvvc, Vcv, Cvv }

        public readonly ClassicSinger Singer;
        readonly string dir;

        public TestVoicebank(Style style, string? overrides = null) {
            dir = Path.Combine(Path.GetTempPath(), $"ja-to-zh-test-{style}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            if (overrides != null) {
                File.WriteAllText(Path.Combine(dir, JaToZhPhonemizer.OverridesFileName), overrides);
            }
            File.WriteAllText(Path.Combine(dir, "character.txt"), $"name=JaToZhTest{style}\n");
            switch (style) {
                case Style.Cvvc: WriteCvvc(); break;
                case Style.Vcv: WriteVcv(); break;
                case Style.Cvv: WriteCvv(); break;
            }
            VoicebankLoader.IsTest = true;
            var voicebank = new Voicebank { File = Path.Combine(dir, "character.txt"), BasePath = Path.GetDirectoryName(dir)! };
            VoicebankLoader.LoadVoicebank(voicebank);
            Singer = new ClassicSinger(voicebank);
            Singer.EnsureLoaded();
        }

        public void Dispose() {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }

        void WriteOto(StringBuilder oto) => File.WriteAllText(Path.Combine(dir, "oto.ini"), oto.ToString());
        static void Alias(StringBuilder oto, string alias) => oto.Append($"x.wav={alias},100,60,-200,40,20\n");

        void WriteCvvc() {
            var syllables = TestSyllables.All.OrderBy(s => s).ToList();
            var noConsonant = syllables.Where(s => TestSyllables.ConsonantOf(s) == "").ToList();
            var presamp = new StringBuilder("[VERSION]\n1.6\n[VOWEL]\n");
            foreach (var group in syllables.GroupBy(TestSyllables.VowelOf)) {
                presamp.Append($"{group.Key}={group.Key}={string.Join(",", group)}=100\n");
            }
            presamp.Append("[CONSONANT]\n");
            foreach (var group in syllables.Where(s => TestSyllables.ConsonantOf(s) != "").GroupBy(TestSyllables.ConsonantOf)) {
                presamp.Append($"{group.Key}={string.Join(",", group)}=1\n");
            }
            foreach (var s in noConsonant) {
                presamp.Append($"{s}={s}=0\n");
            }
            presamp.Append("[REPLACE]\n[ENDTYPE]\n%v% R\n");
            File.WriteAllText(Path.Combine(dir, "presamp.ini"), presamp.ToString());

            var oto = new StringBuilder();
            foreach (var s in syllables) {
                Alias(oto, $"- {s}_oM");
                Alias(oto, $"{s}_oM");
            }
            var nextParts = TestSyllables.Consonants.Concat(noConsonant).ToList();
            Alias(oto, "e yi_oM"); // a vowel-to-syllable join, like real CVVC banks have
            foreach (var v in TestSyllables.Vowels) {
                Alias(oto, $"{v} R_oM");
                foreach (var c in nextParts) {
                    Alias(oto, $"{v} {c}_oM");
                }
            }
            WriteOto(oto);
            string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
            var map = new StringBuilder();
            for (int tone = 107; tone >= 24; tone--) {
                map.Append($"{names[tone % 12]}{tone / 12 - 1}\t\t_oM\n");
            }
            File.WriteAllText(Path.Combine(dir, "prefix.map"), map.ToString());
        }

        void WriteVcv() {
            var syllables = TestSyllables.All.OrderBy(s => s).ToList();
            var tails = syllables.Select(PinyinTables.VcvTail).Distinct().ToList();
            var oto = new StringBuilder();
            foreach (var s in syllables) {
                Alias(oto, $"- {s}");
                foreach (var t in tails) {
                    Alias(oto, $"{t} {s}");
                }
            }
            foreach (var t in tails) {
                Alias(oto, $"{t} R");
            }
            WriteOto(oto);
        }

        void WriteCvv() {
            var oto = new StringBuilder();
            foreach (var s in TestSyllables.All.OrderBy(s => s)) {
                Alias(oto, s);
            }
            foreach (var tail in "_vn,_ing,_ong,_an,_ou,_er,_ao,_eng,_ang,_en,_en2,_ai,_iong,_in,_ei".Split(',')) {
                Alias(oto, tail);
            }
            WriteOto(oto);
        }
    }
}
