using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;

namespace OpenUtau.App.Views {
    /// <summary>
    /// OpenUtau-LEO Regulus Edition: a quiet night sky on the loading screen. Small stars and a few
    /// four-point sparkles (like Regulus in the logo) stay around the edges and twinkle slowly,
    /// each at its own pace.
    /// </summary>
    public partial class SplashWindow {
        const double TwinkleSeconds = 3.0;

        // x, y, radius, brightness, phase offset (made with the approved mock-up).
        static readonly double[] Dots = {
            32.6, 111.5, 0.53, 0.59, 0.07,
            46.5, 94.3, 1.12, 0.42, 0.22,
            274.0, 203.1, 0.93, 0.57, 0.98,
            27.8, 184.6, 0.72, 0.43, 0.12,
            84.6, 127.0, 0.98, 0.55, 0.55,
            34.6, 18.4, 0.65, 0.72, 0.43,
            344.8, 151.4, 0.68, 0.67, 0.53,
            379.1, 157.7, 0.72, 0.89, 0.12,
            72.4, 107.7, 0.53, 0.72, 0.76,
            408.5, 104.6, 1.00, 0.38, 0.70,
            282.4, 212.6, 1.12, 0.51, 0.39,
            291.5, 10.7, 0.85, 0.44, 0.12,
            33.0, 165.8, 0.60, 0.49, 0.39,
            377.5, 22.8, 0.84, 0.65, 0.88,
            355.4, 185.7, 0.71, 0.58, 0.36,
            382.9, 205.2, 0.61, 0.45, 0.23,
            106.9, 106.9, 0.94, 0.49, 0.00,
            248.1, 204.2, 1.02, 0.63, 0.62,
            389.4, 168.2, 1.16, 0.79, 0.39,
            36.6, 49.4, 0.62, 0.54, 0.05,
            8.1, 37.5, 0.58, 0.55, 0.03,
            378.7, 133.7, 0.61, 0.49, 0.35,
            367.9, 212.6, 0.85, 0.62, 0.09,
            51.3, 77.3, 0.70, 0.81, 0.16,
            17.8, 203.8, 0.90, 0.43, 0.54,
            19.5, 115.8, 1.23, 0.82, 0.70,
            78.8, 166.6, 0.90, 0.78, 0.33,
            102.6, 174.8, 1.24, 0.82, 0.81,
            355.0, 159.9, 0.67, 0.63, 0.36,
            20.3, 11.8, 0.71, 0.49, 0.69,
            413.6, 99.0, 1.20, 0.89, 0.96,
            104.2, 46.9, 0.65, 0.69, 0.90,
            364.3, 105.7, 0.99, 0.79, 0.08,
            339.7, 162.0, 0.86, 0.45, 0.79,
            420.0, 88.3, 0.80, 0.87, 0.72,
            80.1, 32.4, 0.61, 0.85, 0.81,
            70.0, 177.9, 1.24, 0.71, 0.35,
            14.0, 207.9, 0.99, 0.64, 0.93,
            358.3, 49.9, 0.69, 0.51, 0.24,
            393.8, 79.6, 0.84, 0.67, 0.90,
            230.0, 9.9, 0.83, 0.45, 0.00,
            346.8, 41.8, 0.86, 0.75, 0.56,
            53.0, 122.5, 0.69, 0.50, 0.77,
            330.2, 195.8, 0.83, 0.69, 0.51,
            210.7, 201.8, 1.02, 0.83, 0.94,
            407.9, 180.7, 0.60, 0.42, 0.44,
        };

        // x, y, radius, gold (1) or white (0), phase offset.
        static readonly double[] Sparkles = {
            46, 40, 6.5, 1, 0.10,
            392, 58, 5.0, 0, 0.45,
            378, 176, 7.5, 1, 0.70,
            70, 168, 4.5, 0, 0.25,
            412, 120, 3.8, 0, 0.85,
            24, 104, 3.5, 1, 0.60,
        };

        readonly List<(Shape shape, double brightness, double offset)> twinklingDots = new();
        readonly List<(Shape star, Shape glow, ScaleTransform scale, double offset)> twinklingSparkles = new();
        readonly Stopwatch starClock = Stopwatch.StartNew();
        DispatcherTimer? starTimer;

        void BuildStarField() {
            if (StarField == null) {
                return;
            }
            for (int i = 0; i < Dots.Length; i += 5) {
                double x = Dots[i], y = Dots[i + 1], r = Dots[i + 2];
                var dot = new Ellipse {
                    Width = r * 2,
                    Height = r * 2,
                    Fill = Brushes.White,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(dot, x - r);
                Canvas.SetTop(dot, y - r);
                StarField.Children.Add(dot);
                twinklingDots.Add((dot, Dots[i + 3], Dots[i + 4]));
            }
            for (int i = 0; i < Sparkles.Length; i += 5) {
                double x = Sparkles[i], y = Sparkles[i + 1], r = Sparkles[i + 2];
                var color = Sparkles[i + 3] > 0 ? Color.Parse("#FFE7A3") : Avalonia.Media.Colors.White;
                double gr = r * 2.4;
                var glow = new Ellipse {
                    Width = gr * 2,
                    Height = gr * 2,
                    IsHitTestVisible = false,
                    Fill = new RadialGradientBrush {
                        GradientStops = {
                            new GradientStop(Color.FromArgb(110, color.R, color.G, color.B), 0),
                            new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
                        },
                    },
                };
                Canvas.SetLeft(glow, x - gr);
                Canvas.SetTop(glow, y - gr);
                StarField.Children.Add(glow);

                var scale = new ScaleTransform(1, 1);
                var star = new Path {
                    Data = SparkleGeometry(r),
                    Fill = new SolidColorBrush(color),
                    IsHitTestVisible = false,
                    RenderTransform = scale,
                    RenderTransformOrigin = RelativePoint.Center,
                };
                Canvas.SetLeft(star, x - r);
                Canvas.SetTop(star, y - r);
                StarField.Children.Add(star);
                twinklingSparkles.Add((star, glow, scale, Sparkles[i + 4]));
            }
            UpdateStars();
            starTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => UpdateStars());
            starTimer.Start();
            Closed += (_, _) => starTimer?.Stop();
        }

        /// <summary>Four-point star in a (2r x 2r) box, like Regulus in the logo.</summary>
        static Geometry SparkleGeometry(double r) {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open()) {
                for (int i = 0; i < 8; i++) {
                    double a = Math.PI / 4 * i - Math.PI / 2;
                    double rr = i % 2 == 0 ? r : r * 0.28;
                    var p = new Point(r + rr * Math.Cos(a), r + rr * Math.Sin(a));
                    if (i == 0) {
                        ctx.BeginFigure(p, true);
                    } else {
                        ctx.LineTo(p);
                    }
                }
                ctx.EndFigure(true);
            }
            return geometry;
        }

        void UpdateStars() {
            double t = starClock.Elapsed.TotalSeconds / TwinkleSeconds;
            foreach (var (shape, brightness, offset) in twinklingDots) {
                double tw = 0.55 + 0.45 * Math.Cos(2 * Math.PI * (t + offset));
                shape.Opacity = brightness * tw;
            }
            foreach (var (star, glow, scale, offset) in twinklingSparkles) {
                double tw = 0.6 + 0.4 * Math.Cos(2 * Math.PI * (t + offset));
                star.Opacity = 0.55 + 0.45 * tw;
                glow.Opacity = 0.35 + 0.65 * tw;
                double s = 0.85 + 0.15 * tw;
                scale.ScaleX = s;
                scale.ScaleY = s;
            }
        }
    }
}
