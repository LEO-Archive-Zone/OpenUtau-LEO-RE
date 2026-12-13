using System;
using OpenUtau.Core;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// Geometry of the modern piano keys. Heights are in semitone rows, counted upwards from the
    /// bottom edge of tone 0, so tone t's row is t to t + 1.
    /// C, D, E share the 5 rows C-E and F, G, A, B share the 7 rows F-B. That keeps the E/F and
    /// B/C edges exactly on the grid, and every white key contains the whole row of its own tone.
    /// </summary>
    static class PianoKeyLayout {
        public const double BlackKeyWidthRatio = 0.62;

        // Semitones of the white keys in an octave and their lower edges; the last edge closes the octave.
        static readonly int[] whiteSemitones = { 0, 2, 4, 5, 7, 9, 11 };
        static readonly double[] whiteEdges = { 0, 5.0 / 3, 10.0 / 3, 5, 6.75, 8.5, 10.25, 12 };

        public static double BlackKeyWidth(double width) => Math.Round(width * BlackKeyWidthRatio);

        /// <summary>Lower and upper edge of a white key.</summary>
        public static (double bottom, double top) WhiteKeySpan(int tone) {
            int octave = (int)Math.Floor(tone / 12.0);
            int index = Array.IndexOf(whiteSemitones, tone - octave * 12);
            if (index < 0) {
                throw new ArgumentException($"Tone {tone} is not a white key.", nameof(tone));
            }
            return (octave * 12 + whiteEdges[index], octave * 12 + whiteEdges[index + 1]);
        }

        /// <summary>The key drawn at a height and a horizontal position of the keyboard.</summary>
        public static int HitTest(double height, double x, double width) {
            int row = (int)Math.Floor(height);
            int octave = (int)Math.Floor(height / 12);
            int semitone = row - octave * 12;
            if (x < BlackKeyWidth(width) && MusicMath.IsBlackKey(semitone)) {
                return row;
            }
            double inOctave = height - octave * 12;
            int index = whiteSemitones.Length - 1;
            while (index > 0 && inOctave < whiteEdges[index]) {
                index--;
            }
            return octave * 12 + whiteSemitones[index];
        }
    }
}
