using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// Modern playback animation: the pitch line, glowing in the track color, drawn up to the playhead
    /// with a dot at its tip. A layer of its own above the notes; it draws nothing unless playing.
    /// </summary>
    class PlaybackPitchCanvas : Control {
        public static readonly StyledProperty<double> TickWidthProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, double>(nameof(TickWidth));
        public static readonly StyledProperty<double> TickOffsetProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, double>(nameof(TickOffset));
        public static readonly StyledProperty<double> TrackHeightProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, double>(nameof(TrackHeight));
        public static readonly StyledProperty<double> TrackOffsetProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, double>(nameof(TrackOffset));
        public static readonly StyledProperty<bool> ShowFinalPitchProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, bool>(nameof(ShowFinalPitch));
        public static readonly StyledProperty<PlaybackFrame> PlaybackFrameProperty =
            AvaloniaProperty.Register<PlaybackPitchCanvas, PlaybackFrame>(nameof(PlaybackFrame));

        public double TickWidth { get => GetValue(TickWidthProperty); set => SetValue(TickWidthProperty, value); }
        public double TickOffset { get => GetValue(TickOffsetProperty); set => SetValue(TickOffsetProperty, value); }
        public double TrackHeight { get => GetValue(TrackHeightProperty); set => SetValue(TrackHeightProperty, value); }
        public double TrackOffset { get => GetValue(TrackOffsetProperty); set => SetValue(TrackOffsetProperty, value); }
        public bool ShowFinalPitch { get => GetValue(ShowFinalPitchProperty); set => SetValue(ShowFinalPitchProperty, value); }
        public PlaybackFrame PlaybackFrame { get => GetValue(PlaybackFrameProperty); set => SetValue(PlaybackFrameProperty, value); }

        const int PitchInterval = 5;
        const double BounceMs = 260;
        static readonly (double width, double opacity)[] glow = { (11, 0.10), (7, 0.16), (4, 0.28) };

        (Color color, bool dark) penTheme;
        IPen[] glowPens = Array.Empty<IPen>();
        IPen linePen = new Pen();
        IBrush dotBrush = Brushes.White;
        bool drewLine;

        static PlaybackPitchCanvas() {
            AffectsRender<PlaybackPitchCanvas>(PlaybackFrameProperty);
        }

        public PlaybackPitchCanvas() {
            ClipToBounds = true;
            IsHitTestVisible = false;
            MessageBus.Current.Listen<ThemeChangedEvent>()
                .Subscribe(_ => RedrawLine());
            MessageBus.Current.Listen<PianorollRefreshEvent>()
                .Subscribe(_ => RedrawLine());
        }

        void RedrawLine() {
            if (drewLine) {
                Dispatcher.UIThread.Post(InvalidateVisual);
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            // Scrolling and zooming only matter while there is a line.
            if (drewLine && (change.Property == TickWidthProperty || change.Property == TickOffsetProperty
                || change.Property == TrackHeightProperty || change.Property == TrackOffsetProperty
                || change.Property == ShowFinalPitchProperty)) {
                InvalidateVisual();
            }
        }

        public static ISolidColorBrush TrackAccent() =>
            Application.Current?.FindResource("SelectedTrackAccentBrush") as ISolidColorBrush
            ?? ThemeManager.AccentBrush1 as ISolidColorBrush
            ?? Brushes.Gray;

        void UpdatePens() {
            var theme = (color: TrackAccent().Color, dark: ThemeManager.IsDarkMode);
            if (glowPens.Length > 0 && theme == penTheme) {
                return;
            }
            penTheme = theme;
            var color = theme.color;
            glowPens = Array.ConvertAll(glow, g => RoundPen(
                Color.FromArgb((byte)Math.Round(255 * g.opacity), color.R, color.G, color.B), g.width));
            // Set apart from the notes, which have the same color.
            var light = Mix(color, theme.dark ? Avalonia.Media.Colors.White : Avalonia.Media.Colors.Black, 0.35);
            linePen = RoundPen(light, 2);
            dotBrush = new ImmutableSolidColorBrush(Mix(light, Avalonia.Media.Colors.White, 0.5));
        }

        static IPen RoundPen(Color color, double width) => new ImmutablePen(
            new ImmutableSolidColorBrush(color), width, null, PenLineCap.Round, PenLineJoin.Round);

        static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        public override void Render(DrawingContext context) {
            base.Render(context);
            drewLine = false;
            var frame = PlaybackFrame;
            if (!frame.IsActive || !ShowFinalPitch || DataContext is not NotesViewModel viewModel
                || viewModel.Part is not { } part
                || TickWidth <= ViewConstants.PianoRollTickWidthShowDetails * 0.5) {
                return;
            }
            drewLine = true;
            UpdatePens();
            double leftTick = TickOffset - 20 / TickWidth;
            double rightTick = Math.Min(frame.Tick, TickOffset + Bounds.Width / TickWidth + 20 / TickWidth);
            // No more than about one point per pixel.
            int stride = Math.Max(1, (int)(1 / (PitchInterval * TickWidth)));
            var points = new List<Point>();
            Point? tip = null;
            using var opacity = context.PushOpacity(frame.Amount);
            lock (part) {
                foreach (var phrase in part.renderPhrases) {
                    int pitchStart = phrase.position - phrase.leading - part.position;
                    if (pitchStart >= rightTick || phrase.end - part.position <= leftTick || phrase.pitches.Length < 2) {
                        continue;
                    }
                    double end = Math.Min(rightTick, pitchStart + (phrase.pitches.Length - 1) * PitchInterval);
                    int first = (int)Math.Max(0, Math.Floor((leftTick - pitchStart) / PitchInterval));
                    first -= first % stride; // The same points in every frame, or the line would shimmer.
                    points.Clear();
                    for (int i = first; pitchStart + i * PitchInterval < end; i += stride) {
                        points.Add(ToPoint(viewModel, pitchStart + i * PitchInterval, phrase.pitches[i]));
                    }
                    double index = (end - pitchStart) / PitchInterval;
                    int before = Math.Clamp((int)index, 0, phrase.pitches.Length - 2);
                    double pitch = phrase.pitches[before]
                        + (phrase.pitches[before + 1] - phrase.pitches[before]) * (index - before);
                    points.Add(ToPoint(viewModel, end, pitch));
                    if (points.Count >= 2) {
                        DrawLine(context, points);
                    }
                    if (end == frame.Tick && frame.Tick <= phrase.end - part.position) {
                        tip = points[points.Count - 1];
                    }
                }
            }
            DrawLyrics(context, viewModel, part, frame, leftTick);
            if (tip is { } point) {
                context.DrawEllipse(glowPens[0].Brush, null, point, 9, 9);
                context.DrawEllipse(glowPens[2].Brush, null, point, 6, 6);
                context.DrawEllipse(dotBrush, null, point, 3.5, 3.5);
            }
        }

        /// <summary>The line runs through the lyrics, so write those that are not dimmed again on top.</summary>
        static void DrawLyrics(DrawingContext context, NotesViewModel viewModel, UVoicePart part, PlaybackFrame frame, double leftTick) {
            if (viewModel.TrackHeight < 10) {
                return;
            }
            double playMs = viewModel.Project.timeAxis.TickPosToMsPos(frame.Tick + part.position);
            for (var note = viewModel.FindVoiceNoteAtOrBefore((int)frame.Tick); note != null && note.End > leftTick; note = note.Prev) {
                double opacity = Preferences.Default.DimSungNotes ? frame.GetLight(note, playMs) : 1;
                bool inTheAir = viewModel.ShowPlaybackNoteBounce && playMs - note.PositionMs < BounceMs;
                if (opacity < 0.01) {
                    return; // The notes before it are dimmed, too.
                }
                if (note.lyric.Length == 0 || inTheAir) {
                    continue;
                }
                var leftTop = viewModel.TickToneToPoint(note.position, note.AdjustedTone);
                using (context.PushOpacity(opacity)) {
                    NotesCanvas.DrawLyric(context, note.lyric,
                        new Point(leftTop.X + 1, Math.Round(leftTop.Y)),
                        new Size(note.duration * viewModel.TickWidth - 1, Math.Floor(viewModel.TrackHeight)), Brushes.White);
                }
            }
        }

        static Point ToPoint(NotesViewModel viewModel, double tick, double pitch) =>
            viewModel.TickToneToPoint(tick, pitch / 100 - 0.5);

        void DrawLine(DrawingContext context, List<Point> points) {
            var line = new PolylineGeometry(points, false);
            if (!Preferences.Default.ReduceAnimations) {
                foreach (var pen in glowPens) {
                    context.DrawGeometry(null, pen, line);
                }
            }
            context.DrawGeometry(null, linePen, line);
        }
    }
}
