using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SharpCompress;
using YamlDotNet.Serialization;

namespace OpenUtau.Core.Ustx {
    public class UCurve {
        public const int interval = 5;

        [YamlIgnore] public UExpressionDescriptor descriptor;
        public List<int> xs = new List<int>();
        public List<int> ys = new List<int>();
        [YamlIgnore] public List<int> realXs = new List<int>();
        [YamlIgnore] public List<int> realYs = new List<int>();
        public string abbr;
        /// <summary>Dots of the Point tool. Null without. Read them through <see cref="CurveDots.Resolve"/>.</summary>
        public List<CurveDot>? dots;

        [YamlIgnore] public bool IsEmpty => xs.Count == 0 || ys.All(y => y == 0);

        public UCurve(UExpressionDescriptor descriptor) {
            Trace.Assert(descriptor != null);
            this.descriptor = descriptor;
            abbr = descriptor.abbr;
        }

        public UCurve() { }

        public UCurve(string abbr) {
            this.abbr = abbr;
        }

        public UCurve Clone() {
            return new UCurve(descriptor) {
                xs = xs.ToList(),
                ys = ys.ToList(),
                dots = dots?.ToList(),
            };
        }

        /// <summary>Moves the whole curve in time.</summary>
        public void Shift(int deltaX) {
            for (int i = 0; i < xs.Count; i++) {
                xs[i] += deltaX;
            }
            dots = dots?.Select(dot => dot.With(x: dot.x + deltaX)).ToList();
        }

        public bool IsEmptyBetween(int x0, int x1, int defaultValue) {
            if (Sample(x0) != defaultValue || Sample(x1) != defaultValue) {
                return false;
            }
            int idx = xs.BinarySearch(x0);
            if (idx < 0) {
                idx = ~idx;
            }
            while (idx < xs.Count && xs[idx] <= x1) {
                if (ys[idx] != defaultValue) {
                    return false;
                }
                idx++;
            }
            return true;
        }

        public int Sample(int x) {
            int idx = xs.BinarySearch(x);
            if (idx >= 0) {
                return ys[idx];
            }
            idx = ~idx;
            if (idx > 0 && idx < xs.Count) {
                return (int)Math.Round(MusicMath.Linear(xs[idx - 1], xs[idx], ys[idx - 1], ys[idx], x));
            }
            return (int)descriptor.CustomDefaultValue;
        }

        private void Insert(int x, int y) {
            int idx = xs.BinarySearch(x);
            if (idx >= 0) {
                ys[idx] = y;
                return;
            }
            idx = ~idx;
            xs.Insert(idx, x);
            ys.Insert(idx, y);
        }

        public void Set(int x, int y, int lastX, int lastY) {
            x = (int)Math.Round((float)x / interval) * interval;
            lastX = (int)Math.Round((float)lastX / interval) * interval;
            if (x == lastX) {
                int leftY = Sample(x - interval);
                int rightY = Sample(x + interval);
                Insert(x - interval, leftY);
                Insert(x, y);
                Insert(x + interval, rightY);
            } else if (x < lastX) {
                int leftY = Sample(x - interval);
                DeleteBetweenExclusive(x, lastX);
                Insert(x - interval, leftY);
                Insert(x, y);
            } else {
                int rightY = Sample(x + interval);
                DeleteBetweenExclusive(lastX, x);
                Insert(x, y);
                Insert(x + interval, rightY);
            }
        }

        private void DeleteBetweenExclusive(int x1, int x2) {
            int li = xs.BinarySearch(x1);
            if (li >= 0) {
                li++;
            } else {
                li = ~li;
            }
            int ri = xs.BinarySearch(x2);
            if (ri >= 0) {
                ri--;
            } else {
                ri = ~ri - 1;
            }
            if (ri >= li) {
                xs.RemoveRange(li, ri - li + 1);
                ys.RemoveRange(li, ri - li + 1);
            }
        }
        public void Simplify() {
            if (xs == null || xs.Count < 3) {
                return;
            }
            int first = 0;
            int last = xs.Count - 1;
            var toKeep = new List<int>() { first, last };
            double tolerance = Math.Min(5, (descriptor.max - descriptor.min) * 0.005);
            Simplify(first, last, tolerance, toKeep);
            toKeep.Sort();
            var newXs = new List<int>();
            var newYs = new List<int>();
            foreach (int index in toKeep) {
                newXs.Add(xs[index]);
                newYs.Add(ys[index]);
            }
            xs = newXs;
            ys = newYs;
        }

