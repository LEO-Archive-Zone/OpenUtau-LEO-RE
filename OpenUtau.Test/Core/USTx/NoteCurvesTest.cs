using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenUtau.Core.Ustx {
    /// <summary>Curves that go along with moved, copied and deleted notes.</summary>
    public class NoteCurvesTest {
        readonly UProject project = new UProject();
        readonly UVoicePart part = new UVoicePart { Duration = 9600 };

        public NoteCurvesTest() {
            Format.Ustx.AddDefaultExpressions(project);
            project.tracks = new List<UTrack> { new UTrack(project) { TrackNo = 0 } };
            project.parts.Add(part);
            // Three notes in a row and one on its own.
            foreach (var (tone, position) in new[] { (60, 480), (62, 960), (64, 1440), (65, 3840) }) {
                part.notes.Add(project.CreateNote(tone, position, 480));
            }
            Draw(Format.Ustx.PITD, 480, 1915, x => x < 960 ? 100 : x < 1440 ? -200 : 300);
            Draw(Format.Ustx.PITD, 3780, 4380, x => 50 + (x - 3780) / 10);
            Draw(Format.Ustx.DYN, 480, 1915, x => x < 960 ? 10 : x < 1440 ? 20 : 30);
        }

        UNote Note(int index) => part.notes.ElementAt(index);
        UCurve Curve(string abbr) => part.curves.First(c => c.abbr == abbr);
        int Pitch(int x) => Curve(Format.Ustx.PITD).Sample(x);

        void Draw(string abbr, int from, int to, Func<int, int> value) {
            var curve = part.curves.FirstOrDefault(c => c.abbr == abbr);
            if (curve == null) {
                part.curves.Add(curve = new UCurve(project.expressions[abbr]));
            }
            var points = Enumerable.Range(0, (to - from) / 5 + 1).Select(i => (from + i * 5, value(from + i * 5)));
            var (xs, ys) = UCurve.ReplaceRange(curve.xs, curve.ys, from, to, points, curve.descriptor);
            (curve.xs, curve.ys) = (xs.ToList(), ys.ToList());
        }

        NoteCurveEdit Moving(CurveFollow follow, params UNote[] notes) =>
            new NoteCurveEdit(project, part, new NoteCurveClip(part, notes), notes, true, follow);

        static void Run(NoteCurveEdit edit, int ticks, int tones = 0) =>
            new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(true, ticks, tones)).Execute();

        int[] Values(string abbr, int from, int to) =>
            Enumerable.Range(0, (to - from) / 5 + 1).Select(i => Curve(abbr).Sample(from + i * 5)).ToArray();

        [Fact]
        public void PitchMovesWithItsNote() {
            var before = Values(Format.Ustx.PITD, 480, 1915);
            Run(Moving(CurveFollow.Pitch, Note(1)), 1440);
            Assert.All(Values(Format.Ustx.PITD, 2400, 2875), y => Assert.Equal(-200, y));
            // Flat where it was, the notes next to it as they were.
            Assert.All(Values(Format.Ustx.PITD, 960, 1435), y => Assert.Equal(0, y));
            Assert.Equal(before.Take(96), Values(Format.Ustx.PITD, 480, 955));
            Assert.Equal(before.Skip(192), Values(Format.Ustx.PITD, 1440, 1915));
            Assert.All(Values(Format.Ustx.PITD, 2885, 3770), y => Assert.Equal(0, y));
            // Only the pitch.
            Assert.Equal(20, Curve(Format.Ustx.DYN).Sample(1200));
        }

        [Fact]
        public void AllCurvesMoveWhenChosen() {
            Run(Moving(CurveFollow.All, Note(1)), 1440);
            Assert.Equal(20, Curve(Format.Ustx.DYN).Sample(2640));
            Assert.Equal(0, Curve(Format.Ustx.DYN).Sample(1200));
            Assert.Equal(-200, Pitch(2640));
        }

        [Fact]
        public void SpaceAroundANoteBelongsToIt() {
            Run(Moving(CurveFollow.Pitch, Note(3)), 2400);
            for (int x = 3780; x <= 4380; x += 5) {
                Assert.Equal(50 + (x - 3780) / 10, Pitch(x + 2400));
                Assert.Equal(0, Pitch(x));
            }
        }

        [Fact]
        public void AGroupKeepsItsShape() {
            var before = Values(Format.Ustx.PITD, 480, 1915);
            Run(Moving(CurveFollow.Pitch, Note(0), Note(1), Note(2)), 240);
            Assert.Equal(before, Values(Format.Ustx.PITD, 720, 2155));
            Assert.All(Values(Format.Ustx.PITD, 0, 710), y => Assert.Equal(0, y));
        }

        [Fact]
        public void PassingOtherNotesLeavesThemAlone() {
            var before = part.curves.Select(c => c.Clone()).ToList();
            var edit = Moving(CurveFollow.Pitch, Note(0));
            NoteCurveEdit.Place? last = null;
            var steps = new Stack<NoteCurvesCommand>();
            for (int ticks = 120; ticks <= 1440 + 480; ticks += 120) {
                var place = new NoteCurveEdit.Place(true, ticks, 0);
                steps.Push(new NoteCurvesCommand(edit, last, place));
                steps.Peek().Execute();
                last = place;
            }
            Assert.Equal(-200, Pitch(1200));
            Assert.Equal(300, Pitch(1680));
            Assert.Equal(100, Pitch(2640));
            Assert.Equal(0, Pitch(720));
            // Next to the last note now, which keeps its pitch to the end.
            Assert.All(Values(Format.Ustx.PITD, 1440, 1915), y => Assert.Equal(300, y));
            while (steps.Count > 0) {
                steps.Pop().Unexecute();
            }
            foreach (var curve in before) {
                Assert.Equal(curve.xs, Curve(curve.abbr).xs);
                Assert.Equal(curve.ys, Curve(curve.abbr).ys);
            }
        }

        [Fact]
        public void TheSpaceBeforeANoteDoesNotCoverItsNewNeighbour() {
            // The single note's slide would reach into the third note.
            Run(Moving(CurveFollow.Pitch, Note(3)), 1920 - 3840);
            Assert.All(Values(Format.Ustx.PITD, 1440, 1915), y => Assert.Equal(300, y));
            Assert.Equal(56, Pitch(1920));
        }

        [Fact]
        public void ANoteWithoutPitchStaysWithoutPitch() {
            var plain = project.CreateNote(60, 5760, 480);
            part.notes.Add(plain);
            Run(Moving(CurveFollow.Pitch, plain), 960 - 5760);
            Assert.All(Values(Format.Ustx.PITD, 960, 1435), y => Assert.Equal(0, y));
            Assert.Equal(100, Pitch(955));
            Assert.Equal(300, Pitch(1440));
        }

        [Fact]
        public void AnEmptyCurveIsNoProblem() {
            // As old files have it, or after undoing the conversion of pitch points to PITD.
            Curve(Format.Ustx.PITD).xs.Clear();
            Curve(Format.Ustx.PITD).ys.Clear();
            part.maskedCurves.Clear();
            var edit = Moving(CurveFollow.All, Note(1));
            Run(edit, 960);
            Assert.True(Curve(Format.Ustx.PITD).IsEmpty);
            Assert.Equal(20, Curve(Format.Ustx.DYN).Sample(2160));
            // Pasted into a part with an empty curve.
            var other = new UVoicePart { Duration = 9600 };
            project.parts.Add(other);
            other.curves.Add(new UCurve(project.expressions[Format.Ustx.PITD]));
            var clip = new NoteCurveClip(part, new[] { Note(1) });
            new NoteCurveEdit(project, other, clip, Array.Empty<UNote>(), false, CurveFollow.All);
        }

        [Fact]
        public void PitchIsPastedIntoAnotherPart() {
            var clip = new NoteCurveClip(part, new[] { Note(1), Note(2) });
            var other = new UVoicePart { Duration = 9600 };
            project.parts.Add(other);
            var edit = new NoteCurveEdit(project, other, clip, Array.Empty<UNote>(), false, CurveFollow.Pitch);
            var paste = new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(true, -960, 0));
            paste.Execute();
            var curve = Assert.Single(other.curves);
            Assert.Equal(Values(Format.Ustx.PITD, 960, 1915), Enumerable.Range(0, 192).Select(i => curve.Sample(i * 5)));
            Assert.Equal(0, curve.Sample(1100));
            Assert.Equal(-200, Pitch(1200));
            paste.Unexecute();
            Assert.Empty(other.curves);
        }

        [Fact]
        public void PitchIsDeletedWithItsNote() {
            var edit = Moving(CurveFollow.Pitch, Note(1));
            Assert.True(edit.Cuts);
            var delete = new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(false, 0, 0));
            delete.Execute();
            Assert.All(Values(Format.Ustx.PITD, 960, 1435), y => Assert.Equal(0, y));
            Assert.Equal((100, 300), (Pitch(955), Pitch(1440)));
            delete.Unexecute();
            Assert.All(Values(Format.Ustx.PITD, 960, 1435), y => Assert.Equal(-200, y));
            Assert.False(new NoteCurveEdit(project, part, new NoteCurveClip(part, new[] { Note(1) }),
                new[] { Note(1) }, true, CurveFollow.Off).Cuts);
        }

        [Fact]
        public void DotsMoveWithTheNote() {
            var curve = new UCurve(project.expressions[Format.Ustx.PITD]);
            part.curves.RemoveAll(c => c.abbr == Format.Ustx.PITD);
            part.curves.Add(curve);
            foreach (var (x, y) in new[] { (3840, 0), (4080, 200), (4315, 0) }) {
                var before = CurveDots.Resolve(curve);
                var after = CurveDots.Add(before, x, y, 1920, curve.descriptor, out int index);
                var (xs, ys) = CurveDots.Bake(curve.xs, curve.ys, before, after, curve.descriptor);
                (curve.xs, curve.ys, curve.dots) = (xs.ToList(), ys.ToList(), CurveDots.Keep(after, index));
            }
            Run(Moving(CurveFollow.Pitch, Note(3)), 2400);
            var dots = CurveDots.Resolve(Curve(Format.Ustx.PITD));
            Assert.Equal(new[] { (6240, 0), (6480, 200), (6715, 0) }, dots.Select(d => (d.x, d.y)));
            Assert.All(dots, dot => Assert.False(dot.found));
        }

        [Fact]
        public void ThePitchOverrideMovesUpAndDown() {
            var pito = new UMaskedCurve(Format.Ustx.PITO);
            pito.Set(960, 6200, 1435, 6300);
            part.maskedCurves.Add(pito);
            var edit = Moving(CurveFollow.Pitch, Note(1));
            var move = new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(true, 1440, 3));
            move.Execute();
            Assert.False(part.maskedCurves[0].TrySample(1200, out _));
            Assert.True(part.maskedCurves[0].TrySample(2400, out float value));
            Assert.Equal(6500, value);
            move.Unexecute();
            Assert.True(part.maskedCurves[0].TrySample(960, out value));
            Assert.Equal(6200, value);
        }

        [Fact]
        public void ManyRangesAreReplacedLikeOneAfterTheOther() {
            var random = new Random(583);
            var descriptor = project.expressions[Format.Ustx.PITD];
            for (int round = 0; round < 200; round++) {
                var curve = new UCurve(descriptor);
                for (int x = random.Next(200); x < 3000; x += 1 + random.Next(120)) {
                    curve.xs.Add(x);
                    curve.ys.Add(random.Next(-500, 500));
                }
                var ranges = new List<(int start, int stop, IReadOnlyList<(int x, int y)> points)>();
                for (int x = random.Next(600); x < 3500; x += 20 + random.Next(900)) {
                    int stop = x + random.Next(60) * 5;
                    ranges.Add((x, stop, new[] { (x, 100), (stop, 200) }));
                    x = stop;
                }
                int[] xs = curve.xs.ToArray();
                int[] ys = curve.ys.ToArray();
                foreach (var (start, stop, points) in ranges) {
                    (xs, ys) = UCurve.ReplaceRange(xs, ys, start, stop, points, descriptor);
                }
                var expected = new UCurve(descriptor) { xs = xs.ToList(), ys = ys.ToList() };
                var result = UCurve.ReplaceRanges(curve.xs, curve.ys, ranges.OrderBy(_ => random.Next()).ToList(), descriptor);
                var actual = new UCurve(descriptor) { xs = result.xs.ToList(), ys = result.ys.ToList() };
                Assert.Equal(actual.xs.Distinct().OrderBy(x => x), actual.xs);
                for (int x = 0; x < 4000; x += 5) {
                    // The step next to a range leads back to the old line, at the ends of the curve in two ways.
                    if (ranges.Any(r => r.start - 5 <= x && x < r.start || r.stop < x && x <= r.stop + 5)) {
                        continue;
                    }
                    // Each step of the other way rounds once more.
                    Assert.InRange(actual.Sample(x) - expected.Sample(x), -2, 2);
                }
            }
        }

        [Fact]
        public void ManyNotesAreMovedQuickly() {
            part.notes.Clear();
            part.curves.Clear();
            for (int i = 0; i < 1500; i++) {
                part.notes.Add(project.CreateNote(60, i * 360, i % 5 == 0 ? 120 : 240));
            }
            Draw(Format.Ustx.PITD, 0, 1500 * 360, x => (int)(100 * Math.Sin(x / 50.0)));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var edit = Moving(CurveFollow.Pitch, part.notes.Where((_, i) => i % 3 != 0).ToArray());
            for (int step = 1; step <= 10; step++) {
                Run(edit, step * 120);
            }
            // Generous: other tests run at the same time.
            Assert.InRange(watch.ElapsedMilliseconds, 0, 10000);
            TestContext.Current.TestOutputHelper?.WriteLine($"{watch.ElapsedMilliseconds} ms");
        }
    }
}
