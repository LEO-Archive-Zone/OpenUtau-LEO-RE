using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using OpenUtau.Core.Ustx;
using ReactiveUI;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// Import Tracks with many tracks of one singer used to crash natively: every track header
    /// decoded and scaled the singer's avatar on its own, from a temporary bitmap nothing kept alive.
    /// The headers now share one cached avatar per singer.
    /// </summary>
    public class LeoImportTracksTest {
        class AvatarSinger : USinger {
            readonly string singerName;
            readonly byte[] avatar;
            public AvatarSinger(string name, byte[] avatar) {
                singerName = name;
                this.avatar = avatar;
                found = true;
            }
            public override string Id => singerName;
            public override string Name => singerName;
            public override USingerType SingerType => USingerType.Classic;
            public override IList<string> SearchTerms { get; } = new List<string>();
            public override byte[] AvatarData => avatar;
        }

        static byte[] MakePng() {
            var bitmap = new RenderTargetBitmap(new PixelSize(300, 300));
            using (var ctx = bitmap.CreateDrawingContext()) {
                ctx.FillRectangle(Brushes.Orange, new Rect(0, 0, 300, 300));
                ctx.FillRectangle(Brushes.MidnightBlue, new Rect(50, 50, 200, 200));
            }
            using var stream = new MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        }

        [Fact]
        public void ImportingManyTracksOfOneSingerSharesOneAvatar() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
                var window = new MainWindow { Width = 1280, Height = 900 };
                try {
                    window.Show();
                    window.InitProject();
                    HeadlessUi.Flush();
                    // Start a new project from the welcome page, as a user does.
                    var newButton = window.GetVisualDescendants().OfType<Button>().First(b =>
                        b.GetVisualDescendants().OfType<TextBlock>()
                            .Any(t => t.Text == window.FindResource("welcome.new") as string));
                    var np = newButton.TranslatePoint(new Point(newButton.Bounds.Width / 2, newButton.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(np, Avalonia.Input.MouseButton.Left);
                    window.MouseUp(np, Avalonia.Input.MouseButton.Left);
                    HeadlessUi.Flush();

                    var singer = new AvatarSinger("Import Test Singer", MakePng());
                    var imported = Ustx.Create();
                    imported.tracks.Clear();
                    for (int i = 0; i < 12; i++) {
                        imported.tracks.Add(new UTrack(imported) { TrackNo = i, Singer = singer });
                    }
                    // What File > Import Tracks does once the file is read. Twice, like the user did.
                    Formats.ImportTracks(DocManager.Inst.Project, new[] { imported }, false);
                    HeadlessUi.Flush();
                    var again = Ustx.Create();
                    again.tracks.Clear();
                    for (int i = 0; i < 12; i++) {
                        again.tracks.Add(new UTrack(again) { TrackNo = i, Singer = singer });
                    }
                    Formats.ImportTracks(DocManager.Inst.Project, new[] { again }, false);

                    // The avatar is decoded in the background and handed to the headers on the UI thread.
                    List<TrackHeaderViewModel> headers = new();
                    var clock = Stopwatch.StartNew();
                    while (clock.ElapsedMilliseconds < 10000) {
                        HeadlessUi.Flush();
                        headers = window.GetVisualDescendants().OfType<TrackHeader>()
                            .Select(h => (TrackHeaderViewModel)h.DataContext!)
                            .Where(h => ReferenceEquals(h.Singer, singer)).ToList();
                        if (headers.Count > 0 && headers.All(h => h.Avatar != null)) {
                            break;
                        }
                        System.Threading.Thread.Sleep(20);
                    }
                    Assert.NotEmpty(headers);
                    Assert.All(headers, h => Assert.NotNull(h.Avatar));
                    var shared = headers[0].Avatar!;
                    Assert.All(headers, h => Assert.Same(shared, h.Avatar));
                    Assert.Equal(new PixelSize(160, 160), shared.PixelSize);
                    Assert.Equal(25, DocManager.Inst.Project.tracks.Count);

                    // A tracks refresh (a track color change sends one) keeps the shared avatar.
                    MessageBus.Current.SendMessage(new TracksRefreshEvent());
                    HeadlessUi.Flush();
                    Assert.All(headers, h => Assert.Same(shared, h.Avatar));

                    var errors = HeadlessUi.Errors.Snapshot();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(window);
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Ustx.Create()));
                }
            });
        }

        static UProject ProjectWithTracks(string filePath, params string[] colors) {
            var project = Ustx.Create();
            project.FilePath = filePath;
            project.tracks.Clear();
            foreach (var color in colors) {
                project.tracks.Add(new UTrack(project) { TrackNo = project.tracks.Count, TrackColor = color });
            }
            return project;
        }

        [Fact]
        public void ImportedTracksContinueTheTwilightPalette() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                // The app registers the code page encodings at startup; UST files need Shift-JIS.
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                HeadlessUi.Errors.Clear();
                var prefs = Core.Util.Preferences.Default;
                bool oldCycle = prefs.CycleTwilightTrackColors;
                var dir = Path.Combine(Path.GetTempPath(), "leo-import-colors-" + System.Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try {
                    prefs.CycleTwilightTrackColors = true;
                    var project = Ustx.Create();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(project));
                    Assert.Single(project.tracks);
                    Assert.Equal("Midnight Blue", project.tracks[0].TrackColor);

                    // Two real UST files: each one has a single track.
                    string ust = "[#VERSION]\r\nUST Version1.2\r\n[#SETTING]\r\nTempo=120.00\r\n" +
                        "[#0000]\r\nLength=480\r\nLyric=a\r\nNoteNum=60\r\n[#TRACKEND]\r\n";
                    var ustA = Path.Combine(dir, "a.ust");
                    var ustB = Path.Combine(dir, "b.ust");
                    File.WriteAllText(ustA, ust);
                    File.WriteAllText(ustB, ust);
                    // File > Open with several UST files selected merges them into one project.
                    var ustC = Path.Combine(dir, "c.ust");
                    File.WriteAllText(ustC, ust);
                    var merged = Formats.ReadProject(new[] { ustA, ustB, ustC })!;
                    Assert.Equal(new[] { "Midnight Blue", "Twilight Violet", "Orchid" },
                        merged.tracks.Select(t => t.TrackColor).ToArray());

                    Formats.ImportTracks(project, Formats.ReadProjects(new[] { ustA, ustB }), false);
                    Assert.Equal(new[] { "Midnight Blue", "Twilight Violet", "Orchid" },
                        project.tracks.Select(t => t.TrackColor).ToArray());

                    // A MIDI-like project: its own colors restart at the first color, it is recolored.
                    var midi = ProjectWithTracks(Path.Combine(dir, "song.mid"), "Midnight Blue", "Twilight Violet");
                    // A USTX with one color on every track (the old default): recolored.
                    var plain = ProjectWithTracks(Path.Combine(dir, "plain.ustx"), "Blue", "Blue");
                    // A USTX whose author picked different colors: kept.
                    var picked = ProjectWithTracks(Path.Combine(dir, "picked.ustx"), "Hot Pink", "Aqua");
                    Assert.True(Formats.ShouldRecolorImportedTracks(midi));
                    Assert.True(Formats.ShouldRecolorImportedTracks(plain));
                    Assert.False(Formats.ShouldRecolorImportedTracks(picked));
                    Formats.ImportTracks(project, new[] { midi, plain, picked }, false);
                    Assert.Equal(new[] { "Midnight Blue", "Twilight Violet", "Orchid",
                        "Rose", "Coral", "Amber", "Regulus Gold", "Hot Pink", "Aqua" },
                        project.tracks.Select(t => t.TrackColor).ToArray());

                    // With the switch off, imports keep the colors they come with.
                    prefs.CycleTwilightTrackColors = false;
                    var offUst = Formats.ReadProjects(new[] { ustA });
                    string before = offUst[0].tracks[0].TrackColor;
                    Assert.False(Formats.ShouldRecolorImportedTracks(offUst[0]));
                    Formats.ImportTracks(project, offUst, false);
                    Assert.Equal(before, project.tracks.Last().TrackColor);
                } finally {
                    prefs.CycleTwilightTrackColors = oldCycle;
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Ustx.Create()));
                    try { Directory.Delete(dir, true); } catch { }
                }
            });
        }
    }
}
