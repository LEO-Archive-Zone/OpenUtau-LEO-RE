using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Classic;
using OpenUtau.Core.Ustx;
using Serilog;

namespace OpenUtau.Plugin.ZhPhonemizers {
    /// <summary>
    /// The engine shared by the "X to ZH" phonemizers: sings pinyin syllables with a Chinese (Mandarin) UTAU
    /// voicebank of any common style (VCV, CVVC, CV/CVV). Subclasses only turn lyrics into
    /// <see cref="SungSyllable"/>s; everything about samples, timing and smoothness is here.
    ///
    /// For every syllable the first kind of sample the voicebank has is used:
    ///   1. a joined sample from the previous sound: "ang ke" (VCV), or a vowel-to-vowel join like "ei en";
    ///   2. a consonant transition plus the syllable: "a k" + "ke" (CVVC, as OpenUtau's ZH CVVC phonemizer);
    ///   3. the syllable alone: "ke" (CV), plus a CVV tail sample like "_ang" on long notes (as ZH CVV).
    /// Phrase starts use "- ke" and phrase ends "a R" when the voicebank has them.
    ///
    /// Credits: the CVVC timing and presamp.ini reading are adapted from OpenUtau's ChineseCVVCPhonemizer, and
    /// the VCV tail table from OpenUtau's ChineseVCVPhonemizer (Tsuro / 樗儿 style Chinese VCV, by 樗儿).
    /// OpenUtau: https://github.com/stakira/OpenUtau, MIT License, Copyright (c) 2014 StAkira.
    /// </summary>
    public abstract class ZhSamplePhonemizer : Phonemizer {
        /// <summary>Notes shorter than this (ticks) don't glide into the pure vowel: there's no time.</summary>
        public const int SlideMinTicks = 120;
        /// <summary>The same for fast glides ("ke>>yi"), which only keep the consonant.</summary>
        public const int FastSlideMinTicks = 60;
        /// <summary>Notes shorter than this (ticks) get no CVV tail sample.</summary>
        public const int TailMinTicks = 240;
        /// <summary>Default consonant velocity for Mandarin aspirated consonants (k, t, p, q, c, ch): above 100
        /// shortens the strong Mandarin puff of air. Change it with "vel = ..." in the overrides file.</summary>
        public const int DefaultAspiratedVelocity = 150;
        /// <summary>Extra velocity before an "i"/"y" sound (k + yi): there the puff of air turns into a hiss
        /// that sounds like "shi".</summary>
        public const int PalatalVelocityBoost = 40;
        /// <summary>Length (ticks) of each cluster consonant sung before a syllable ("s" of "street").</summary>
        public const int LeadTicks = 45;
        /// <summary>Longest a final consonant takes at the end of a syllable (ticks).</summary>
        public const int CodaMaxTicks = 80;
        /// <summary>Longest a final stop (t, d, k, g, p, b) takes: its closure is silent.</summary>
        public const int StopCodaMaxTicks = 45;
        /// <summary>Volume of the short extra syllables that stand in for final consonants ("love" → "fu").</summary>
        public const int ShortSyllableVolume = 70;
        /// <summary>End-sound prefix for "ended on a final consonant" (followed by the syllable that stands in
        /// for it on voicebanks without consonant samples): "~fu".</summary>
        const string AfterCoda = "~";

        private readonly Dictionary<string, string> presampVowel = new();
        private readonly Dictionary<string, string> presampConsonant = new();
        private readonly Dictionary<string, string> replace = new();
        private USinger? singer;
        private int aspiratedVelocity = DefaultAspiratedVelocity;
        /// <summary>Planned syllables of each note in the part, by note position (filled in SetUp);
        /// null = the lyric isn't in this phonemizer's language and is used as it is.</summary>
        protected readonly Dictionary<int, SungSyllable[]?> plans = new();