        public void Simplify(int first, int last, double tolerance, List<int> toKeep) {
            double maxHeight = 0;
            int maxHeightIdx = 0;
            for (int index = first; index < last; index++) {
                double height = PerpendicularDistance(
                    xs[first], ys[first], xs[last], ys[last], xs[index], ys[index]);
                if (height > maxHeight) {
                    maxHeight = height;
                    maxHeightIdx = index;
                }
            }
            if (maxHeight > tolerance && maxHeightIdx != 0) {
                toKeep.Add(maxHeightIdx);
                Simplify(first, maxHeightIdx, tolerance, toKeep);
                Simplify(maxHeightIdx, last, tolerance, toKeep);
            }
        }

        private double PerpendicularDistance(int x, int y, int x1, int y1, int x2, int y2) {
            double area = 0.5 * Math.Abs(x1 * (y2 - y) + x2 * (y - y1) + x * (y1 - y2));
            double bottom = Math.Sqrt(Math.Pow(x1 - x2, 2) + Math.Pow(y1 - y2, 2));
            return area / bottom * 2;
        }
        public static List<UCurve> MergeCurves(params List<UCurve>[] merging) {
            var merged = new Dictionary<UExpressionDescriptor, UCurve>();
            foreach (var curves in merging) {
                foreach (var curve in curves) {
                    if (curve.descriptor == null) continue;
                    if (!merged.TryGetValue(curve.descriptor, out var existing)) {
                        merged[curve.descriptor] = curve.Clone();
                    } else {
                        // Merge xs and ys, keeping them sorted by xs
                        var xs = existing.xs.Concat(curve.xs).ToList();
                        var ys = existing.ys.Concat(curve.ys).ToList();
                        var zipped = xs.Zip(ys, (x, y) => (x, y)).ToList();
                        zipped.Sort((a, b) => a.x.CompareTo(b.x));
                        existing.xs = zipped.Select(z => z.x).ToList();
                        existing.ys = zipped.Select(z => z.y).ToList();
                        if (curve.dots != null) {
                            existing.dots = (existing.dots ?? new List<CurveDot>())
                                .Concat(curve.dots).OrderBy(dot => dot.x).ToList();
                        }
                    }
                }
            }
            return merged.Values.ToList();
        }

        /// <summary>
        /// Returns a copy of the points with every point in [clearMinX, clearMaxX] removed and the given points inserted.
        /// An inserted point overwrites any point at the same tick. The input lists are not modified.
        /// Anchor points are added <see cref="interval"/> ticks outside the range so that the curve
        /// outside [clearMinX - interval, clearMaxX + interval] keeps its original values.
        /// </summary>
        public static (int[] xs, int[] ys) ReplaceRange(
            IReadOnlyList<int> xs,
            IReadOnlyList<int> ys,
            int clearMinX,
            int clearMaxX,
            IEnumerable<(int x, int y)> points,
            UExpressionDescriptor descriptor) {
            var baseCurve = new UCurve(descriptor) { xs = xs.ToList(), ys = ys.ToList() };
            var newXs = new List<int>(xs.Count);
            var newYs = new List<int>(ys.Count);
            int leftIdx = -1;
            int rightIdx = xs.Count;
            for (int i = 0; i < xs.Count; i++) {
                if (clearMinX <= xs[i] && xs[i] <= clearMaxX) {
                    continue;
                }
                if (xs[i] < clearMinX) {
                    leftIdx = i;
                } else if (rightIdx == xs.Count) {
                    rightIdx = i;
                }
                newXs.Add(xs[i]);
                newYs.Add(ys[i]);
            }

            // A side without points still gets an anchor, so the edited points always
            // return to the default value there (as UCurve.Set does).
            var anchors = new List<int>();
            int leftAnchor = clearMinX - interval;
            if (leftIdx < 0 || xs[leftIdx] < leftAnchor) {
                if (leftIdx >= 0 && leftIdx == xs.Count - 1) {
                    // The curve is at its default value after its last point. Keep it flat.
                    anchors.Add(xs[leftIdx] + 1);
                }
                anchors.Add(leftAnchor);
            }
            int rightAnchor = clearMaxX + interval;
            if (rightIdx == xs.Count || rightAnchor < xs[rightIdx]) {
                anchors.Add(rightAnchor);
                if (rightIdx == 0 && xs.Count > 0) {
                    // The curve is at its default value before its first point. Keep it flat.
                    anchors.Add(xs[rightIdx] - 1);
                }
            }

            foreach (int x in anchors) {
                InsertSorted(newXs, newYs, x, baseCurve.Sample(x));
            }
            foreach (var (x, y) in points) {
                InsertSorted(newXs, newYs, x, (int)Math.Clamp(y, descriptor.min, descriptor.max));
            }
            return (newXs.ToArray(), newYs.ToArray());
        }

