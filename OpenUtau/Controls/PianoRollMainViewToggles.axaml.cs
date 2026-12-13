using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using OpenUtau.App.ViewModels;

namespace OpenUtau.App.Controls {
    public partial class PianoRollMainViewToggles : UserControl {
        public static readonly StyledProperty<bool> ShowDiffSingerToolbarProperty =
            AvaloniaProperty.Register<PianoRollMainViewToggles, bool>(
                nameof(ShowDiffSingerToolbar), true);

        public static readonly StyledProperty<bool> ShowPitchOverwriteToggleProperty =
            AvaloniaProperty.Register<PianoRollMainViewToggles, bool>(
                nameof(ShowPitchOverwriteToggle), true);

        public bool ShowDiffSingerToolbar {
            get => GetValue(ShowDiffSingerToolbarProperty);
            set => SetValue(ShowDiffSingerToolbarProperty, value);
        }

        public bool ShowPitchOverwriteToggle {
            get => GetValue(ShowPitchOverwriteToggleProperty);
            set => SetValue(ShowPitchOverwriteToggleProperty, value);
        }

        public static readonly StyledProperty<Orientation> LayoutOrientationProperty =
            AvaloniaProperty.Register<PianoRollMainViewToggles, Orientation>(
                nameof(LayoutOrientation), Orientation.Vertical);

        public Orientation LayoutOrientation {
            get => GetValue(LayoutOrientationProperty);
            set => SetValue(LayoutOrientationProperty, value);
        }

        public PianoRollMainViewToggles() {
            InitializeComponent();
        }

        void OnCurveFollowMenu(object sender, RoutedEventArgs args) {
            if (DataContext is PianoRollViewModel vm) {
                // The button only opens the menu: it stays lit while curves follow.
                CurveFollowToggle.SetCurrentValue(ToggleButton.IsCheckedProperty, vm.AppearancePreferences.CurveFollowOn);
            }
            FlyoutBase.ShowAttachedFlyout(CurveFollowToggle);
        }

        void OnCurveFollow(object sender, RoutedEventArgs args) {
            if (sender is MenuItem menu && int.TryParse(menu.Tag?.ToString(), out int follow)
                && DataContext is PianoRollViewModel vm) {
                vm.AppearancePreferences.CurveFollow = follow;
            }
        }
    }
}