        /// <summary>Name of the overrides file, read next to the plugin and in the voicebank folder.</summary>
        protected abstract string OverridesFile { get; }
        /// <summary>The voicebank changed: rebuild the converter with this availability check and overrides.</summary>
        protected abstract void OnSingerChanged(Func<string, bool> has, List<KeyValuePair<string, string>> overrides);
        /// <summary>Converts the lyrics of a whole part into <see cref="plans"/>.</summary>
        protected abstract void PlanPart(Note[][] groups);
        /// <summary>Converts one note when it wasn't planned in SetUp; null = use the lyric as it is.</summary>
        protected abstract SungSyllable[]? PlanNote(Note note);

        public override void SetSinger(USinger singer) {
            if (this.singer == singer) {
                return;
            }
            this.singer = singer;
            presampVowel.Clear();
            presampConsonant.Clear();
            replace.Clear();
            aspiratedVelocity = DefaultAspiratedVelocity;
            if (this.singer == null) {
                OnSingerChanged(_ => true, new List<KeyValuePair<string, string>>());
                return;
            }
            LoadPresamp(singer);
            var overrides = LoadOverrides(singer);
            foreach (var (key, value) in overrides) {
                if (key.Equals("vel", StringComparison.OrdinalIgnoreCase) && int.TryParse(value, out int vel)) {
                    aspiratedVelocity = Math.Clamp(vel, 0, 200);
                }
            }
            OnSingerChanged(Has, overrides);
        }

        public override void SetUp(Note[][] groups, UProject project, UTrack track) {
            base.SetUp(groups, project, track);
            plans.Clear();
            PlanPart(groups);
        }

