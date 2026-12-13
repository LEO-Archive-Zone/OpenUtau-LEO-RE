using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    /// Makes the README screenshots (ui-screenshots/readme-*.png) from a made-up demo
    /// project: no voicebank, no files, no welcome page.
    /// </summary>
    public class LeoReadmeScreenshotsTest {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static readonly (int tone, string lyric)[] Melody = {
            (64, "la"), (67, "la"), (69, "lu"), (67, "la"), (64, "li"), (62, "la"), (60, "lu"), (62, "la"),
        };

        [Fact]
        public void MakeReadmeScreenshots() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var prefs = Preferences.Default;
                var saved = (prefs.ThemeName, prefs.TransportStyle, prefs.TransportPosition, prefs.CycleTwilightTrackColors, prefs.PianoKeyStyle);
                prefs.CycleTwilightTrackColors = true;
                var main = new MainWindow { Width = 1280, Height = 720 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    // Start a new project from the welcome page (the welcome page itself is never captured).
                    var newButton = main.GetVisualDescendants().OfType<Button>().First(b =>
                        b.GetVisualDescendants().OfType<TextBlock>()
                            .Any(t => t.Text == main.FindResource("welcome.new") as string));
                    var np = newButton.TranslatePoint(new Point(newButton.Bounds.Width / 2, newButton.Bounds.Height / 2), main)!.Value;
                    main.MouseDown(np, MouseButton.Left);
                    main.MouseUp(np, MouseButton.Left);
                    HeadlessUi.Flush();

                    var vm = (MainWindowViewModel)main.DataContext!;
                    for (int i = 0; i < 3; i++) {
                        vm.TracksViewModel.AddTrack();
                    }
                    var project = DocManager.Inst.Project;
                    UVoicePart? first = null;
                    DocManager.Inst.StartUndoGroup("demo");
                    for (int t = 0; t < 4; t++) {
                        var part = new UVoicePart() { trackNo = t, position = 1920 * new[] { 0, 3, 6, 4 }[t], name = $"Part {t + 1}", Duration = 1920 * 3 };
                        DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                        int at = 0;
                        for (int i = 0; i < Melody.Length; i++) {
                            var (tone, lyric) = Melody[(i + t * 2) % Melody.Length];
                            int length = i % 3 == 2 ? 960 : 480;
                            var note = project.CreateNote(tone - t * 3, at, length);
                            at += length;
                            note.lyric = lyric;
                            DocManager.Inst.ExecuteCmd(new AddNoteCommand(part, note));
                        }
                        first ??= part;
                    }
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();
                    // Some pan, so the knobs show their arcs.
                    var pans = new[] { 0.0, -40, 30, -15 };
                    foreach (var header in main.GetVisualDescendants().OfType<TrackHeader>()) {
                        var hvm = (TrackHeaderViewModel)header.DataContext!;
                        hvm.Pan = pans[hvm.TrackNo - 1];
                    }
                    // DAW Player in the middle of the top bar.
                    void Choose(string handler, int tag) {
                        typeof(MainWindow).GetMethod(handler, Any)!.Invoke(main, new object[] { new MenuItem { Tag = tag.ToString() }, new RoutedEventArgs() });
                        HeadlessUi.Flush();
                    }
                    Choose("OnTransportStyle", 2);
                    Choose("OnTransportPosition", 1);

                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = vm.PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 720, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(first!, project, 0));
                    HeadlessUi.Flush();
                    // The new (Modern) piano key design.
                    typeof(PianoRoll).GetMethod("OnMenuPianoKeyStyle", Any)!
                        .Invoke(pianoRoll, new object[] { new MenuItem { Tag = "1" }, new RoutedEventArgs() });
                    Assert.Equal(1, prefs.PianoKeyStyle);
                    // Zoom so the whole melody fits: about 2.5 bars wide, notes in the middle.
                    var notes = pianoRoll.ViewModel.NotesViewModel;
                    notes.TickWidth = 100.0 / 480.0;
                    notes.TrackOffset = 12 * 11 - 77;
                    HeadlessUi.Flush();

                    void SetColors(params string[] colors) {
                        DocManager.Inst.StartUndoGroup("demo");
                        for (int i = 0; i < colors.Length; i++) {
                            DocManager.Inst.ExecuteCmd(new ChangeTrackColorCommand(project, project.tracks[i], colors[i]));
                        }
                        DocManager.Inst.EndUndoGroup();
                        DocManager.Inst.ExecuteCmd(new LoadPartNotification(first!, project, 0));
                        HeadlessUi.Flush();
                        notes.TickWidth = 100.0 / 480.0;
                        notes.TrackOffset = 12 * 11 - 77;
                    }
                    void Shoot(string theme, string name, bool withPianoRoll) {
                        prefs.ThemeName = theme;
                        App.App.SetTheme();
                        System.Threading.Thread.Sleep(300);
                        HeadlessUi.Flush();
                        HeadlessUi.SaveScreenshot(main, $"readme-{name}");
                        if (withPianoRoll) {
                            HeadlessUi.SaveScreenshot(host, $"readme-{name}-pianoroll");
                        }
                    }

                    SetColors("Midnight Blue", "Twilight Violet", "Orchid", "Rose");
                    Shoot("TwilightDark", "twilight-dark", true);
                    SetColors("Hot Pink", "Aqua", "Sunset Orange", "Neon Purple");
                    Shoot("MiamiNeonClub", "miami-neon-club", false);
                    Shoot("NeonSunsetNevada", "neon-sunset-nevada", false);
                    Shoot("FloridaGreenCity", "florida-green-city", false);
                    Assert.True(HeadlessUi.CountRenderedColors(main) > 10);
                } finally {
                    (prefs.ThemeName, prefs.TransportStyle, prefs.TransportPosition, prefs.CycleTwilightTrackColors, prefs.PianoKeyStyle) = saved;
                    App.App.SetTheme();
                    HeadlessUi.Flush();
                    host?.Close();
                    // Leave a fresh, unchanged project, so the next test's "New" is not asked to save.
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }
    }
}
