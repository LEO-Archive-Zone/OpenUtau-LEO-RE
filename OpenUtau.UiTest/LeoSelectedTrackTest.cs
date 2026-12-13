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
    /// LEO selected-track look (lifted card + glowing frame + rounded avatar), the stand-in avatars
    /// and the activity dot.
    /// </summary>
    public class LeoSelectedTrackTest {
        class PictureLessSinger : USinger {
            public PictureLessSinger() { found = true; loaded = true; }
            public override string Id => "leo-test-nopicture";
            public override string Name => "Mika Test";
            public override USingerType SingerType => USingerType.Classic;
            public override IList<string> SearchTerms { get; } = new List<string>();
            public override IList<USubbank> Subbanks { get; } = new List<USubbank>();
        }

        /// <summary>One second of 16-bit mono silence, written to the temp folder.</summary>
        static string WriteSilentWav() {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "leo-test-instrumental.wav");
            const int rate = 44100;
            int dataBytes = rate * 2;
            using var w = new System.IO.BinaryWriter(System.IO.File.Create(path));
            w.Write("RIFF"u8); w.Write(36 + dataBytes); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(dataBytes); w.Write(new byte[dataBytes]);
            return path;
        }

        static Point CenterOf(Control c, TopLevel top) =>
            c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), top)!.Value;

        static TrackHeader HeaderOf(MainWindow main, int trackNo) =>
            main.GetVisualDescendants().OfType<TrackHeader>()
                .First(h => ((TrackHeaderViewModel)h.DataContext!).TrackNo == trackNo);

        static Control Named(TrackHeader h, string name) => h.FindControl<Control>(name)!;

        // TrackHeaderCanvas is internal to the app; run its activity update by name.
        static void UpdateActivity(MainWindow main) {
            var canvas = main.GetVisualDescendants().First(v => v.GetType().Name == "TrackHeaderCanvas");
            canvas.GetType().GetMethod("UpdateActivity",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(canvas, null);
            HeadlessUi.Flush();
        }

        [Fact]
        public void SelectedLookAvatarsAndActivityDot() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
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
                    HeadlessUi.Flush();
                    var vm = (MainWindowViewModel)main.DataContext!;
                    var project = DocManager.Inst.Project;

                    DocManager.Inst.StartUndoGroup("test");
                    while (project.tracks.Count < 4) {
                        DocManager.Inst.ExecuteCmd(new AddTrackCommand(project, new UTrack(project) { TrackNo = project.tracks.Count }));
                    }
                    // Track 1: a singer without a picture and a voice part.
                    DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(project, project.tracks[0], new PictureLessSinger()));
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project,
                        new UVoicePart() { trackNo = 0, position = 0, name = "verse", Duration = 1920 }));
                    // Track 2: voice part, will be selected.
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project,
                        new UVoicePart() { trackNo = 1, position = 0, name = "chorus", Duration = 1920 }));
                    // Track 3: audio only.
                    var wave = new UWavePart() { FilePath = WriteSilentWav() };
                    wave.Load(project);
                    wave.trackNo = 2;
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, wave));
                    // Track 4: nothing.
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();

                    vm.TracksViewModel.SelectTrack(project.tracks[1]);
                    HeadlessUi.Flush();
                    UpdateActivity(main);
                    HeadlessUi.Flush();
                    HeadlessUi.SaveScreenshot(main, "leo-selected-track");

                    var h1 = HeaderOf(main, 1);
                    var h2 = HeaderOf(main, 2);
                    var h3 = HeaderOf(main, 3);
                    var h4 = HeaderOf(main, 4);
                    var v1 = (TrackHeaderViewModel)h1.DataContext!;
                    var v2 = (TrackHeaderViewModel)h2.DataContext!;
                    var v3 = (TrackHeaderViewModel)h3.DataContext!;
                    var v4 = (TrackHeaderViewModel)h4.DataContext!;

                    // Selected look only on the selected track.
                    Assert.True(v2.IsSelected);
                    Assert.Equal(5, h2.ZIndex);
                    Assert.Equal(0, h1.ZIndex);
                    Assert.Equal(new CornerRadius(10), v2.HeaderCornerRadius);
                    Assert.Equal(new CornerRadius(6, 0, 0, 6), v1.HeaderCornerRadius);
                    Assert.True(v2.HeaderBoxShadow.Count > 0);
                    Assert.Equal(0, v1.HeaderBoxShadow.Count);

                    // Stand-in avatars.
                    Assert.True(v1.ShowLetterAvatar);
                    Assert.Equal("M", v1.AvatarLetter);
                    Assert.True(v3.ShowAudioAvatar);
                    Assert.True(v3.ShowAudioLabel);
                    Assert.False(v1.ShowAudioLabel);
                    Assert.True(v4.ShowMicAvatar);
                    Assert.False(v4.ShowAudioAvatar || v4.ShowLetterAvatar || v4.ShowAvatarImage);

                    // Paused at tick 0: tracks with a part ahead show a still dot, the rest none.
                    Assert.Equal(TrackActivity.Still, h1.ActivityState);
                    Assert.Equal(TrackActivity.Still, h2.ActivityState);
                    Assert.Equal(TrackActivity.Hidden, h4.ActivityState);
                    Assert.True(Named(h1, "ActivityDot").IsVisible);
                    Assert.False(Named(h4, "ActivityDot").IsVisible);

                    // Muted: the dot disappears.
                    v1.ToggleMute();
                    HeadlessUi.Flush();
                    UpdateActivity(main);
                    Assert.Equal(TrackActivity.Hidden, h1.ActivityState);
                    v1.ToggleMute();
                    HeadlessUi.Flush();

                    // Past the end of every part: no dots.
                    DocManager.Inst.playPosTick = 4000;
                    UpdateActivity(main);
                    Assert.Equal(TrackActivity.Hidden, h1.ActivityState);
                    Assert.Equal(TrackActivity.Hidden, h2.ActivityState);

                    // The pulse itself: halo fades and grows over one period.
                    h2.SetActivity(TrackActivity.Pulse, 0);
                    double start = Named(h2, "ActivityDotHalo").Opacity;
                    h2.SetActivity(TrackActivity.Pulse, 0.5);
                    double mid = Named(h2, "ActivityDotHalo").Opacity;
                    Assert.True(start > mid, $"halo should fade: {start} -> {mid}");
                    Assert.True(Named(h2, "ActivityDot").IsVisible);

                    // The audio track's label is plain text, so it can't open the singer picker.
                    var audioLabel = Named(h3, "AudioTrackLabel");
                    Assert.IsType<TextBlock>(audioLabel);
                    Assert.True(audioLabel.IsEffectivelyVisible);
                    Assert.Null(audioLabel.FindAncestorOfType<Button>());
                } finally {
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        [Fact]
        public void DraggingAHeaderMovesTheTrackAndAClickDoesNot() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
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
                    HeadlessUi.Flush();
                    var project = DocManager.Inst.Project;
                    DocManager.Inst.StartUndoGroup("test");
                    while (project.tracks.Count < 3) {
                        DocManager.Inst.ExecuteCmd(new AddTrackCommand(project, new UTrack(project) { TrackNo = project.tracks.Count }));
                    }
                    // A singer without a picture: its letter tile has no click action of its own
                    // (an empty track's microphone tile opens the singer picker instead).
                    DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(project, project.tracks[2], new PictureLessSinger()));
                    var part3 = new UVoicePart() { trackNo = 2, position = 0, name = "third", Duration = 1920 };
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part3));
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();
                    var third = project.tracks[2];
                    var first = project.tracks[0];

                    // A plain click on the avatar selects the track but does not move it.
                    var avatar = Named(HeaderOf(main, 3), "AvatarChrome");
                    var at = CenterOf(avatar, main);
                    main.MouseDown(at, MouseButton.Left);
                    main.MouseUp(at, MouseButton.Left);
                    HeadlessUi.Flush();
                    Assert.Same(third, project.tracks[2]);
                    Assert.True(((TrackHeaderViewModel)HeaderOf(main, 3).DataContext!).IsSelected);

                    // Dragging from the avatar (not the number stripe) to the top moves the track
                    // and its part.
                    var target = CenterOf(Named(HeaderOf(main, 1), "AvatarChrome"), main);
                    main.MouseMove(new Point(at.X + 200, at.Y + 200));
                    HeadlessUi.Flush();
                    System.Threading.Thread.Sleep(600); // not a double click
                    main.MouseDown(at, MouseButton.Left);
                    main.MouseMove(new Point(at.X, at.Y - 10), RawInputModifiers.LeftMouseButton);
                    main.MouseMove(new Point(target.X, target.Y - 20), RawInputModifiers.LeftMouseButton);
                    main.MouseUp(new Point(target.X, target.Y - 20), MouseButton.Left);
                    HeadlessUi.Flush();
                    Assert.Same(third, project.tracks[0]);
                    Assert.Same(first, project.tracks[1]);
                    Assert.Equal(0, part3.trackNo);
                    var moved = main.GetVisualDescendants().OfType<TrackHeader>()
                        .First(h => ((TrackHeaderViewModel)h.DataContext!).TrackNo == 1);
                    Assert.Equal(1.0, moved.Opacity);
                } finally {
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        [Fact]
        public void OldNeonThemeNamesStillWork() {
            Assert.Equal("MiamiNeonClub", Core.Util.Preferences.MigrateLeoThemeName("MiamiNeon"));
            Assert.Equal("NeonSunsetNevada", Core.Util.Preferences.MigrateLeoThemeName("NeonSunset"));
            Assert.Equal("FloridaGreenCity", Core.Util.Preferences.MigrateLeoThemeName("ViceCity"));
            Assert.Equal("TwilightDark", Core.Util.Preferences.MigrateLeoThemeName("TwilightDark"));
            Assert.True(OpenUtau.Colors.BuiltInThemeLoader.TryCreateThemeByName("ViceCity", out var theme));
            Assert.Equal("FloridaGreenCity", theme.Name);
        }
    }
}