        public override Result Process(Note[] notes, Note? prev, Note? next, Note? prevNeighbour, Note? nextNeighbour, Note[] prevNeighbours) {
            var note = notes[0];
            var plan = Plan(note, out bool converted);
            int totalDuration = notes.Sum(n => n.duration);
            string? prevEnd = null;
            if (prevNeighbour is Note before) {
                prevEnd = EndSound(Plan(before, out _), note.position - before.position);
            }

            var first = plan[0];
            string firstMain = Replace(first.Syllable.Main);
            if (plan.Length == 1 && first.Syllable.SlideTo == null && first.Leads.Length == 0 && first.Codas.Length == 0
                && (firstMain == "-" || firstMain.ToLowerInvariant() == "r")) {
                // An ending on its own note ("R", "-", or っ). Voicebanks without ending samples (CV) stay silent.
                // After a final consonant the sound has already ended: nothing more to add.
                var stop = prevEnd?.StartsWith(AfterCoda) == true ? null : FindEnding(prevEnd ?? "-", note, 0);
                return stop != null ? MakeSimpleResult(stop) : new Result { phonemes = Array.Empty<Phoneme>() };
            }

            var phonemes = new List<Phoneme>();
            int[] starts = SyllableStarts(notes, plan, totalDuration);
            string current = "-";
            bool endedWithCoda = false;
            for (int i = 0; i < plan.Length; i++) {
                var sung = plan[i];
                var syllable = sung.Syllable;
                string main = Replace(syllable.Main);
                int start = starts[i];
                int end = i + 1 < plan.Length ? starts[i + 1] : totalDuration;
                int segment = end - start;
                bool beforeY = syllable.Fast && syllable.SlideTo?.StartsWith('y') == true;

                bool continuesVowel = sung.Leads.Length == 0 && PinyinTables.Initial(main) is "" or "y" or "w";
                if (i == 0 || i < notes.Length || !continuesVowel) {
                    // A syllable that starts a note: from the previous note, or from the previous syllable of the word
                    // (on an extension note). A further syllable with its own consonant inside the same note
                    // ("hun-dred" on one note) starts the same way, with its consonant transition.
                    string? from = i == 0 ? prevEnd
                        : endedWithCoda ? AfterCoda + Replace(SyllableSpec.Pick(CodaSyllable(plan[i - 1].Codas[^1]), Has).FirstOrDefault().Main ?? plan[i - 1].Codas[^1])
                        : current;
                    Note? fromNote = i == 0 ? prevNeighbour : null;
                    int? prevSegment = i == 0 ? null : start - starts[i - 1];
                    from = AddLeads(phonemes, note, sung.Leads, from, start, converted);
                    AddStart(phonemes, notes, main, from, fromNote, start, prevSegment, allowVc: sung.Leads.Length == 0);
                    if (converted) {
                        SoftenAspiration(phonemes, phonemes.Count - 1, main, beforeY);
                    }
                } else {
                    // A further syllable inside the same note (にゃ → ni + ya).
                    AddJoined(phonemes, note, current, main, start, requireFound: false);
                }
                current = main;

                // Glide into the pure vowel ("ke" → "eh") when there's time and the voicebank can. A fast glide into
                // a "y" sound uses the plain vowel sample ("yi"): a join like "e yi" is recorded as e → y, and
                // squeezed after the consonant only its hissy "y" is left.
                bool slid = false;
                if (syllable.SlideTo != null && segment >= (syllable.Fast ? FastSlideMinTicks : SlideMinTicks)) {
                    string target = Replace(syllable.SlideTo);
                    int slideAt = SlidePosition(segment, syllable.Fast, syllable.Late);
                    if (sung.Codas.Length > 0) {
                        slideAt = Math.Max(Math.Min(slideAt, segment - CodaLength(sung.Codas, segment) - 30), Math.Min(slideAt, 40));
                    }
                    if (AddJoined(phonemes, note, current, target, start + slideAt,
                            requireFound: true, preferPlain: beforeY)) {
                        current = target;
                        slid = true;
                    }
                }

                // A second, late glide ("air": "eh" held, then "er" near the end).
                if (sung.EndGlide != null && segment >= SlideMinTicks) {
                    int lateAt = SlidePosition(segment, false, true);
                    if (sung.Codas.Length > 0) {
                        lateAt = Math.Min(lateAt, segment - CodaLength(sung.Codas, segment) - 30);
                    }
                    if (slid) {
                        lateAt = Math.Max(lateAt, SlidePosition(segment, syllable.Fast, syllable.Late) + 40);
                    }
                    string glide = Replace(sung.EndGlide);
                    if (lateAt < segment && AddJoined(phonemes, note, current, glide, start + lateAt, requireFound: true)) {
                        current = glide;
                        slid = true;
                    }
                }

                endedWithCoda = false;
                if (sung.Codas.Length > 0) {
                    AddCodas(phonemes, note, current, sung.Codas, start, end, converted);
                    endedWithCoda = true;
                } else if (!slid && segment >= TailMinTicks) {
                    // CVV voicebanks: the tail sample ("_ang") closes long syllables. For converted lyrics only
                    // nasal tails: "_ei", "_ou", "_ao" would add back the Mandarin glide.
                    foreach (var tail in PinyinTables.CvvTails(current).Where(t => !converted || PinyinTables.IsNasalTail(t))) {
                        if (TryOto(tail, note, phonemes.Count, out var tailOto)) {
                            phonemes.Add(new Phoneme { phoneme = tailOto.Alias, position = end - Math.Min(120, segment / 3) });
                            break;
                        }
                    }
                }
            }

            if (nextNeighbour == null && !endedWithCoda) {
                var ending = FindEnding(current, note, phonemes.Count);
                if (ending != null) {
                    phonemes.Add(new Phoneme { phoneme = ending, position = totalDuration - Math.Min(totalDuration / 6, 60) });
                }
            }
            return new Result { phonemes = phonemes.ToArray() };
        }

        /// <summary>Where each syllable starts (ticks from the note start). The syllables of a word go on the
        /// note and its extension notes ("+"), one each; more syllables than notes share the last note.</summary>
        static int[] SyllableStarts(Note[] notes, SungSyllable[] plan, int totalDuration) {
            var starts = new int[plan.Length];
            int onOwnNotes = Math.Min(notes.Length, plan.Length);
            for (int i = 0; i < onOwnNotes; i++) {
                starts[i] = notes[i].position - notes[0].position;
            }
            int lastStart = starts[onOwnNotes - 1];
            int lastLength = totalDuration - lastStart;
            int inLastNote = plan.Length - onOwnNotes + 1;
            for (int k = 1; k < inLastNote; k++) {
                int i = onOwnNotes - 1 + k;
                string before = plan[i - 1].Syllable.Main;
                bool glide = inLastNote == 2 && before.EndsWith('i') && plan[i].Syllable.Main.StartsWith('y');
                starts[i] = lastStart + (glide ? Math.Min(60, lastLength / 4) : lastLength * k / inLastNote);
            }
            return starts;
        }

