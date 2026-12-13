using System.Collections.Generic;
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
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// LEO: the vertical zoom control must stay on screen with overlay scrollbars, and the
    /// track settings (gear) button must open the Track Settings dialog for UTAU singers.
    /// </summary>
    public class LeoZoomAndTrackSettingsTest {
        class ClassicSinger : USinger {
            public ClassicSinger() { found = true; loaded = true; }
            public override string Id => "leo-test-classic";
            public override string Name => "Test Classic";
            public override USingerType SingerType => USingerType.Classic;
            public override IList<string> SearchTerms { get; } = new List<string>();
            public override IList<USubbank> Subbanks { get; } = new List<USubbank>();
        }

        static void AssertScalerOnScreen(TopLevel top, string where) {
            var scaler = top.GetVisualDescendants().OfType<ViewScaler>().First();
            Assert.True(scaler.IsEffectivelyVisible, $"{where}: zoom control hidden");
            var center = scaler.TranslatePoint(new Point(scaler.Bounds.Width / 2, scaler.Bounds.Height / 2), top)!.Value;
            Assert.True(center.X > 0 && center.X < top.Bounds.Width, $"{where}: zoom control off screen at x {center.X}");
            Assert.True(center.Y > 0 && center.Y < top.Bounds.Height, $"{where}: zoom control off screen at y {center.Y}");
            var hit = top.InputHitTest(center) as Visual;
            Assert.True(hit != null && (hit == scaler || scaler.IsVisualAncestorOf(hit)),
                $"{where}: something covers the zoom control ({hit?.GetType().Name})");
        }

        static Point CenterOf(Control c, TopLevel top) =>
            c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), top)!.Value;

        [Fact]
        public void ZoomControlsAreVisibleAndGearOpensTrackSettings() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
                var main = new MainWindow { Width = 1280, Height = 720 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    var newButton = main.GetVisualDescendants().OfType<Button>().First(b =>
                        b.GetVisualDescendants().OfType<TextBlock>()
                            .Any(t => t.Text == main.FindResource("welcome.new") as string));
                    var np = CenterOf(newButton, main);
                    main.MouseDown(np, MouseButton.Left);
                    main.MouseUp(np, MouseButton.Left);
                    HeadlessUi.Flush();
                    var vm = (MainWindowViewModel)main.DataContext!;
                    var project = DocManager.Inst.Project;
                    var part = new UVoicePart() { trackNo = 0, position = 0, name = "P", Duration = 1920 };
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                    DocManager.Inst.StartUndoGroup("test");
                    DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(project, project.tracks[0], new ClassicSinger()));
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();

                    // Tracks area: zoom control visible and the wheel on it zooms.
                    AssertScalerOnScreen(main, "tracks");
                    double before = vm.TracksViewModel.TrackHeight;
                    main.MouseWheel(CenterOf(main.GetVisualDescendants().OfType<ViewScaler>().First(), main), new Vector(0, 1));
                    HeadlessUi.Flush();
                    Assert.NotEqual(before, vm.TracksViewModel.TrackHeight);

                    // Gear button opens Track Settings, at the current and at a tall track height.
                    foreach (double height in new[] { vm.TracksViewModel.TrackHeight, vm.TracksViewModel.TrackHeightMax }) {
                        vm.TracksViewModel.TrackHeight = height;
                        HeadlessUi.Flush();
                        var header = main.GetVisualDescendants().OfType<TrackHeader>()
                            .First(h => ((TrackHeaderViewModel)h.DataContext!).TrackNo == 1);
                        var gear = new[] { "SettingsChip", "SettingsInlineChip" }
                            .Select(n => header.FindControl<Button>(n))
                            .FirstOrDefault(b => b != null && b.IsEffectivelyVisible);
                        Assert.True(gear != null, $"no visible gear button at track height {height}");
                        var gp = CenterOf(gear!, main);
                        main.MouseDown(gp, MouseButton.Left);
                        main.MouseUp(gp, MouseButton.Left);
                        HeadlessUi.Flush();
                        var dialog = main.OwnedWindows.OfType<TrackSettingsDialog>().FirstOrDefault();
                        Assert.True(dialog != null, $"gear did not open Track Settings at track height {height}");
                        dialog!.Close();
                        HeadlessUi.Flush();
                    }

                    // Piano roll: zoom control visible and the wheel on it zooms.
                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = vm.PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 720, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                    HeadlessUi.Flush();
                    AssertScalerOnScreen(host, "piano roll");
                    var notes = pianoRoll.ViewModel.NotesViewModel;
                    double b2 = notes.TrackHeight;
                    host.MouseWheel(CenterOf(host.GetVisualDescendants().OfType<ViewScaler>().First(), host), new Vector(0, 1));
                    HeadlessUi.Flush();
                    Assert.NotEqual(b2, notes.TrackHeight);
                    HeadlessUi.SaveScreenshot(host, "leo-zoom-pianoroll");
                    HeadlessUi.SaveScreenshot(main, "leo-zoom-tracks");
                } finally {
                    host?.Close();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }
    }
}
