using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenUtau.Api;
using OpenUtau.Classic;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    /// <summary>
    /// Optional sandbox run on one of your own .ustx files (read only, never written or copied): every part whose
    /// track uses EN to ZH (or JA to ZH) is phonemized with the first voicebank of JA_TO_ZH_VOICEBANK, grouping
    /// notes and neighbours exactly as OpenUtau's phonemizer runner does. It reports how each note starts
    /// (smooth join, consonant transition, plain syllable, phrase restart), missing samples and unconverted
    /// lyrics. Set ZH_SANDBOX_USTX to the file; ZH_SANDBOX_OUT (optional) gets a per-note listing.
    /// </summary>
    public class UstxSandboxTest {
        readonly ITestOutputHelper output;
        public UstxSandboxTest(ITestOutputHelper output) { this.output = output; }

        static readonly Regex HintPattern = new(@"\[(.*)\]");

        [Fact]
        public void PhonemizesAUserProject() {
            var file = Environment.GetEnvironmentVariable("ZH_SANDBOX_USTX");
            var banks = Environment.GetEnvironmentVariable("JA_TO_ZH_VOICEBANK");
            Assert.SkipUnless(!string.IsNullOrEmpty(file) && !string.IsNullOrEmpty(banks), "ZH_SANDBOX_USTX / JA_TO_ZH_VOICEBANK not set");
            var project = Yaml.DefaultDeserializer.Deserialize<UProject>(File.ReadAllText(file!, Encoding.UTF8));
            Ustx.AddDefaultExpressions(project);
            var timeAxis = new TimeAxis();
            timeAxis.BuildSegments(project);

            VoicebankLoader.IsTest = true;
            var folder = banks!.Split(';')[0];
            var voicebank = new Voicebank { File = Path.Combine(folder, "character.txt"), BasePath = Path.GetDirectoryName(folder)! };
            VoicebankLoader.LoadVoicebank(voicebank);
            var singer = new ClassicSinger(voicebank);
            singer.EnsureLoaded();

            var listing = new StringBuilder();
            var starts = new Dictionary<string, int>();
            var missing = new SortedDictionary<string, int>();
            var unconverted = new SortedDictionary<string, int>();
            var blends = new SortedDictionary<string, int>();
            int groupsTotal = 0;
            for (int t = 0; t < project.tracks.Count; t++) {
                var track = project.tracks[t];
                Phonemizer? phonemizer = track.phonemizer switch {
                    var p when p != null && p.EndsWith(".EnToZhPhonemizer") => new EnToZhPhonemizer(),
                    var p when p != null && p.EndsWith(".JaToZhPhonemizer") => new OpenUtau.Plugin.JaToZh.JaToZhPhonemizer(),
                    _ => null,
                };
                if (phonemizer == null) {
                    continue;
                }
                foreach (var part in project.voiceParts!.Where(p => p.trackNo == t)) {
                    var notes = part.notes.OrderBy(n => n.position).ToList();
                    if (notes.Count == 0) {
                        continue;
                    }
                    // Notes → phonemizer notes; "+" notes extend the group before (as UPart does).
                    var groups = new List<List<Phonemizer.Note>>();
                    foreach (var n in notes) {
                        string hint = "";
                        string lyric = HintPattern.Replace(n.lyric, m => { hint = m.Groups[1].Value; return ""; }).Trim();
                        var pn = new Phonemizer.Note {
                            lyric = lyric, phoneticHint = hint.Trim(), tone = n.tone,
                            position = part.position + n.position, duration = n.duration,
                            phonemeAttributes = Array.Empty<Phonemizer.PhonemeAttributes>(),
                        };
                        if (lyric.StartsWith('+') && groups.Count > 0) {
                            groups[^1].Add(pn);
                        } else {
                            groups.Add(new List<Phonemizer.Note> { pn });
                        }
                    }
                    var arrays = groups.Select(g => g.ToArray()).ToArray();
                    phonemizer.SetSinger(singer);
                    phonemizer.SetTiming(timeAxis);
                    phonemizer.SetUp(arrays, project, track);
                    listing.AppendLine($"=== track {t}, part at {part.position}");
                    for (int i = 0; i < arrays.Length; i++) {
                        // Neighbours as in OpenUtau's PhonemizerRunner: the notes touch (or overlap).
                        bool prevIsNeighbour = i > 0 && arrays[i - 1][^1].position + arrays[i - 1][^1].duration >= arrays[i][0].position;
                        bool nextIsNeighbour = i + 1 < arrays.Length && arrays[i][^1].position + arrays[i][^1].duration >= arrays[i + 1][0].position;
                        var result = phonemizer.Process(arrays[i],
                            i > 0 ? arrays[i - 1][0] : null,
                            i + 1 < arrays.Length ? arrays[i + 1][0] : null,
                            prevIsNeighbour ? arrays[i - 1][0] : null,
                            nextIsNeighbour ? arrays[i + 1][0] : null,
                            prevIsNeighbour ? arrays[i - 1] : Array.Empty<Phonemizer.Note>());
                        groupsTotal++;
                        var phonemes = result.phonemes;
                        string kind = StartKind(phonemes, prevIsNeighbour);
                        starts[kind] = starts.GetValueOrDefault(kind) + 1;
                        foreach (var p in phonemes.Where(p => !singer.TryGetOto(p.phoneme, out _))) {
                            missing[p.phoneme] = missing.GetValueOrDefault(p.phoneme) + 1;
                        }
                        var lyric = arrays[i][0].lyric;
                        var lowered = lyric.Trim().ToLowerInvariant();
                        if (phonemizer is EnToZhPhonemizer && EnToPinyin.Blend(lowered) != null && !EnToPinyin.CommonWords.Contains(lowered)) {
                            blends[lowered] = blends.GetValueOrDefault(lowered) + 1;
                        }
                        if (phonemes.Length == 1 && phonemes[0].phoneme == lyric && lyric != "R" && lyric != "-") {
                            unconverted[lyric] = unconverted.GetValueOrDefault(lyric) + 1;
                        }
                        int dur = arrays[i].Sum(n => n.duration);
                        listing.AppendLine($"{arrays[i][0].position,7} {dur,5} {(prevIsNeighbour ? "~" : " ")} {lyric,-14} {kind,-10} " +
                            string.Join(" | ", phonemes.Select(p => $"{p.phoneme}@{p.position}")));
                    }
                }
            }
            var outFile = Environment.GetEnvironmentVariable("ZH_SANDBOX_OUT");
            if (!string.IsNullOrEmpty(outFile)) {
                File.WriteAllText(outFile, listing.ToString(), Encoding.UTF8);
            }
            output.WriteLine($"{groupsTotal} notes/words. Starts: " + string.Join(", ", starts.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            output.WriteLine($"missing samples: {missing.Count} " + string.Join(", ", missing.Take(20).Select(k => $"{k.Key}×{k.Value}")));
            output.WriteLine($"sung as typed (not converted): {unconverted.Count} " + string.Join(", ", unconverted.Take(30).Select(k => $"{k.Key}×{k.Value}")));
            output.WriteLine($"read from the blend chart: {blends.Values.Sum()} lyrics " + string.Join(", ", blends.Select(k => $"{k.Key}×{k.Value}")));
        }

        /// <summary>How a note starts: after a rest ("start"), or joined to the note before: "joined" (one
        /// joined sample), "vc+cv" (consonant transition + syllable), "plain" (a syllable with no transition),
        /// "restart" (a phrase-start sample although the notes touch), "lead" (cluster syllable first).</summary>
        static string StartKind(Phonemizer.Phoneme[] phonemes, bool prevIsNeighbour) {
            if (phonemes.Length == 0) {
                return "silent";
            }
            var first = phonemes.OrderBy(p => p.position).First();
            if (!prevIsNeighbour) {
                return "start";
            }
            if (first.phoneme.StartsWith("- ")) {
                return "restart";
            }
            if (first.position < 0 && phonemes.Length > 1 && !first.phoneme.Contains(' ')) {
                return "lead";
            }
            if (first.phoneme.Contains(' ')) {
                return first.position < 0 ? "vc+cv" : "joined";
            }
            return "plain";
        }
    }
}
