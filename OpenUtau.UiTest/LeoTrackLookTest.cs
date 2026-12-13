using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// OpenUtau-LEO track look: new tracks take the twilight colors in turn,
    /// and the track header turns pan with a round knob.
    /// </summary>
    public class LeoTrackLookTest {
        [Fact]
        public void NewTracksCycleTheTwilightColors() {
            HeadlessUi.Run(() => {
                var prefs = Preferences.Default;
                bool oldCycle = prefs.CycleTwilightTrackColors;
                string oldDefault = prefs.DefaultTrackColor;
                try {
                    prefs.CycleTwilightTrackColors = true;
                    var project = new UProject();
                    Assert.Equal("Midnight Blue", project.tracks[0].TrackColor);
                    var names = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < 8; i++) {
                        var track = new UTrack(project) { TrackNo = project.tracks.Count };
                        project.tracks.Add(track);
                        names.Add(track.TrackColor);
                    }
                    Assert.Equal(new[] { "Twilight Violet", "Orchid", "Rose", "Coral", "Amber", "Regulus Gold",
                        "Midnight Blue", "Twilight Violet" }, names);

                    // The neon colors are in the track color picker too.
                    var picker = new TrackColorPickerControl();
                    var pickerNames = picker.FindControl<ItemsControl>("ItemsHost")!.ItemsSource!
                        .OfType<TrackColorPickerItemViewModel>().Where(i => i.Color != null).Select(i => i.Color!.Name).ToList();
                    foreach (var name in Preferences.TwilightTrackColors.Concat(new[] {
                            "Hot Pink", "Sunset Orange", "Aqua", "Neon Purple", "Palm Yellow", "Ocean Blue", "Dusk Indigo" })) {
                        Assert.Contains(name, pickerNames);
                    }

                    // With the switch off, new tracks take the one default color.
                    prefs.CycleTwilightTrackColors = false;
                    prefs.DefaultTrackColor = "Rose";
                    Assert.Equal("Rose", new UTrack(project).TrackColor);
                } finally {
                    prefs.CycleTwilightTrackColors = oldCycle;
                    prefs.DefaultTrackColor = oldDefault;
                }
            });
        }

        [Fact]
        public void PanKnobTurnsWithDragWheelAndDoubleClick() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
                Preferences.Default.CycleTwilightTrackColors = true;
                var window = new MainWindow { Width = 1280, Height = 800 };
                try {
                    window.Show();
                    window.InitProject();
                    HeadlessUi.Flush();
                    var vm = (MainWindowViewModel)window.DataContext!;
                    // Start a new project from the welcome page, as a user does.
                    var newButton = window.GetVisualDescendants().OfType<Button>().First(b =>
                        b.GetVisualDescendants().OfType<TextBlock>()
                            .Any(t => t.Text == window.FindResource("welcome.new") as string));
                    var np = newButton.TranslatePoint(new Point(newButton.Bounds.Width / 2, newButton.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(np, MouseButton.Left);
                    window.MouseUp(np, MouseButton.Left);
                    HeadlessUi.Flush();
                    for (int i = 0; i < 3; i++) {
                        vm.TracksViewModel.AddTrack();
                    }
                    HeadlessUi.Flush();

                    var header = window.GetVisualDescendants().OfType<TrackHeader>()
                        .First(h => ((TrackHeaderViewModel)h.DataContext!).TrackNo == 1); // TrackNo here counts from 1
                    var knob = header.FindControl<PanKnob>("PanKnob")!;
                    Assert.True(knob.IsEffectivelyVisible);
                    Assert.Null(header.FindControl<Slider>("PanSlider"));
                    var track = DocManager.Inst.Project.tracks[0];
                    Assert.Equal(0, track.Pan);

                    var at = knob.TranslatePoint(new Point(knob.Bounds.Width / 2, knob.Bounds.Height / 2), window)!.Value;
                    // Drag up 20 px: 2 per pixel, to the right.
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseMove(at - new Point(0, 10), RawInputModifiers.LeftMouseButton);
                    window.MouseMove(at - new Point(0, 20), RawInputModifiers.LeftMouseButton);
                    window.MouseUp(at - new Point(0, 20), MouseButton.Left);
                    HeadlessUi.Flush();
                    Assert.Equal(40, track.Pan, 3);
                    Assert.Equal(135, knob.AngleFor(100), 3);

                    // Wheel down twice: 5 each, toward the left.
                    window.MouseWheel(at, new Vector(0, -1));
                    window.MouseWheel(at, new Vector(0, -1));
                    HeadlessUi.Flush();
                    Assert.Equal(30, track.Pan, 3);

                    // Drag down far: it stops at full left. (Pressed a little lower,
                    // so it is not taken as a double-click with the first press.)
                    var low = at + new Point(0, 7);
                    window.MouseDown(low, MouseButton.Left);
                    window.MouseMove(low + new Point(0, 200), RawInputModifiers.LeftMouseButton);
                    window.MouseUp(low + new Point(0, 200), MouseButton.Left);
                    HeadlessUi.Flush();
                    Assert.Equal(-100, track.Pan, 3);
                    HeadlessUi.SaveScreenshot(window, "leo-pan-knob");

                    // Double-click: back to center.
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    HeadlessUi.Flush();
                    Assert.Equal(0, track.Pan, 3);

                    // The four tracks took the first four twilight colors, and the
                    // headers show those real colors (not the fallback).
                    var expected = new[] { "Midnight Blue", "Twilight Violet", "Orchid", "Rose" };
                    Assert.Equal(expected,
                        DocManager.Inst.Project.tracks.Select(t => t.TrackColor).Take(4).ToArray());
                    Assert.Equal(expected, window.GetVisualDescendants().OfType<TrackHeader>()
                        .Select(h => (TrackHeaderViewModel)h.DataContext!).OrderBy(h => h.TrackNo)
                        .Select(h => h.TrackColor.Name).Take(4).ToArray());

                    var errors = HeadlessUi.Errors.Snapshot();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(window);
                    // Leave a fresh, unchanged project, so the next test's "New" is not asked to save.
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                }
            });
        }
    }
}
