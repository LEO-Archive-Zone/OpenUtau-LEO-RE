using System;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.App.ViewModels {
    /// <summary>
    /// The values the expression panel shows from top to bottom. The PITD panel can be zoomed in around its default
    /// value with Ctrl + mouse wheel. Only for drawing and the mouse: the values themselves keep their full range.
    /// </summary>
    public static class ExpressionZoom {
        /// <summary>How many times closer, from the whole range to 1 semitone up and down.</summary>
        public static readonly double[] Levels = { 1, 2, 3, 4, 6, 8, 12 };

        public static bool Zooms(UExpressionDescriptor descriptor) =>
            descriptor.abbr == Core.Format.Ustx.PITD && descriptor.type == UExpressionType.Curve;

        public static double Level(UExpressionDescriptor descriptor) =>
            Zooms(descriptor) ? Math.Clamp(Preferences.Default.PitdZoom, Levels[0], Levels[^1]) : 1;

        public static (double min, double max) Range(UExpressionDescriptor descriptor) {
            double level = Level(descriptor);
            if (level == 1) {
                return (descriptor.min, descriptor.max);
            }
            double center = Math.Clamp(descriptor.CustomDefaultValue, descriptor.min, descriptor.max);
            double half = (descriptor.max - descriptor.min) / 2 / level;
            return (center - half, center + half);
        }

        /// <summary>A copy with the shown range as its range, for drawing only.</summary>
        public static UExpressionDescriptor View(UExpressionDescriptor descriptor) {
            if (Level(descriptor) == 1) {
                return descriptor;
            }
            var (min, max) = Range(descriptor);
            var view = descriptor.Clone();
            view.min = (float)min;
            view.max = (float)max;
            return view;
        }

        /// <summary>The value at a height in the panel, not limited to the range.</summary>
        public static double ValueAt(UExpressionDescriptor descriptor, double y, double height) {
            var (min, max) = Range(descriptor);
            return max - (max - min) * y / Math.Max(1, height);
        }

        public static double YOf(UExpressionDescriptor descriptor, double value, double height) {
            var (min, max) = Range(descriptor);
            return height * (max - value) / (max - min);
        }

        public static double ValuePerPixel(UExpressionDescriptor descriptor, double height) {
            var (min, max) = Range(descriptor);
            return (max - min) / Math.Max(1, height);
        }

        /// <summary>One step closer (up) or farther (down). False when nothing changed.</summary>
        public static bool Step(UExpressionDescriptor descriptor, int steps) {
            if (!Zooms(descriptor) || steps == 0) {
                return false;
            }
            int index = Array.IndexOf(Levels, Level(descriptor));
            if (index < 0) {
                index = 0;
            }
            int next = Math.Clamp(index + Math.Sign(steps), 0, Levels.Length - 1);
            if (next == index) {
                return false;
            }
            Preferences.Default.PitdZoom = Levels[next];
            Preferences.Save();
            return true;
        }
    }
}
