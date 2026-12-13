using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Editing;
using OpenUtau.Core.Pipeline;
using OpenUtau.Core.Render;
using Xunit;

namespace OpenUtau.Core.Ustx {
    /// <summary>Pitch points and vibrato, shown behind PITD and converted to it. The renderer is the judge.</summary>
    public class NotePitchTest {
        /// <summary>Cents. PITD has whole numbers and straight lines of 5 ticks, the test has fast slides.</summary>
        const float Tolerance = 4;

        readonly List<UCommand> executed = new List<UCommand>();
        readonly UProject project;
        readonly UTrack track;
        readonly UVoicePart part;

        public NotePitchTest() {
            (project, track, part) = PhraseSourceHashTest.BuildFixture();
            var notes = part.notes.ToArray();
            notes[0].vibrato.volLink = 0;
            // Begins with a jump.
            notes[3].tone = 66;
            // Slides from the note before, one with a dip that reaches far into it, and vibrato.
            Set(notes[1], (-60, -19), (-20, -25), (50, 3), (90, 0));
            notes[1].vibrato.length = 75;
            notes[1].vibrato.depth = 60;
            notes[1].vibrato.drift = 20;
            notes[1].vibrato.volLink = 0;
            // Starts off its tone, after a gap.
            Set(notes[2], (-100, -30), (80, 12), (200, 0));
            Set(notes[3], (-40, 0), (30, -20), (60, 0));
            foreach (var shape in new[] { (notes[1], PitchPointShape.l), (notes[2], PitchPointShape.i), (notes[3], PitchPointShape.o) }) {
                shape.Item1.pitch.data[1].shape = shape.Item2;
            }
            notes[3].pitch.data.ForEach(p => p.shape = PitchPointShape.sp);
        }

        void Convert(params UNote[] notes) => Convert(true, notes);

        void Convert(bool withVibrato, params UNote[] notes) {
            executed.AddRange(NotePitchToCurve.Convert(
                project, part, (notes.Length > 0 ? notes : part.notes.ToArray()).ToList(), withVibrato));
            executed.ForEach(cmd => cmd.Execute());
        }

        /// <summary>A consonant before the phrases. The renderer's steps of 5 ticks begin with it.</summary>
        void Consonant(double ms) {
            foreach (var phoneme in part.phonemes) {
                phoneme.preutterDelta = ms;
            }
            foreach (var phoneme in part.phonemes) {
                phoneme.Validate(new ValidateOptions(), project, track, part, phoneme.Parent);
            }
            Assert.Equal(ms, part.phonemes[0].preutter, 3);
        }

        static void Set(UNote note, params (float x, float y)[] points) {
            note.pitch = new UPitch { snapFirst = false };
            foreach (var (x, y) in points) {
                note.pitch.AddPoint(new PitchPoint(x, y));
            }
        }

        float[][] Rendered() => RenderPhrase.FromPart(project, track, part).Select(phrase => phrase.pitches).ToArray();

        static void Same(float[][] expected, float[][] actual, float tolerance) {
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++) {
                Assert.Equal(expected[i].Length, actual[i].Length);
                for (int j = 0; j < expected[i].Length; j++) {
                    Assert.True(Math.Abs(expected[i][j] - actual[i][j]) <= tolerance,
                        $"phrase {i} tick {j * 5}: {expected[i][j]} became {actual[i][j]}");
                }
            }
        }

        void Undo() {
            foreach (var cmd in Enumerable.Reverse(executed)) {
                cmd.Unexecute();
            }
            executed.Clear();
        }

        static bool Plain(UNote note) => note.pitch.data.All(p => p.Y == 0) && note.vibrato.length == 0;

