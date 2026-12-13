using System;
using System.Collections.Generic;
using System.Linq;
using YamlDotNet.Serialization;

namespace OpenUtau.Core.Ustx {
    /// <summary>A dot of the expression Point tool. Never changed in place, so curves can share it.</summary>
    public class CurveDot {
        /// <summary>Tick from the start of the part.</summary>
        public int x;
        public int y;
        /// <summary>Shape of the line to the next dot.</summary>
        public PitchPointShape shape = PitchPointShape.sp;
        /// <summary>No line to the next dot.</summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitDefaults)]
        public bool end;
        /// <summary>First or last of a line that was drawn another way, which ends here: not joined to new dots.</summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitDefaults)]
        public bool closed;
        /// <summary>Placed on a line that was drawn another way, not yet edited as a dot.</summary>
        [YamlIgnore] public bool found;

        public CurveDot() { }
        public CurveDot(int x, int y, PitchPointShape shape = PitchPointShape.sp, bool end = false, bool found = false, bool closed = false) {
            this.x = x;
            this.y = y;
            this.shape = shape;
            this.end = end;
            this.found = found;
            this.closed = closed;
        }

        public CurveDot With(int? x = null, int? y = null, PitchPointShape? shape = null, bool? end = null, bool? found = null, bool? closed = null) {
            return new CurveDot(x ?? this.x, y ?? this.y, shape ?? this.shape,
                end ?? this.end, found ?? this.found, closed ?? this.closed);
        }

        public bool SameLine(CurveDot other) {
            return x == other.x && y == other.y && shape == other.shape && end == other.end;
        }
    }

    /// <summary>
    /// Dots on top of a curve. The curve stays the only thing that is rendered: editing a dot writes the line
    /// between the dots into the curve. Every other edit only changes the curve, so a stored dot counts only while
    /// the curve still follows it, and a line without dots gets them by fitting (<see cref="Resolve"/>).
    /// </summary>
    public static class CurveDots {
        const int interval = UCurve.interval;
        /// <summary>Plain stretches from this length on separate two lines.</summary>
        const int plainGap = 20;

        /// <summary>How far the curve may be from the dots' line.</summary>
        public static double Tolerance(UExpressionDescriptor descriptor) {
            return Math.Max(0.6, Math.Min(10, (descriptor.max - descriptor.min) * 0.01));
        }

        static int Default(UExpressionDescriptor descriptor) => (int)descriptor.CustomDefaultValue;

        static bool Linked(IReadOnlyList<CurveDot> dots, int index) {
            return index >= 0 && index + 1 < dots.Count && !dots[index].end;
        }

        // Follows its neighbours without going past them.
        static double Slope(IReadOnlyList<CurveDot> dots, int index) {
            if (!Linked(dots, index - 1) || !Linked(dots, index)) {
                return 0;
            }
            double left = (dots[index].y - dots[index - 1].y) / (double)(dots[index].x - dots[index - 1].x);
            double right = (dots[index + 1].y - dots[index].y) / (double)(dots[index + 1].x - dots[index].x);
            return left * right <= 0 ? 0 : 2 * left * right / (left + right);
        }

        /// <summary>Value of the line from dot <paramref name="index"/> to the next one.</summary>
        public static double Value(IReadOnlyList<CurveDot> dots, int index, int x) {
            var a = dots[index];
            var b = dots[index + 1];
            if (a.shape != PitchPointShape.sp) {
                return MusicMath.InterpolateShape(a.x, b.x, a.y, b.y, x, a.shape);
            }
            double width = b.x - a.x;
            double t = (x - a.x) / width;
            double t2 = t * t;
            double t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * a.y + (t3 - 2 * t2 + t) * width * Slope(dots, index)
                + (3 * t2 - 2 * t3) * b.y + (t3 - t2) * width * Slope(dots, index + 1);
        }

        static IEnumerable<(int x, int y)> Line(IReadOnlyList<CurveDot> dots, int index) {
            var a = dots[index];
            var b = dots[index + 1];
            yield return (a.x, a.y);
            if (a.shape != PitchPointShape.l && a.y != b.y) {
                for (int x = a.x + interval; x < b.x; x += interval) {
                    yield return (x, (int)Math.Round(Value(dots, index, x)));
                }
            }
            yield return (b.x, b.y);
        }

        /// <summary>
        /// The dots of a curve: the stored ones the curve still follows, and a few for every other line on it.
        /// </summary>
        public static List<CurveDot> Resolve(UCurve? curve) {
            if (curve == null || curve.descriptor == null) {
                return new List<CurveDot>();
            }
            var dots = Followed(curve);
            return curve.xs.Count == 0 ? dots : AddFound(curve, dots);
        }

