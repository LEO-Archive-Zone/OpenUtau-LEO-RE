using System.Linq;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Core.Commands {
    /// <summary>2.1.577 expression Line tool.</summary>
    public class SetCurveLineCommandTest {
        static (UProject project, UVoicePart part) Setup() {
            var project = Format.Ustx.Create();
            var part = new UVoicePart();
            project.parts.Add(part);
            return (project, part);
        }

        [Fact]
        public void DrawsAStraightLineFromStartToEnd() {
            var (project, part) = Setup();
            new SetCurveLineCommand(project, part, Format.Ustx.DYN, null, null, 0, 0, 100, 100).Execute();
            var curve = part.curves.Single(c => c.abbr == Format.Ustx.DYN);
            Assert.Equal(0, curve.Sample(0));
            Assert.Equal(50, curve.Sample(50));
            Assert.Equal(100, curve.Sample(100));
        }

        [Fact]
        public void EachStepReplacesThePreviousLineAndUndoRestores() {
            var (project, part) = Setup();
            var first = new SetCurveLineCommand(project, part, Format.Ustx.DYN, null, null, 0, 0, 200, 100);
            first.Execute();
            var curve = part.curves.Single(c => c.abbr == Format.Ustx.DYN);
            var second = new SetCurveLineCommand(project, part, Format.Ustx.DYN, null, null, 0, 0, 100, -100);
            second.Execute();
            Assert.Equal(-50, curve.Sample(50));
            // Nothing of the first, longer line is left after its end.
            Assert.Equal(0, curve.Sample(200));
            second.Unexecute();
            Assert.Equal(50, curve.Sample(100));
            first.Unexecute();
            Assert.Empty(curve.xs);
        }

        [Fact]
        public void KeepsTheRestOfTheCurveAndWorksRightToLeft() {
            var (project, part) = Setup();
            var curve = new UCurve(project.expressions[Format.Ustx.DYN]);
            // An existing flat stretch at 80 from tick 500 to 600.
            curve.xs.AddRange(new[] { 495, 500, 600, 605 });
            curve.ys.AddRange(new[] { 0, 80, 80, 0 });
            part.curves.Add(curve);
            var baseXs = curve.xs.ToArray();
            var baseYs = curve.ys.ToArray();
            Assert.Equal(80, curve.Sample(550));
            new SetCurveLineCommand(project, part, Format.Ustx.DYN, baseXs, baseYs, 200, 40, 0, 0).Execute();
            Assert.Equal(20, curve.Sample(100));
            Assert.Equal(80, curve.Sample(550));
        }
    }
}