        [Theory]
        [InlineData(0)]
        [InlineData(61)]
        [InlineData(62)]
        [InlineData(63)]
        [InlineData(64)]
        [InlineData(65)]
        public void ConvertingKeepsTheSound(double consonant) {
            Consonant(consonant);
            var before = Rendered();
            Convert();
            Assert.All(part.notes, note => Assert.True(Plain(note)));
            Same(before, Rendered(), Tolerance);
            Assert.Contains(part.curves.Single(c => c.abbr == "pitd").ys, y => y < -150);
            Undo();
            Assert.All(part.notes, note => Assert.False(Plain(note)));
            Same(before, Rendered(), 0);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 0)]
        [InlineData(2, 0)]
        [InlineData(3, 0)]
        [InlineData(0, 63)]
        [InlineData(1, 63)]
        [InlineData(2, 63)]
        [InlineData(3, 63)]
        public void ConvertingOneNoteKeepsItsNeighbours(int index, double consonant) {
            Consonant(consonant);
            var before = Rendered();
            var note = part.notes.ElementAt(index);
            Convert(note);
            Assert.Equal(new[] { note }, part.notes.Where(Plain));
            Same(before, Rendered(), Tolerance);
        }

        [Fact]
        public void ItAddsToWhatPitdHas() {
            var curve = part.curves.Single(c => c.abbr == "pitd");
            curve.xs = new List<int> { 0, 300, 305, 1900 };
            curve.ys = new List<int> { 100, 100, -50, -50 };
            var before = Rendered();
            Convert();
            Same(before, Rendered(), Tolerance);
            // A second time there is nothing left to do.
            executed.Clear();
            Convert();
            Assert.Empty(executed);
        }

        [Fact]
        public void NotesThatDontFitStayAsTheyAre() {
            part.curves.RemoveAll(c => c.abbr == "pitd");
            project.expressions["pitd"].min = -270;
            project.expressions["pitd"].max = 270;
            var before = Rendered();
            Convert();
            // The third note starts 3 semitones below its tone.
            Assert.Equal(new[] { true, true, false, true }, part.notes.Select(Plain));
            Same(before, Rendered(), Tolerance);
        }

        [Fact]
        public void VibratoThatChangesTheVolumeStays() {
            var note = part.notes.First();
            note.vibrato.volLink = 40;
            var before = Rendered();
            Convert();
            Assert.Equal(60, note.vibrato.length);
            Assert.All(note.pitch.data, p => Assert.Equal(0, p.Y));
            Same(before, Rendered(), Tolerance);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(63)]
        public void SlidesOnly(double consonant) {
            Consonant(consonant);
            var before = Rendered();
            var vibratos = part.notes.Select(note => note.vibrato.length).ToArray();
            Convert(false);
            Assert.Equal(vibratos, part.notes.Select(note => note.vibrato.length));
            Assert.All(part.notes, note => Assert.All(note.pitch.data, p => Assert.Equal(0, p.Y)));
            Same(before, Rendered(), Tolerance);
            // The vibrato is not in PITD: converting it later adds it.
            executed.Clear();
            Convert(true);
            Assert.All(part.notes.Where(note => note.vibrato.volLink == 0), note => Assert.Equal(0, note.vibrato.length));
            Same(before, Rendered(), Tolerance);
        }

        [Fact]
        public void PreviewIsWhatConvertingGives() {
            var note = part.notes.ElementAt(1);
            var preview = NotePitchToCurve.Preview(project, part, new List<UNote> { note })!.Value;
            Assert.Equal(new[] { note }, preview.notes);
            Convert(note);
            var curve = part.curves.Single(c => c.abbr == "pitd");
            Assert.Equal(preview.xs, curve.xs);
            Assert.Equal(preview.ys, curve.ys);
            Assert.Null(NotePitchToCurve.Preview(project, part, new List<UNote> { note }));
        }

        [Fact]
        public void PlainNotesHaveNoLine() {
            var plain = part.notes.Select(note => {
                Set(note, (0, 0), (1, 0));
                note.vibrato.length = 0;
                return new NotePitch(project, part, note);
            }).ToList();
            Assert.All(NotePitch.Lines(plain).SelectMany(line => line), p => Assert.Equal(0, p.y));
        }
    }
}
