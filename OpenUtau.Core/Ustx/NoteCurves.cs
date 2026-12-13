using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUtau.Core.Ustx {
    /// <summary>Which curves go along when notes are moved, copied or deleted.</summary>
    public enum CurveFollow {
        Off = 0,
        Pitch = 1,
        All = 2,
    }

    /// <summary>The pieces of the curves that belong to some notes of a part, in ticks of that part.</summary>
    public class NoteCurveClip {
        /// <summary>Space around a note that belongs to it, where no other note is: slides and fades.</summary>
        public const int Margin = 120;

        /// <summary>Notes next to each other, and the ticks that belong to them.</summary>
        public readonly record struct Range(int First, int End, int Start, int Stop);

        public class Piece {
            /// <summary>Empty where the curve is at its default value.</summary>
            public List<(int x, int y)> points = new List<(int x, int y)>();
            public List<CurveDot> dots = new List<CurveDot>();
        }

        public readonly List<Range> ranges = new List<Range>();
        /// <summary>A piece for every range.</summary>
        public readonly Dictionary<string, List<Piece>> curves = new Dictionary<string, List<Piece>>();
        public readonly Dictionary<string, List<List<(int x, float y)>>> maskedCurves
            = new Dictionary<string, List<List<(int x, float y)>>>();

        public NoteCurveClip(UVoicePart part, ICollection<UNote> notes) {
            FindRanges(part, notes);
            foreach (var curve in part.curves.Where(c => c.descriptor != null && c.xs.Count > 0)) {
                curves[curve.abbr] = ranges.Select(range => Cut(curve, range)).ToList();
            }
            foreach (var curve in part.maskedCurves) {
                var steps = curve.ToSteps();
                maskedCurves[curve.abbr] = ranges.Select(range => steps
                    .Where(step => range.Start <= step.Key && step.Key <= range.Stop)
                    .Select(step => (step.Key, step.Value)).ToList()).ToList();
            }
        }

        public static bool Follows(CurveFollow follow, string abbr) {
            return follow == CurveFollow.All
                || follow == CurveFollow.Pitch && (abbr == Format.Ustx.PITD || abbr == Format.Ustx.PITO);
        }

        void FindRanges(UVoicePart part, ICollection<UNote> notes) {
            var selected = notes as HashSet<UNote> ?? notes.ToHashSet();
            var ordered = part.notes.OrderBy(note => note.position).ToList();
            for (int i = 0; i < ordered.Count; i++) {
                if (!selected.Contains(ordered[i])) {
                    continue;
                }
                int before = i > 0 ? ordered[i - 1].End : int.MinValue;
                int first = ordered[i].position;
                int end = ordered[i].End;
                while (i + 1 < ordered.Count && selected.Contains(ordered[i + 1])) {
                    i++;
                    end = Math.Max(end, ordered[i].End);
                }
                int after = i + 1 < ordered.Count ? ordered[i + 1].position : int.MaxValue;
                int start = first - Space((long)first - before);
                int stop = end + Space((long)after - end) - UCurve.interval;
                ranges.Add(new Range(first, end, Math.Max(0, start), Math.Max(stop, first)));
            }
        }

        // Two notes share a short gap.
        static int Space(long gap) {
            return (int)Math.Clamp(gap / 2 / UCurve.interval * UCurve.interval, 0, Margin);
        }

        static Piece Cut(UCurve curve, Range range) {
            var piece = new Piece();
            if (curve.dots != null) {
                piece.dots.AddRange(curve.dots.Where(dot => range.Start <= dot.x && dot.x <= range.Stop));
            }
            if (curve.IsEmptyBetween(range.Start, range.Stop, (int)curve.descriptor.CustomDefaultValue)) {
                return piece;
            }
            piece.points.Add((range.Start, curve.Sample(range.Start)));
            int index = curve.xs.BinarySearch(range.Start);
            for (index = index < 0 ? ~index : index + 1; index < curve.xs.Count && curve.xs[index] < range.Stop; index++) {
                piece.points.Add((curve.xs[index], curve.ys[index]));
            }
            if (range.Stop > range.Start) {
                piece.points.Add((range.Stop, curve.Sample(range.Stop)));
            }
            return piece;
        }
    }

    /// <summary>
    /// Lets the curves of a part follow some notes. Always starts from the curves as they were when it was made,
    /// so that dragging notes across others leaves those alone.
    /// </summary>
    public class NoteCurveEdit {
        /// <summary>Where the pieces are. Not placed: deleted.</summary>
        public readonly record struct Place(bool Placed, int DeltaTick, int DeltaTone);

        class CurveState {
            public UExpressionDescriptor descriptor = null!;
            public UCurve? before;
            public int[] xs = null!;
            public int[] ys = null!;
            public List<CurveDot> dots = null!;
        }

        class MaskedState {
            public UExpressionDescriptor descriptor = null!;
            public UMaskedCurve? before;
            public SortedDictionary<int, float> steps = null!;
        }

        public readonly UVoicePart part;
        readonly NoteCurveClip clip;
        readonly Dictionary<string, CurveState> curves = new Dictionary<string, CurveState>();
        readonly Dictionary<string, MaskedState> maskedCurves = new Dictionary<string, MaskedState>();
        readonly List<(int start, int end)> others;

        /// <param name="notes">The notes the clip was cut from, when they are in the part.</param>
        /// <param name="cut">Whether the pieces leave their place, which goes back to the default value.</param>
        public NoteCurveEdit(
            UProject project, UVoicePart part, NoteCurveClip clip, ICollection<UNote> notes, bool cut, CurveFollow follow) {
            this.part = part;
            this.clip = clip;
            var ignored = notes as HashSet<UNote> ?? notes.ToHashSet();
            others = part.notes.Where(note => !ignored.Contains(note)).Select(note => (note.position, note.End)).ToList();
            var track = project.tracks[part.trackNo];
            foreach (var abbr in part.curves.Select(c => c.abbr).Union(clip.curves.Keys)) {
                var curve = part.curves.FirstOrDefault(c => c.abbr == abbr);
                if (!NoteCurveClip.Follows(follow, abbr)
                    // An empty curve is not in the clip.
                    || (curve == null || curve.IsEmpty && curve.dots == null)
                        && (!clip.curves.TryGetValue(abbr, out var pieces)
                            || pieces.All(piece => piece.points.Count == 0 && piece.dots.Count == 0))
                    || !track.TryGetExpDescriptor(project, abbr, out var descriptor)
                    || descriptor.type != UExpressionType.Curve) {
                    continue;
                }
                curves[abbr] = Prepare(curve, descriptor, cut);
            }
            foreach (var abbr in part.maskedCurves.Select(c => c.abbr).Union(clip.maskedCurves.Keys)) {
                var curve = part.maskedCurves.FirstOrDefault(c => c.abbr == abbr);
                if (!NoteCurveClip.Follows(follow, abbr)
                    || curve == null && (!clip.maskedCurves.TryGetValue(abbr, out var steps0)
                        || steps0.All(piece => piece.Count == 0))
                    || !track.TryGetExpDescriptor(project, abbr, out var descriptor)) {
                    continue;
                }
                var steps = curve?.ToSteps() ?? new SortedDictionary<int, float>();
                if (cut) {
                    int count = steps.Count;
                    foreach (var range in clip.ranges) {
                        Remove(steps, range.Start, range.Stop);
                    }
                    Cuts |= steps.Count < count;
                }
                maskedCurves[abbr] = new MaskedState { descriptor = descriptor, before = curve?.Clone(), steps = steps };
            }
        }

        public bool IsEmpty => curves.Count == 0 && maskedCurves.Count == 0;
        /// <summary>Whether any of the notes has something on its curves that was cut.</summary>
        public bool Cuts { get; private set; }
        public bool HasPitchOverride => maskedCurves.ContainsKey(Format.Ustx.PITO);
        public string[] Abbrs => curves.Keys.Concat(maskedCurves.Keys).ToArray();

        CurveState Prepare(UCurve? curve, UExpressionDescriptor descriptor, bool cut) {
            var state = new CurveState {
                descriptor = descriptor,
                before = curve?.Clone(),
                xs = curve?.xs.ToArray() ?? Array.Empty<int>(),
                ys = curve?.ys.ToArray() ?? Array.Empty<int>(),
                dots = curve?.dots?.ToList() ?? new List<CurveDot>(),
            };
            if (cut && curve != null) {
                int plain = (int)descriptor.CustomDefaultValue;
                var edited = clip.ranges
                    .Where(range => !curve.IsEmptyBetween(range.Start, range.Stop, plain))
                    .Select(range => Flat(range.Start, range.Stop, plain)).ToList();
                (state.xs, state.ys) = UCurve.ReplaceRanges(state.xs, state.ys, edited, descriptor);
                int dots = state.dots.RemoveAll(
                    dot => clip.ranges.Any(range => range.Start <= dot.x && dot.x <= range.Stop));
                Cuts |= edited.Count > 0 || dots > 0;
            }
            return state;
        }

        static (int start, int stop, IReadOnlyList<(int x, int y)> points) Flat(int start, int stop, int value) {
            return (start, stop, new[] { (start, value), (stop, value) });
        }

        static void Remove(SortedDictionary<int, float> steps, int start, int stop) {
            foreach (int x in steps.Keys.Where(x => start <= x && x <= stop).ToList()) {
                steps.Remove(x);
            }
        }

        /// <summary>The curves as they were.</summary>
        public void Restore() {
            lock (part) {
                foreach (var (abbr, state) in curves) {
                    if (state.before == null) {
                        part.curves.RemoveAll(c => c.abbr == abbr);
                    } else {
                        Set(abbr, state, state.before.xs, state.before.ys, state.before.dots);
                    }
                }
                foreach (var (abbr, state) in maskedCurves) {
                    part.maskedCurves.RemoveAll(c => c.abbr == abbr);
                    if (state.before != null) {
                        part.maskedCurves.Add(state.before.Clone());
                    }
                }
            }
        }

        public void Apply(Place place) {
            lock (part) {
                // Not into the notes at the new place, except for what is under the notes themselves.
                var targets = place.Placed
                    ? clip.ranges.Select(range => Target(range, place.DeltaTick)).ToList()
                    : new List<(int start, int stop)>();
                foreach (var (abbr, state) in curves) {
                    ApplyCurve(abbr, state, place, targets);
                }
                foreach (var (abbr, state) in maskedCurves) {
                    ApplyMasked(abbr, state, place, targets);
                }
            }
        }

        (int start, int stop) Target(NoteCurveClip.Range range, int delta) {
            int first = range.First + delta;
            int end = range.End + delta;
            int start = Math.Max(0, range.Start + delta);
            int stop = range.Stop + delta;
            foreach (var other in others) {
                if (other.start < first) {
                    start = Math.Max(start, Math.Min(other.end, first));
                }
                if (other.end > end) {
                    stop = Math.Min(stop, Math.Max(other.start, end) - UCurve.interval);
                }
            }
            return (start, Math.Max(start, stop));
        }

        void ApplyCurve(string abbr, CurveState state, Place place, List<(int start, int stop)> targets) {
            int plain = (int)state.descriptor.CustomDefaultValue;
            var cleared = new UCurve(state.descriptor) { xs = state.xs.ToList(), ys = state.ys.ToList() };
            clip.curves.TryGetValue(abbr, out var pieces);
            var ranges = new List<(int start, int stop, IReadOnlyList<(int x, int y)> points)>();
            var dots = state.dots.ToList();
            for (int i = 0; i < targets.Count; i++) {
                var (start, stop) = targets[i];
                dots.RemoveAll(dot => start <= dot.x && dot.x <= stop);
                var piece = pieces?[i];
                if (piece == null || piece.points.Count == 0) {
                    if (!cleared.IsEmptyBetween(start, stop, plain)) {
                        ranges.Add(Flat(start, stop, plain));
                    }
                } else {
                    ranges.Add((start, stop, Trim(piece.points, place.DeltaTick, start, stop)));
                }
                if (piece != null) {
                    dots.AddRange(piece.dots.Select(dot => dot.With(x: dot.x + place.DeltaTick))
                        .Where(dot => start <= dot.x && dot.x <= stop));
                }
            }
            var (xs, ys) = UCurve.ReplaceRanges(state.xs, state.ys, ranges, state.descriptor);
            Set(abbr, state, xs, ys, dots.Count > 0 ? dots.OrderBy(dot => dot.x).ToList() : null);
        }

        static List<(int x, int y)> Trim(List<(int x, int y)> points, int delta, int start, int stop) {
            int Sample(int x) {
                int after = points.FindIndex(p => p.x + delta >= x);
                if (after < 0) {
                    return points[^1].y;
                }
                var b = points[after];
                if (after == 0 || b.x + delta == x) {
                    return b.y;
                }
                var a = points[after - 1];
                return (int)Math.Round(MusicMath.Linear(a.x + delta, b.x + delta, a.y, b.y, x));
            }
            var result = new List<(int x, int y)> { (start, Sample(start)) };
            result.AddRange(points.Select(p => (x: p.x + delta, p.y)).Where(p => start < p.x && p.x < stop));
            if (stop > start) {
                result.Add((stop, Sample(stop)));
            }
            return result;
        }

        void Set(string abbr, CurveState state, IEnumerable<int> xs, IEnumerable<int> ys, List<CurveDot>? dots) {
            var curve = part.curves.FirstOrDefault(c => c.abbr == abbr);
            if (curve == null) {
                curve = new UCurve(state.descriptor);
                part.curves.Add(curve);
            }
            curve.xs = xs.ToList();
            curve.ys = ys.ToList();
            curve.dots = dots?.ToList();
        }

        void ApplyMasked(string abbr, MaskedState state, Place place, List<(int start, int stop)> targets) {
            int deltaTick = UMaskedCurve.Snap(place.DeltaTick);
            // The override is the pitch itself, not an offset from the note.
            int deltaValue = abbr == Format.Ustx.PITO ? place.DeltaTone * 100 : 0;
            clip.maskedCurves.TryGetValue(abbr, out var pieces);
            var steps = new SortedDictionary<int, float>(state.steps);
            for (int i = 0; i < targets.Count; i++) {
                var (start, stop) = targets[i];
                Remove(steps, start, stop);
                if (pieces == null) {
                    continue;
                }
                foreach (var (x, y) in pieces[i]) {
                    if (start <= x + deltaTick && x + deltaTick <= stop) {
                        steps[x + deltaTick] = Math.Clamp(y + deltaValue, state.descriptor.min, state.descriptor.max);
                    }
                }
            }
            part.maskedCurves.RemoveAll(c => c.abbr == abbr);
            if (steps.Count > 0) {
                var curve = new UMaskedCurve(abbr);
                curve.SetSteps(steps);
                part.maskedCurves.Add(curve);
            }
        }
    }
}
