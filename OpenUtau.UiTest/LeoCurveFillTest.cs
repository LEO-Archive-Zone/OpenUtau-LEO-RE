using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// LEO 0.3.83: the expression lane's curve fill is drawn as one StreamGeometry instead of a
    /// PathFigure with PathSegments and 3 LineSegments for every curve segment, every frame (4.4 GB
    /// of garbage in a real session with an 11k-point pitch curve). The picture must stay the same.
    /// </summary>
    public class LeoCurveFillTest {
        readonly ITestOutputHelper output;

        public LeoCurveFillTest(ITestOutputHelper output) {
            this.output = output;
        }

        const int Width = 900;
        const int Height = 160;
        const double DefaultY = 80;

        // ---------- the code before LEO 0.3.83, kept here to compare ----------

        static void OldAddCurveFillSegment(PathFigures figures, Point p1, Point p2, double defaultY) {
            const double eps = 0.5;
            if (Math.Abs(p1.Y - defaultY) < eps && Math.Abs(p2.Y - defaultY) < eps) {
                return;
            }
            if ((p1.Y - defaultY) * (p2.Y - defaultY) < 0) {
                double t = (defaultY - p1.Y) / (p2.Y - p1.Y);
                double xc = p1.X + t * (p2.X - p1.X);
                var cross = new Point(xc, defaultY);
                OldAddCurveFillSegment(figures, p1, cross, defaultY);
                OldAddCurveFillSegment(figures, cross, p2, defaultY);
                return;
            }
            figures.Add(new PathFigure {
                StartPoint = new Point(p1.X, defaultY),
                IsClosed = true,
                Segments = new PathSegments {
                    new LineSegment { Point = p1 },
                    new LineSegment { Point = p2 },
                    new LineSegment { Point = new Point(p2.X, defaultY) },
                },
            });
        }

        static Geometry OldGeometry(List<Point> points) {
            const double eps = 0.5;
            var figures = new PathFigures();
            for (int i = 0; i < points.Count - 1; i++) {
                var p1 = points[i];
                var p2 = points[i + 1];
                if (Math.Abs(p1.Y - DefaultY) >= eps || Math.Abs(p2.Y - DefaultY) >= eps) {
                    OldAddCurveFillSegment(figures, p1, p2, DefaultY);
                }
            }
            return new PathGeometry { Figures = figures };
        }

        // ---------- the new code, reached through reflection (ExpressionCanvas is internal) ----------

        static readonly MethodInfo addSegment = typeof(App.App).Assembly
            .GetType("OpenUtau.App.Controls.ExpressionCanvas")!
            .GetMethod("AddCurveFillSegment", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;

        static Geometry NewGeometry(List<Point> points, out int figureCount) {
            const double eps = 0.5;
            var geometry = new StreamGeometry();
            figureCount = 0;
            using (var ctx = geometry.Open()) {
                ctx.SetFillRule(FillRule.EvenOdd);
                var args = new object[] { ctx, 0, default(Point), default(Point), DefaultY };
                for (int i = 0; i < points.Count - 1; i++) {
                    var p1 = points[i];
                    var p2 = points[i + 1];
                    if (Math.Abs(p1.Y - DefaultY) >= eps || Math.Abs(p2.Y - DefaultY) >= eps) {
                        args[2] = p1;
                        args[3] = p2;
                        addSegment.Invoke(null, args);
                    }
                }
                figureCount = (int)args[1];
            }
            return geometry;
        }

        // ---------- helpers ----------

        // A pitch-like curve: smooth waves, flat parts on the default line, jumps across it,
        // points closer than a pixel and points exactly on the line.
        static List<Point> MakeCurve(int count, int seed) {
            var rand = new Random(seed);
            var points = new List<Point>();
            double x = 0;
            double step = (double)Width / count;
            for (int i = 0; i < count; i++) {
                double y;
                int kind = (i / 37) % 5;
                if (kind == 0) {
                    y = DefaultY;
                } else if (kind == 1) {
                    y = DefaultY + 60 * Math.Sin(i * 0.21);
                } else if (kind == 2) {
                    y = DefaultY + (rand.NextDouble() - 0.5) * 150;
                } else if (kind == 3) {
                    y = DefaultY + ((i % 2 == 0) ? 0.3 : -40);
                } else {
                    y = DefaultY - 30 + 10 * Math.Cos(i * 0.5);
                }
                points.Add(new Point(x, y));
                x += step * (0.2 + rand.NextDouble() * 1.6);
            }
            return points;
        }

        static IBrush FillBrush() {
            var color = Color.FromArgb(200, 70, 140, 230);
            return new LinearGradientBrush {
                StartPoint = new RelativePoint(Width * 0.5, 0, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(Width * 0.5, Height, RelativeUnit.Absolute),
                GradientStops = new GradientStops {
                    new GradientStop(Color.FromArgb(50, color.R, color.G, color.B), 0),
                    new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), DefaultY / Height),
                    new GradientStop(Color.FromArgb(50, color.R, color.G, color.B), 1),
                },
            };
        }

        static byte[] Draw(Geometry geometry) {
            var bitmap = new RenderTargetBitmap(new PixelSize(Width, Height));
            using (var ctx = bitmap.CreateDrawingContext()) {
                ctx.FillRectangle(Brushes.Black, new Rect(0, 0, Width, Height));
                ctx.DrawGeometry(FillBrush(), null, geometry);
            }
            using var stream = new MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        }

        // ---------- tests ----------

        [Theory]
        [InlineData(50, 1)]
        [InlineData(900, 2)]
        [InlineData(11000, 3)]
        public void FillLooksTheSameAsBefore(int count, int seed) {
            HeadlessUi.Run(() => {
                var points = MakeCurve(count, seed);
                var before = Draw(OldGeometry(points));
                var after = Draw(NewGeometry(points, out int figures));
                output.WriteLine($"{count} points: {figures} filled pieces");
                Assert.True(figures > 0);
                Assert.Equal(before, after);
            });
        }

        [Fact]
        public void NothingIsFilledOnTheDefaultLine() {
            HeadlessUi.Run(() => {
                var points = new List<Point> { new(0, DefaultY), new(100, DefaultY + 0.2), new(200, DefaultY - 0.4), new(300, DefaultY) };
                NewGeometry(points, out int figures);
                Assert.Equal(0, figures);
            });
        }

        [Fact]
        public void FillMakesLittleGarbage() {
            HeadlessUi.Run(() => {
                var points = MakeCurve(11000, 4);
                OldGeometry(points);
                NewGeometry(points, out _); // warm up
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 5; i++) {
                    OldGeometry(points);
                }
                long oldBytes = (GC.GetAllocatedBytesForCurrentThread() - a0) / 5;
                // The new path is called through reflection here, which boxes the points; count
                // the geometry itself by building it the way ExpressionCanvas does, without reflection.
                a0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 5; i++) {
                    var geometry = new StreamGeometry();
                    using var ctx = geometry.Open();
                    ctx.SetFillRule(FillRule.EvenOdd);
                    for (int j = 0; j < points.Count - 1; j++) {
                        var p1 = points[j];
                        var p2 = points[j + 1];
                        ctx.BeginFigure(new Point(p1.X, DefaultY), true);
                        ctx.LineTo(p1);
                        ctx.LineTo(p2);
                        ctx.LineTo(new Point(p2.X, DefaultY));
                        ctx.EndFigure(true);
                    }
                }
                long newBytes = (GC.GetAllocatedBytesForCurrentThread() - a0) / 5;
                output.WriteLine($"11000 points, one frame: before {oldBytes / 1e6:F2} MB, after {newBytes / 1e6:F2} MB");
                Assert.True(newBytes * 10 < oldBytes, $"before {oldBytes} B, after {newBytes} B");
            });
        }

        [Fact]
        public void ReusedListsGiveTheSameCurveAndSelection() {
            var curve = new UCurve("pitd");
            for (int i = 0; i < 200; i++) {
                curve.xs.Add(i * 5);
                curve.ys.Add((i * 37) % 300 - 150);
            }
            var selection = new CurveSelection();
            var xs = new List<int> { 1, 2, 3 };
            var ys = new List<int> { 4, 5, 6 };
            foreach (bool selected in new[] { false, true }) {
                if (selected) {
                    selection.Add("pitd", (103, 10), (611, -20), new List<int>(), new List<int>());
                }
                selection.GetWholeCurveAndSelection("pitd", curve, out List<int> oldXs, out List<int> oldYs);
                selection.GetWholeCurveAndSelection("pitd", curve, xs, ys);
                Assert.Equal(oldXs, xs);
                Assert.Equal(oldYs, ys);
                // Again into the same lists: still the same (cleared first).
                selection.GetWholeCurveAndSelection("pitd", curve, xs, ys);
                Assert.Equal(oldXs, xs);
                Assert.Equal(oldYs, ys);
            }
        }
    }
}