        /// <summary>
        /// <see cref="ReplaceRange"/> for many ranges at once. They must not overlap.
        /// </summary>
        public static (int[] xs, int[] ys) ReplaceRanges(
            IReadOnlyList<int> xs,
            IReadOnlyList<int> ys,
            IReadOnlyList<(int start, int stop, IReadOnlyList<(int x, int y)> points)> ranges,
            UExpressionDescriptor descriptor) {
            if (ranges.Count == 0) {
                return (xs.ToArray(), ys.ToArray());
            }
            var baseCurve = new UCurve(descriptor) { xs = xs.ToList(), ys = ys.ToList() };
            var covered = new List<(int start, int stop)>();
            foreach (var (start, stop) in ranges.Select(r => (r.start, r.stop)).OrderBy(r => r.start)) {
                if (covered.Count > 0 && start <= covered[^1].stop) {
                    covered[^1] = (covered[^1].start, Math.Max(covered[^1].stop, stop));
                } else {
                    covered.Add((start, stop));
                }
            }
            bool IsCovered(int x) {
                int lo = 0, hi = covered.Count - 1;
                while (lo <= hi) {
                    int mid = (lo + hi) / 2;
                    if (covered[mid].stop < x) {
                        lo = mid + 1;
                    } else if (x < covered[mid].start) {
                        hi = mid - 1;
                    } else {
                        return true;
                    }
                }
                return false;
            }
            var anchors = new List<(int x, int y)>();
            void Anchor(int x) {
                if (!IsCovered(x)) {
                    anchors.Add((x, baseCurve.Sample(x)));
                }
            }
            foreach (var (start, stop) in covered) {
                Anchor(start - interval);
                Anchor(stop + interval);
            }
            // The curve is at its default value before its first and after its last point. Keep it flat.
            if (xs.Count > 0 && covered[0].start < xs[0]) {
                Anchor(xs[0] - 1);
            }
            if (xs.Count > 0 && xs[^1] < covered[^1].stop) {
                Anchor(xs[^1] + 1);
            }
            anchors.Sort();
            // Both are in order now: anchors and the new points, and the old points between them.
            var added = new List<(int x, int y)>();
            int nextAnchor = 0;
            foreach (var range in ranges.OrderBy(r => r.start)) {
                while (nextAnchor < anchors.Count && anchors[nextAnchor].x < range.start) {
                    added.Add(anchors[nextAnchor++]);
                }
                foreach (var (x, y) in range.points) {
                    added.Add((x, (int)Math.Clamp(y, descriptor.min, descriptor.max)));
                }
            }
            added.AddRange(anchors.Skip(nextAnchor));
            var newXs = new List<int>(xs.Count + added.Count);
            var newYs = new List<int>(xs.Count + added.Count);
            void Add(int x, int y) {
                if (newXs.Count > 0 && newXs[^1] == x) {
                    newYs[^1] = y;
                } else {
                    newXs.Add(x);
                    newYs.Add(y);
                }
            }
            int old = 0;
            int hidden = 0;
            void AddOld(int until) {
                for (; old < xs.Count && xs[old] < until; old++) {
                    while (hidden < covered.Count && covered[hidden].stop < xs[old]) {
                        hidden++;
                    }
                    if (hidden == covered.Count || xs[old] < covered[hidden].start) {
                        Add(xs[old], ys[old]);
                    }
                }
            }
            foreach (var (x, y) in added) {
                AddOld(x);
                Add(x, y);
            }
            AddOld(int.MaxValue);
            return (newXs.ToArray(), newYs.ToArray());
        }

        /// <summary>
        /// How far points (the selected range, sorted, first and last are its ends) can move to the left.
        /// Only edited points have to stay inside the part, the plain line before them can leave it.
        /// </summary>
        public static int ClampMove(IReadOnlyList<(int x, int y)> points, int deltaX) {
            int firstEdited = points.Count > 2 ? points[1].x : points[0].x;
            return Math.Max(deltaX, -Math.Max(0, firstEdited));
        }

