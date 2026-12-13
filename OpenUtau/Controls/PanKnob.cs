using System;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// A small round knob for track pan (-100 left .. 0 center .. 100 right).
    /// Drag up or down to turn it (hold Shift for fine steps), use the mouse wheel,
    /// or double-click to go back to center. The arc from the top shows the pan
    /// in the track color.
    /// </summary>
    public class PanKnob : RangeBase {
        public static readonly StyledProperty<IBrush?> AccentProperty =
            AvaloniaProperty.Register<PanKnob, IBrush?>(nameof(Accent));

        /// <summary>The color of the value arc (the track color).</summary>
        public IBrush? Accent {
            get => GetValue(AccentProperty);
            set => SetValue(AccentProperty, value);
        }

        /// <summary>Half of the turning range, in degrees: the knob turns from -135 to +135.</summary>
        const double SweepHalf = 135;
        /// <summary>Pan units per pixel of mouse movement.</summary>
        const double DragStep = 2.0;
        const double FineDragStep = 0.5;

        bool dragging;
        double dragStartY;
        double dragStartValue;

        static PanKnob() {
            AffectsRender<PanKnob>(ValueProperty, AccentProperty, IsEnabledProperty);
            FocusableProperty.OverrideDefaultValue<PanKnob>(false);
            MinimumProperty.OverrideDefaultValue<PanKnob>(-100);
            MaximumProperty.OverrideDefaultValue<PanKnob>(100);
        }

        public PanKnob() {
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize) {
            double size = 16;
            return new Size(
                double.IsInfinity(availableSize.Width) ? size : Math.Min(size, availableSize.Width),
                double.IsInfinity(availableSize.Height) ? size : Math.Min(size, availableSize.Height));
        }

        /// <summary>The angle in degrees for a pan value: 0 is straight up, negative is left.</summary>
        public double AngleFor(double value) {
            double range = Maximum - Minimum;
            if (range <= 0) {
                return 0;
            }
            double center = (Maximum + Minimum) / 2;
            return Math.Clamp((value - center) / (range / 2), -1, 1) * SweepHalf;
        }

        static Point OnCircle(Point center, double radius, double degrees) {
            double rad = (degrees - 90) * Math.PI / 180;
            return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
        }

        static Geometry Arc(Point center, double radius, double fromDeg, double toDeg) {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open()) {
                ctx.BeginFigure(OnCircle(center, radius, fromDeg), false);
                ctx.ArcTo(OnCircle(center, radius, toDeg), new Size(radius, radius), 0,
                    Math.Abs(toDeg - fromDeg) > 180,
                    toDeg > fromDeg ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
                ctx.EndFigure(false);
            }
            return geometry;
        }

        public override void Render(DrawingContext context) {
            base.Render(context);
            // Fill the whole box so clicks anywhere on it reach the knob.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            double size = Math.Min(Bounds.Width, Bounds.Height);
            if (size < 6) {
                return;
            }
            bool dark = ThemeManager.IsDarkMode;
            var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
            double ringRadius = size / 2 - 1.5;
            double bodyRadius = ringRadius - 2.5;
            double opacity = IsEffectivelyEnabled ? 1 : 0.45;

            using (context.PushOpacity(opacity)) {
                // The track the value arc runs on.
                var trackPen = new Pen(new SolidColorBrush(dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0)),
                    2, lineCap: PenLineCap.Round);
                context.DrawGeometry(null, trackPen, Arc(center, ringRadius, -SweepHalf, SweepHalf));

                // The value arc, from the top (center pan) to the current pan.
                double angle = AngleFor(Value);
                if (Math.Abs(angle) > 0.5) {
                    var accent = Accent ?? new SolidColorBrush(Color.Parse("#9B5DE5"));
                    var arcPen = new Pen(accent, 2, lineCap: PenLineCap.Round);
                    context.DrawGeometry(null, arcPen, Arc(center, ringRadius, 0, angle));
                }

                // The knob body.
                var body = new SolidColorBrush(dark ? Color.Parse("#1E1F21") : Color.Parse("#D9D7E2"));
                var bodyEdge = new Pen(new SolidColorBrush(dark ? Color.Parse("#3A3D40") : Color.Parse("#B4B0C4")), 1);
                context.DrawEllipse(body, bodyEdge, center, bodyRadius, bodyRadius);

                // The pointer.
                var pointerBrush = new SolidColorBrush(dark ? Avalonia.Media.Colors.White : Color.Parse("#2A2540"));
                var pointerPen = new Pen(pointerBrush, 1.5, lineCap: PenLineCap.Round);
                context.DrawLine(pointerPen, OnCircle(center, bodyRadius * 0.15, angle), OnCircle(center, bodyRadius * 0.85, angle));
            }
        }

        void SetValueClamped(double value) {
            Value = Math.Round(Math.Clamp(value, Minimum, Maximum));
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e) {
            base.OnPointerPressed(e);
            if (!IsEffectivelyEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) {
                return;
            }
            if (e.ClickCount >= 2) {
                SetValueClamped((Maximum + Minimum) / 2);
                dragging = false;
                e.Handled = true;
                return;
            }
            dragging = true;
            dragStartY = e.GetPosition(this).Y;
            dragStartValue = Value;
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) {
            base.OnPointerMoved(e);
            if (!dragging) {
                return;
            }
            double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? FineDragStep : DragStep;
            double dy = dragStartY - e.GetPosition(this).Y;
            SetValueClamped(dragStartValue + dy * step);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) {
            base.OnPointerReleased(e);
            if (dragging) {
                dragging = false;
                e.Pointer.Capture(null);
                e.Handled = true;
            }
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
            base.OnPointerCaptureLost(e);
            dragging = false;
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) {
            base.OnPointerWheelChanged(e);
            if (!IsEffectivelyEnabled || e.Delta.Y == 0) {
                return;
            }
            double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 5;
            SetValueClamped(Value + Math.Sign(e.Delta.Y) * step);
            e.Handled = true;
        }
    }
}