        // ---------- The sample choices ----------

        /// <summary>The start of a syllable: joined sample, else consonant transition + syllable, else the
        /// syllable. Positions are relative to the note start; the syllable starts at "offset".</summary>
        void AddStart(List<Phoneme> phonemes, Note[] notes, string syllable, string? prevEnd, Note? prevNeighbour,
                int offset, int? prevSegment, bool allowVc) {
            var note = notes[0];
            if (prevEnd != null && prevEnd.StartsWith(AfterCoda)) {
                // The previous word ended on a consonant: carry on mid-phrase with the plain syllable (CVVC, CV),
                // or joined from the short vowel that stood in for that consonant (VCV: "u ye" after "a fu").
                // A phrase-start sample ("- ye") would add an attack, a small break.
                string codaSyllable = prevEnd[AfterCoda.Length..];
                var candidates = new List<string> { syllable };
                candidates.AddRange(VowelNames(codaSyllable).Select(v => $"{v} {syllable}"));
                candidates.Add($"- {syllable}");
                foreach (var candidate in candidates) {
                    if (TryOto(candidate, note, phonemes.Count, out var oto)) {
                        phonemes.Add(new Phoneme { phoneme = oto.Alias, position = offset });
                        return;
                    }
                }
                phonemes.Add(new Phoneme { phoneme = syllable, position = offset });
                return;
            }
            var prevVowels = prevEnd == null ? new List<string>() : VowelNames(prevEnd);
            bool phraseStart = prevEnd == null || prevEnd == "-" || prevEnd.ToLowerInvariant() == "r" || prevVowels.Count == 0;

            if (phraseStart) {
                if (TryOto($"- {syllable}", note, phonemes.Count, out var startOto)) {
                    phonemes.Add(new Phoneme { phoneme = startOto.Alias, position = offset });
                    return;
                }
                prevVowels = new List<string> { "-" };
            } else {
                // 1. Joined sample: "ang ke" (VCV), "ei en" (vowel to vowel), "* ke".
                foreach (var v in prevVowels.Append("*")) {
                    if (TryOto($"{v} {syllable}", note, phonemes.Count, out var joined)) {
                        phonemes.Add(new Phoneme { phoneme = joined.Alias, position = offset });
                        return;
                    }
                }
            }

            // 2. Consonant transition + syllable: "a k" + "ke" (CVVC).
            TryOto(syllable, note, phonemes.Count + 1, out var cvOto);
            string cvAlias = cvOto?.Alias ?? (TryOto(syllable, note, phonemes.Count, out var plain) ? plain.Alias : syllable);
            if (allowVc) {
                int vcTone = prevNeighbour?.tone ?? note.tone;
                foreach (var v in prevVowels) {
                    foreach (var c in ConsonantNames(syllable)) {
                        if (TryOto($"{v} {c}", note, phonemes.Count, out var vcOto, vcTone)) {
                            int vcLen = VcLength(notes, cvOto, prevNeighbour, prevSegment);
                            phonemes.Add(new Phoneme { phoneme = vcOto.Alias, position = offset - vcLen });
                            phonemes.Add(new Phoneme { phoneme = cvAlias, position = offset });
                            return;
                        }
                    }
                }
            }

            // 3. The syllable alone (CV).
            phonemes.Add(new Phoneme { phoneme = cvAlias, position = offset });
        }

