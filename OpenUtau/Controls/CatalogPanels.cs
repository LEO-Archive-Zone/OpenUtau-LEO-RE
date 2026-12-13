using System;
using Avalonia;
using Avalonia.Controls;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// Lays out children in as many equal columns as fit, so they always fill the width.
    /// All children of a row get the same height.
    /// </summary>
    public class CatalogPanel : Panel {
        /// <summary>Narrowest column. Infinity makes a list with a single column.</summary>
        public double MinItemWidth { get; set; } = double.PositiveInfinity;
        public double Spacing { get; set; } = 8;

        int Columns(double width) {
            if (double.IsInfinity(width) || double.IsInfinity(MinItemWidth)) {
                return 1;
            }
            return Math.Max(1, (int)((width + Spacing) / (MinItemWidth + Spacing)));
        }

        double ItemWidth(double width, int columns) =>
            Math.Max(0, (width - Spacing * (columns - 1)) / columns);

        protected override Size MeasureOverride(Size availableSize) {
            int columns = Columns(availableSize.Width);
            double itemWidth = ItemWidth(availableSize.Width, columns);
            double width = 0;
            double height = 0;
            for (int i = 0; i < Children.Count; i += columns) {
                double rowHeight = 0;
                for (int j = i; j < Math.Min(i + columns, Children.Count); j++) {
                    Children[j].Measure(new Size(itemWidth, double.PositiveInfinity));
                    rowHeight = Math.Max(rowHeight, Children[j].DesiredSize.Height);
                    width = Math.Max(width, Children[j].DesiredSize.Width);
                }
                height += rowHeight + (i > 0 ? Spacing : 0);
            }
            return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
        }

        protected override Size ArrangeOverride(Size finalSize) {
            int columns = Columns(finalSize.Width);
            double itemWidth = ItemWidth(finalSize.Width, columns);
            double y = 0;
            for (int i = 0; i < Children.Count; i += columns) {
                double rowHeight = 0;
                for (int j = i; j < Math.Min(i + columns, Children.Count); j++) {
                    rowHeight = Math.Max(rowHeight, Children[j].DesiredSize.Height);
                }
                for (int j = i; j < Math.Min(i + columns, Children.Count); j++) {
                    Children[j].Arrange(new Rect((j - i) * (itemWidth + Spacing), y, itemWidth, rowHeight));
                }
                y += rowHeight + Spacing;
            }
            return finalSize;
        }
    }

    /// <summary>Makes its child as high as the width it gets.</summary>
    public class SquareDecorator : Decorator {
        protected override Size MeasureOverride(Size availableSize) {
            double side = double.IsInfinity(availableSize.Width) ? availableSize.Height : availableSize.Width;
            if (double.IsInfinity(side)) {
                side = 100;
            }
            var size = new Size(side, side);
            Child?.Measure(size);
            return size;
        }
    }
}
