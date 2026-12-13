using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenUtau.Core.Util;
using SkiaSharp;

namespace OpenUtau.App.Controls {
    /// <summary>What a note is made of (Preferences.NoteStyle).</summary>
    public enum NoteMaterial {
        /// <summary>Filled: nothing behind the note shows through.</summary>
        Solid = 0,
        /// <summary>Glass: what is behind is blurred and bent, with a shine on top.</summary>
        Liquid = 1,
        /// <summary>See-through by the note opacity setting (the Lunai look).</summary>
        Gas = 2,
    }

    /// <summary>The outline of a note (Preferences.NoteShape).</summary>
    public enum NoteShapeKind {
        Rounded = 0,
        Box = 1,
        Capsule = 2,
        Bevel = 3,
        Leaf = 4,
    }

    /// <summary>
    /// OpenUtau-LEO note looks: draws a note body in one of the shapes and materials.
    /// Only the drawing changes; hit testing of notes stays the plain rectangle.
    /// </summary>
    public static class NoteLook {
        public static NoteMaterial Material =>
            (NoteMaterial)Math.Clamp(Preferences.Default.NoteStyle, 0, 2);
        public static NoteShapeKind Shape =>
            (NoteShapeKind)Math.Clamp(Preferences.Default.NoteShape, 0, 4);

        /// <summary>The corner radius a shape uses for things drawn around it (glow, badges).</summary>
        public static double OuterRadius(NoteShapeKind shape, Rect rect, double radius) => shape switch {
            NoteShapeKind.Box => 0,
            NoteShapeKind.Capsule => Math.Min(rect.Height, rect.Width) / 2,
            NoteShapeKind.Bevel => 2,
            NoteShapeKind.Leaf => LeafRadius(rect),
            _ => radius,
        };

        static double LeafRadius(Rect rect) => Math.Min(9, Math.Min(rect.Height, rect.Width) / 2);
        static double BevelCut(Rect rect) => Math.Min(5, Math.Min(rect.Height, rect.Width) / 3);

        /// <summary>Draws the shape filled with brush and outlined with pen (either may be null).</summary>
        public static void Draw(DrawingContext context, IBrush? brush, IPen? pen, Rect rect, NoteShapeKind shape, double radius) {
            switch (shape) {
                case NoteShapeKind.Rounded:
                    context.DrawRectangle(brush, pen, rect, radius, radius);
                    break;
                case NoteShapeKind.Box:
                    context.DrawRectangle(brush, pen, rect);
                    break;
                case NoteShapeKind.Capsule: {
                        double r = Math.Min(rect.Height, rect.Width) / 2;
                        context.DrawRectangle(brush, pen, rect, r, r);
                        break;
                    }
                default:
                    using (context.PushTransform(Matrix.CreateTranslation(rect.X, rect.Y))) {
                        context.DrawGeometry(brush, pen, GetGeometry(shape, rect.Width, rect.Height));
                    }
                    break;
            }
        }

        // Bevel and Leaf outlines by size, so playback (every note, every frame) does not rebuild them.
        static readonly Dictionary<(NoteShapeKind, int, int), Geometry> geometries = new();

        static Geometry GetGeometry(NoteShapeKind shape, double width, double height) {
            var key = (shape, (int)Math.Round(width * 4), (int)Math.Round(height * 4));
            if (geometries.TryGetValue(key, out var cached)) {
                return cached;
            }
            if (geometries.Count > 2048) {
                geometries.Clear();
            }
            var geometry = new StreamGeometry();
            using (var g = geometry.Open()) {
                var rect = new Rect(0, 0, width, height);
                if (shape == NoteShapeKind.Bevel) {
                    double c = BevelCut(rect);
                    g.BeginFigure(new Point(c, 0), true);
                    g.LineTo(new Point(width - c, 0));
                    g.LineTo(new Point(width, c));
                    g.LineTo(new Point(width, height - c));
                    g.LineTo(new Point(width - c, height));
                    g.LineTo(new Point(c, height));
                    g.LineTo(new Point(0, height - c));
                    g.LineTo(new Point(0, c));
                } else {
                    // Leaf: round top-left and bottom-right corners, sharp top-right and bottom-left.
                    double r = LeafRadius(rect);
                    var size = new Size(r, r);
                    g.BeginFigure(new Point(r, 0), true);
                    g.LineTo(new Point(width, 0));
                    g.LineTo(new Point(width, height - r));
                    g.ArcTo(new Point(width - r, height), size, 0, false, SweepDirection.Clockwise);
                    g.LineTo(new Point(0, height));
                    g.LineTo(new Point(0, r));
                    g.ArcTo(new Point(r, 0), size, 0, false, SweepDirection.Clockwise);
                }
                g.EndFigure(true);
            }
            geometries[key] = geometry;
            return geometry;
        }

        /// <summary>An opaque version of a note color, for Solid notes.</summary>
        public static Color SolidColor(Color color) => Color.FromRgb(color.R, color.G, color.B);

