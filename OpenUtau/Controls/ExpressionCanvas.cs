using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OpenUtau.App.ViewModels;
using OpenUtau.App;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.ViewModels;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    public enum ExpDisMode { Hidden, Visible, Shadow };

    class ExpressionCanvas : Control {
        public static readonly DirectProperty<ExpressionCanvas, double> TickWidthProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, double>(
                nameof(TickWidth),
                o => o.TickWidth,
                (o, v) => o.TickWidth = v);
        public static readonly DirectProperty<ExpressionCanvas, double> TickOffsetProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, double>(
                nameof(TickOffset),
                o => o.TickOffset,
                (o, v) => o.TickOffset = v);
        public static readonly DirectProperty<ExpressionCanvas, UVoicePart?> PartProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, UVoicePart?>(
                nameof(Part),
                o => o.Part,
                (o, v) => o.Part = v);
        public static readonly DirectProperty<ExpressionCanvas, string> KeyProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, string>(
                nameof(Key),
                o => o.Key,
                (o, v) => o.Key = v);
        public static readonly DirectProperty<ExpressionCanvas, bool> ShowRealCurveProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, bool>(
                nameof(ShowRealCurve),
                o => o.ShowRealCurve,
                (o, v) => o.ShowRealCurve = v);

        public static readonly DirectProperty<ExpressionCanvas, bool> ShowDotsProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, bool>(
                nameof(ShowDots),
                o => o.ShowDots,
                (o, v) => o.ShowDots = v);

        public static readonly DirectProperty<ExpressionCanvas, ExpDisMode> DisplayModeProperty =
            AvaloniaProperty.RegisterDirect<ExpressionCanvas, ExpDisMode>(
                nameof(DisplayMode), o => o.DisplayMode, (o, v) => o.DisplayMode = v);

        public double TickWidth {
            get => tickWidth;
            private set => SetAndRaise(TickWidthProperty, ref tickWidth, value);
        }
        public double TickOffset {
            get => tickOffset;
            private set => SetAndRaise(TickOffsetProperty, ref tickOffset, value);
        }
        public UVoicePart? Part {
            get => part;
            set => SetAndRaise(PartProperty, ref part, value);
        }
        public string Key {
            get => key;
            set => SetAndRaise(KeyProperty, ref key, value);
        }
        public bool ShowRealCurve {
            get => showRealCurve;
            set => SetAndRaise(ShowRealCurveProperty, ref showRealCurve, value);
        }
        
        /// <summary>Whether the Point tool's dots are drawn on curves.</summary>
        public bool ShowDots {
            get => showDots;
            set => SetAndRaise(ShowDotsProperty, ref showDots, value);
        }

        public ExpDisMode DisplayMode {
            get => displayMode;
            set => SetAndRaise(DisplayModeProperty, ref displayMode, value);
        }

        private double tickWidth;
        private double tickOffset;
        private UVoicePart? part;
        private string key = string.Empty;
        private bool showRealCurve = true;
        private bool showDots;
        private ExpDisMode displayMode = ExpDisMode.Visible;

        private HashSet<UNote> selectedNotes = new HashSet<UNote>();
        private CurveSelection curveSelection = new CurveSelection();
        private Geometry pointGeometry;
        private Geometry circleGeometry;
        private string? cachedFillBrushKey;
        private IBrush? cachedFillBrush;
        // Reused every frame for the curve points (LEO 0.3.83: was two new copies of the curve per frame).
        private readonly List<int> drawXs = new List<int>();
        private readonly List<int> drawYs = new List<int>();

        public ExpressionCanvas() {
            ClipToBounds = true;
            pointGeometry = new EllipseGeometry(new Rect(-2.5, -2.5, 5, 5));
            circleGeometry = new EllipseGeometry(new Rect(-4.5, -4.5, 9, 9));
            MessageBus.Current.Listen<NotesRefreshEvent>()
                .Subscribe(_ => InvalidateVisual());
            MessageBus.Current.Listen<RealCurveRefreshEvent>()
                .Subscribe(_ => {
                    if (ShowRealCurve) {
                        InvalidateVisual();
                    }
                });
            MessageBus.Current.Listen<NotesSelectionEvent>()
                .Subscribe(e => {
                    selectedNotes.Clear();
                    selectedNotes.UnionWith(e.selectedNotes);
                    selectedNotes.UnionWith(e.tempSelectedNotes);
                    InvalidateVisual();
                });
            MessageBus.Current.Listen<CurveSelectionEvent>()
                .Subscribe(e => {
                    curveSelection = e.selection;
                    InvalidateVisual();
                });
            MessageBus.Current.Listen<ThemeChangedEvent>()
                .Subscribe(_ => {
                    cachedFillBrush = null;
                    cachedFillBrushKey = null;
                    InvalidateVisual();
                });
            MessageBus.Current.Listen<ExpressionCurveStyleChangedEvent>()
                .Subscribe(_ => InvalidateVisual());
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == PartProperty ||
                change.Property == KeyProperty ||
                change.Property == TickWidthProperty ||
                change.Property == TickOffsetProperty) {
                cachedFillBrush = null;
                cachedFillBrushKey = null;
            }
            InvalidateVisual();
        }

        /// <summary>The pitch the notes have by themselves, pitch points and vibrato, behind PITD, which adds to it.</summary>
        private void DrawNotePitch(DrawingContext context, NotesViewModel viewModel, UProject project,
            UExpressionDescriptor descriptor, IPen pen, double leftTick, double rightTick) {
            List<NotePitch> pitches;
            lock (Part!) {
                // A slide can begin before its note and end after it.
                pitches = Part.notes
                    .Where(note => !note.OverlapError && note.position < rightTick + 960 && leftTick - 960 < note.End)
                    .Select(note => new NotePitch(project, Part, note))
                    .ToList();
            }
            var notePen = new Pen(pen.Brush, 1.5);
            int interval = Math.Max(UCurve.interval, (int)(1 / viewModel.TickWidth));
            using (context.PushOpacity(0.5)) {
                foreach (var line in NotePitch.Lines(pitches, null, interval)) {
                    var points = new Points();
                    void Draw() {
                        if (points.Count > 1) {
                            context.DrawGeometry(null, notePen, new PolylineGeometry(points, false));
                        }
                        points = new Points();
                    }
                    for (int i = 0; i < line.Count; i++) {
                        var (x, y) = line[i];
                        bool used = y != 0 || i > 0 && line[i - 1].y != 0 || i + 1 < line.Count && line[i + 1].y != 0;
                        if (!used || x < leftTick || rightTick < x) {
                            Draw();
                            continue;
                        }
                        points.Add(new Point(viewModel.TickToneToPoint(x, 0).X,
                            Bounds.Height * (descriptor.max - y) / (descriptor.max - descriptor.min)));
                    }
                    Draw();
                }
            }
        }

        /// <summary>Zoomed in, a faint line for every semitone and how far the panel goes.</summary>
        private void DrawSemitones(DrawingContext context, UExpressionDescriptor view, double x1, double x2, IBrush brush) {
            if (ExpressionZoom.Level(view) == 1 || Bounds.Height <= 0) {
                return;
            }
            double perSemitone = Bounds.Height * 100 / (view.max - view.min);
            if (perSemitone >= 6) {
                var pen = new Pen(brush, 1) { };
                using (context.PushOpacity(0.35)) {
                    for (int cents = (int)Math.Ceiling(view.min / 100) * 100; cents <= view.max; cents += 100) {
                        if (cents == 0) {
                            continue;
                        }
                        double y = Math.Round(Bounds.Height * (view.max - cents) / (view.max - view.min)) + 0.5;
                        context.DrawLine(pen, new Point(x1, y), new Point(x2, y));
                    }
                }
            }
            int semitones = (int)Math.Round(view.max / 100);
            var text = new FormattedText($"±{semitones}", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, 10, brush);
            context.DrawText(text, new Point(4, 2));
        }

        // Full dots are the ones that were set, empty ones are offered on a line that was drawn another way. The note
        // under the mouse also gets dots on its pitch points before they are converted.
        private void DrawDots(DrawingContext context, NotesViewModel viewModel, UExpressionDescriptor descriptor,
            UCurve? curve, IPen pen, double leftTick, double rightTick) {
            if (!ShowDots || DataContext is not PianoRollViewModel pianoRoll || Part == null) {
                return;
            }
            var curveVm = pianoRoll.CurveViewModel;
            foreach (var dot in curveVm.ShownDots(viewModel.Project, Part, curve, descriptor.abbr, out _)) {
                if (dot.x < leftTick || rightTick < dot.x) {
                    continue;
                }
                double x = viewModel.TickToneToPoint(dot.x, 0).X;
                double y = Bounds.Height * (descriptor.max - dot.y) / (descriptor.max - descriptor.min);
                context.DrawEllipse(dot.found ? ThemeManager.BackgroundBrush : pen.Brush, pen, new Point(x, y), 3.5, 3.5);
            }
        }

        public override void Render(DrawingContext context) {
            base.Render(context);
            
            // Skip rendering if hidden
            if (DisplayMode == ExpDisMode.Hidden) {
                return;
            }
            if (Part == null) {
                return;
            }
            var viewModel = ((PianoRollViewModel?)DataContext)?.NotesViewModel;
            if (viewModel == null) {
                return;
            }
            var project = DocManager.Inst.Project;
            var track = project.tracks[Part.trackNo];
            if (!track.TryGetExpDescriptor(project, key, out var descriptor)) {
                return;
            }
            if (descriptor.max <= descriptor.min) {
                return;
            }
            bool useTrackColor = Preferences.Default.UseTrackColor;
            var tcolor = ThemeManager.GetTrackColor(track.TrackColor);
            var pointOutlinePenNormal = useTrackColor ? new Pen(tcolor.AccentColorCenterKey, 2) : ThemeManager.AccentPen1Thickness2;
            var pointOutlinePenSelected = useTrackColor ? new Pen(tcolor.AccentColorLight, 2) : ThemeManager.AccentPen1Thickness2;
            var useTrackColorForCurve = useTrackColor && !ThemeManager.IsDarkMode;
            var lPen = useTrackColorForCurve ? new Pen(tcolor.AccentColorDark, 1) : ThemeManager.AccentPen1;
            var lPen2 = useTrackColorForCurve ? new Pen(tcolor.AccentColorDark, 2) : ThemeManager.AccentPen1Thickness2;
            var accentBrush = useTrackColor ? tcolor.AccentColor : (IBrush)ThemeManager.AccentBrush1Note;
            var accentPen2 = useTrackColor ? new Pen(tcolor.AccentColorDark, 2) : ThemeManager.AccentPen2Thickness2;
            var accentPen3 = useTrackColor ? new Pen(tcolor.AccentColorDark, 3) : ThemeManager.AccentPen2Thickness3;
            var accentBrush2 = useTrackColor ? tcolor.AccentColorDark : (IBrush)ThemeManager.AccentBrush2;
            DrawBackgroundForHitTest(context);
            double leftTick = TickOffset - 480;
            double rightTick = TickOffset + Bounds.Width / TickWidth + 480;
            double optionHeight = descriptor.type == UExpressionType.Options
                ? Bounds.Height / descriptor.options.Length
                : 0;
            if (descriptor.type == UExpressionType.MaskedCurve) {
                DrawMaskedCurve(context, viewModel, descriptor, leftTick, rightTick);
                return;
            }
            if (descriptor.type == UExpressionType.Curve) {
                var curve = Part.curves.FirstOrDefault(c => c.descriptor == descriptor);
                // From here on the shown range: the panel can be zoomed in.
                descriptor = ExpressionZoom.View(descriptor);
                float baseline = descriptor.CustomDefaultValue;
                double defaultHeight = Math.Round(Bounds.Height - Bounds.Height * (baseline - descriptor.min) / (descriptor.max - descriptor.min));
                Color curveFillColor = useTrackColor
                    ? tcolor.AccentColor.Color
                    : ((SolidColorBrush)ThemeManager.AccentBrush1).Color;
                var lPen2Selected = useTrackColorForCurve ? new Pen(tcolor.AccentColorDark, 2) : ThemeManager.AccentPen2Thickness2;
                IBrush defaultLineBrush = Preferences.Default.SolidExpPanelGridLines
                    ? HalveEffectiveOpacity(ThemeManager.NeutralAccentBrush)
                    : ThemeManager.NeutralAccentBrush;
                var defaultValuePen = Preferences.Default.SolidExpPanelGridLines
                    ? new Pen(defaultLineBrush, 1)
                    : new Pen(ThemeManager.NeutralAccentBrush, 1, new DashStyle(new double[] { 4, 4 }, 0));
                double x3 = Math.Round(viewModel.TickToneToPoint(leftTick, 0).X);
                double x4 = Math.Round(viewModel.TickToneToPoint(rightTick, 0).X);
                if (ShowRealCurve || Key == viewModel.PrimaryKey) {
                    DrawCurveSelection(context, viewModel, descriptor.abbr, accentBrush);
                }
                // Project default baseline — always visible; authored curve is drawn only on real points.
                context.DrawLine(defaultValuePen, new Point(x3, defaultHeight), new Point(x4, defaultHeight));

                if (descriptor.abbr == Core.Format.Ustx.PITD) {
                    DrawSemitones(context, descriptor, x3, x4, defaultLineBrush);
                    DrawNotePitch(context, viewModel, project, descriptor, lPen, leftTick, rightTick);
                }

                var xs = drawXs;
                var ys = drawYs;
                curveSelection.GetWholeCurveAndSelection(descriptor.abbr, curve, xs, ys);
                if (xs.Count == 0) {
                    DrawDots(context, viewModel, descriptor, curve, lPen2, leftTick, rightTick);
                    return;
                }

                int lTick = (int)Math.Floor(leftTick / 5) * 5;
                int rTick = (int)Math.Ceiling(rightTick / 5) * 5;
                if (ShowRealCurve && xs.Count >= 2) {
                    DrawCurveValueFill(context, viewModel, descriptor, xs, ys, defaultHeight, baseline, lTick, rTick, curveFillColor);
                }
                // Only connect real control points — never invent edge points at the current default
                // (that created long diagonals across empty regions after the default changed).
                for (int i = 0; i < xs.Count - 1; i++) {
                    int tick1 = xs[i];
                    int tick2 = xs[i + 1];
                    if (tick2 < lTick || tick1 > rTick) {
                        continue;
                    }
                    float value1 = ys[i];
                    float value2 = ys[i + 1];
                    bool atDefault = Math.Abs(value1 - baseline) < 0.0001f && Math.Abs(value2 - baseline) < 0.0001f;
                    if (atDefault) {
                        // Flat on the baseline — already drawn as the default line.
                        continue;
                    }
                    double x1 = viewModel.TickToneToPoint(tick1, 0).X;
                    double y1 = defaultHeight - Bounds.Height * (value1 - baseline) / (descriptor.max - descriptor.min);
                    double x2 = viewModel.TickToneToPoint(tick2, 0).X;
                    double y2 = defaultHeight - Bounds.Height * (value2 - baseline) / (descriptor.max - descriptor.min);
                    IPen pen;
                    if (curveSelection.HasValue(descriptor.abbr) &&
                        curveSelection.StartPoint.x <= tick1 && tick1 <= curveSelection.EndPoint.x &&
                        curveSelection.StartPoint.x <= tick2 && tick2 <= curveSelection.EndPoint.x) {
                        pen = lPen2Selected;
                    } else {
                        pen = lPen2;
                    }
                    context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
                }
                if (xs.Count == 1) {
                    int tick = xs[0];
                    if (tick >= lTick && tick <= rTick) {
                        float value = ys[0];
                        double x = viewModel.TickToneToPoint(tick, 0).X;
                        double y = defaultHeight - Bounds.Height * (value - baseline) / (descriptor.max - descriptor.min);
                        bool selected = curveSelection.HasValue(descriptor.abbr) &&
                            curveSelection.StartPoint.x <= tick && tick <= curveSelection.EndPoint.x;
                        var pen = selected ? lPen2Selected : lPen2;
                        context.DrawEllipse(null, pen, new Point(x, y), 2.5, 2.5);
                    }
                }
                if (ShowRealCurve && curve != null) {
                    int baseIndexL = curve.realXs.BinarySearch(lTick);
                    if (baseIndexL < 0) {
                        baseIndexL = ~baseIndexL;
                    }
                    baseIndexL = Math.Max(0, baseIndexL - 1);
                    int baseIndexR = curve.realXs.BinarySearch(rTick);
                    if (baseIndexR < 0) {
                        baseIndexR = ~baseIndexR;
                    }
                    int offset = baseIndexL;
                    while (offset < baseIndexR) {
                        int start = offset;
                        while (start < baseIndexR && curve.realYs[start] < 0) ++start;
                        int end = start;
                        while (end < baseIndexR && curve.realYs[end] >= 0) ++end;
                        if (end - start < 2) {
                            offset = end;
                            continue;
                        }
                        var geometry = new PathGeometry();
                        var figure = new PathFigure {
                            IsClosed = false
                        };
                        for (int i = start; i < end; ++i) {
                            float tick = curve.realXs[i];
                            float value = curve.realYs[i];
                            double x = viewModel.TickToneToPoint(tick, 0).X;
                            double y = Bounds.Height * (1 - value / 1000.0);

                            if (i == start) {
                                figure.StartPoint = new Point(x, Bounds.Height);
                            }
                            figure.Segments!.Add(new LineSegment {
                                Point = new Point(x, y),
                                IsStroked = i != start
                            });
                            if (i == end - 1) {
                                figure.Segments!.Add(new LineSegment {
                                    Point = new Point(x, Bounds.Height),
                                    IsStroked = false
                                });
                            }
                        }
                        geometry.Figures!.Add(figure);
                        var realCurvePen = Preferences.Default.SolidExpPanelGridLines
                            ? new Pen(ThemeManager.RealCurveStrokeBrush, ThemeManager.RealCurvePen.Thickness)
                            : ThemeManager.RealCurvePen;
                        context.DrawGeometry(ThemeManager.RealCurveFillBrush, realCurvePen, geometry);
                        offset = end;
                    }
                }
                DrawDrivenCurve(context, viewModel, descriptor, lTick, rTick);
                DrawDots(context, viewModel, descriptor, curve, lPen2, leftTick, rightTick);
                return;
            }
            if (descriptor.type == UExpressionType.Numerical) {
                double p1 = Math.Round(viewModel.TickToneToPoint(leftTick, 0).X);
                double p2 = Math.Round(viewModel.TickToneToPoint(rightTick, 0).X);
                var dashedPen = new Pen(ThemeManager.NeutralAccentBrushSemi, 1, new DashStyle(new double[] { 4, 4 }, 0));
                double defaultHeight = Math.Round(Bounds.Height - Bounds.Height * (descriptor.defaultValue - descriptor.min) / (descriptor.max - descriptor.min));
                context.DrawLine(dashedPen, new Point(p1, defaultHeight), new Point(p2, defaultHeight));
            }
            var drivenValues = DrivenPhonemeValues();
            var shadowHPen = new Pen(ThemeManager.NeutralAccentBrush, 3);
            var shadowVPen = new Pen(ThemeManager.NeutralAccentBrush, 3);

            foreach (var phoneme in Part.phonemes) {
                if (phoneme.Error || phoneme.Parent == null) {
                    continue;
                }
                double leftBound = phoneme.position;
                double rightBound = phoneme.End;
                if (leftBound >= rightTick || rightBound <= leftTick) {
                    continue;
                }
                var note = phoneme.Parent;
                var hPen = selectedNotes.Contains(note) ? accentPen2 : lPen2;
                var vPen = selectedNotes.Contains(note) ? accentPen3 : (useTrackColor ? new Pen(tcolor.AccentColor, 3) : ThemeManager.AccentPen1Thickness3);
                var brush = selectedNotes.Contains(note) ? accentBrush2 : (useTrackColor ? tcolor.AccentColor : (IBrush)ThemeManager.AccentBrush1);
                var (value, overriden) = phoneme.GetExpression(project, track, Key);
                double x1 = Math.Round(viewModel.TickToneToPoint(phoneme.position, 0).X);
                double x2 = Math.Round(viewModel.TickToneToPoint(phoneme.End, 0).X);
                
                if (descriptor.type == UExpressionType.Numerical) {
                    if (drivenValues.TryGetValue(phoneme.position, out float drivenValue)) {
                        double drivenHeight = Bounds.Height - Bounds.Height * (drivenValue - descriptor.min) / (descriptor.max - descriptor.min);
                        context.DrawLine(DrivenPen, new Point(x1, drivenHeight), new Point(Math.Max(x1, x2), drivenHeight));
                    }
                    double valueHeight = Math.Round(Bounds.Height - Bounds.Height * (value - descriptor.min) / (descriptor.max - descriptor.min));
                    double zeroHeight = Math.Round(Bounds.Height - Bounds.Height * (0f - descriptor.min) / (descriptor.max - descriptor.min));
                    
                    double rectX = x1;
                    double rectY = Math.Min(zeroHeight, valueHeight);
                    double rectHeight = Math.Abs(zeroHeight - valueHeight);
                    double rectWidth = Math.Max(0, Math.Max(x1, x2) - rectX);
                    var fillRect = new Rect(rectX, rectY, rectWidth, rectHeight);
                    
                    // Use 20% opacity if edited, 10% opacity if default
                    double fillOpacity = overriden ? 0.20 : 0.10;

                    using (var state = context.PushOpacity(fillOpacity)) {
                        context.DrawRectangle(brush, null, fillRect);
                    }

                    // Vertical and horizontal lines
                    context.DrawLine(vPen, new Point(x1 + 0.5, zeroHeight + 0.5), new Point(x1 + 0.5, valueHeight + 3));
                    context.DrawLine(hPen, new Point(x1 + 3, valueHeight), new Point(Math.Max(x1 + 3, x2 - 3), valueHeight));
                    var pointOutlinePen = selectedNotes.Contains(note) ? pointOutlinePenSelected : pointOutlinePenNormal;
                    using (var state = context.PushTransform(Matrix.CreateTranslation(x1 + 0.5, valueHeight))) {
                        context.DrawGeometry(overriden ? brush : ThemeManager.BackgroundBrush, pointOutlinePen, pointGeometry);
                    }
                } else if (descriptor.type == UExpressionType.Options) {
                    var circleOutlinePen = selectedNotes.Contains(note) ? pointOutlinePenSelected : pointOutlinePenNormal;
                    for (int i = 0; i < descriptor.options.Length; ++i) {
                        double y = optionHeight * (descriptor.options.Length - 1 - i + 0.5);
                        using (var state = context.PushTransform(Matrix.CreateTranslation(x1 + 4.5, y))) {
                            if ((int)value == i) {
                                if (overriden) {
                                    context.DrawGeometry(brush, null, pointGeometry);
                                }
                                context.DrawGeometry(null, circleOutlinePen, circleGeometry);
                            } else {
                                context.DrawGeometry(null, ThemeManager.NeutralAccentPenSemi, circleGeometry);
                            }
                        }
                    }
                }
            }
            
            if (descriptor.type == UExpressionType.Options && DisplayMode != ExpDisMode.Shadow) {
                for (int i = 0; i < descriptor.options.Length; ++i) {
                    string option = descriptor.options[i];
                    if (string.IsNullOrEmpty(option)) {
                        option = "\"\"";
                    }
                    var textLayout = TextLayoutCache.Get(option, ThemeManager.ForegroundBrush, 12);
                    double y = optionHeight * (descriptor.options.Length - 1 - i + 0.5) - textLayout.Height * 0.5;
                    y = Math.Round(y);
                    var size = new Size(textLayout.Width + 8, textLayout.Height + 2);
                    using (var state = context.PushTransform(Matrix.CreateTranslation(12, y))) {
                        context.DrawRectangle(
                            ThemeManager.BackgroundBrush,
                            ThemeManager.NeutralAccentPenSemi,
                            new Rect(new Point(-4, -0.5), size), 4, 4);
                        textLayout.Draw(context, new Point());
                    }
                }
            }
        }

        static IPen DrivenPen => new Pen(ThemeManager.FinalPitchBrush, 1.5, new DashStyle(new double[] { 3, 2 }, 0));

        /// <summary>The selected range is visible on a flat line, too.</summary>
        private void DrawCurveSelection(DrawingContext context, NotesViewModel viewModel, string abbr, IBrush brush) {
            if (!curveSelection.HasValue(abbr)) {
                return;
            }
            double left = Math.Max(-2, viewModel.TickToneToPoint(curveSelection.StartPoint.x, 0).X);
            double right = Math.Min(Bounds.Width + 2, viewModel.TickToneToPoint(curveSelection.EndPoint.x, 0).X);
            if (right <= left) {
                return;
            }
            using (context.PushOpacity(0.16)) {
                context.DrawRectangle(brush, null, new Rect(left, 0, right - left, Bounds.Height));
            }
            using (context.PushOpacity(0.6)) {
                context.DrawRectangle(brush, null, new Rect(left, 0, 1, Bounds.Height));
                context.DrawRectangle(brush, null, new Rect(right - 1, 0, 1, Bounds.Height));
            }
        }

        /// <summary>A masked curve's runs; nothing is drawn where it has no value.</summary>
        private void DrawMaskedCurve(DrawingContext context, NotesViewModel viewModel, UExpressionDescriptor descriptor,
                double leftTick, double rightTick) {
            var curve = Part!.maskedCurves.FirstOrDefault(c => c.abbr == descriptor.abbr);
            if (curve == null) {
                return;
            }
            var pen = DisplayMode == ExpDisMode.Shadow ? new Pen(ThemeManager.NeutralAccentBrush, 3) : ThemeManager.AccentPen1Thickness3;
            foreach (var run in curve.runs) {
                if (run.End < leftTick || run.x > rightTick) {
                    continue;
                }
                var points = new Points();
                for (int i = 0; i < run.ys.Length; ++i) {
                    int tick = run.x + i * UMaskedCurve.interval;
                    if (tick < leftTick - UMaskedCurve.interval || tick > rightTick + UMaskedCurve.interval) {
                        continue;
                    }
                    double x = viewModel.TickToneToPoint(tick, 0).X;
                    double y = Bounds.Height - Bounds.Height * (run.ys[i] - descriptor.min) / (descriptor.max - descriptor.min);
                    points.Add(new Point(x, y));
                }
                if (points.Count == 1) {
                    points.Add(points[0] + new Vector(1, 0));
                }
                context.DrawGeometry(null, pen, new PolylineGeometry(points, false));
            }
        }

        /// <summary>What the track's expression graph drives this lane's curve to, from the built phrases.</summary>
        private void DrawDrivenCurve(DrawingContext context, NotesViewModel viewModel, UExpressionDescriptor descriptor,
                double leftTick, double rightTick) {
            var part = Part!;
            lock (part) {
                foreach (var phrase in part.renderPhrases) {
                    if (phrase.drivenCurves == null || !phrase.drivenCurves.TryGetValue(key, out var values)
                            || phrase.position - part.position > rightTick || phrase.end - part.position < leftTick) {
                        continue;
                    }
                    int start = phrase.position - phrase.leading - part.position;
                    int startIdx = (int)Math.Max(0, (leftTick - start) / 5);
                    int endIdx = (int)Math.Min(values.Length, (rightTick - start) / 5 + 1);
                    var points = new Points();
                    for (int i = startIdx; i < endIdx; ++i) {
                        double x = viewModel.TickToneToPoint(start + i * 5, 0).X;
                        double y = Bounds.Height - Bounds.Height * (values[i] - descriptor.min) / (descriptor.max - descriptor.min);
                        points.Add(new Point(x, y));
                    }
                    context.DrawGeometry(null, DrivenPen, new PolylineGeometry(points, false));
                }
            }
        }

        /// <summary>This lane's per-phoneme values the expression graph drives, by phoneme position in the part.</summary>
        private Dictionary<int, float> DrivenPhonemeValues() {
            var result = new Dictionary<int, float>();
            var part = Part!;
            lock (part) {
                foreach (var phrase in part.renderPhrases) {
                    foreach (var phone in phrase.phones) {
                        if (phone.drivenExpressions != null && phone.drivenExpressions.TryGetValue(key, out float value)) {
                            result[phrase.position - part.position + phone.position] = value;
                        }
                    }
                }
            }
            return result;
        }

        private void DrawBackgroundForHitTest(DrawingContext context) {
            context.DrawRectangle(Brushes.Transparent, null, Bounds.WithX(0).WithY(0));
        }

        IBrush GetCurveFillBrush(double defaultHeight, Color color) {
            double w = Bounds.Width;
            double h = Bounds.Height;
            string key = $"{w:R}:{h:R}:{defaultHeight:R}:{color}";
            if (cachedFillBrush != null && cachedFillBrushKey == key) {
                return cachedFillBrush;
            }
            // Absolute coordinates so each fill segment samples the same panel-wide gradient
            // (RelativeUnit.Relative maps to each geometry's bounds and causes 100%-0%-100% bands).
            double defaultOffset = h > 0 ? Math.Clamp(defaultHeight / h, 0, 1) : 0.5;
            byte peakAlpha = (byte)Math.Clamp((int)Math.Round(color.A * 0.25), 0, 255);
            var peak = Color.FromArgb(peakAlpha, color.R, color.G, color.B);
            var transparent = Color.FromArgb(0, color.R, color.G, color.B);
            var brush = new LinearGradientBrush {
                StartPoint = new RelativePoint(w * 0.5, 0, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(w * 0.5, h, RelativeUnit.Absolute),
                GradientStops = new GradientStops {
                    new GradientStop(peak, 0),
                    new GradientStop(transparent, defaultOffset),
                    new GradientStop(peak, 1),
                },
            };
            cachedFillBrushKey = key;
            cachedFillBrush = brush;
            return brush;
        }

        void DrawCurveValueFill(DrawingContext context, NotesViewModel viewModel, UExpressionDescriptor descriptor,
            List<int> xs, List<int> ys, double defaultHeight, float baseline, int lTick, int rTick, Color fillColor) {
            const double eps = 0.5;
            // LEO 0.3.83: one StreamGeometry with the same closed figure per segment as before,
            // instead of a PathFigure, PathSegments and 3 LineSegments per segment every frame.
            var geometry = new StreamGeometry();
            int figureCount = 0;
            using (var ctx = geometry.Open()) {
                ctx.SetFillRule(FillRule.EvenOdd);
                for (int i = 0; i < xs.Count - 1; i++) {
                    int tick1 = xs[i];
                    int tick2 = xs[i + 1];
                    if (tick2 < lTick || tick1 > rTick) {
                        continue;
                    }
                    float value1 = ys[i];
                    float value2 = ys[i + 1];
                    double x1 = viewModel.TickToneToPoint(tick1, 0).X;
                    double y1 = defaultHeight - Bounds.Height * (value1 - baseline) / (descriptor.max - descriptor.min);
                    double x2 = viewModel.TickToneToPoint(tick2, 0).X;
                    double y2 = defaultHeight - Bounds.Height * (value2 - baseline) / (descriptor.max - descriptor.min);
                    var p1 = new Point(x1, y1);
                    var p2 = new Point(x2, y2);
                    if (Math.Abs(p1.Y - defaultHeight) >= eps || Math.Abs(p2.Y - defaultHeight) >= eps) {
                        AddCurveFillSegment(ctx, ref figureCount, p1, p2, defaultHeight);
                    }
                }
            }
            if (figureCount == 0) {
                return;
            }
            context.DrawGeometry(GetCurveFillBrush(defaultHeight, fillColor), null, geometry);
        }

        internal static void AddCurveFillSegment(StreamGeometryContext ctx, ref int figureCount, Point p1, Point p2, double defaultY) {
            const double eps = 0.5;
            if (Math.Abs(p1.Y - defaultY) < eps && Math.Abs(p2.Y - defaultY) < eps) {
                return;
            }
            if ((p1.Y - defaultY) * (p2.Y - defaultY) < 0) {
                double t = (defaultY - p1.Y) / (p2.Y - p1.Y);
                double xc = p1.X + t * (p2.X - p1.X);
                var cross = new Point(xc, defaultY);
                AddCurveFillSegment(ctx, ref figureCount, p1, cross, defaultY);
                AddCurveFillSegment(ctx, ref figureCount, cross, p2, defaultY);
                return;
            }
            ctx.BeginFigure(new Point(p1.X, defaultY), true);
            ctx.LineTo(p1);
            ctx.LineTo(p2);
            ctx.LineTo(new Point(p2.X, defaultY));
            ctx.EndFigure(true);
            figureCount++;
        }

        static IBrush HalveEffectiveOpacity(IBrush brush) {
            if (brush is not SolidColorBrush scb) {
                return brush;
            }
            var c = scb.Color;
            double effective = (c.A / 255.0) * scb.Opacity * 0.5;
            byte newA = (byte)Math.Clamp((int)Math.Round(effective * 255.0), 0, 255);
            return new SolidColorBrush(Color.FromArgb(newA, c.R, c.G, c.B));
        }
    }
}
