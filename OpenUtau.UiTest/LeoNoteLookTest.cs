using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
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
    /// OpenUtau-LEO note looks: Solid / Liquid / Gas and five shapes, chosen from the piano roll's
    /// View menu or the preferences. Solid hides the other track's notes behind a note, Gas shows them.
    /// </summary>
    public class LeoNoteLookTest {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        // A stand-in singer: without one, notes get no phonemes and are drawn as error notes.
        class StandInSinger : USinger {
            public StandInSinger() {
                found = true;
                loaded = true;
            }
            // Every phoneme has a (dummy) oto, so the notes are drawn as normal notes.
            public override bool TryGetOto(string phoneme, out UOto oto) {
                oto = UOto.OfDummy(phoneme);
                return true;
            }
            public override string Id => "leo-note-look-test";
            public override string Name => "Test Singer";
            public override USingerType SingerType => USingerType.Classic;
            public override System.Collections.Generic.IList<string> SearchTerms { get; } = new System.Collections.Generic.List<string>();
            public override System.Collections.Generic.IList<USubbank> Subbanks { get; } = new System.Collections.Generic.List<USubbank>();
        }

        [Fact]
        public void NoteStylesAndShapesFromTheViewMenu() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
                var prefs = Preferences.Default;
                var saved = (prefs.NoteStyle, prefs.NoteShape, prefs.ShowGhostNotes, prefs.ThemeName);
                prefs.ShowGhostNotes = true;
                prefs.ThemeName = "TwilightDark";
                App.App.SetTheme();
                var main = new MainWindow { Width = 1280, Height = 720 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    var newButton = main.GetVisualDescendants().OfType<Button>().First(b =>
                        b.GetVisualDescendants().OfType<TextBlock>()
                            .Any(t => t.Text == main.FindResource("welcome.new") as string));
                    var np = newButton.TranslatePoint(new Point(newButton.Bounds.Width / 2, newButton.Bounds.Height / 2), main)!.Value;
                    main.MouseDown(np, MouseButton.Left);
                    main.MouseUp(np, MouseButton.Left);
                    HeadlessUi.Flush();

                    var vm = (MainWindowViewModel)main.DataContext!;
                    vm.TracksViewModel.AddTrack();
                    var project = DocManager.Inst.Project;
                    // Track 1 and track 2 sing the same notes, so every note has a ghost note under it.
                    UVoicePart? first = null;
                    DocManager.Inst.StartUndoGroup("demo");
                    for (int t = 0; t < 2; t++) {
                        var part = new UVoicePart() { trackNo = t, position = 0, name = $"Part {t + 1}", Duration = 1920 * 2 };
                        DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                        int[] tones = { 64, 67, 69, 67 };
                        for (int i = 0; i < tones.Length; i++) {
                            var note = project.CreateNote(tones[i], i * 960, 960);
                            note.lyric = "la";
                            DocManager.Inst.ExecuteCmd(new AddNoteCommand(part, note));
                        }
                        first ??= part;
                    }
                    var singer = new StandInSinger();
                    foreach (var track in project.tracks) {
                        DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(project, track, singer));
                    }
                    DocManager.Inst.EndUndoGroup();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    while (first!.phonemes.Count == 0 && clock.ElapsedMilliseconds < 10000) {
                        HeadlessUi.Flush();
                        System.Threading.Thread.Sleep(20);
                    }
                    Assert.NotEmpty(first!.phonemes);
                    HeadlessUi.Flush();

                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = vm.PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 720, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(first!, project, 0));
                    HeadlessUi.Flush();
                    var notesVm = pianoRoll.ViewModel.NotesViewModel;
                    notesVm.TickWidth = 200.0 / 480.0;
                    notesVm.TrackOffset = 127 - 72;
                    HeadlessUi.Flush();

                    var canvas = pianoRoll.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "NotesCanvas");
                    var note0 = first!.notes.First();
                    void Choose(string handler, int tag) {
                        typeof(PianoRoll).GetMethod(handler, Any)!
                            .Invoke(pianoRoll, new object[] { new MenuItem { Tag = tag.ToString() }, new RoutedEventArgs() });
                        HeadlessUi.Flush();
                    }
                    // Pixel at a point of the first note, in the host window.
                    int Pixel(double fx, double fy) {
                        var leftTop = notesVm.TickToneToPoint(note0.position, note0.tone);
                        var size = notesVm.TickToneToSize(note0.duration, 1);
                        var p = canvas.TranslatePoint(new Point(leftTop.X + size.Width * fx, leftTop.Y + size.Height * fy), host)!.Value;
                        using var frame = host.CaptureRenderedFrame()!;
                        using var buffer = frame.Lock();
                        return Marshal.ReadInt32(buffer.Address, (int)p.Y * buffer.RowBytes + (int)p.X * 4);
                    }

                    var prefsVm = pianoRoll.ViewModel.AppearancePreferences;
                    string[] styles = { "solid", "liquid", "gas" };
                    string[] shapes = { "rounded", "box", "capsule", "bevel", "leaf" };
                    for (int style = 0; style < 3; style++) {
                        Choose("OnMenuNoteStyle", style);
                        Assert.Equal(style, prefs.NoteStyle);
                        Assert.Equal(style, prefsVm.NoteStyle);
                        Assert.True((bool)typeof(PianoRollViewModel).GetProperty($"NoteStyle{style}")!.GetValue(pianoRoll.ViewModel)!);
                        Assert.Equal(style == 2, prefsVm.IsGasNoteStyle);
                        for (int shape = 0; shape < 5; shape++) {
                            Choose("OnMenuNoteShape", shape);
                            Assert.Equal(shape, prefs.NoteShape);
                            Assert.Equal(shape, prefsVm.NoteShape);
                            HeadlessUi.SaveScreenshot(host, $"leo-notes-{styles[style]}-{shapes[shape]}");
                        }
                        Choose("OnMenuNoteShape", 0);
                        // Just below the middle (the pitch line runs through the middle): the ghost note is there. Upper part: no ghost note.
                        int middle = Pixel(0.6, 0.62);
                        int upper = Pixel(0.6, 0.12);
                        if (style == 0) {
                            Assert.True(middle == upper, "A Solid note must hide the ghost note behind it.");
                        } else if (style == 2) {
                            Assert.True(middle != upper, "A Gas note must show the ghost note behind it.");
                        }
                    }

                    // The preferences pane drives the same settings, and the View menu follows.
                    prefsVm.NoteStyle = 1;
                    prefsVm.NoteShape = 3;
                    HeadlessUi.Flush();
                    Assert.Equal(1, prefs.NoteStyle);
                    Assert.Equal(3, prefs.NoteShape);
                    Assert.True(pianoRoll.ViewModel.NoteStyle1);
                    Assert.True(pianoRoll.ViewModel.NoteShape3);
                    Assert.False(prefsVm.IsRoundedNoteShape);

                    // The piano roll hosted on its own reports binding errors unrelated to notes, and the
                    // stand-in singer has no sound files, so pre-rendering its notes fails.
                    var errors = HeadlessUi.Errors.Snapshot()
                        .Where(e => !e.StartsWith("Avalonia Binding") && !e.Contains("Failed to pre-render")).ToList();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    (prefs.NoteStyle, prefs.NoteShape, prefs.ShowGhostNotes, prefs.ThemeName) = saved;
                    App.App.SetTheme();
                    HeadlessUi.Flush();
                    host?.Close();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }
    }
}
