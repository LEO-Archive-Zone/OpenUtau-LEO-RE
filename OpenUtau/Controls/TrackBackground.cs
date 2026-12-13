using System;
using System.Linq;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using OpenUtau.App;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Util;
using ReactiveUI;
using Avalonia.Threading;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    class TrackBackground : TemplatedControl {
        public static readonly DirectProperty<TrackBackground, double> TrackHeightProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, double>(
                nameof(TrackHeight),
                o => o.TrackHeight,
                (o, v) => o.TrackHeight = v);
        public static readonly DirectProperty<TrackBackground, double> TrackOffsetProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, double>(
                nameof(TrackOffset),
                o => o.TrackOffset,
                (o, v) => o.TrackOffset = v);
        public static readonly DirectProperty<TrackBackground, bool> IsPianoRollProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(IsPianoRoll),
                o => o.IsPianoRoll,
                (o, v) => o.IsPianoRoll = v);
        public static readonly DirectProperty<TrackBackground, bool> IsKeyboardProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(IsKeyboard),
                o => o.IsKeyboard,
                (o, v) => o.IsKeyboard = v);
        public static readonly DirectProperty<TrackBackground, int> KeyProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int>(
                nameof(Key),
                o => o.Key,
                (o, v) => o.Key = v);
        public static readonly DirectProperty<TrackBackground, bool> KeyIsMajorProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(KeyIsMajor),
                o => o.KeyIsMajor,
                (o, v) => o.KeyIsMajor = v);
        public static readonly DirectProperty<TrackBackground, bool> ShowKeyScaleProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, bool>(
                nameof(ShowKeyScale),
                o => o.ShowKeyScale,
                (o, v) => o.ShowKeyScale = v);
        public static readonly DirectProperty<TrackBackground, int> PianoRollHighlightTrackNoProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int>(
                nameof(PianoRollHighlightTrackNo),
                o => o.PianoRollHighlightTrackNo,
                (o, v) => o.PianoRollHighlightTrackNo = v);

        public static readonly DirectProperty<TrackBackground, int?> PressedToneProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int?>(
                nameof(PressedTone),
                o => o.PressedTone,
                (o, v) => o.PressedTone = v);

        public static readonly DirectProperty<TrackBackground, int?> PlayingToneProperty =
            AvaloniaProperty.RegisterDirect<TrackBackground, int?>(
                nameof(PlayingTone),
                o => o.PlayingTone,
                (o, v) => o.PlayingTone = v);

        public double TrackHeight {
            get => _trackHeight;
            private set => SetAndRaise(TrackHeightProperty, ref _trackHeight, value);
        }
        public double TrackOffset {
            get => _trackOffset;
            private set => SetAndRaise(TrackOffsetProperty, ref _trackOffset, value);
        }
        public bool IsPianoRoll {
            get => _isPianoRoll;
            set => SetAndRaise(IsPianoRollProperty, ref _isPianoRoll, value);
        }
        public bool IsKeyboard {
            get => _isKeyboard;
            set => SetAndRaise(IsKeyboardProperty, ref _isKeyboard, value);
        }
        public int Key {
            get => _key;
            set => SetAndRaise(KeyProperty, ref _key, value);
        }
        public bool KeyIsMajor {
            get => _keyIsMajor;
            set => SetAndRaise(KeyIsMajorProperty, ref _keyIsMajor, value);
        }
        public bool ShowKeyScale {
            get => _showKeyScale;
            set => SetAndRaise(ShowKeyScaleProperty, ref _showKeyScale, value);
        }
        public int PianoRollHighlightTrackNo {
            get => _pianoRollHighlightTrackNo;
            set => SetAndRaise(PianoRollHighlightTrackNoProperty, ref _pianoRollHighlightTrackNo, value);
        }
        /// <summary>The key being clicked; lit up by the modern keys.</summary>
        public int? PressedTone {
            get => _pressedTone;
            set => SetAndRaise(PressedToneProperty, ref _pressedTone, value);
        }
        /// <summary>The note being sung; lit up by both key styles.</summary>
        public int? PlayingTone {
            get => _playingTone;
            set => SetAndRaise(PlayingToneProperty, ref _playingTone, value);
        }
        bool IsLit(int tone) => tone == PressedTone || tone == PlayingTone;
        public static bool UseModernKeys => Preferences.Default.PianoKeyStyle == 1;

        private int? _pressedTone;
        private int? _playingTone;
        private double _trackHeight;
        private double _trackOffset;
        private bool _isPianoRoll;
        private bool _isKeyboard;
        private int _key;
        private bool _keyIsMajor = true;
        private bool _showKeyScale;
        private int _pianoRollHighlightTrackNo = -1;
        const double KeyScaleLineOpacity = 0.5;

        public TrackBackground() {
            MessageBus.Current.Listen<ThemeChangedEvent>()
                .Subscribe(_ => RequestInvalidateVisual());
            MessageBus.Current.Listen<PianorollRefreshEvent>()
                .Subscribe(_ => RequestInvalidateVisual());
        }

        static IBrush TrackAccentBrush =>
            Application.Current?.FindResource("SelectedTrackAccentBrush") as ISolidColorBrush ?? ThemeManager.AccentBrush1;

        void RequestInvalidateVisual() {
            if (Dispatcher.UIThread.CheckAccess()) {
                InvalidateVisual();
            } else {
                Dispatcher.UIThread.Post(InvalidateVisual);
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == TrackHeightProperty ||
                change.Property == TrackOffsetProperty ||
                change.Property == ForegroundProperty ||
                change.Property == BackgroundProperty ||
                change.Property == KeyProperty ||
                change.Property == KeyIsMajorProperty ||
                change.Property == ShowKeyScaleProperty ||
                change.Property == PianoRollHighlightTrackNoProperty ||
                change.Property == PressedToneProperty ||
                change.Property == PlayingToneProperty) {
                InvalidateVisual();
            }
        }

        int mod(int a, int b){
            return (a % b + b) % b;
        }

        public override void Render(DrawingContext context) {
            if (TrackHeight == 0) {
                return;
            }
            int track = (int)TrackOffset;
            double top = TrackHeight * (track - TrackOffset);
            string[] degreeNames;
            switch(Preferences.Default.DegreeStyle){
                case 1:
                    degreeNames = MusicMath.Solfeges;
                    break;
                case 2:
                    degreeNames = MusicMath.NumberedNotations;
                    break;
                default:
                    degreeNames = Enumerable.Repeat("", 12).ToArray();
                    break;
            }
            if (IsKeyboard && UseModernKeys) {
                RenderModernKeys(context, degreeNames);
                return;
            }
            while (top < Bounds.Height) {
                bool isAltTrack = IsAltTrack(track) ^ (ThemeManager.IsDarkMode && !IsKeyboard);
                bool isCenterKey = IsKeyboard && IsCenterKey(track);
                int tone = ViewConstants.MaxTone - 1 - track;
                var musicalKey = new MusicalKey(Key, KeyIsMajor);
                bool isScaleTone = IsPianoRoll && !IsKeyboard && ShowKeyScale && tone >= 0
                    && KeySignatureHelper.IsInScale(tone, musicalKey);
                var pianoRollBase = Background ?? ThemeManager.BackgroundBrush;
                IBrush brush;
                if (isCenterKey) {
                    brush = ThemeManager.CenterKeyBrush;
                } else if (IsKeyboard) {
                    brush = isAltTrack ? ThemeManager.BlackKeyBrush : ThemeManager.WhiteKeyBrush;
                } else if (!IsPianoRoll) {
                    brush = isAltTrack
                        ? Foreground ?? ThemeManager.TrackBackgroundAltBrush
                        : pianoRollBase;
                } else if (isAltTrack) {
                    var altBrush = Foreground ?? ThemeManager.TrackBackgroundAltBrush;
                    brush = GetPianoRollBlackKeyTintedBrush(pianoRollBase, altBrush);
                } else {
                    brush = GetPianoRollWhiteKeyTintedBrush(pianoRollBase);
                }
                var rowRect = new Rect(0, (int)top, Bounds.Width, TrackHeight);
                context.DrawRectangle(
                    brush,
                    null,
                    rowRect);
                if (IsKeyboard && tone == PlayingTone) {
                    using (context.PushOpacity(0.6)) {
                        context.DrawRectangle(TrackAccentBrush, null, rowRect);
                    }
                }
                if (isScaleTone) {
                    double centerY = top + TrackHeight / 2;
                    var lineStart = new Point(0, centerY);
                    var lineEnd = new Point(Bounds.Width, centerY);
                    using (context.PushOpacity(KeyScaleLineOpacity)) {
                        context.DrawLine(ThemeManager.NoteBorderPenPressed, lineStart, lineEnd);
                    }
                }
                if (IsKeyboard && TrackHeight >= 12) {
                    brush = isCenterKey ? ThemeManager.CenterKeyNameBrush
                        : isAltTrack ? ThemeManager.BlackKeyNameBrush
                            : ThemeManager.WhiteKeyNameBrush;
                    string toneName = MusicMath.GetToneName(tone);
                    var toneTextLayout = TextLayoutCache.Get(toneName, brush, 12);
                    var toneTextPosition = new Point(Bounds.Width - 4 - (int)toneTextLayout.Width, (int)(top + (TrackHeight - toneTextLayout.Height) / 2));
                    using (var state = context.PushTransform(Matrix.CreateTranslation(toneTextPosition))) {
                        toneTextLayout.Draw(context, new Point());
                    }
                    //scale degree display
                    int degree = mod(tone - Key, 12);
                    string degreeName = degreeNames[degree];
                    var degreeTextLayout = TextLayoutCache.Get(degreeName, brush, 12);
                    var degreeTextPosition = new Point(4, (int)(top + (TrackHeight - degreeTextLayout.Height) / 2));
                    using (var state = context.PushTransform(Matrix.CreateTranslation(degreeTextPosition))) {
                        degreeTextLayout.Draw(context, new Point());
                    }
                }
                track++;
                top += TrackHeight;
            }
        }

        public int PointToModernKey(Point point) => PianoKeyLayout.HitTest(
            ViewConstants.MaxTone - (point.Y / TrackHeight + TrackOffset), point.X, Bounds.Width);

        // Tall white keys with shorter black keys on top. The black keys are as high as their grid row.
        void RenderModernKeys(DrawingContext context, string[] degreeNames) {
            double width = Bounds.Width;
            double blackWidth = PianoKeyLayout.BlackKeyWidth(width);
            double ToY(double height) => Math.Floor((ViewConstants.MaxTone - height - TrackOffset) * TrackHeight + 1e-6);
            int highest = Math.Min(ViewConstants.MaxTone - 1, ViewConstants.MaxTone - (int)Math.Floor(TrackOffset));
            int lowest = Math.Max(0, ViewConstants.MaxTone - 2 - (int)Math.Ceiling(TrackOffset + Bounds.Height / TrackHeight));

            var colors = ModernKeyColors.Resolve(Background);
            using var clip = context.PushClip(new Rect(Bounds.Size));
            context.DrawRectangle(colors.Gap, null, new Rect(Bounds.Size));
            for (int tone = highest; tone >= lowest; tone--) {
                if (MusicMath.IsBlackKey(tone)) {
                    continue;
                }
                var (bottom, top) = PianoKeyLayout.WhiteKeySpan(tone);
                double y = ToY(top);
                var rect = new Rect(0, y, width - 1, ToY(bottom) - y - 1);
                var brush = MusicMath.IsCenterKey(tone)
                    ? (IsLit(tone) ? colors.CenterPressed : colors.Center)
                    : (IsLit(tone) ? colors.WhitePressed : colors.White);
                context.DrawRectangle(brush, null,
                    new RoundedRect(rect, 0, 3, 3, 0));
            }
            for (int tone = highest; tone >= lowest; tone--) {
                if (!MusicMath.IsBlackKey(tone)) {
                    continue;
                }
                double y = ToY(tone + 1);
                var rect = new Rect(0, y, blackWidth, ToY(tone) - y);
                context.DrawRectangle(colors.Gap, null, new RoundedRect(rect, 0, 3, 3, 0));
                context.DrawRectangle(IsLit(tone) ? colors.BlackPressed : colors.Black, null,
                    new RoundedRect(rect.Deflate(new Thickness(0, 0, 1, 1)), 0, 2, 2, 0));
            }
            for (int tone = highest; tone >= lowest; tone--) {
                bool isCenterKey = MusicMath.IsCenterKey(tone);
                if (TrackHeight < 12 && !isCenterKey) {
                    continue; // Zoomed far out: only the C names fit.
                }
                DrawModernKeyNames(context, tone, isCenterKey, degreeNames[mod(tone - Key, 12)],
                    colors, width, blackWidth, ToY);
            }
        }

        void DrawModernKeyNames(DrawingContext context, int tone, bool isCenterKey, string degreeName,
            ModernKeyColors colors, double width, double blackWidth, Func<double, double> toY) {
            bool isBlack = MusicMath.IsBlackKey(tone);
            bool showName = isCenterKey || Preferences.Default.ShowPianoKeyNames;
            var brush = isBlack ? colors.BlackName : isCenterKey ? colors.CenterName : colors.WhiteName;
            bool showDegree = TrackHeight >= 12 && !string.IsNullOrEmpty(degreeName);
            double fontSize = isBlack ? (showDegree ? 9 : 10) : TrackHeight < 12 ? 10 : 12;
            var name = TextLayoutCache.Get(MusicMath.GetToneName(tone), brush, fontSize, isCenterKey);
            // Level with the tone's own row, so the name points at the notes next to it.
            double centerY = (toY(tone + 1) + toY(tone)) / 2;
            if (!isBlack) {
                // Very small keys: keep the name inside its key.
                var (bottom, top) = PianoKeyLayout.WhiteKeySpan(tone);
                double min = toY(top) + name.Height / 2;
                double max = toY(bottom) - name.Height / 2;
                centerY = min < max ? Math.Clamp(centerY, min, max) : (min + max) / 2;
            }
            double nameX = isBlack ? 4 : width - 5 - name.Width;
            using var opacity = context.PushOpacity(isBlack || isCenterKey ? 1 : 0.75);
            if (showName) {
                name.Draw(context, new Point(Math.Floor(nameX), Math.Floor(centerY - name.Height / 2)));
            }
            if (!showDegree) {
                return;
            }
            // On a white key it sits between two black keys, so it must not be higher than the row.
            double degreeSize = isBlack ? fontSize : Math.Clamp(Math.Floor(TrackHeight * 0.75), 8, 12);
            var degree = TextLayoutCache.Get(degreeName, brush, degreeSize);
            double degreeX = 4;
            if (isBlack) {
                // Both names have to fit on the black key.
                if (4 + name.Width + 3 + degree.Width + 3 > blackWidth) {
                    degree = TextLayoutCache.Get(degreeName, brush, 8);
                }
                degreeX = blackWidth - 3 - degree.Width;
            }
            degree.Draw(context, new Point(Math.Floor(degreeX), Math.Floor(centerY - degree.Height / 2)));
        }

        /// <summary>
        /// The theme's key colors made solid: themes may use transparent keys, which only works for
        /// the legacy keys because those never overlap.
        /// </summary>
        sealed class ModernKeyColors {
            public IBrush White = Brushes.White;
            public IBrush WhitePressed = Brushes.White;
            public IBrush WhiteName = Brushes.Black;
            public IBrush Center = Brushes.White;
            public IBrush CenterPressed = Brushes.White;
            public IBrush CenterName = Brushes.Black;
            public IBrush Black = Brushes.Black;
            public IBrush BlackPressed = Brushes.Black;
            public IBrush BlackName = Brushes.White;
            public IBrush Gap = Brushes.Black;

            public static ModernKeyColors Resolve(IBrush? background) {
                var back = Flatten(SolidOf(background) ?? SolidOf(ThemeManager.BackgroundBrush) ?? Avalonia.Media.Colors.Black, Avalonia.Media.Colors.Black);
                var (whiteLeft, whiteRight) = EndsOf(ThemeManager.WhiteKeyBrush, Avalonia.Media.Colors.White);
                whiteLeft = Flatten(whiteLeft, back);
                whiteRight = Flatten(whiteRight, back);
                // C keys: the track color fade of the legacy keys.
                var (centerLeft, centerRight) = EndsOf(ThemeManager.CenterKeyBrush, Avalonia.Media.Colors.White);
                centerLeft = Flatten(centerLeft, back);
                centerRight = Flatten(centerRight, back);
                var black = Flatten(EndsOf(ThemeManager.BlackKeyBrush, Avalonia.Media.Colors.Black).right, back);
                var blackName = ThemeManager.BlackKeyNameBrush;
                if (Math.Abs(Luminance(black) - Luminance(whiteRight)) < 0.12) {
                    // Both kinds of keys ended up alike on this theme.
                    black = Color.FromRgb(0x2A, 0x2A, 0x2A);
                    blackName = Brushes.White;
                }
                var accent = Flatten(SolidOf(TrackAccentBrush) ?? Avalonia.Media.Colors.Gray, back);
                return new ModernKeyColors {
                    White = Gradient(whiteLeft, whiteRight),
                    WhitePressed = new SolidColorBrush(Lit(whiteRight, accent)),
                    WhiteName = ThemeManager.WhiteKeyNameBrush,
                    Center = Gradient(centerLeft, centerRight),
                    CenterPressed = new SolidColorBrush(Lit(centerRight, accent)),
                    CenterName = ThemeManager.CenterKeyNameBrush,
                    Black = new SolidColorBrush(black),
                    BlackPressed = new SolidColorBrush(Lit(black, accent)),
                    BlackName = blackName,
                    Gap = new SolidColorBrush(BlendColors(whiteRight, black, ThemeManager.IsDarkMode ? 0.8 : 0.4)),
                };
            }

            static Color Lit(Color key, Color accent) {
                var lit = BlendColors(key, accent, 0.6);
                int change = Math.Abs(lit.R - key.R) + Math.Abs(lit.G - key.G) + Math.Abs(lit.B - key.B);
                // Keys that already have the track color get lighter or darker instead.
                return change >= 60 ? lit : BlendColors(key,
                    Luminance(key) < 0.6 ? Avalonia.Media.Colors.White : Avalonia.Media.Colors.Black, 0.35);
            }

            static IBrush Gradient(Color left, Color right) => new LinearGradientBrush {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = { new GradientStop(left, 0), new GradientStop(right, 1) },
            };

            static Color? SolidOf(IBrush? brush) => brush is ISolidColorBrush solid
                ? Color.FromArgb((byte)Math.Round(solid.Color.A * Math.Clamp(solid.Opacity, 0, 1)), solid.Color.R, solid.Color.G, solid.Color.B)
                : null;

            static (Color left, Color right) EndsOf(IBrush brush, Color fallback) {
                if (brush is IGradientBrush gradient && gradient.GradientStops.Count > 0) {
                    return (gradient.GradientStops[0].Color, gradient.GradientStops[gradient.GradientStops.Count - 1].Color);
                }
                var color = SolidOf(brush) ?? fallback;
                return (color, color);
            }

            static Color Flatten(Color color, Color back) => BlendColors(back, color, color.A / 255.0);

            static double Luminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        }

        IBrush GetPianoRollWhiteKeyTintedBrush(IBrush backgroundBrush) {
            if (!IsPianoRoll
                || !Preferences.Default.UseTrackColor
                || !Preferences.Default.TintPianoRollBackgroundWithTrackColor) {
                return backgroundBrush;
            }
            if (backgroundBrush is not SolidColorBrush backgroundColorBrush
                || ThemeManager.WorkspaceCardBrush is not SolidColorBrush cardBrush) {
                return backgroundBrush;
            }
            return new SolidColorBrush(BlendColors(backgroundColorBrush.Color, cardBrush.Color, 0.08));
        }

        IBrush GetPianoRollBlackKeyTintedBrush(IBrush backgroundBrush, IBrush altBrush) {
            if (!IsPianoRoll
                || !Preferences.Default.UseTrackColor
                || !Preferences.Default.TintPianoRollBackgroundWithTrackColor) {
                return altBrush;
            }
            if (backgroundBrush is not SolidColorBrush backgroundColorBrush
                || altBrush is not SolidColorBrush altColorBrush
                || ThemeManager.NoteBrush is not SolidColorBrush trackBrush) {
                return altBrush;
            }
            return new SolidColorBrush(BlendColors(
                backgroundColorBrush.Color, altColorBrush.Color, trackBrush.Color,
                0.75, 0.18, 0.07));
        }

        static Color BlendColors(Color baseColor, Color trackColor, double trackWeight) {
            double baseWeight = 1.0 - trackWeight;
            return Color.FromArgb(
                255,
                (byte)Math.Clamp((int)Math.Round(baseColor.R * baseWeight + trackColor.R * trackWeight), 0, 255),
                (byte)Math.Clamp((int)Math.Round(baseColor.G * baseWeight + trackColor.G * trackWeight), 0, 255),
                (byte)Math.Clamp((int)Math.Round(baseColor.B * baseWeight + trackColor.B * trackWeight), 0, 255));
        }

        static Color BlendColors(Color backgroundColor, Color altColor, Color trackColor,
            double backgroundWeight, double altWeight, double trackWeight) {
            return Color.FromArgb(
                255,
                (byte)Math.Clamp((int)Math.Round(
                    backgroundColor.R * backgroundWeight + altColor.R * altWeight + trackColor.R * trackWeight), 0, 255),
                (byte)Math.Clamp((int)Math.Round(
                    backgroundColor.G * backgroundWeight + altColor.G * altWeight + trackColor.G * trackWeight), 0, 255),
                (byte)Math.Clamp((int)Math.Round(
                    backgroundColor.B * backgroundWeight + altColor.B * altWeight + trackColor.B * trackWeight), 0, 255));
        }

        private bool IsAltTrack(int track) {
            if (!IsPianoRoll) {
                return track % 2 == 1;
            }
            int tone = ViewConstants.MaxTone - 1 - track;
            if (tone < 0) {
                return false;
            }
            return MusicMath.IsBlackKey(tone);
        }

        private bool IsCenterKey(int track) {
            int tone = ViewConstants.MaxTone - 1 - track;
            return MusicMath.IsCenterKey(tone);
        }
    }
}
