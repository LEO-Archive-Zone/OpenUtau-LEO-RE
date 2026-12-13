using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace OpenUtau.App.Controls {
    /// <summary>LEO: what a track header's activity dot shows.</summary>
    public enum TrackActivity { Hidden, Still, Pulse }

    public partial class TrackHeader : UserControl, IDisposable {
        public static readonly DirectProperty<TrackHeader, double> TrackHeightProperty =
            AvaloniaProperty.RegisterDirect<TrackHeader, double>(
                nameof(TrackHeight),
                o => o.TrackHeight,
                (o, v) => o.TrackHeight = v);
        public static readonly DirectProperty<TrackHeader, Point> OffsetProperty =
            AvaloniaProperty.RegisterDirect<TrackHeader, Point>(
                nameof(Offset),
                o => o.Offset,
                (o, v) => o.Offset = v);
        public static readonly DirectProperty<TrackHeader, int> TrackNoProperty =
            AvaloniaProperty.RegisterDirect<TrackHeader, int>(
                nameof(TrackNo),
                o => o.TrackNo,
                (o, v) => o.TrackNo = v);

        public double TrackHeight {
            get => trackHeight;
            set => SetAndRaise(TrackHeightProperty, ref trackHeight, value);
        }
        public Point Offset {
            get => offset;
            set => SetAndRaise(OffsetProperty, ref offset, value);
        }
        public int TrackNo {
            get => trackNo;
            set => SetAndRaise(TrackNoProperty, ref trackNo, value);
        }

        private double trackHeight;
        private Point offset;
        private int trackNo;
        private readonly KeyModifiers cmdKey =
            OS.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

        public TrackHeaderViewModel? ViewModel;

        private List<IDisposable> unbinds = new List<IDisposable>();

        private UTrack? track;
        private TrackHeaderCanvas? canvas;

        public TrackHeader() {
            InitializeComponent();
            Width = ViewConstants.TrackHeaderBaseWidth;
            SingersMenu.ContainerPrepared += OnSingersMenuContainerPrepared;
            PhonemizersMenu.ContainerPrepared += OnPhonemizersMenuContainerPrepared;
            SyncAvatarChromeSize();
        }

        void OnSingersMenuContainerPrepared(object? sender, ContainerPreparedEventArgs e) {
            if (e.Container is not MenuItem menuItem) {
                return;
            }
            switch (menuItem.DataContext) {
                case SingerMenuItemViewModel:
                    menuItem.Classes.Set("singerMenuItem", true);
                    break;
                case MenuSeparatorViewModel:
                    menuItem.Classes.Set("singerMenuSpacer", true);
                    break;
            }
        }

        void OnPhonemizersMenuContainerPrepared(object? sender, ContainerPreparedEventArgs e) {
            if (e.Container is not MenuItem menuItem) {
                return;
            }
            switch (menuItem.DataContext) {
                case PhonemizerMenuItemViewModel:
                    menuItem.Classes.Set("phonemizerMenuItem", true);
                    break;
                case PhonemizerMenuSeparatorViewModel:
                    menuItem.Classes.Set("phonemizerMenuSeparator", true);
                    break;
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == TrackHeightProperty) {
                SyncAvatarChromeSize();
            }
            if (change.Property == OffsetProperty ||
                change.Property == TrackNoProperty ||
                change.Property == TrackHeightProperty) {
                SetPosition();
            }
        }

        internal void Bind(UTrack track, TrackHeaderCanvas canvas) {
            this.track = track;
            this.canvas = canvas;
            unbinds.Add(this.Bind(TrackHeightProperty, canvas.GetObservable(TrackHeaderCanvas.TrackHeightProperty)));
            unbinds.Add(this.Bind(HeightProperty, canvas.GetObservable(TrackHeaderCanvas.TrackHeightProperty)));
            unbinds.Add(this.Bind(OffsetProperty, canvas.WhenAnyValue(x => x.TrackOffset, trackOffset => new Point(0, -trackOffset * TrackHeight))));
            if (ViewModel != null) {
                unbinds.Add(ViewModel.WhenAnyValue(x => x.IsTrackSettingsVisible)
                    .Subscribe(_ => RefreshChipLayout()));
                // LEO: the selected card glows over its neighbours, so draw it on top.
                unbinds.Add(ViewModel.WhenAnyValue(x => x.IsSelected)
                    .Subscribe(selected => ZIndex = selected ? 5 : 0));
                unbinds.Add(ViewModel.WhenAnyValue(x => x.TrackAccentColor)
                    .Subscribe(accent => ActivityDotHalo.Fill = new RadialGradientBrush {
                        GradientStops = {
                            new GradientStop(Color.FromArgb(230, accent.Color.R, accent.Color.G, accent.Color.B), 0),
                            new GradientStop(Color.FromArgb(90, accent.Color.R, accent.Color.G, accent.Color.B), 0.45),
                            new GradientStop(Color.FromArgb(0, accent.Color.R, accent.Color.G, accent.Color.B), 1),
                        },
                    }));
            }
            SetPosition();
        }

        TrackActivity activityState = TrackActivity.Hidden;

        /// <summary>
        /// LEO activity dot. <paramref name="phase"/> runs 0..1 over one pulse and is shared by all
        /// tracks so every dot breathes in step.
        /// </summary>
        public void SetActivity(TrackActivity state, double phase) {
            if (state != activityState) {
                activityState = state;
                ActivityDot.IsVisible = state != TrackActivity.Hidden;
                if (state != TrackActivity.Pulse) {
                    ActivityDotHalo.Opacity = 0;
                    ActivityDotCore.Opacity = 1;
                }
            }
            if (state == TrackActivity.Pulse) {
                // Soft breathing: the halo grows and fades while the core dims slightly.
                double p = 0.5 - 0.5 * Math.Cos(2 * Math.PI * phase);
                ActivityDotHalo.Opacity = 0.85 * (1 - p) + 0.15;
                double scale = 0.45 + 0.55 * p;
                ActivityDotHalo.RenderTransform = new ScaleTransform(scale, scale);
                ActivityDotCore.Opacity = 1 - 0.35 * p;
            }
        }

        public TrackActivity ActivityState => activityState;

        void AvatarTileTapped(object? sender, TappedEventArgs args) {
            // LEO: an empty track's microphone tile opens the singer picker.
            if (ViewModel?.ShowMicAvatar == true && sender is Control anchor) {
                args.Handled = true;
                ShowSingerFlyout(anchor);
            }
        }

        internal void RefreshChipLayout() {
            if (ChipLayoutGrid is null || MuteChip is null || SoloChip is null || FxChip is null ||
                SettingsChip is null || SettingsInlineChip is null || SingerPhonemizerPanel is null) {
                return;
            }

            const int muteRow = 0;
            const int soloRow = 1;
            const int fxRow = 2;
            const int settingsRow = 3;

            bool settingsVisible = ViewModel?.IsTrackSettingsVisible == true;
            double chipStep = ViewConstants.TrackHeaderChipStep;
            double availableHeight = Math.Max(chipStep, TrackHeight - 2);
            int maxRows = Math.Max(1, (int)(availableHeight / chipStep));
            int requiredRows = settingsVisible ? 4 : 3;
            bool settingsBesideSolo = settingsVisible && maxRows < requiredRows;

            SettingsInlineChip.IsVisible = settingsBesideSolo;
            SettingsChip.IsVisible = settingsVisible && !settingsBesideSolo;
            SingerPhonemizerPanel.Margin = settingsBesideSolo
                ? new Thickness(0, 0, ViewConstants.TrackMetaInsetForSettings, 0)
                : new Thickness(0);
            SettingsInlineChip.Margin = new Thickness(0, ViewConstants.TrackSettingsInlineTop, 0, 0);

            Grid.SetRow(MuteChip, muteRow);
            Grid.SetColumn(MuteChip, 0);
            Grid.SetRow(SoloChip, soloRow);
            Grid.SetColumn(SoloChip, 0);

            if (!settingsBesideSolo && settingsVisible) {
                Grid.SetRow(SettingsChip, settingsRow);
                Grid.SetColumn(SettingsChip, 0);
            }

            int overflowColumns = 0;
            if (maxRows < 2) {
                int col = 1;
                Grid.SetRow(SoloChip, 0);
                Grid.SetColumn(SoloChip, col++);
                Grid.SetRow(FxChip, 0);
                Grid.SetColumn(FxChip, col);
                overflowColumns = col;
            } else if (maxRows < 3) {
                Grid.SetRow(FxChip, soloRow);
                Grid.SetColumn(FxChip, 1);
                overflowColumns = 1;
            } else {
                Grid.SetRow(FxChip, fxRow);
                Grid.SetColumn(FxChip, 0);
            }

            double extraWidth = overflowColumns * chipStep;
            Width = ViewConstants.TrackHeaderBaseWidth + extraWidth;
            canvas?.UpdateTrackHeaderWidths();
        }

        internal void RefreshLayout() {
            SyncAvatarChromeSize();
            RefreshChipLayout();
            InvalidateMeasure();
            InvalidateArrange();
        }

        void SyncAvatarChromeSize() {
            if (AvatarChrome is null) {
                return;
            }
            const double verticalInset = 2 + 6; // outer header margin + LEO avatar inset (3 each side)
            double cap = ViewConstants.TrackHeightMax - verticalInset;
            double h = TrackHeight;
            double available = h > 0 ? h - verticalInset : cap;
            double side = Math.Max(0, Math.Min(available, cap));
            AvatarChrome.Width = side;
            AvatarChrome.Height = side;
        }

        internal void RefreshPosition() => SetPosition();

        private void SetPosition() {
            Canvas.SetLeft(this, 0);
            Canvas.SetTop(this, Offset.Y + (track?.TrackNo ?? 0) * trackHeight);
            if (ViewModel != null) {
                ViewModel.IsSingerVisible = trackHeight >= ViewConstants.TrackHeightDelta * 3;
                ViewModel.IsPhonemizerVisible = trackHeight >= ViewConstants.TrackHeightDelta * 4;
            }
            RefreshChipLayout();
        }

        void HeaderPointerPressed(object? sender, PointerPressedEventArgs args) {
            if (args.Handled) {
                return;
            }
            SelectTrackFromPointer(args);
            // LEO: a plain left press on an empty spot may become a drag to reorder the track.
            pendingDrag = canvas != null && track != null
                && args.GetCurrentPoint(this).Properties.IsLeftButtonPressed
                && args.KeyModifiers == KeyModifiers.None;
            if (pendingDrag) {
                pendingDragStartY = args.GetPosition(canvas).Y;
                pendingDragGrabY = args.GetPosition(this).Y;
            }
        }

        bool pendingDrag;
        double pendingDragStartY;
        double pendingDragGrabY;
        const double HeaderDragThreshold = 4;

        void HeaderPointerMoved(object? sender, PointerEventArgs args) {
            if (!pendingDrag || canvas == null || track == null) {
                return;
            }
            if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed) {
                pendingDrag = false;
                return;
            }
            if (Math.Abs(args.GetPosition(canvas).Y - pendingDragStartY) < HeaderDragThreshold) {
                return;
            }
            pendingDrag = false;
            canvas.BeginTrackReorderFromHeader(track, this, pendingDragStartY, pendingDragGrabY, args);
        }

        void HeaderPointerReleased(object? sender, PointerReleasedEventArgs args) {
            pendingDrag = false;
        }

        void SelectTrackFromPointer(PointerEventArgs args) {
            if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed ||
                track == null ||
                canvas?.DataContext is not TracksViewModel tracksViewModel) {
                return;
            }
            if (args.KeyModifiers == KeyModifiers.Shift) {
                tracksViewModel.SelectTracksUntil(track);
            } else if (args.KeyModifiers == cmdKey) {
                tracksViewModel.ToggleSelectTrack(track);
            } else {
                tracksViewModel.SelectTrack(track);
            }
        }

        void TrackNoBadgePointerPressed(object? sender, PointerPressedEventArgs args) {
            SelectTrackFromPointer(args);
            if (track != null && canvas != null) {
                canvas.BeginTrackReorder(track, this, args);
            }
            args.Handled = true;
        }

        void TrackNameButtonClicked(object sender, RoutedEventArgs args) {
            ViewModel?.Rename();
            args.Handled = true;
        }

        // 2.1.577: the singer picker (from Lunai 15.11.26) replaces Lunai 0.2.1's singer menu.
        void SingerButtonClicked(object sender, RoutedEventArgs args) {
            args.Handled = true;
            ShowSingerFlyout(sender);
        }

        void SingerButtonContextRequested(object sender, ContextRequestedEventArgs args) {
            args.Handled = true;
            ShowSingerFlyout(sender);
        }

        void ShowSingerFlyout(object sender) {
            if (ViewModel == null || sender is not Control anchor) {
                return;
            }
            try {
                var viewModel = new SingerFlyoutViewModel(
                    () => ViewModel.Singer,
                    ViewModel.SelectSingerCommand,
                    ViewModel.AllSetSingerCommand);
                var content = new SingerFlyout() { DataContext = viewModel };
                var flyout = new Flyout() {
                    Content = content,
                    Placement = PlacementMode.BottomEdgeAlignedLeft,
                    ShowMode = FlyoutShowMode.Standard,
                };
                flyout.FlyoutPresenterClasses.Add("singerFlyout");
                viewModel.CloseRequested += flyout.Hide;
                flyout.Opened += (_, _) => DocManager.Inst.AddSubscriber(viewModel);
                flyout.Closed += (_, _) => DocManager.Inst.RemoveSubscriber(viewModel);
                content.FitToScreen(anchor);
                flyout.ShowAt(anchor);
            } catch (Exception e) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
            }
        }

        void PhonemizerButtonClicked(object sender, RoutedEventArgs args) {
            ViewModel?.RefreshPhonemizers();
            PhonemizersMenu.Open((Control)sender);
            args.Handled = true;
        }

        void PhonemizerButtonContextRequested(object sender, ContextRequestedEventArgs args) {
            args.Handled = true;
        }

        void VolumeFaderPointerPressed(object sender, PointerPressedEventArgs args) {
            if (args.GetCurrentPoint((Visual?)sender).Properties.IsRightButtonPressed && ViewModel != null) {
                ViewModel.Volume = 0;
                args.Handled = true;
            }
        }

        void PanFaderPointerPressed(object sender, PointerPressedEventArgs args) {
            if (args.GetCurrentPoint((Visual?)sender).Properties.IsRightButtonPressed && ViewModel != null) {
                ViewModel.Pan = 0;
                args.Handled = true;
            }
        }

        void VolumeFaderContextRequested(object sender, ContextRequestedEventArgs args) {
            if (ViewModel != null) {
                ViewModel.Volume = 0;
            }
            args.Handled = true;
        }

        void PanFaderContextRequested(object sender, ContextRequestedEventArgs args) {
            if (ViewModel != null) {
                ViewModel.Pan = 0;
            }
            args.Handled = true;
        }

        void TrackSettingsButtonClicked(object sender, RoutedEventArgs args) {
            if (track?.Singer is not { Found: true, SingerType: USingerType.Classic }) {
                return;
            }
            // Avalonia 12: VisualRoot is no longer the Window; ask for the TopLevel instead.
            if (TopLevel.GetTopLevel(this) is Window window) {
                var dialog = new Views.TrackSettingsDialog(track);
                dialog.ShowDialog(window);
            }
        }

        void VolumePointerPressed(object sender, PointerPressedEventArgs args) {
            if (args.ClickCount == 2 && ViewModel != null) {
                ActivateVolumeOrPanTextBox(
                    VolumeTextBox, string.Format("{0:0.0}", ViewModel.Volume));
                args.Handled = true;
                args.Pointer.Capture(sender as IInputElement);
            }
        }
        void PanPointerPressed(object sender, PointerPressedEventArgs args) {
            if (args.ClickCount == 2 && ViewModel != null) {
                ActivateVolumeOrPanTextBox(
                    PanTextBox, string.Format("{0:0}", ViewModel.Pan));
                args.Handled = true;
            }
        }
        void VolumeOrPanTextBoxKeyDown(object sender, KeyEventArgs args) {
            if (args.Key == Key.Enter) {
                FinishVolumeOrPanInput(sender, true);
                args.Handled = true;
            } else if (args.Key == Key.Escape) {
                FinishVolumeOrPanInput(sender, false);
                args.Handled = true;
            }
        }
        void VolumeOrPanTextBoxLostFocus(object sender, RoutedEventArgs args) {
            FinishVolumeOrPanInput(sender, true);
            args.Handled = true;
        }
        void VolumeOrPanSliderValueChanged(object sender, RangeBaseValueChangedEventArgs args) {
            VolumeTextBox.IsVisible = false;
            VolumeTextBox.IsEnabled = false;
            PanTextBox.IsVisible = false;
            PanTextBox.IsEnabled = false;
        }

        void ActivateVolumeOrPanTextBox(TextBox textBox, string text) {
            textBox.Text = text;
            textBox.IsEnabled = true;
            textBox.IsVisible = true;
            textBox.Focus();
        }
        private void FinishVolumeOrPanInput(object sender, bool commit) {
            if (sender == VolumeTextBox) {
                if (!VolumeTextBox.IsVisible) {
                    return; // Avoid double commit.
                }
                VolumeTextBox.IsVisible = false;
                VolumeTextBox.IsEnabled = false;
                if (commit && double.TryParse(VolumeTextBox.Text, out var volume) && ViewModel != null) {
                    ViewModel.Volume = Math.Clamp(volume, VolumeSlider.Minimum, VolumeSlider.Maximum);
                }
            } else {
                if (!PanTextBox.IsVisible) {
                    return; // Avoid double commit.
                }
                PanTextBox.IsVisible = false;
                PanTextBox.IsEnabled = false;
                if (commit && double.TryParse(PanTextBox.Text, out var pan) && ViewModel != null) {
                    ViewModel.Pan = Math.Clamp(pan, PanKnob.Minimum, PanKnob.Maximum);
                }
            }
        }

        public void Dispose() {
            SingersMenu.ContainerPrepared -= OnSingersMenuContainerPrepared;
            unbinds.ForEach(u => u.Dispose());
            unbinds.Clear();
        }
    }
}