        /// <summary>
        /// Returns a copy of the points with the selected range moved by (deltaX, deltaY).
        /// A straight line fills the place it leaves, or the original stays there with <paramref name="copy"/>.
        /// The input lists are not modified.
        /// </summary>
        public static (int[] xs, int[] ys) MoveRange(
            IReadOnlyList<int> xs,
            IReadOnlyList<int> ys,
            IReadOnlyList<(int x, int y)> points,
            int deltaX,
            int deltaY,
            bool copy,
            UExpressionDescriptor descriptor) {
            deltaX = ClampMove(points, deltaX);
            if (deltaX == 0 && deltaY == 0) {
                return (xs.ToArray(), ys.ToArray());
            }
            var moved = points
                .Select(p => (x: p.x + deltaX, y: (int)Math.Clamp(p.y + deltaY, descriptor.min, descriptor.max)))
                .ToList();
            int inside = moved.FindIndex(p => p.x >= 0);
            if (inside > 0) {
                var (x0, y0) = moved[inside - 1];
                var (x1, y1) = moved[inside];
                moved.RemoveRange(0, inside);
                if (x1 > 0) {
                    moved.Insert(0, (0, (int)Math.Round(MusicMath.Linear(x0, x1, y0, y1, 0))));
                }
            }
            IReadOnlyList<int> baseXs = xs;
            IReadOnlyList<int> baseYs = ys;
            if (!copy) {
                (baseXs, baseYs) = ReplaceRange(
                    xs, ys, points[0].x, points[points.Count - 1].x, Array.Empty<(int x, int y)>(), descriptor);
            }
            return ReplaceRange(baseXs, baseYs, moved[0].x, moved[moved.Count - 1].x, moved, descriptor);
        }

        /// <summary>
        /// Returns a copy of the points, smoothened by a soft round brush. Null when it changes nothing.
        /// </summary>
        /// <param name="radius">Reach of the brush in ticks.</param>
        /// <param name="kernel">Distance in ticks over which values are averaged.</param>
        public static (int[] xs, int[] ys)? Smoothen(
            IReadOnlyList<int> xs,
            IReadOnlyList<int> ys,
            int center,
            int radius,
            int kernel,
            UExpressionDescriptor descriptor) {
            var curve = new UCurve(descriptor) { xs = xs.ToList(), ys = ys.ToList() };
            int kernelSteps = Math.Max(1, kernel / interval);
            int first = Math.Max(0, (center - radius + interval - 1) / interval * interval);
            var points = new List<(int x, int y)>();
            bool changed = false;
            for (int x = first; x <= center + radius; x += interval) {
                double total = 0;
                for (int i = -kernelSteps; i <= kernelSteps; i++) {
                    total += curve.Sample(x + i * interval);
                }
                int old = curve.Sample(x);
                double weight = 0.5 + 0.5 * Math.Cos(Math.PI * (x - center) / (double)radius);
                int y = (int)Math.Round(old + (total / (2 * kernelSteps + 1) - old) * weight);
                changed |= y != old;
                points.Add((x, y));
            }
            if (!changed) {
                return null;
            }
            return ReplaceRange(xs, ys, points[0].x, points[points.Count - 1].x, points, descriptor);
        }

        /// <summary>An S from (x0, y0) to (x1, y1). Strength 1 is a straight line.</summary>
        public static List<(int x, int y)> SCurve(int x0, int y0, int x1, int y1, double strength) {
            return Shape(x0, y0, x1, y1, (x, t) => y0 + (y1 - y0) * SCurveRatio(t, strength));
        }

        /// <summary>A sine wave around the line from (x0, y0) to (x1, y1), fading in and out at its ends.</summary>
        public static List<(int x, int y)> SineWave(int x0, int y0, int x1, int y1, double waveLength, double amplitude) {
            return Shape(x0, y0, x1, y1, (x, t) =>
                y0 + (y1 - y0) * t + amplitude * SineRatio(x - x0, x1 - x0, waveLength));
        }

        public static double SCurveRatio(double t, double strength) {
            double a = Math.Pow(t, strength);
            double b = Math.Pow(1 - t, strength);
            return a / (a + b);
        }

        /// <summary>-1 to 1 at <paramref name="x"/> ticks into a wave of <paramref name="length"/> ticks.</summary>
        public static double SineRatio(double x, double length, double waveLength) {
            double fade = Math.Max(interval, Math.Min(length * 0.1, waveLength));
            double envelope = Math.Min(Math.Clamp(x / fade, 0, 1), Math.Clamp((length - x) / fade, 0, 1));
            return Math.Sin(2 * Math.PI * x / waveLength) * envelope;
        }

