using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenUtau.Core.Ustx {
    /// <summary>The expression panel's Point tool.</summary>
    public class CurveDotsTest {
        const int bar = 1920;
        static readonly UExpressionDescriptor dyn = new UExpressionDescriptor("dynamics", "dyn", -240, 120, 0) { type = UExpressionType.Curve };
        static readonly UExpressionDescriptor pitd = new UExpressionDescriptor("pitch deviation", "pitd", -1200, 1200, 0) { type = UExpressionType.Curve };

        // Does what the Point tool does with an edit of the dots.
        static void Edit(UCurve curve, Func<List<CurveDot>, (List<CurveDot> dots, int index)> edit) {
            var before = CurveDots.Resolve(curve);
            var (after, index) = edit(before);
            var (xs, ys) = CurveDots.Bake(curve.xs, curve.ys, before, after, curve.descriptor);
            curve.xs = xs.ToList();
            curve.ys = ys.ToList();
            curve.dots = CurveDots.Keep(after, index);
            Assert.Equal(curve.xs.Distinct().OrderBy(x => x), curve.xs);
        }

        static void Click(UCurve curve, int x, int y) =>
            Edit(curve, dots => (CurveDots.Add(dots, x, y, bar, curve.descriptor, out int index), index));

        static UCurve Clicked(params (int x, int y)[] clicks) {
            var curve = new UCurve(dyn);
            foreach (var (x, y) in clicks) {
                Click(curve, x, y);
            }
            return curve;
        }

        static int[] Values(UCurve curve, int from, int to) =>
            Enumerable.Range(0, (to - from) / 5 + 1).Select(i => curve.Sample(from + i * 5)).ToArray();

        static (int, int)[] Places(UCurve curve) => CurveDots.Resolve(curve).Select(d => (d.x, d.y)).ToArray();

        [Fact]
        public void ClicksMakeASmoothLine() {
            var curve = Clicked((480, 0), (720, 60), (960, 0));
            Assert.Equal(new[] { (480, 0), (720, 60), (960, 0) }, Places(curve));
            Assert.Equal(0, curve.Sample(480));
            Assert.Equal(60, curve.Sample(720));
            Assert.Equal(30, curve.Sample(600));
            var up = Values(curve, 480, 720);
            Assert.Equal(up.OrderBy(y => y), up);
            // Slow at the dots, no corners.
            Assert.True(curve.Sample(500) < 60 * 20 / 240);
            Assert.All(Values(curve, 0, 475).Concat(Values(curve, 965, 2000)), y => Assert.Equal(0, y));
        }

        [Fact]
        public void ALineThroughManyDotsHasNoStairsAndNoOvershoot() {
            var curve = Clicked((0, 0), (240, 30), (480, 60), (720, 90), (960, 90));
            var values = Values(curve, 0, 960);
            Assert.Equal(values.OrderBy(y => y), values);
            Assert.Equal(90, values.Max());
            // Goes on rising at a dot in the middle.
            Assert.InRange(curve.Sample(260) - curve.Sample(220), 4, 6);
        }

        [Fact]
        public void DotsCanBeAddedInAnyOrder() {
            var ordered = Clicked((480, 0), (720, 60), (960, 0));
            var mixed = Clicked((960, 0), (480, 0), (720, 60));
            Assert.Equal(Values(ordered, 0, 1500), Values(mixed, 0, 1500));
        }

        [Fact]
        public void MovingADotOnlyChangesTheLinesNextToIt() {
            var curve = Clicked((0, 0), (240, 50), (480, -50), (720, 50), (960, -50), (1200, 0));
            var before = curve.Clone();
            Edit(curve, dots => (CurveDots.Move(dots, 4, 1000, -100, dyn), 4));
            Assert.Equal(new[] { (0, 0), (240, 50), (480, -50), (720, 50), (1000, -100), (1200, 0) }, Places(curve));
            Assert.Equal(Values(before, 0, 720), Values(curve, 0, 720));
            Assert.Equal(-100, curve.Sample(1000));
        }

        [Fact]
        public void ADotStaysBetweenItsNeighbours() {
            var curve = Clicked((0, 0), (240, 50), (480, 0));
            Edit(curve, dots => (CurveDots.Move(dots, 1, 5000, 999, dyn), 1));
            Assert.Equal(new[] { (0, 0), (475, 120), (480, 0) }, Places(curve));
            Edit(curve, dots => (CurveDots.Move(dots, 1, -5000, -999, dyn), 1));
            Assert.Equal(new[] { (0, 0), (5, -240), (480, 0) }, Places(curve));
        }

        [Fact]
        public void MovingTheLastDotLeavesNothingBehind() {
            var curve = Clicked((480, 0), (720, 60), (960, 40));
            Edit(curve, dots => (CurveDots.Move(dots, 2, 800, 40, dyn), 2));
            Assert.All(Values(curve, 805, 2000), y => Assert.Equal(0, y));
            Edit(curve, dots => (CurveDots.Move(dots, 0, 600, 20, dyn), 0));
            Assert.All(Values(curve, 0, 595), y => Assert.Equal(0, y));
        }

        [Fact]
        public void DeletingJoinsTheNeighbours() {
            var curve = Clicked((0, 10), (240, 100), (480, 10), (720, 50));
            Edit(curve, dots => (CurveDots.Remove(dots, 1), 1));
            Assert.Equal(new[] { (0, 10), (480, 10), (720, 50) }, Places(curve));
            Assert.All(Values(curve, 0, 480), y => Assert.Equal(10, y));
            Edit(curve, dots => (CurveDots.Remove(dots, 2), 1));
            Assert.All(Values(curve, 485, 1500), y => Assert.Equal(0, y));
            Edit(curve, dots => (CurveDots.Remove(dots, 0), 0));
            Edit(curve, dots => (CurveDots.Remove(dots, 0), 0));
            Assert.Null(curve.dots);
            Assert.True(curve.IsEmpty);
        }

        [Theory]
        [InlineData(PitchPointShape.l, 30)]
        [InlineData(PitchPointShape.io, 30)]
        [InlineData(PitchPointShape.i, 18)]
        [InlineData(PitchPointShape.o, 42)]
        public void ShapesChangeTheLine(PitchPointShape shape, int middle) {
            var curve = Clicked((0, 0), (240, 60), (480, 0));
            Edit(curve, dots => (CurveDots.SetShape(dots, 0, shape), 0));
            Assert.Equal(middle, curve.Sample(120));
            Assert.Equal(shape, CurveDots.Resolve(curve)[0].shape);
            Assert.Equal(PitchPointShape.sp, CurveDots.Resolve(curve)[1].shape);
        }

        [Fact]
        public void AFinishedLineIsNotJoinedFromFarAway() {
            var curve = Clicked((0, 0), (240, 60), (480, 0), (480 + 2 * bar, 50));
            Assert.All(Values(curve, 480, 480 + 2 * bar - 5), y => Assert.Equal(0, y));
            // An unfinished one is.
            curve = Clicked((0, 0), (2 * bar, 50));
            Assert.Equal(25, curve.Sample(bar));
        }

        static UCurve Drawn(UExpressionDescriptor descriptor, int from, int to, Func<int, double> value) {
            var curve = new UCurve(descriptor);
            curve.Set(from, (int)Math.Round(value(from)), from, (int)Math.Round(value(from)));
            for (int x = from; x < to; x += 5) {
                curve.Set(x + 5, (int)Math.Round(value(x + 5)), x, (int)Math.Round(value(x)));
            }
            return curve;
        }

        [Fact]
        public void ADrawnLineGetsAFewDots() {
            var curve = Drawn(pitd, 480, 2400, x => 200 * Math.Sin(x * Math.PI / 240));
            var before = curve.Clone();
            var dots = CurveDots.Resolve(curve);
            Assert.InRange(dots.Count, 8, 40);
            Assert.All(dots, dot => Assert.True(dot.found));
            Assert.All(dots, dot => Assert.InRange(Math.Abs(dot.y - curve.Sample(dot.x)), 0, 10));
            Assert.Equal(before.ys, curve.ys);

            // Editing one keeps the rest of the line as it was drawn.
            int index = dots.Count / 2;
            int left = dots[index - 1].x;
            int right = dots[index + 1].x;
            Edit(curve, d => (CurveDots.Move(d, index, d[index].x, 500, pitd), index));
            Assert.Equal(500, curve.Sample(dots[index].x));
            Assert.Equal(Values(before, 0, left), Values(curve, 0, left));
            Assert.Equal(Values(before, right, 3000), Values(curve, right, 3000));
            // The dots are the same ones, and stored now.
            Assert.Equal(dots.Select(d => d.x), CurveDots.Resolve(curve).Select(d => d.x));
            Assert.All(CurveDots.Resolve(curve), dot => Assert.False(dot.found));
        }

        [Fact]
        public void EditingOneLineLeavesOtherDrawnLinesAlone() {
            var curve = Drawn(pitd, 480, 960, x => 100);
            var other = Drawn(pitd, 2880, 3360, x => 300 * Math.Sin(x * Math.PI / 240));
            (curve.xs, curve.ys) = (curve.xs.Concat(other.xs).ToList(), curve.ys.Concat(other.ys).ToList());
            var before = curve.Clone();
            Click(curve, 720, 400);
            Assert.Equal(Values(before, 965, 4000), Values(curve, 965, 4000));
            Assert.All(curve.dots!, dot => Assert.InRange(dot.x, 480, 960));
            // A click on the plain line between them starts a new one.
            Click(curve, 1920, 200);
            Assert.All(Values(curve, 965, 1915).Concat(Values(curve, 1925, 2870)), y => Assert.Equal(0, y));
        }

        [Fact]
        public void DrawingOverDotsReplacesThem() {
            var curve = Clicked((0, 0), (480, 60), (960, 0), (1440, 60), (1920, 0));
            for (int x = 400; x < 560; x += 5) {
                curve.Set(x + 5, -100, x, -100);
            }
            curve.Simplify();
            var dots = CurveDots.Resolve(curve);
            Assert.DoesNotContain(dots, dot => dot.y == 60 && dot.x == 480);
            Assert.Contains(dots, dot => dot.y == -100 && dot.found);
            // The others are still there.
            Assert.Contains(dots, dot => dot.x == 1440 && dot.y == 60 && !dot.found);
            Assert.Contains(dots, dot => dot.x == 1920 && dot.y == 0 && !dot.found);

            (curve.xs, curve.ys) = (new List<int>(), new List<int>());
            Assert.DoesNotContain(CurveDots.Resolve(curve), dot => dot.y != 0);
        }

        [Fact]
        public void DotsAreSavedAndOldFilesHaveNone() {
            var curve = Clicked((480, 0), (720, 60), (960, 0));
            Edit(curve, dots => (CurveDots.SetShape(dots, 1, PitchPointShape.l), 1));
            string yaml = Yaml.DefaultSerializer.Serialize(curve);
            var loaded = Yaml.DefaultDeserializer.Deserialize<UCurve>(yaml);
            loaded.descriptor = dyn;
            Assert.Equal(curve.xs, loaded.xs);
            Assert.Equal(curve.ys, loaded.ys);
            Assert.Equal(CurveDots.Resolve(curve).Select(d => (d.x, d.y, d.shape, d.end)),
                CurveDots.Resolve(loaded).Select(d => (d.x, d.y, d.shape, d.end)));

            Assert.DoesNotContain("dots", Yaml.DefaultSerializer.Serialize(Drawn(dyn, 0, 100, x => 20)));
        }

        [Fact]
        public void RandomEditsKeepTheCurveInOrder() {
            var random = new Random(583);
            for (int round = 0; round < 60; round++) {
                var curve = new UCurve(dyn);
                for (int step = 0; step < 40; step++) {
                    int count = CurveDots.Resolve(curve).Count;
                    int index = count > 0 ? random.Next(count) : 0;
                    int x = random.Next(1000) * 5;
                    int y = random.Next(-300, 200);
                    switch (count == 0 ? 0 : random.Next(6)) {
                        case 0:
                        case 1:
                            Click(curve, x, y);
                            Assert.Equal((int)Math.Clamp(y, dyn.min, dyn.max), curve.Sample(CurveDots.Resolve(curve).MinBy(d => Math.Abs(d.x - x))!.x));
                            break;
                        case 2:
                            Edit(curve, dots => (CurveDots.Move(dots, index, x, y, dyn), index));
                            break;
                        case 3:
                            Edit(curve, dots => (CurveDots.Remove(dots, index), index));
                            break;
                        case 4:
                            Edit(curve, dots => (CurveDots.SetShape(dots, index, (PitchPointShape)random.Next(5)), index));
                            break;
                        default:
                            curve.Set(x + 200, y / 4, x, y / 4);
                            curve.Simplify();
                            break;
                    }
                    var resolved = CurveDots.Resolve(curve);
                    Assert.Equal(resolved.Select(d => d.x).Distinct().OrderBy(v => v), resolved.Select(d => d.x));
                    Assert.All(resolved, d => Assert.InRange(Math.Abs(d.y - curve.Sample(d.x)), 0, CurveDots.Tolerance(dyn)));
                }
            }
        }
    }
}