        static List<CurveDot> Followed(UCurve curve) {
            var result = new List<CurveDot>();
            var dots = curve.dots;
            if (dots == null) {
                return result;
            }
            double tolerance = Tolerance(curve.descriptor);
            int plain = Default(curve.descriptor);
            bool On(CurveDot dot) => Math.Abs(curve.Sample(dot.x) - dot.y) <= tolerance;
            bool linkedLeft = false;
            for (int i = 0; i < dots.Count; i++) {
                var dot = dots[i];
                bool on = On(dot);
                bool linked = on && Linked(dots, i) && On(dots[i + 1]);
                if (linked) {
                    for (int x = dot.x + interval; linked && x < dots[i + 1].x; x += interval) {
                        linked = Math.Abs(curve.Sample(x) - Value(dots, i, x)) <= tolerance;
                    }
                }
                bool alone = on && !Linked(dots, i) && !Linked(dots, i - 1)
                    && curve.Sample(dot.x - interval) == plain && curve.Sample(dot.x + interval) == plain;
                if (linked || linkedLeft || alone) {
                    result.Add(dot.With(end: !linked, found: false));
                }
                linkedLeft = linked;
            }
            return result;
        }

        static List<CurveDot> AddFound(UCurve curve, List<CurveDot> dots) {
            int plain = Default(curve.descriptor);
            double tolerance = Tolerance(curve.descriptor);
            int first = (int)Math.Floor(curve.xs[0] / (double)interval) - 1;
            int count = (int)Math.Ceiling(curve.xs[^1] / (double)interval) + 2 - first;
            var values = new int[count];
            var free = new bool[count];
            var joined = new bool[count];
            for (int i = 0, next = 0; i < count; i++) {
                int x = (first + i) * interval;
                while (next < curve.xs.Count && curve.xs[next] < x) {
                    next++;
                }
                if (next < curve.xs.Count && curve.xs[next] == x) {
                    values[i] = curve.ys[next];
                } else if (next > 0 && next < curve.xs.Count) {
                    values[i] = (int)Math.Round(MusicMath.Linear(
                        curve.xs[next - 1], curve.xs[next], curve.ys[next - 1], curve.ys[next], x));
                } else {
                    values[i] = plain;
                }
                free[i] = values[i] != plain;
            }
            int Index(double x) => (int)Math.Round(x / interval) - first;
            for (int i = 0; i < dots.Count; i++) {
                bool linked = Linked(dots, i);
                bool alone = !linked && !Linked(dots, i - 1);
                int from = Index(dots[i].x) - (alone ? 1 : 0);
                int to = linked ? Index(dots[i + 1].x) : Index(dots[i].x) + (alone ? 1 : 0);
                for (int j = Math.Max(0, from); j <= Math.Min(count - 1, to); j++) {
                    free[j] = false;
                    joined[j] |= !alone;
                }
            }
            var result = new List<CurveDot>();
            int nextDot = 0;
            int at = 0;
            while (true) {
                while (at < count && !free[at]) {
                    at++;
                }
                if (at >= count) {
                    break;
                }
                int start = at;
                int last = at;
                // Until a dot or a long enough plain stretch.
                for (; at < count && at - last <= plainGap / interval; at++) {
                    if (free[at]) {
                        last = at;
                    } else if (values[at] != plain || joined[at]) {
                        break;
                    }
                }
                int stop = last;
                at = last + 1;
                while (nextDot < dots.Count && Index(dots[nextDot].x) < start) {
                    result.Add(dots[nextDot++]);
                }
                // Dots inside are alone and on the plain line: the new ones replace them.
                while (nextDot < dots.Count && Index(dots[nextDot].x) <= stop) {
                    nextDot++;
                }
                var left = result.Count > 0 && Index(result[^1].x) == start - 1 ? result[^1] : null;
                var right = nextDot < dots.Count && Index(dots[nextDot].x) == stop + 1 ? dots[nextDot] : null;
                bool spike = start == stop;
                bool softStart = !spike && StartsSoftly(values[start], values[start + 1], plain);
                bool softStop = !spike && StartsSoftly(values[stop], values[stop - 1], plain);
                if (left != null || softStart) {
                    start--;
                }
                if (right != null || softStop) {
                    stop++;
                }
                var fitted = Fit(values, start, stop, tolerance);
                for (int i = 0; i < fitted.Count; i++) {
                    var (index, shape) = fitted[i];
                    bool end = i == fitted.Count - 1;
                    if (i == 0 && left != null) {
                        result[^1] = left.With(shape: shape, end: end);
                    } else if (!end || right == null) {
                        result.Add(new CurveDot(
                            (first + index) * interval, values[index], shape, end, found: true, closed: i == 0 || end));
                    }
                }
            }
            result.AddRange(dots.Skip(nextDot));
            return result;
        }