        /// <summary>Cluster consonants sung as short syllables just before a syllable ("street": "si", then
        /// "te" for t, then the syllable). Returns the sound the syllable then starts from.</summary>
        string? AddLeads(List<Phoneme> phonemes, Note note, string[] leads, string? from, int start, bool converted) {
            for (int k = 0; k < leads.Length; k++) {
                string lead = Replace(leads[k]);
                int position = start - LeadTicks * (leads.Length - k);
                bool phraseStart = from == null || from == "-";
                string? vowelFrom = from == null || from == "-" ? null : from.StartsWith(AfterCoda) ? from[AfterCoda.Length..] : from;
                var fromVowels = vowelFrom == null ? new List<string>() : VowelNames(vowelFrom);
                // Phrase start: "- si". Mid-phrase: joined ("a si"), else plain ("si"); "- si" only as a last resort.
                var candidates = phraseStart
                    ? new[] { $"- {lead}", lead }
                    : fromVowels.Select(v => $"{v} {lead}").Append(lead).Append($"- {lead}");
                string alias = lead;
                bool found = false;
                foreach (var candidate in candidates) {
                    if (TryOto(candidate, note, phonemes.Count, out var oto)) {
                        alias = oto.Alias;
                        found = true;
                        break;
                    }
                }
                if (!found && TryOto(lead, note, phonemes.Count, out var plainOto)) {
                    alias = plainOto.Alias;
                }
                phonemes.Add(new Phoneme { phoneme = alias, position = position });
                if (converted) {
                    SoftenAspiration(phonemes, phonemes.Count - 1, lead, false);
                }
                from = lead;
            }
            return from;
        }

        /// <summary>Final consonants at the end of a syllable: the voicebank's vowel-to-consonant sample
        /// ("a f") when it has one, else a short quiet syllable ("fu").</summary>
        void AddCodas(List<Phoneme> phonemes, Note note, string current, string[] codas, int start, int end, bool converted) {
            int segment = end - start;
            int codaLength = CodaLength(codas, segment);
            int first = end - codaLength;
            for (int k = 0; k < codas.Length; k++) {
                int position = first + codaLength * k / codas.Length;
                string coda = codas[k];
                if (k == 0) {
                    bool added = false;
                    foreach (var v in VowelNames(current)) {
                        foreach (var c in CodaVcNames(coda)) {
                            if (TryOto($"{v} {c}", note, phonemes.Count, out var vc)) {
                                phonemes.Add(new Phoneme { phoneme = vc.Alias, position = position });
                                added = true;
                                break;
                            }
                        }
                        if (added) {
                            break;
                        }
                    }
                    if (added) {
                        continue;
                    }
                }
                var stand = SyllableSpec.Pick(CodaSyllable(coda), Has).FirstOrDefault();
                string name = Replace(stand.Main ?? coda);
                // Joined from the vowel ("a fu", VCV), or a start sample, or the plain syllable.
                string alias = name;
                var fromVowels = k == 0 ? VowelNames(current) : new List<string>();
                foreach (var candidate in fromVowels.Select(v => $"{v} {name}").Append(name).Append($"- {name}")) {
                    if (TryOto(candidate, note, phonemes.Count, out var oto)) {
                        alias = oto.Alias;
                        break;
                    }
                }
                phonemes.Add(new Phoneme {
                    phoneme = alias,
                    position = position,
                    expressions = new List<PhonemeExpression> { new PhonemeExpression { abbr = "vol", value = ShortSyllableVolume } },
                });
                if (converted) {
                    SoftenAspiration(phonemes, phonemes.Count - 1, name, false);
                }
            }
        }

        /// <summary>Names a voicebank may use for a final consonant in a vowel-to-consonant sample.</summary>
        static IEnumerable<string> CodaVcNames(string coda) => coda switch {
            "t" => new[] { "t", "d" }, "d" => new[] { "d", "t" },
            "k" => new[] { "k", "g" }, "g" => new[] { "g", "k" },
            "p" => new[] { "p", "b" }, "b" => new[] { "b", "p" },
            "s" => new[] { "s", "x" }, "sh" => new[] { "sh", "x" },
            "z" => new[] { "z", "s" }, "zh" => new[] { "zh", "j" }, "ch" => new[] { "ch", "q" }, "c" => new[] { "c", "z" },
            "ng" => new[] { "ng", "n" },
            _ => new[] { coda },
        };

