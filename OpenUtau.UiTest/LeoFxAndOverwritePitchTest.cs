using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// LEO: the track's fx button is blue while its effects are on, like the red Mute and the green Solo,
    /// and the Overwrite Pitch button is also there when the piano roll is expanded (top bar).
    /// </summary>
    public class LeoFxAndOverwritePitchTest {
        static Point CenterOf(Control c, TopLevel top) =>
            c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), top)!.Value;

        static void Settle() {
            for (int i = 0; i < 12; i++) {
                HeadlessUi.Flush();
                Thread.Sleep(25);
            }
        }

        [Fact]
        public void FxButtonIsBlueWhileOn() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var main = new MainWindow { Width = 1280, Height = 720 };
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
                    Settle();
                    var header = main.GetVisualDescendants().OfType<TrackHeader>()
                        .First(h => ((TrackHeaderViewModel)h.DataContext!).TrackNo == 1);
                    var vm = (TrackHeaderViewModel)header.DataContext!;
                    var chip = header.FindControl<Button>("FxChip")!;
                    var label = chip.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "fx");
                    var box = chip.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
                    Color Letters() => ((ISolidColorBrush)label.Foreground!).Color;
                    var blue = Color.Parse("#4DA3FF");
                    var off = Letters();
                    Assert.NotEqual(blue, off);
                    vm.MixFxEnabled = true;
                    Settle();
                    Assert.Equal(blue, Letters());
                    Assert.Equal(blue, ((ISolidColorBrush)box.Background!).Color);
                    // Stays blue under the mouse.
                    main.MouseMove(CenterOf(chip, main));
                    Settle();
                    Assert.Equal(blue, Letters());
                    Assert.Equal(blue, ((ISolidColorBrush)box.Background!).Color);
                    main.MouseMove(new Point(700, 500));
                    vm.ToggleSolo();
                    Settle();
                    HeadlessUi.SaveScreenshot(main, "leo-fx-on");
                    vm.ToggleSolo();
                    vm.MixFxEnabled = false;
                    Settle();
                    Assert.Equal(off, Letters());
                } finally {
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        [Theory]
        [InlineData(1280)]
        [InlineData(1920)]
        public void OverwritePitchButtonIsThereWhenExpanded(int width) {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var main = new MainWindow { Width = 1280, Height = 720 };
                Window? host = null;
                var roll = new PianoRollViewModel();
                bool before = roll.PitchOverwrite;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    var pianoRoll = new PianoRoll(roll);
                    roll.PlaybackViewModel = ((MainWindowViewModel)main.DataContext!).PlaybackViewModel;
                    host = new Window { Width = width, Height = 720, Content = pianoRoll };
                    host.Show();
                    roll.PitchOverwrite = false;
                    Settle();

                    ToggleButton Shown(string where) {
                        var shown = host.GetVisualDescendants().OfType<ToggleButton>()
                            .Where(b => b.Classes.Contains("pitchOverwriteToggle") && b.IsEffectivelyVisible && b.Bounds.Width > 0)
                            .Where(b => host.InputHitTest(CenterOf(b, host)) is Visual hit && (hit == b || b.IsVisualAncestorOf(hit)))
                            .ToList();
                        Assert.True(shown.Count == 1, $"{where}: {shown.Count} reachable Overwrite Pitch buttons");
                        return shown[0];
                    }
                    void ClickTogglesIt(string where) {
                        var p = CenterOf(Shown(where), host);
                        foreach (bool on in new[] { true, false }) {
                            host.MouseDown(p, MouseButton.Left);
                            host.MouseUp(p, MouseButton.Left);
                            HeadlessUi.Flush();
                            Assert.Equal(on, roll.PitchOverwrite);
                        }
                    }

                    var side = Shown("side bar");
                    ClickTogglesIt("side bar");
                    roll.PianoRollFullscreen = true;
                    pianoRoll.NotifyDetachedLayoutChanged();
                    Settle();
                    Assert.NotSame(side, Shown("expanded"));
                    ClickTogglesIt("expanded");
                    roll.PitchOverwrite = true;
                    Settle();
                    HeadlessUi.SaveScreenshot(host, $"leo-overwrite-expanded-{width}");
                    roll.PianoRollFullscreen = false;
                    pianoRoll.NotifyDetachedLayoutChanged();
                    Settle();
                    Assert.Same(side, Shown("side bar again"));
                } finally {
                    roll.PitchOverwrite = before;
                    host?.Close();
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }
    }
}