        private static List<(int x, int y)> Shape(int x0, int y0, int x1, int y1, Func<int, double, double> value) {
            var points = new List<(int x, int y)>();
            for (int x = x0; x < x1; x += interval) {
                points.Add((x, (int)Math.Round(value(x, (x - x0) / (double)(x1 - x0)))));
            }
            points.Add((x1, y1));
            return points;
        }

        private static void InsertSorted(List<int> xs, List<int> ys, int x, int y) {
            int idx = xs.BinarySearch(x);
            if (idx >= 0) {
                ys[idx] = y;
            } else {
                xs.Insert(~idx, x);
                ys.Insert(~idx, y);
            }
        }
    }

    public class CurveSelection {
        public string? Abbr { get; private set; }
        public (int x, int y) StartPoint { get; set; } = (0, 0);
        public (int x, int y) EndPoint { get; set; } = (0, 0);
        private List<int> xs = new List<int>(); // tick from part start
        private List<int> ys = new List<int>();

        public CurveSelection() { }

        public bool HasValue(string? abbr = null) {
            return Abbr != null && (abbr == null || Abbr == abbr);
        }

        public void Clear() {
            Abbr = null;
            StartPoint = (0, 0);
            EndPoint = (0, 0);
            xs.Clear();
            ys.Clear();
        }

        public void Add (string abbr, (int x, int y) startPoint, (int x, int y) endPoint, IEnumerable<int> xs, IEnumerable<int> ys) {
            Abbr = abbr;
            StartPoint = startPoint;
            EndPoint = endPoint;
            this.xs.AddRange(xs);
            this.ys.AddRange(ys);
        }

        public void GetWholeCurveAndSelection(string abbr, UCurve? curve, out List<int> wholeXs, out List<int> wholeYs) {
            wholeXs = new List<int>();
            wholeYs = new List<int>();
            GetWholeCurveAndSelection(abbr, curve, wholeXs, wholeYs);
        }

        /// <summary>
        /// Same as the other overload, but fills the given lists (cleared first), so a caller that
        /// draws every frame can keep reusing two lists instead of copying the curve into new ones.
        /// </summary>
        public void GetWholeCurveAndSelection(string abbr, UCurve? curve, List<int> wholeXs, List<int> wholeYs) {
            wholeXs.Clear();
            wholeYs.Clear();
            if (curve != null) {
                wholeXs.AddRange(curve.xs);
                wholeYs.AddRange(curve.ys);
            }
            if (HasValue(abbr)) {
                bool flag = false;
                for (int i = 0; i < wholeXs.Count; i++) {
                    int x = wholeXs[i];
                    if (StartPoint.x < x) {
                        wholeXs.Insert(i, StartPoint.x);
                        wholeYs.Insert(i, StartPoint.y);
                        flag = true;
                        break;
                    }
                }
                if (!flag) {
                    wholeXs.Add(StartPoint.x);
                    wholeYs.Add(StartPoint.y);
                }

                if (StartPoint.x != EndPoint.x) {
                    flag = false;
                    for (int i = 0; i < wholeXs.Count; i++) {
                        int x = wholeXs[i];
                        if (EndPoint.x < x) {
                            wholeXs.Insert(i, EndPoint.x);
                            wholeYs.Insert(i, EndPoint.y);
                            flag = true;
                            break;
                        }
                    }
                    if (!flag) {
                        wholeXs.Add(EndPoint.x);
                        wholeYs.Add(EndPoint.y);
                    }
                }
            }
        }

        public void GetSelectedRange(string abbr, out List<int> xs, out List<int> ys) {
            xs = new List<int>();
            ys = new List<int>();
            if (!HasValue(abbr)) {
                return;
            }
            xs.Add(StartPoint.x);
            ys.Add(StartPoint.y);
            xs.AddRange(this.xs);
            ys.AddRange(this.ys);
            xs.Add(EndPoint.x);
            ys.Add(EndPoint.y);
        }

        public CurveSelection Clone() {
            return new CurveSelection() {
                Abbr = Abbr,
                StartPoint = StartPoint,
                EndPoint = EndPoint,
                xs = new List<int>(xs),
                ys = new List<int>(ys)
            };
        }
    }
}