        // A line that rises from the plain value starts there, not one step later.
        static bool StartsSoftly(int value, int next, int plain) {
            return Math.Abs(value - plain) <= 1.5 * Math.Abs(next - value) + 1;
        }

        static readonly PitchPointShape[] fitShapes = {
            PitchPointShape.io, PitchPointShape.l, PitchPointShape.i, PitchPointShape.o,
        };

        static List<(int index, PitchPointShape shape)> Fit(int[] values, int start, int stop, double tolerance) {
            var result = new List<(int, PitchPointShape)>();
            var todo = new Stack<(int a, int b)>();
            if (start < stop) {
                todo.Push((start, stop));
            }
            while (todo.Count > 0) {
                var (a, b) = todo.Pop();
                var best = PitchPointShape.l;
                double bestError = double.MaxValue;
                int worst = a;
                foreach (var shape in fitShapes) {
                    double error = 0;
                    int at = a;
                    for (int i = a + 1; i < b; i++) {
                        double e = Math.Abs(values[i] - MusicMath.InterpolateShape(a, b, values[a], values[b], i, shape));
                        if (e > error) {
                            (error, at) = (e, i);
                        }
                    }
                    if (error < bestError) {
                        (best, bestError, worst) = (shape, error, at);
                    }
                }
                if (bestError <= tolerance || b - a < 2) {
                    result.Add((a, best));
                    continue;
                }
                // Dots belong on the tops and bottoms.
                int low = Math.Min(values[a], values[b]);
                int high = Math.Max(values[a], values[b]);
                double beyond = tolerance;
                for (int i = a + 1; i < b; i++) {
                    int over = Math.Max(values[i] - high, low - values[i]);
                    if (over > beyond) {
                        (beyond, worst) = (over, i);
                    }
                }
                todo.Push((worst, b));
                todo.Push((a, worst));
            }
            result.Add((stop, PitchPointShape.sp));
            return result;
        }

        /// <summary>
        /// Adds a dot, or finds the one that is already there. On a line it becomes part of it. On the plain line
        /// it is joined to the dots next to it, unless those belong to a line that is finished or drawn another way.
        /// </summary>
        public static List<CurveDot> Add(
            IReadOnlyList<CurveDot> dots, int x, int y, int barTicks, UExpressionDescriptor descriptor, out int index) {
            var result = dots.ToList();
            x = Math.Max(0, x);
            index = result.FindIndex(dot => Math.Abs(dot.x - x) < interval);
            if (index >= 0) {
                return Move(result, index, result[index].x, y, descriptor);
            }
            index = result.FindIndex(dot => dot.x > x);
            if (index < 0) {
                index = result.Count;
            }
            var shape = PitchPointShape.sp;
            bool end = false;
            if (Linked(result, index - 1)) {
                if (result[index - 1].shape == PitchPointShape.l) {
                    shape = PitchPointShape.l;
                } else {
                    result[index - 1] = result[index - 1].With(shape: PitchPointShape.sp);
                }
            } else {
                if (index > 0) {
                    bool join = Joins(result, index - 1, !Linked(result, index - 2), x, barTicks, descriptor);
                    result[index - 1] = result[index - 1].With(shape: join ? PitchPointShape.sp : null, end: !join);
                }
                end = index == result.Count || !Joins(result, index, !Linked(result, index), x, barTicks, descriptor);
            }
            result.Insert(index, new CurveDot(x, (int)Math.Clamp(y, descriptor.min, descriptor.max), shape, end));
            return result;
        }

        static bool Joins(List<CurveDot> dots, int index, bool alone, int x, int barTicks, UExpressionDescriptor descriptor) {
            var dot = dots[index];
            int distance = Math.Abs(dot.x - x);
            if (distance < 2 * interval) {
                return true;
            }
            if (dot.closed) {
                return false;
            }
            return distance <= (alone || dot.y != Default(descriptor) ? 4 * barTicks : barTicks);
        }

        /// <summary>Moves a dot, up to the dots next to it.</summary>
        public static List<CurveDot> Move(IReadOnlyList<CurveDot> dots, int index, int x, int y, UExpressionDescriptor descriptor) {
            var result = dots.ToList();
            int min = index > 0 ? dots[index - 1].x + (Linked(dots, index - 1) ? 1 : 2) * interval : 0;
            int max = index + 1 < dots.Count ? dots[index + 1].x - (Linked(dots, index) ? 1 : 2) * interval : int.MaxValue;
            x = min <= max ? Math.Clamp(x, min, max) : dots[index].x;
            result[index] = dots[index].With(x: x, y: (int)Math.Clamp(y, descriptor.min, descriptor.max), found: false, closed: false);
            return result;
        }