        /// <summary>White or near black lyric text, whichever reads better on the fill.</summary>
        public static IBrush TextOn(Color fill) =>
            0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B > 165 ? DarkText : Brushes.White;

        static readonly IBrush DarkText = new ImmutableSolidColorBrush(Color.Parse("#1A1A1E"));

        /// <summary>Glass tint: the note color at a fixed strength, so what is behind still shows.</summary>
        public static IBrush LiquidTint(Color color) =>
            new ImmutableSolidColorBrush(Color.FromArgb(72, color.R, color.G, color.B));

        /// <summary>The shine along the top of a Liquid note.</summary>
        public static readonly IBrush LiquidShine = new LinearGradientBrush {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops {
                new GradientStop(Color.FromArgb(85, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(18, 255, 255, 255), 0.4),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.5),
            },
        }.ToImmutable();

        public static readonly IPen LiquidEdge = new ImmutablePen(
            new ImmutableSolidColorBrush(Color.FromArgb(170, 255, 255, 255)), 1);

        /// <summary>
        /// Blurs and slightly magnifies what is already drawn behind each rect, inside the note shape,
        /// like looking through a drop of water. Done straight on the Skia canvas, since Avalonia has
        /// no backdrop filter. Where the canvas has no Skia (or no backdrop), nothing happens and the
        /// note is still drawn as tinted glass.
        /// </summary>
        public static void DrawLiquidBackdrop(DrawingContext context, IReadOnlyList<Rect> rects, NoteShapeKind shape, double radius, Rect bounds) {
            if (rects.Count == 0) {
                return;
            }
            context.Custom(new LiquidBackdropOperation(rects.ToArrayCopy(), shape, radius, bounds));
        }

        static Rect[] ToArrayCopy(this IReadOnlyList<Rect> rects) {
            var array = new Rect[rects.Count];
            for (int i = 0; i < array.Length; i++) {
                array[i] = rects[i];
            }
            return array;
        }

        sealed class LiquidBackdropOperation : ICustomDrawOperation {
            readonly Rect[] rects;
            readonly NoteShapeKind shape;
            readonly double radius;

            public LiquidBackdropOperation(Rect[] rects, NoteShapeKind shape, double radius, Rect bounds) {
                this.rects = rects;
                this.shape = shape;
                this.radius = radius;
                Bounds = bounds;
            }

            public Rect Bounds { get; }
            public bool HitTest(Point p) => false;
            public bool Equals(ICustomDrawOperation? other) => false;
            public void Dispose() { }

            public void Render(ImmediateDrawingContext context) {
                var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                if (leaseFeature == null) {
                    return;
                }
                using var lease = leaseFeature.Lease();
                var canvas = lease.SkCanvas;
                using var blur = SKImageFilter.CreateBlur(2.2f, 2.2f);
                foreach (var rect in rects) {
                    var skRect = new SKRect((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);
                    // Magnify about the note center a little: the "bent" part of the glass.
                    var lens = SKMatrix.CreateScale(1.05f, 1.15f, skRect.MidX, skRect.MidY);
                    using var bend = SKImageFilter.CreateMatrix(lens, new SKSamplingOptions(SKFilterMode.Linear), blur);
                    using var path = OutlinePath(skRect);
                    canvas.Save();
                    canvas.ClipPath(path, SKClipOperation.Intersect, true);
                    canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = skRect, Backdrop = bend });
                    canvas.Restore();
                    canvas.Restore();
                }
            }

            SKPath OutlinePath(SKRect r) {
                var path = new SKPath();
                var rect = new Rect(r.Left, r.Top, r.Width, r.Height);
                switch (shape) {
                    case NoteShapeKind.Box:
                        path.AddRect(r);
                        break;
                    case NoteShapeKind.Capsule: {
                            float c = Math.Min(r.Width, r.Height) / 2;
                            path.AddRoundRect(r, c, c);
                            break;
                        }
                    case NoteShapeKind.Rounded:
                        path.AddRoundRect(r, (float)radius, (float)radius);
                        break;
                    case NoteShapeKind.Bevel: {
                            float c = (float)BevelCut(rect);
                            path.MoveTo(r.Left + c, r.Top);
                            path.LineTo(r.Right - c, r.Top);
                            path.LineTo(r.Right, r.Top + c);
                            path.LineTo(r.Right, r.Bottom - c);
                            path.LineTo(r.Right - c, r.Bottom);
                            path.LineTo(r.Left + c, r.Bottom);
                            path.LineTo(r.Left, r.Bottom - c);
                            path.LineTo(r.Left, r.Top + c);
                            path.Close();
                            break;
                        }
                    default: {
                            float c = (float)LeafRadius(rect);
                            var rrect = new SKRoundRect();
                            rrect.SetRectRadii(r, new[] {
                                new SKPoint(c, c), new SKPoint(0, 0), new SKPoint(c, c), new SKPoint(0, 0),
                            });
                            path.AddRoundRect(rrect);
                            break;
                        }
                }
                return path;
            }
        }
    }
}
