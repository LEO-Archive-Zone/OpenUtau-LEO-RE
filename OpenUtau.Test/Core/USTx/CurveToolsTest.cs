using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenUtau.Core.Ustx {
    /// <summary>The maths behind the expression panel's move, S-curve, sine wave and smoothen tools.</summary>
    public class CurveToolsTest {
        static readonly UExpressionDescriptor dyn = new UExpressionDescriptor("dynamics", "dyn", -240, 120, 0) { type = UExpressionType.Curve };

        static UCurve Curve((int[] xs, int[] ys) points) => new UCurve(dyn) { xs = points.xs.ToList(), ys = points.ys.ToList() };

        // A hill from 480 to 960 on a flat line.
        static readonly int[] xs = { 475, 480, 720, 960, 965 };
        static readonly int[] ys = { 0, 20, 60, 20, 0 };
        static readonly (int x, int y)[] hill = { (480, 20), (720, 60), (960, 20) };

        static void Sorted(UCurve curve) {
            Assert.Equal(curve.xs.Distinct().OrderBy(x => x), curve.xs);
            Assert.Equal(curve.xs.Count, curve.ys.Count);
        }

        [Theory]
        [InlineData(960, 0)]
        [InlineData(120, 0)]
        [InlineData(-240, 30)]
        [InlineData(0, -50)]
        public void MoveTakesTheRangeAlong(int dx, int dy) {
            var moved = Curve(UCurve.MoveRange(xs, ys, hill, dx, dy, false, dyn));
            Sorted(moved);
            for (int x = 480; x <= 960; x += 5) {
                Assert.Equal(Curve((xs, ys)).Sample(x) + dy, moved.Sample(x + dx));
            }
            // Flat everywhere else, also where it was.
            for (int x = 0; x <= 2400; x += 5) {
                if (x < 480 + dx || x > 960 + dx) {
                    Assert.Equal(0, moved.Sample(x));
                }
            }
        }

        [Fact]
        public void CopyKeepsTheOriginal() {
            var copied = Curve(UCurve.MoveRange(xs, ys, hill, 960, 10, true, dyn));
            Sorted(copied);
            for (int x = 480; x <= 960; x += 5) {
                int y = Curve((xs, ys)).Sample(x);
                Assert.Equal(y, copied.Sample(x));
                Assert.Equal(y + 10, copied.Sample(x + 960));
            }
            Assert.Equal(0, copied.Sample(1200));
            Assert.Equal(0, copied.Sample(2000));
        }

        [Fact]
        public void MoveStaysInsideThePartAndTheValues() {
            // The whole line is selected: what can move left is the flat start only.
            var all = new[] { (0, 0) }.Concat(xs.Zip(ys)).Append((1920, 0)).ToArray();
            Assert.Equal(-475, UCurve.ClampMove(all, -2000));
            var moved = Curve(UCurve.MoveRange(xs, ys, all, -2000, 100, false, dyn));
            Sorted(moved);
            Assert.True(moved.xs.Where(x => x >= 0).Any());
            Assert.Equal(100, moved.Sample(0));
            Assert.Equal(120, moved.Sample(5));
            Assert.Equal(120, moved.Sample(245));
            Assert.Equal(100, moved.Sample(800));
            Assert.All(moved.ys, y => Assert.InRange(y, -240, 120));
        }

        [Fact]
        public void MoveWorksWithoutACurve() {
            var moved = Curve(UCurve.MoveRange(new int[0], new int[0], new[] { (480, 0), (960, 0) }, 0, 40, false, dyn));
            Assert.Equal(0, moved.Sample(470));
            Assert.Equal(40, moved.Sample(480));
            Assert.Equal(40, moved.Sample(960));
            Assert.Equal(0, moved.Sample(970));
        }

        [Fact]
        public void Shapes() {
            var s = UCurve.SCurve(100, -100, 580, 100, 2);
            Assert.Equal((100, -100), s.First());
            Assert.Equal((580, 100), s.Last());
            Assert.Equal((340, 0), s[48]);
            Assert.All(s.Zip(s.Skip(1)), p => Assert.True(p.First.y <= p.Second.y));
            // Steeper in the middle than a line, flat at the ends.
            Assert.True(s[12].y < -50 - 10 && s[84].y > 50 + 10);
            var line = UCurve.SCurve(100, -100, 580, 100, 1);
            Assert.Equal(-50, line[24].y);

            var wave = UCurve.SineWave(0, 10, 960, 10, 120, 40);
            Assert.Equal((0, 10), wave.First());
            Assert.Equal((960, 10), wave.Last());
            Assert.Equal(50, wave.Max(p => p.y));
            Assert.Equal(-30, wave.Min(p => p.y));
            Assert.Equal(8, wave.Zip(wave.Skip(1)).Count(p => p.First.y <= 10 && p.Second.y > 10));
        }

        [Fact]
        public void SmoothenEvensOutOnlyUnderTheBrush() {
            // A step from 0 to 100 at 600, and one at 1500.
            int[] stepXs = { 595, 600, 1500, 1505 };
            int[] stepYs = { 0, 100, 100, 0 };
            (int[] xs, int[] ys) points = (stepXs, stepYs);
            int Steepest(UCurve c, int from, int to) =>
                Enumerable.Range(from / 5, (to - from) / 5).Max(i => Math.Abs(c.Sample(i * 5 + 5) - c.Sample(i * 5)));
            int last = Steepest(Curve(points), 500, 700);
            for (int i = 0; i < 4; i++) {
                points = UCurve.Smoothen(points.xs, points.ys, 600, 100, 50, dyn)!.Value;
                Sorted(Curve(points));
            }
            var curve = Curve(points);
            Assert.True(Steepest(curve, 500, 700) < last / 4, $"{Steepest(curve, 500, 700)}");
            Assert.Equal(0, curve.Sample(490));
            Assert.Equal(100, curve.Sample(710));
            Assert.Equal(100, curve.Sample(1500));
            Assert.Equal(0, curve.Sample(1505));
            // Nothing to do on a flat line.
            Assert.Null(UCurve.Smoothen(stepXs, stepYs, 1000, 100, 50, dyn));
            Assert.Null(UCurve.Smoothen(new int[0], new int[0], 0, 100, 50, dyn));
        }
    }
}