        /// <summary>Deletes a dot. The dots next to it are joined if both were joined to it.</summary>
        public static List<CurveDot> Remove(IReadOnlyList<CurveDot> dots, int index) {
            var result = dots.ToList();
            if (index > 0 && dots[index].end) {
                result[index - 1] = result[index - 1].With(end: true);
            }
            result.RemoveAt(index);
            return result;
        }

        public static List<CurveDot> SetShape(IReadOnlyList<CurveDot> dots, int index, PitchPointShape shape) {
            var result = dots.ToList();
            result[index] = result[index].With(shape: shape);
            return result;
        }

        /// <summary>
        /// The dots to store after an edit around <paramref name="index"/>: the line that was edited
        /// and those stored before. Other found dots are found again.
        /// </summary>
        public static List<CurveDot>? Keep(IReadOnlyList<CurveDot> dots, int index) {
            var result = new List<CurveDot>();
            for (int start = 0; start < dots.Count;) {
                int stop = start;
                while (Linked(dots, stop)) {
                    stop++;
                }
                bool edited = start <= index && index <= stop;
                for (int i = start; i <= stop; i++) {
                    if (edited || !dots[i].found) {
                        result.Add(dots[i].With(
                            found: false, end: i == stop || !edited && dots[i + 1].found));
                    }
                }
                start = stop + 1;
            }
            return result.Count > 0 ? result : null;
        }

        /// <summary>Writes the lines that differ between two states of the dots into the curve's points.</summary>
        public static (int[] xs, int[] ys) Bake(
            IReadOnlyList<int> xs,
            IReadOnlyList<int> ys,
            IReadOnlyList<CurveDot> before,
            IReadOnlyList<CurveDot> after,
            UExpressionDescriptor descriptor) {
            int head = 0;
            while (head < before.Count && head < after.Count && before[head].SameLine(after[head])) {
                head++;
            }
            if (head == before.Count && head == after.Count) {
                return (xs.ToArray(), ys.ToArray());
            }
            int tail = 0;
            while (tail < before.Count - head && tail < after.Count - head
                && before[before.Count - 1 - tail].SameLine(after[after.Count - 1 - tail])) {
                tail++;
            }
            // The unchanged dots next to the change, and one more where a smooth line bends differently now.
            int from = head - 1;
            if (Linked(after, from) && Linked(after, from - 1) && after[from - 1].shape == PitchPointShape.sp) {
                from--;
            }
            int to = after.Count - tail;
            if (Linked(after, to) && after[to].shape == PitchPointShape.sp) {
                to++;
            }

            int plain = Default(descriptor);
            var points = new SortedDictionary<int, int>();
            if (from < 0) {
                from = 0;
                int start = new[] { before, after }.Where(dots => dots.Count > 0).Min(dots => dots[0].x) - interval;
                points[start] = plain;
                if (after.Count > 0) {
                    points[after[0].x - interval] = plain;
                }
            }
            if (to >= after.Count) {
                to = after.Count - 1;
                int stop = new[] { before, after }.Where(dots => dots.Count > 0).Max(dots => dots[^1].x) + interval;
                points[stop] = plain;
                if (after.Count > 0) {
                    points[after[^1].x + interval] = plain;
                }
            }
            for (int i = from; i <= to; i++) {
                points[after[i].x] = after[i].y;
                if (i == to) {
                    break;
                }
                if (after[i].end) {
                    points[after[i].x + interval] = plain;
                    points[after[i + 1].x - interval] = plain;
                } else {
                    foreach (var (x, y) in Line(after, i)) {
                        points[x] = y;
                    }
                }
            }
            return UCurve.ReplaceRange(xs, ys, points.Keys.First(), points.Keys.Last(),
                points.Select(p => (p.Key, p.Value)).ToList(), descriptor);
        }

        /// <summary>Moves (or copies) the stored dots of a range together with its piece of the curve.</summary>
        public static List<CurveDot>? MoveRange(
            List<CurveDot>? dots, int start, int stop, int deltaX, int deltaY, bool copy, UExpressionDescriptor descriptor) {
            if (dots == null || deltaX == 0 && deltaY == 0) {
                return dots;
            }
            var moved = dots
                .Where(dot => start <= dot.x && dot.x <= stop && dot.x + deltaX >= 0)
                .Select(dot => dot.With(x: dot.x + deltaX, y: (int)Math.Clamp(dot.y + deltaY, descriptor.min, descriptor.max)));
            var kept = dots.Where(dot => (copy || dot.x < start || stop < dot.x)
                && (dot.x < start + deltaX || stop + deltaX < dot.x));
            var result = kept.Concat(moved).OrderBy(dot => dot.x).ToList();
            return result.Count > 0 ? result : null;
        }
    }
}