        /// <summary>The short syllable that stands in for a final consonant when there's no consonant sample.</summary>
        static string CodaSyllable(string coda) => coda switch {
            "t" => "te|de", "d" => "de|te", "k" => "ke|ge", "g" => "ge|ke", "p" => "pu|bu", "b" => "bu|pu",
            "f" => "fu", "s" => "si|su", "sh" => "shi|xi", "z" => "zi|zu", "zh" => "zhi|ri", "ch" => "chi|qi", "c" => "ci|cu",
            "r" => "er", "l" => "le|lu", "m" => "mu", "n" => "en|ne", "ng" => "eng|en", "w" => "wu",
            _ => coda,
        };

        /// <summary>Adds the sound "to" later in a note, joined from "from" if the voicebank has a joined
        /// sample ("e eh", "i ya"), else the plain syllable. With requireFound, adds nothing if neither exists.
        /// With preferPlain, the plain syllable is tried first.</summary>
        bool AddJoined(List<Phoneme> phonemes, Note note, string from, string to, int position, bool requireFound, bool preferPlain = false) {
            if (preferPlain && TryOto(to, note, phonemes.Count, out var plainFirst)) {
                phonemes.Add(new Phoneme { phoneme = plainFirst.Alias, position = position });
                return true;
            }
            foreach (var v in VowelNames(from)) {
                if (TryOto($"{v} {to}", note, phonemes.Count, out var joined)) {
                    phonemes.Add(new Phoneme { phoneme = joined.Alias, position = position });
                    return true;
                }
            }
            if (TryOto(to, note, phonemes.Count, out var plain)) {
                phonemes.Add(new Phoneme { phoneme = plain.Alias, position = position });
                return true;
            }
            if (!requireFound) {
                phonemes.Add(new Phoneme { phoneme = to, position = position });
            }
            return false;
        }

        string? FindEnding(string from, Note note, int index) {
            foreach (var v in from == "-" ? new List<string> { "-" } : VowelNames(from)) {
                if (TryOto($"{v} R", note, index, out var ending)) {
                    return ending.Alias;
                }
            }
            return null;
        }

        /// <summary>Consonant transition length, as in OpenUtau's ZH CVVC phonemizer.</summary>
        int VcLength(Note[] notes, UOto? cvOto, Note? prevNeighbour, int? prevSegment) {
            int vcLen = 120;
            int endTick = notes[^1].position + notes[^1].duration;
            var attr1 = Attr(notes[0], 1);
            if (cvOto != null) {
                vcLen = -timeAxis.MsToTickAt(-cvOto.Preutter, endTick);
                if (cvOto.Overlap == 0 && vcLen < 120) {
                    vcLen = Math.Min(120, vcLen * 2); // explosive consonant with short preutter.
                }
                if (cvOto.Overlap < 0) {
                    vcLen = -timeAxis.MsToTickAt(-(cvOto.Preutter - cvOto.Overlap), endTick);
                }
            }
            double stretch = attr1.consonantStretchRatio ?? GetParentConsonantStretchRatio();
            if (prevSegment != null) {
                return Convert.ToInt32(Math.Min(prevSegment.Value / 1.5, Math.Max(30, vcLen * stretch)));
            }
            if (prevNeighbour != null) {
                int prevDuration = notes[0].position - prevNeighbour.Value.position;
                return Convert.ToInt32(Math.Min(prevDuration / 1.5, Math.Max(30, vcLen * stretch)));
            }
            return Convert.ToInt32(Math.Min(vcLen * 2, Math.Max(30, vcLen * stretch)));
        }

        /// <summary>Where the glide's vowel starts. Normal: a little into the syllable. Fast: right after the
        /// consonant (which sits before the syllable start), so the Mandarin vowel is barely heard.</summary>
        static int SlidePosition(int segment, bool fast, bool late = false) =>
            fast ? Math.Clamp(segment / 10, 20, 40)
            : late ? Math.Clamp(segment * 6 / 10, 40, Math.Max(40, segment - 60))
            : Math.Clamp(segment / 4, 40, 110);

