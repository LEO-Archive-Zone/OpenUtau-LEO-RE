using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenUtau.Core.Ustx {
    /// <summary>
    /// The pitch a note makes by itself, its pitch points and vibrato, in cents from the tone of the note that
    /// sounds. The same sum as in RenderPhrase, so it can be moved to the PITD curve without changing the sound.
    /// </summary>
    public class NotePitch {
        /// <summary>
        /// How much longer than needed a pitch that does not start at the note's tone is held before a phrase, for
        /// consonants that get longer later.
        /// </summary>
        const int lead = 120;

        public readonly UNote note;
        /// <summary>Ticks from the start of the part. The pitch is 0 before Start and from End on.</summary>
        public readonly int Start;
        public readonly int End;
        /// <summary>
        /// The renderer works in steps of 5 ticks, and begins a note's pitch and ends its vibrato up to a step too early.
        /// Where that is heard depends on the phrase, so it is the same for every tick a step can fall on.
        /// </summary>
        const int early = UCurve.interval - 1;

        readonly UNote? previous;
        readonly bool joined;
        readonly bool replace;
        readonly List<PitchPoint> points;
        readonly CubicSplineSegment?[] splines;
        readonly float vibratoPeriod;
        readonly bool vibrato;

        /// <param name="replace">What has to be added when the note gets a plain pitch instead.</param>
        public NotePitch(UProject project, UVoicePart part, UNote note, bool withVibrato = true, bool replace = false) {
            this.note = note;
            this.replace = replace;
            previous = note.Prev;
            var axis = project.timeAxis;
            double noteMs = axis.TickPosToMsPos(part.position + note.position);
            float tone = note.AdjustedTone * 100;
            points = note.pitch.data
                .Select(p => new PitchPoint(axis.MsPosToTickPos(noteMs + p.X) - part.position, p.Y * 10 + tone, p.shape))
                .ToList();
            joined = previous != null && previous.End >= note.position;
            if (points.Count == 0) {
                points.Add(new PitchPoint(note.position, tone, PitchPointShape.io, true));
                points.Add(new PitchPoint(note.End, tone, PitchPointShape.io, true));
            }
            int first = joined ? note.position : PhraseStart(project, part, note);
            if (points[0].X > first) {
                points.Insert(0, new PitchPoint(first, points[0].Y, PitchPointShape.io, true));
            }
            Start = (int)Math.Ceiling(points[0].X) - (!joined ? lead : replace ? early : 0);
            if (!joined && previous != null) {
                // Another phrase, up to and including its end: the slide is not heard there.
                Start = Math.Max(Start, previous.End + 1);
            }
            if (points[^1].X < note.End) {
                points.Add(new PitchPoint(note.End, points[^1].Y, PitchPointShape.io, true));
            }
            splines = new CubicSplineSegment?[points.Count - 1];
            for (int i = 0; i < splines.Length; i++) {
                if (note.pitch.data.Count > 2 && points[i].shape == PitchPointShape.sp && !points[i + 1].autoCompleted) {
                    var a = points[Math.Max(0, i - 1)];
                    var b = points[Math.Min(points.Count - 1, i + 2)];
                    splines[i] = new CubicSplineSegment(
                        a.X, a.Y, points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, b.X, b.Y);
                }
            }
            vibrato = withVibrato && note.vibrato.length > 0;
            vibratoPeriod = (float)(note.vibrato.period
                / axis.MsBetweenTickPos(part.position + note.position, part.position + note.End));
            End = Math.Max(note.End, (int)Math.Ceiling(points[^1].X));
        }

        /// <summary>Where the sound of the first note of a phrase begins, with the consonant before it.</summary>
        static int PhraseStart(UProject project, UVoicePart part, UNote note) {
            var phoneme = part.phonemes.FirstOrDefault(p => p.Parent == note && !p.Error);
            if (phoneme == null) {
                return note.position;
            }
            double ms = project.timeAxis.TickPosToMsPos(part.position + phoneme.position);
            return phoneme.position - Math.Max(0, project.timeAxis.TicksBetweenMsPos(ms - phoneme.preutter, ms));
        }

        /// <summary>Where the pitch can jump or has a corner.</summary>
        IEnumerable<int> Steps => new[] { Start, note.position, note.End - early, note.End, End }
            .Concat(points.Select(p => (int)p.X).Where(x => Start < x && x < End))
            .Concat(joined && replace ? new[] { note.position - early } : Array.Empty<int>());

        public double At(int x) {
            if (x < Start || End <= x) {
                return 0;
            }
            double result = 0;
            if (vibrato && note.position <= x && x < note.End - early) {
                float position = (float)(x - note.position) / note.duration;
                result = (note.vibrato.Evaluate(position, vibratoPeriod, note).Y - note.AdjustedTone) * 100;
            }
            int i = 0;
            while (i < points.Count - 1 && points[i + 1].X <= x) {
                i++;
            }
            if (i == points.Count - 1) {
                return result;
            }
            double pitch = splines[i]?.GetY(x)
                ?? MusicMath.InterpolateShape(points[i].X, points[i + 1].X, points[i].Y, points[i + 1].Y, x, points[i].shape);
            if (x < points[0].X && !joined) {
                pitch = points[0].Y;
            }
            // A plain pitch begins at the note, and early as well.
            int own = joined && replace ? note.position - early : previous?.End ?? int.MinValue;
            float tone = (x < own ? previous! : note).AdjustedTone * 100;
            return result + pitch - tone;
        }

        /// <summary>
        /// The sum of the notes' pitch, where there is any. Values every 5 ticks, on both sides of every step, and at
        /// the points of the curve it is added to. The interval is for drawing, where fewer values can be enough.
        /// </summary>
        public static List<List<(int x, double y)>> Lines(
            IEnumerable<NotePitch> pitches, UCurve? curve = null, int interval = UCurve.interval) {
            var ordered = pitches.OrderBy(p => p.Start).ToList();
            var curveTicks = new SortedSet<int>(curve?.xs ?? new List<int>());
            if (curveTicks.Count > 0) {
                // It stops there.
                curveTicks.Add(curve!.xs[0] - 1);
                curveTicks.Add(curve.xs[^1] + 1);
            }
            var result = new List<List<(int x, double y)>>();
            for (int i = 0; i < ordered.Count;) {
                int from = i;
                int start = ordered[i].Start;
                int end = ordered[i].End;
                for (i++; i < ordered.Count && ordered[i].Start <= end + 1; i++) {
                    end = Math.Max(end, ordered[i].End);
                }
                var group = ordered.GetRange(from, i - from);
                var ticks = new SortedSet<int> { start - 1, end };
                for (int x = (int)Math.Ceiling(start / (double)interval) * interval; x < end; x += interval) {
                    ticks.Add(x);
                }
                foreach (int step in group.SelectMany(p => p.Steps)) {
                    ticks.Add(Math.Max(step - 1, start - 1));
                    ticks.Add(Math.Min(step, end));
                }
                ticks.UnionWith(curveTicks.GetViewBetween(start - 1, end));
                var line = new List<(int x, double y)>(ticks.Count);
                int open = 0;
                foreach (int x in ticks) {
                    while (open < group.Count && group[open].End <= x) {
                        open++;
                    }
                    double y = 0;
                    for (int j = open; j < group.Count && group[j].Start <= x; j++) {
                        y += group[j].At(x);
                    }
                    line.Add((x, y));
                }
                result.Add(line);
            }
            return result;
        }
    }
}