        /// <summary>How long the final consonants take at the end of a syllable.</summary>
        static int CodaLength(string[] codas, int segment) {
            // Stops (t, d, k, g, p, b) end in a silent closure: keep them short so the next word follows
            // without a gap. Hissing / humming consonants (s, f, m, n, l) can last longer.
            bool stop = codas[0] is "t" or "d" or "k" or "g" or "p" or "b";
            return stop ? Math.Min(StopCodaMaxTicks, segment / 5) : Math.Min(CodaMaxTicks, segment / 4);
        }

        static readonly HashSet<string> AspiratedInitials = new() { "k", "t", "p", "q", "c", "ch" };

        /// <summary>Suggests a higher consonant velocity on a sample that carries an aspirated consonant
        /// (the user's own "vel" on a note still wins). Mandarin h is also shortened before "i".</summary>
        void SoftenAspiration(List<Phoneme> phonemes, int index, string syllable, bool beforeY) {
            string initial = PinyinTables.Initial(syllable);
            bool soften = AspiratedInitials.Contains(initial) || (initial == "h" && beforeY);
            if (aspiratedVelocity == 100 || !soften || index < 0) {
                return;
            }
            int velocity = beforeY ? Math.Min(200, aspiratedVelocity + PalatalVelocityBoost) : aspiratedVelocity;
            var phoneme = phonemes[index];
            var expressions = phoneme.expressions?.Where(e => e.abbr != "vel").ToList() ?? new List<PhonemeExpression>();
            expressions.Add(new PhonemeExpression { abbr = "vel", value = velocity });
            phoneme.expressions = expressions;
            phonemes[index] = phoneme;
        }

        // ---------- Pinyin helpers ----------

        SungSyllable[] Plan(Note note, out bool converted) {
            if (!plans.TryGetValue(note.position, out var planned)) {
                planned = PlanNote(note);
            }
            converted = planned != null && planned.Length > 0;
            return converted ? planned! : new[] { new SungSyllable(new Syllable(note.lyric)) };
        }

        /// <summary>The sound a note ends on, which the next note joins from ("~fu" after a final consonant).</summary>
        string EndSound(SungSyllable[] plan, int noteTicks) {
            var last = plan[^1];
            if (last.Codas.Length > 0) {
                string coda = last.Codas[^1];
                return AfterCoda + Replace(SyllableSpec.Pick(CodaSyllable(coda), Has).FirstOrDefault().Main ?? coda);
            }
            if (last.EndGlide != null && noteTicks >= SlideMinTicks && Has(last.EndGlide)) {
                return Replace(last.EndGlide);
            }
            var s = last.Syllable;
            int minTicks = s.Fast ? FastSlideMinTicks : SlideMinTicks;
            return Replace(s.SlideTo != null && noteTicks >= minTicks && Has(s.SlideTo) ? s.SlideTo : s.Main);
        }

        string Replace(string syllable) => replace.TryGetValue(syllable, out var replaced) ? replaced : syllable;

        /// <summary>Names a voicebank may use for the vowel a syllable ends on, most specific first:
        /// its presamp.ini vowel, the VCV tail, and the syllable itself if it is a vowel. Empty if unknown
        /// (a breath or other non-pinyin lyric).</summary>
        List<string> VowelNames(string syllable) {
            var names = new List<string>();
            if (presampVowel.TryGetValue(syllable, out var v)) {
                names.Add(v);
            }
            string tail = PinyinTables.VcvTail(syllable);
            if (tail != syllable || PinyinTables.Initial(syllable) == "") {
                names.Add(tail);
            }
            if (PinyinTables.Initial(syllable) == "") {
                names.Add(syllable);
                if (syllable == "eh") {
                    names.AddRange(new[] { "e", "ei", "ie" });
                } else if (syllable == "o") {
                    names.Add("wo");
                }
            }
            return names.Distinct().ToList();
        }

        /// <summary>Names a voicebank may use for the consonant a syllable starts with.</summary>
        List<string> ConsonantNames(string syllable) {
            var names = new List<string>();
            if (presampConsonant.TryGetValue(syllable, out var c)) {
                names.Add(c);
            }
            string initial = PinyinTables.Initial(syllable);
            names.Add(initial == "" ? syllable : initial);
            return names.Distinct().ToList();
        }

        // ---------- Voicebank lookups ----------

        static PhonemeAttributes Attr(Note note, int index) =>
            note.phonemeAttributes?.FirstOrDefault(attr => attr.index == index) ?? default;

        bool TryOto(string alias, Note note, int index, out UOto oto, int? tone = null) {
            var attr = Attr(note, index);
            return singer!.TryGetMappedOto(alias, (tone ?? note.tone) + (attr.toneShift ?? GetParentToneShift()),
                attr.voiceColor ?? GetParentVoiceColor(), out oto);
        }

        /// <summary>Whether the voicebank can sing this syllable in any style ("ke", "- ke"). Only the oto
        /// counts: presamp.ini often lists syllables a voicebank never recorded (e.g. kei, tei, lia).</summary>
        protected bool Has(string syllable) {
            if (singer == null) {
                return false;
            }
            return singer.TryGetMappedOto(syllable, 60, out _) || singer.TryGetOto(syllable, out _)
                || singer.TryGetMappedOto($"- {syllable}", 60, out _) || singer.TryGetOto($"- {syllable}", out _);
        }

        void LoadPresamp(USinger singer) {
            string file = Path.Combine(singer.Location, "presamp.ini");
            if (!File.Exists(file)) {
                return; // fine: VCV and CV voicebanks usually have none, the built-in tables are used
            }
            try {
                using var reader = new StreamReader(file, singer.TextFileEncoding);
                var blocks = Ini.ReadBlocks(reader, file, @"\[\w+\]");
                foreach (var iniLine in blocks.Find(block => block.header == "[VOWEL]")?.lines ?? new()) {
                    var parts = iniLine.line.Split('=');
                    if (parts.Length >= 3) {
                        foreach (var sound in parts[2].Split(',')) {
                            presampVowel[sound] = parts[0];
                        }
                    }
                }
                foreach (var iniLine in blocks.Find(block => block.header == "[CONSONANT]")?.lines ?? new()) {
                    var parts = iniLine.line.Split('=');
                    if (parts.Length >= 3) {
                        foreach (var sound in parts[1].Split(',')) {
                            presampConsonant[sound] = parts[0];
                        }
                    }
                }
                foreach (var iniLine in blocks.Find(block => block.header == "[REPLACE]")?.lines ?? new()) {
                    var parts = iniLine.line.Split('=');
                    if (parts.Length == 2) {
                        replace[parts[0]] = parts[1];
                    }
                }
            } catch (Exception e) {
                Log.Error(e, "ZH phonemizers: failed to load presamp.ini");
            }
        }

        /// <summary>Reads "key = value" lines from the overrides file in OpenUtau's Plugins folder (built in: where
        /// the plugin DLL used to be) and in the voicebank folder (the voicebank's file wins). "#" starts a comment.</summary>
        List<KeyValuePair<string, string>> LoadOverrides(USinger singer) {
            var result = new List<KeyValuePair<string, string>>();
            var folders = new[] { PluginsFolder(), singer.Location };
            foreach (var folder in folders) {
                if (string.IsNullOrEmpty(folder)) {
                    continue;
                }
                var file = Path.Combine(folder, OverridesFile);
                if (!File.Exists(file)) {
                    continue;
                }
                try {
                    result.AddRange(ParseOverrides(File.ReadAllLines(file)));
                    Log.Information($"ZH phonemizers: using {file}");
                } catch (Exception e) {
                    Log.Error(e, $"ZH phonemizers: failed to read {file}");
                }
            }
            return result;
        }

        static string? PluginsFolder() {
            try {
                return OpenUtau.Core.PathManager.Inst.PluginsPath;
            } catch {
                return null;
            }
        }

        internal static IEnumerable<KeyValuePair<string, string>> ParseOverrides(IEnumerable<string> lines) {
            foreach (var raw in lines) {
                var line = raw.Split('#')[0].Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) {
                    continue;
                }
                yield return new KeyValuePair<string, string>(line[..eq].Trim(), line[(eq + 1)..].Trim());
            }
        }
    }
}
