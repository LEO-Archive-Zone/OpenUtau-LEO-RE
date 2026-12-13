using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using NAudio.Wave;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Audio;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using OpenUtau.ViewModels;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>2.1.583 round 2: expression shape tools, moving a selected range, the transport bar.</summary>
    public class ExpressionToolsTest {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        const string Dyn = "dyn";

        sealed class Setup {
            public MainWindow Main = null!;
            public Window Window = null!;
            public PianoRoll PianoRoll = null!;
            public UVoicePart Part = null!;
            public Control Canvas = null!;
            public NotesViewModel Notes => PianoRoll.ViewModel.NotesViewModel;
            public CurveViewModel Curves => PianoRoll.ViewModel.CurveViewModel;
            public object? EditState => typeof(PianoRoll).GetField("editState", Any)!.GetValue(PianoRoll);
            public UCurve? Curve => Part.curves.FirstOrDefault(c => c.abbr == Dyn);
            public int At(int tick) => Curve?.Sample(tick) ?? 0;
            public void Tool(CurveTools tool) {
                Curves.CurveToolIndex = (int)tool;
                Flush();
            }
            // -240 to 120 over the height of the panel.
            public Point P(double tick, double value) => Canvas.TranslatePoint(new Point(
                (tick - Notes.TickOffset) * Notes.TickWidth, (120 - value) / 360 * Canvas.Bounds.Height), Window)!.Value;
            public void Drag(Point from, Point to, RawInputModifiers mods = RawInputModifiers.None, bool release = true) {
                Window.MouseMove(from, mods);
                Window.MouseDown(from, MouseButton.Left, mods);
                for (int i = 1; i <= 8; i++) {
                    Window.MouseMove(from + (to - from) * i / 8.0, mods | RawInputModifiers.LeftMouseButton);
                }
                if (release) {
                    Window.MouseUp(to, MouseButton.Left, mods);
                }
                Flush();
            }
            public void Click(Point p, MouseButton button = MouseButton.Left) {
                Window.MouseMove(p);
                Window.MouseDown(p, button);
                Window.MouseUp(p, button);
                Flush();
            }
            public void Key(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None) {
                Window.KeyPressQwerty(key, mods);
                Window.KeyReleaseQwerty(key, mods);
                Flush();
            }
            public Control NotesCanvas => PianoRoll.GetVisualDescendants().OfType<Control>().Last(c => c.GetType().Name == "NotesCanvas");
            // The middle of a note's left half.
            public Point OnNote(UNote note, int ticks = 0, int tones = 0) => NotesCanvas.TranslatePoint(
                Notes.TickToneToPoint(note.position + ticks + 120, note.tone + tones) + new Point(0, Notes.TrackHeight / 2), Window)!.Value;
            public int Pitch(int tick) => Part.curves.FirstOrDefault(c => c.abbr == "pitd")?.Sample(tick) ?? 0;
            public void Shot(string name) => HeadlessUi.SaveScreenshot(Window, name);
        }

        static string Text(string key) => (string)Application.Current!.FindResource(key)!;

        static void Flush() {
            for (int i = 0; i < 3; i++) {
                HeadlessUi.Flush();
                System.Threading.Thread.Sleep(15);
            }
        }

        static void WithPianoRoll(Action<Setup> test) {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var prefs = Preferences.Default;
                var saved = (prefs.TransportPosition, prefs.TransportStyle, prefs.ThemeName, prefs.MetronomeEnabled, prefs.CurveFollow, prefs.PitdZoom);
                prefs.PitdZoom = 1;
                prefs.CurveFollow = 1;
                var main = new MainWindow { Width = 1280, Height = 800 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    var project = DocManager.Inst.Project;
                    var part = new UVoicePart() { trackNo = 0, position = 0, name = "Test", Duration = 1920 * 3 };
                    DocManager.Inst.StartUndoGroup("test");
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                    for (int i = 0; i < 6; i++) {
                        var note = project.CreateNote(60 + i, i * 480, 480);
                        note.lyric = "la";
                        DocManager.Inst.ExecuteCmd(new AddNoteCommand(part, note));
                    }
                    DocManager.Inst.EndUndoGroup();
                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = ((MainWindowViewModel)main.DataContext!).PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 800, Content = pianoRoll };
                    host.Show();
                    // Connects the keyboard, as the main window does.
                    pianoRoll.InitializePianoRollWindowAsync();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                    var notes = pianoRoll.ViewModel.NotesViewModel;
                    notes.ShowExpressions = true;
                    DocManager.Inst.ExecuteCmd(new SelectExpressionNotification(Dyn, 0, true));
                    Flush();
                    notes.TickWidth = 0.25;
                    notes.TickOffset = 0;
                    notes.IsSnapOn = false;
                    pianoRoll.Focus();
                    Flush();
                    Assert.Equal(Dyn, notes.PrimaryKey);
                    Assert.True(notes.ShowCurveToolbar);
                    test(new Setup {
                        Main = main,
                        Window = host,
                        PianoRoll = pianoRoll,
                        Part = part,
                        Canvas = pianoRoll.GetVisualDescendants().OfType<Control>().Last(c => c.GetType().Name == "ExpressionCanvas"),
                    });
                } finally {
                    (prefs.TransportPosition, prefs.TransportStyle, prefs.ThemeName, prefs.MetronomeEnabled, prefs.CurveFollow, prefs.PitdZoom) = saved;
                    PlaybackManager.Inst.LoopPlayback = false;
                    App.App.SetTheme();
                    HeadlessUi.Flush();
                    host?.Close();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        [Fact]
        public void ShapeTools() {
            WithPianoRoll(s => {
                s.Tool(CurveTools.CurveSCurveTool);
                s.Drag(s.P(480, -100), s.P(960, 60));
                Assert.Equal("ExpShapeState", s.EditState?.GetType().Name);
                Assert.InRange(s.At(490), -102, -90);
                Assert.InRange(s.At(950), 50, 62);
                int quarter = s.At(600);
                // Adjusting: up makes it steeper.
                s.Window.MouseMove(s.P(960, 60) - new Point(0, 40));
                Flush();
                Assert.True(s.At(600) < quarter - 5, $"{s.At(600)} {quarter}");
                s.Click(s.P(960, 60) - new Point(0, 40));
                Assert.Null(s.EditState);
                Assert.False(DocManager.Inst.HasOpenUndoGroup);
                var sCurve = s.Curve!.ys.ToArray();

                s.Tool(CurveTools.CurveSineWaveTool);
                s.Drag(s.P(1440, 0), s.P(2400, 0));
                Assert.Equal("ExpShapeState", s.EditState?.GetType().Name);
                int height = s.Curve!.ys.Max();
                s.Window.MouseMove(s.P(2400, 0) + new Point(40, -15));
                Flush();
                s.Shot("exp-sine-adjusting");
                // Right click: as if nothing happened.
                s.Click(s.P(2400, 0) + new Point(40, -15), MouseButton.Right);
                Assert.Null(s.EditState);
                Assert.False(DocManager.Inst.HasOpenUndoGroup);
                Assert.Equal(sCurve, s.Curve!.ys);
                // Esc does the same.
                s.Drag(s.P(1440, 0), s.P(2400, 0));
                s.Key(PhysicalKey.Escape);
                Assert.Null(s.EditState);
                Assert.Equal(sCurve, s.Curve!.ys);

                // The mouse adjusts it outside of the panel, too: far up is as high as it gets. A click there keeps it.
                s.Drag(s.P(1440, 0), s.P(2400, 0));
                s.Click(s.PianoRoll.FindControl<Control>("NotesCanvas")!.TranslatePoint(new Point(900, 20), s.Window)!.Value);
                Assert.Null(s.EditState);
                Assert.False(DocManager.Inst.HasOpenUndoGroup);
                Assert.Equal(120, Enumerable.Range(1440, 960).Max(s.At));
                s.Shot("exp-shapes");

                // One undo per shape.
                DocManager.Inst.Undo();
                Assert.Equal(sCurve, s.Curve!.ys);
                DocManager.Inst.Undo();
                Assert.Equal(0, s.At(700));
                DocManager.Inst.Redo();
                Assert.Equal(sCurve, s.Curve!.ys);

                // A click without a drag draws nothing.
                s.Click(s.P(3000, 80));
                Assert.Null(s.EditState);
                Assert.Equal(sCurve, s.Curve!.ys);
            });
        }

        [Fact]
        public void SmoothenTool() {
            WithPianoRoll(s => {
                s.Tool(CurveTools.CurveLineTool);
                s.Drag(s.P(480, 80), s.P(960, 80));
                s.Drag(s.P(1200, -100), s.P(1680, -100));
                s.Shot("exp-smoothen-before");
                int before = Math.Abs(s.At(965) - s.At(955));
                s.Tool(CurveTools.CurveSmoothenTool);
                for (int i = 0; i < 3; i++) {
                    s.Drag(s.P(400, 0), s.P(1800, 0));
                }
                s.Shot("exp-smoothen-after");
                int after = Enumerable.Range(170, 50).Max(i => Math.Abs(s.At(i * 5) - s.At(i * 5 + 5)));
                Assert.True(after < before / 3, $"{before} {after}");
                Assert.InRange(s.At(720), 70, 82);
                Assert.Null(s.EditState);
                Assert.False(DocManager.Inst.HasOpenUndoGroup);
            });
        }

        [Fact]
        public void SelectedRangeMovesAndCopies() {
            WithPianoRoll(s => {
                s.Tool(CurveTools.CurveSCurveTool);
                s.Drag(s.P(480, 0), s.P(720, 80));
                s.Click(s.P(720, 80));
                s.Drag(s.P(720, 80), s.P(960, 0));
                s.Click(s.P(960, 0));
                Assert.InRange(s.At(720), 75, 82);
                s.Tool(CurveTools.CurveSelectTool);
                s.Drag(s.P(460, 50), s.P(980, 50));
                Assert.True(s.Curves.IsSelected(Dyn));
                s.Shot("exp-selected");

                // Sideways, with a shaky hand.
                s.Drag(s.P(700, 20), s.P(700 + 1200, 20) + new Point(0, 2));
                Assert.InRange(s.At(720 + 1200), 75, 82);
                Assert.Equal(0, s.At(720));
                Assert.True(s.Curves.IsInSelection(Dyn, 720 + 1200));
                s.Shot("exp-moved");
                DocManager.Inst.Undo();
                Assert.InRange(s.At(720), 75, 82);
                Assert.Equal(0, s.At(720 + 1200));
                Assert.False(s.Curves.IsSelected(Dyn));

                // Ctrl copies, in any direction.
                s.Drag(s.P(460, 50), s.P(980, 50));
                s.Drag(s.P(700, 20), s.P(700 + 1200, -10), RawInputModifiers.Control);
                Assert.InRange(s.At(720), 75, 82);
                Assert.InRange(s.At(720 + 1200), 45, 55);
                Assert.Equal(0, s.At(1300));
                s.Shot("exp-copied");

                // Delete puts the copy back to the default value and leaves the notes alone.
                int notes = s.Part.notes.Count;
                s.Key(PhysicalKey.Delete);
                Assert.Equal(0, s.At(720 + 1200));
                Assert.InRange(s.At(720), 75, 82);
                Assert.Equal(notes, s.Part.notes.Count);

                // The whole line; a click clears the selection.
                s.Key(PhysicalKey.A, RawInputModifiers.Control);
                Assert.True(s.Curves.IsInSelection(Dyn, s.Part.Duration));
                Assert.True(s.Notes.Selection.IsEmpty);
                s.Drag(s.P(3000, 0), s.P(3000, -100));
                Assert.InRange(s.At(3500), -102, -98);
                Assert.InRange(s.At(720), -25, -18);
                s.Shot("exp-all-moved");
                s.Click(s.P(3000, 0));
                Assert.False(s.Curves.IsSelected(Dyn));

                // With the notes in use, the keys are for the notes.
                s.Click(s.PianoRoll.FindControl<Control>("NotesCanvas")!.TranslatePoint(new Point(900, 20), s.Window)!.Value);
                s.Key(PhysicalKey.A, RawInputModifiers.Control);
                Assert.Equal(s.Part.notes.Count, s.Notes.Selection.Count);
                Assert.False(s.Curves.IsSelected(Dyn));
            });
        }

        [Fact]
        public void PointTool() {
            WithPianoRoll(setup => {
                setup.Tool(CurveTools.CurvePointTool);
                Assert.True(setup.Curves.ShowDots);
                setup.Click(setup.P(480, 0));
                setup.Click(setup.P(960, 80));
                setup.Click(setup.P(1440, -100));
                setup.Click(setup.P(1920, 0));
                var dots = setup.Curves.GetDots(setup.Curve);
                Assert.Equal(4, dots.Count);
                Assert.InRange(setup.At(960), 76, 84);
                Assert.InRange(setup.At(1440), -104, -96);
                Assert.Equal(0, setup.At(2000));
                setup.Shot("dots-smooth");

                // Drag a dot, undo, redo.
                int x = dots[1].x;
                int y = dots[1].y;
                setup.Drag(setup.P(x, y), setup.P(x + 200, 110));
                Assert.Equal(4, setup.Curves.GetDots(setup.Curve).Count);
                Assert.InRange(setup.At(x + 200), 106, 114);
                setup.Key(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.Equal(y, setup.At(x));
                Assert.Equal((x, y), (setup.Curves.GetDots(setup.Curve)[1].x, setup.Curves.GetDots(setup.Curve)[1].y));
                setup.Key(PhysicalKey.Y, RawInputModifiers.Control);
                Assert.InRange(setup.At(x + 200), 106, 114);
                setup.Key(PhysicalKey.Z, RawInputModifiers.Control);
                // A click on a dot does not change it.
                setup.Click(setup.P(x, y));
                Assert.Equal(y, setup.At(x));
                // Shift keeps the time.
                setup.Drag(setup.P(x, y), setup.P(x + 200, 20), RawInputModifiers.Shift);
                Assert.Equal(x, setup.Curves.GetDots(setup.Curve)[1].x);
                Assert.InRange(setup.At(x), 16, 24);
                setup.Key(PhysicalKey.Z, RawInputModifiers.Control);

                // The menu of a dot.
                MenuItem Item(string key) => setup.Window.GetVisualDescendants().Concat(
                        TopLevel.GetTopLevel(setup.PianoRoll)!.GetVisualDescendants()).OfType<MenuItem>()
                    .First(item => item.Header as string == Text(key));
                setup.Click(setup.P(x, y), MouseButton.Right);
                setup.Shot("dots-menu");
                Assert.Null(setup.EditState);
                Item("context.pitch.linear").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Flush();
                Assert.Equal(PitchPointShape.l, setup.Curves.GetDots(setup.Curve)[1].shape);
                setup.Key(PhysicalKey.Escape);
                setup.Shot("dots-linear");
                setup.Click(setup.P(x, y), MouseButton.Right);
                Item("context.pitch.pointdel").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Flush();
                setup.Key(PhysicalKey.Escape);
                Assert.Equal(3, setup.Curves.GetDots(setup.Curve).Count);
                setup.Key(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.Equal(4, setup.Curves.GetDots(setup.Curve).Count);

                // A pen line is offered dots, and becomes a dotted line when one is moved.
                setup.Tool(CurveTools.CurvePenTool);
                setup.Window.MouseMove(setup.P(2400, 0));
                setup.Window.MouseDown(setup.P(2400, 0), MouseButton.Left);
                for (int tick = 2400; tick <= 3600; tick += 20) {
                    setup.Window.MouseMove(setup.P(tick, 60 * Math.Sin((tick - 2400) * Math.PI / 300)), RawInputModifiers.LeftMouseButton);
                }
                setup.Window.MouseUp(setup.P(3600, 0), MouseButton.Left);
                Flush();
                setup.Shot("dots-hidden");
                setup.Tool(CurveTools.CurvePointTool);
                var found = setup.Curves.GetDots(setup.Curve).Where(d => d.found).ToList();
                Assert.InRange(found.Count, 4, 20);
                Assert.All(setup.Curve!.dots!, dot => Assert.True(dot.x < 2000));
                setup.Shot("dots-found");
                var top = found.MaxBy(d => d.y)!;
                setup.Drag(setup.P(top.x, top.y), setup.P(top.x, 115));
                Assert.InRange(setup.At(top.x), 111, 119);
                Assert.DoesNotContain(setup.Curves.GetDots(setup.Curve), d => d.found);
                setup.Shot("dots-edited");
                setup.Key(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.InRange(setup.At(top.x), top.y - 2, top.y + 2);

                // The selection takes the dots along.
                setup.Tool(CurveTools.CurveSelectTool);
                setup.Drag(setup.P(300, 50), setup.P(2100, 50));
                setup.Drag(setup.P(1000, 50), setup.P(1000 + 2000, 50));
                Assert.Contains(setup.Curve!.dots!, d => Math.Abs(d.x - (x + 2000)) <= 10);
            });
        }

        [Fact]
        public void CurvesFollowNotes() {
            WithPianoRoll(setup => {
                var part = setup.Part;
                var project = DocManager.Inst.Project;
                setup.Notes.TrackHeight = 20;
                setup.Notes.TrackOffset += setup.Notes.TickToneToPoint(0, 72).Y / 20;
                var notes = part.notes.ToList();
                // Only the second and the last note are tuned.
                DocManager.Inst.StartUndoGroup("test");
                foreach (var note in new[] { notes[1], notes[5] }) {
                    var hill = Enumerable.Range(0, 96).Select(i => (x: note.position + i * 5, y: (int)(300 * Math.Sin(i * Math.PI / 95) + 50))).ToList();
                    var curve = part.curves.FirstOrDefault(c => c.abbr == "pitd");
                    var (xs, ys) = UCurve.ReplaceRange(curve?.xs ?? new List<int>(), curve?.ys ?? new List<int>(),
                        hill[0].x, hill[^1].x, hill, project.expressions["pitd"]);
                    DocManager.Inst.ExecuteCmd(new MergedSetCurveCommand(project, part, "pitd", curve?.xs.ToArray(), curve?.ys.ToArray(), xs, ys));
                }
                DocManager.Inst.ExecuteCmd(new MergedSetCurveCommand(project, part, Dyn, null, null,
                    new[] { 475, 480, 955, 960 }, new[] { 0, 40, 40, 0 }));
                DocManager.Inst.EndUndoGroup();
                setup.Notes.ShowFinalPitch = true;
                Flush();
                var before = part.curves.ToDictionary(c => c.abbr, c => (xs: c.xs.ToArray(), ys: c.ys.ToArray()));
                setup.Shot("follow-before");

                void Undo() {
                    setup.Key(PhysicalKey.Z, RawInputModifiers.Control);
                    foreach (var (abbr, points) in before) {
                        var curve = part.curves.First(c => c.abbr == abbr);
                        Assert.Equal(points.xs, curve.xs);
                        Assert.Equal(points.ys, curve.ys);
                    }
                    Assert.Equal(6, part.notes.Count);
                }

                // Drag the second note to the right past the others, and up.
                setup.Drag(setup.OnNote(notes[1]), setup.OnNote(notes[1], 2880, 3));
                Assert.InRange(notes[1].position, 3340, 3380);
                int moved = notes[1].position - 480;
                Assert.Equal(350, setup.Pitch(720 + moved), 5.0);
                Assert.Equal(0, setup.Pitch(720));
                Assert.Equal(350, setup.Pitch(2640), 5.0);
                Assert.Equal(40, setup.At(720));
                setup.Shot("follow-moved");
                Undo();
                Assert.Equal(480, notes[1].position);

                // By keyboard.
                setup.Notes.SelectNote(notes[1]);
                setup.Notes.MoveSelectedNotes(-240);
                Assert.Equal(350, setup.Pitch(480), 5.0);
                Undo();

                // Copy, paste at the playhead, paste plain.
                setup.Notes.SelectNote(notes[1]);
                Flush();
                setup.PianoRoll.Focus();
                setup.Key(PhysicalKey.C, RawInputModifiers.Control);
                DocManager.Inst.ExecuteCmd(new SeekPlayPosTickNotification(3840));
                setup.Key(PhysicalKey.V, RawInputModifiers.Control);
                Assert.Equal(7, part.notes.Count);
                Assert.Equal(350, setup.Pitch(3840 + 240), 5.0);
                Assert.Equal(350, setup.Pitch(720), 5.0);
                setup.Shot("follow-pasted");
                Undo();
                setup.Notes.PastePlainNotes();
                Assert.Equal(0, setup.Pitch(3840 + 240));
                Undo();

                // Cut, delete.
                setup.Notes.SelectNote(notes[1]);
                setup.Notes.CutNotes();
                Assert.Equal((0, 5), (setup.Pitch(720), part.notes.Count));
                Assert.Equal(350, setup.Pitch(2640), 5.0);
                Undo();
                setup.Notes.SelectNote(notes[1]);
                setup.PianoRoll.ViewModel.Delete();
                Assert.Equal((0, 5), (setup.Pitch(720), part.notes.Count));
                Undo();

                // All curves.
                setup.PianoRoll.ViewModel.AppearancePreferences.CurveFollow = 2;
                Assert.Equal(2, Preferences.Default.CurveFollow);
                setup.Notes.SelectNote(notes[1]);
                setup.Notes.MoveSelectedNotes(2880);
                Assert.Equal((0, 40), (setup.At(720), setup.At(3600)));
                Undo();

                // The button and its menu. Off leaves everything where it is.
                var button = setup.PianoRoll.GetVisualDescendants().OfType<ToggleButton>()
                    .First(b => b.Name == "CurveFollowToggle" && b.IsEffectivelyVisible);
                Assert.True(button.IsChecked);
                setup.Click(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), setup.Window)!.Value);
                Assert.True(button.IsChecked);
                setup.Shot("follow-menu");
                setup.Window.GetVisualDescendants().OfType<MenuItem>()
                    .First(item => item.Header as string == Text("prefs.curvefollow.off"))
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Flush();
                Assert.Equal(0, Preferences.Default.CurveFollow);
                Assert.False(button.IsChecked);
                setup.Key(PhysicalKey.Escape);
                setup.Shot("follow-off");
                setup.Notes.SelectNote(notes[1]);
                setup.Notes.MoveSelectedNotes(2880);
                Assert.Equal(350, setup.Pitch(720), 5.0);
                Assert.Equal(0, setup.Pitch(3600));
            });
        }

        /// <summary>As a UST has it: slides and vibrato on the notes, nothing in PITD. The PITD panel is shown.</summary>
        static List<UNote> OldPitch(Setup s) {
            var notes = s.Part.notes.ToList();
            DocManager.Inst.StartUndoGroup("test");
            for (int i = 0; i < notes.Count; i++) {
                var pitch = new UPitch { snapFirst = i != 3 };
                pitch.AddPoint(new PitchPoint(-80, i == 3 ? -70 : 0));
                pitch.AddPoint(new PitchPoint(20, i % 2 == 0 ? 25 : -25));
                pitch.AddPoint(new PitchPoint(120, 0));
                DocManager.Inst.ExecuteCmd(new SetPitchPointsCommand(s.Part, notes[i], pitch));
                DocManager.Inst.ExecuteCmd(new VibratoLengthCommand(s.Part, notes[i], 60));
                DocManager.Inst.ExecuteCmd(new VibratoDepthCommand(s.Part, notes[i], 100));
            }
            DocManager.Inst.EndUndoGroup();
            DocManager.Inst.ExecuteCmd(new SelectExpressionNotification("pitd", 0, true));
            Flush();
            return notes;
        }

        [Fact]
        public void MenuChoicesHaveOneTick() {
            WithPianoRoll(s => {
                // A click anywhere on a choice, also right on its tick box, chooses it, and only it is ticked.
                void ClickOn(Control target) {
                    var root = TopLevel.GetTopLevel(target)!;
                    var p = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), root)!.Value;
                    root.MouseMove(p);
                    root.MouseDown(p, MouseButton.Left);
                    root.MouseUp(p, MouseButton.Left);
                    Flush();
                }
                List<MenuItem> Open(Control owner, FlyoutBase flyout) {
                    flyout.ShowAt(owner);
                    Flush();
                    return ((MenuFlyout)flyout).Items.OfType<MenuItem>().ToList();
                }
                bool[] Ticks(List<MenuItem> items) => items.Select(item => ((CheckBox)item.Icon!).IsChecked == true).ToArray();
                CheckBox Box(MenuItem item) => (CheckBox)item.Icon!;

                // The playback bar's menu.
                var main = s.Main;
                ((MainWindowViewModel)main.DataContext!).Page = 1;
                main.Activate();
                Flush();
                var options = main.FindControl<Button>("TransportOptionsButton")!;
                var items = Open(options, options.Flyout!);
                // Left, Center, Right; Legacy Player, Music Player, DAW Player.
                Assert.Equal(new[] { false, true, false, false, true, false }, Ticks(items));
                ClickOn(Box(items[0]));
                Assert.Equal(0, Preferences.Default.TransportPosition);
                items = Open(options, options.Flyout!);
                Assert.Equal(new[] { true, false, false, false, true, false }, Ticks(items));
                s.Shot("menu-transport-left");
                ClickOn(Box(items[3]));
                Assert.Equal(0, Preferences.Default.TransportStyle);
                items = Open(options, options.Flyout!);
                Assert.Equal(new[] { true, false, false, true, false, false }, Ticks(items));
                ClickOn(Box(items[5]));
                Assert.Equal(2, Preferences.Default.TransportStyle);
                items = Open(options, options.Flyout!);
                Assert.Equal(new[] { true, false, false, false, false, true }, Ticks(items));
                ClickOn(items[1]);
                items = Open(options, options.Flyout!);
                Assert.Equal(new[] { false, true, false, false, false, true }, Ticks(items));
                ClickOn(Box(items[4]));
                Assert.Equal((1, 1), (Preferences.Default.TransportPosition, Preferences.Default.TransportStyle));

                // Curves follow notes: Off by its tick box, and the PITD stays where it is.
                s.Window.Activate();
                Flush();
                var notes = s.Part.notes.ToList();
                var pitd = new UCurve(DocManager.Inst.Project.expressions["pitd"]);
                pitd.xs.AddRange(new[] { 480, 955 });
                pitd.ys.AddRange(new[] { 200, 200 });
                s.Part.curves.Add(pitd);
                var toggle = s.PianoRoll.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Name == "CurveFollowToggle");
                var follow = FlyoutBase.GetAttachedFlyout(toggle)!;
                // Earlier tests set the preference itself, which the open views don't hear of.
                s.PianoRoll.ViewModel.AppearancePreferences.CurveFollow = 1;
                Flush();
                items = Open(toggle, follow);
                Assert.Equal(new[] { false, true, false }, Ticks(items));
                ClickOn(Box(items[0]));
                Assert.Equal(0, Preferences.Default.CurveFollow);
                Assert.False(toggle.IsChecked);
                items = Open(toggle, follow);
                Assert.Equal(new[] { true, false, false }, Ticks(items));
                s.Shot("menu-follow-off");
                follow.Hide();
                Flush();
                s.Drag(s.OnNote(notes[1]), s.OnNote(notes[1], 960));
                Assert.InRange(notes[1].position, 1380, 1500);
                Assert.Equal(200, s.Pitch(700));
                Assert.Equal(0, s.Pitch(notes[1].position + 220));
                s.Key(PhysicalKey.Z, RawInputModifiers.Control);

                // Pitch only, by the text of its line: now the PITD goes along.
                items = Open(toggle, follow);
                ClickOn(items[1]);
                Assert.Equal(1, Preferences.Default.CurveFollow);
                Assert.True(toggle.IsChecked);
                s.Drag(s.OnNote(notes[1]), s.OnNote(notes[1], 960));
                Assert.Equal(0, s.Pitch(700));
                Assert.Equal(200, s.Pitch(notes[1].position + 220));
                s.Key(PhysicalKey.Z, RawInputModifiers.Control);
            });
        }

        [Fact]
        public void PitdZoomAndDotsOnNotes() {
            WithPianoRoll(s => {
                var project = DocManager.Inst.Project;
                var notes = OldPitch(s);
                var descriptor = project.expressions["pitd"];
                UCurve? Pitd() => s.Part.curves.FirstOrDefault(c => c.abbr == "pitd");
                bool Empty() => Pitd() == null || Pitd()!.IsEmpty;
                bool Plain(UNote note) => note.pitch.data.All(p => p.Y == 0);
                Point Pd(int tick, double cents) => s.Canvas.TranslatePoint(new Point(
                    (tick - s.Notes.TickOffset) * s.Notes.TickWidth,
                    ExpressionZoom.YOf(descriptor, cents, s.Canvas.Bounds.Height)), s.Window)!.Value;
                s.Tool(CurveTools.CurvePointTool);

                // Ctrl + mouse wheel zooms in, and only the PITD panel.
                for (int i = 0; i < 3; i++) {
                    s.Window.MouseWheel(Pd(1000, 0), new Vector(0, 1), RawInputModifiers.Control);
                    Flush();
                }
                Assert.Equal(4, Preferences.Default.PitdZoom);
                Assert.Equal((-300.0, 300.0), ExpressionZoom.Range(descriptor));
                Assert.Equal(1, ExpressionZoom.Level(project.expressions[Dyn]));

                // The note under the mouse gets the dots its slides get once converted.
                s.Window.MouseMove(Pd(notes[2].position + 200, 0));
                Flush();
                Assert.Equal(notes[2], s.Curves.HoverNote);
                var visible = s.Curves.ShownDots(project, s.Part, Pitd(), "pitd", out var converts).ToList();
                Assert.Equal(notes[2], converts);
                Assert.InRange(visible.Count, 3, 30);
                Assert.All(visible, d => Assert.InRange(d.x, notes[2].position - 120, notes[2].End));
                s.Shot("pitd-1-zoom-hover");

                // Dragging one converts that note's slides first, in the same undo step. The vibrato stays.
                var top = visible.MaxBy(d => d.y)!;
                s.Drag(Pd(top.x, top.y), Pd(top.x, top.y + 50));
                Assert.True(Plain(notes[2]));
                Assert.Equal(60, notes[2].vibrato.length);
                Assert.Equal(1, notes.Count(Plain));
                Assert.InRange(s.Pitch(top.x), top.y + 40, top.y + 60);
                s.Shot("pitd-2-dot-dragged");
                s.Key(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.False(Plain(notes[2]));
                Assert.True(Empty());

                // Adding a dot on a note converts it as well.
                s.Click(Pd(notes[4].position + 300, 150));
                Assert.True(Plain(notes[4]));
                Assert.InRange(s.Pitch(notes[4].position + 300), 140, 160);
                s.Key(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.True(Empty());
                Assert.DoesNotContain(notes, Plain);

                // Slides only: the vibrato stays on the notes.
                var slides = s.PianoRoll.ViewModel.NoteBatchEdits.Single(item => item.CommandParameter is
                    Core.Editing.NotePitchToCurve && (string?)item.Header == Text("pianoroll.menu.notes.slidestocurve"));
                s.Notes.Selection.SelectNone();
                slides.Command!.Execute(slides.CommandParameter);
                Flush();
                Assert.All(notes, note => Assert.Equal(60, note.vibrato.length));
                Assert.All(notes, note => Assert.All(note.pitch.data, p => Assert.Equal(0, p.Y)));
                Assert.False(Empty());
                s.Window.MouseMove(Pd(notes[3].position + 200, 0));
                Flush();
                s.Shot("pitd-3-slides-only");
                // All dots are shown, on every note.
                var all = s.Curves.ShownDots(project, s.Part, Pitd(), "pitd", out converts);
                Assert.Null(converts);
                Assert.All(notes.Skip(1), note => Assert.Contains(all, d => note.position - 120 <= d.x && d.x <= note.End));
                s.Key(PhysicalKey.Z, RawInputModifiers.Control);

                // Back to the whole range.
                for (int i = 0; i < 5; i++) {
                    s.Window.MouseWheel(Pd(1000, 0), new Vector(0, -1), RawInputModifiers.Control);
                }
                Flush();
                Assert.Equal(1, Preferences.Default.PitdZoom);
            });
        }

        [Fact]
        public void PitchOfOldFiles() {
            WithPianoRoll(s => {
                var project = DocManager.Inst.Project;
                var notes = OldPitch(s);
                UCurve? Pitd() => s.Part.curves.FirstOrDefault(c => c.abbr == "pitd");
                bool Empty() => Pitd() == null || Pitd()!.IsEmpty;
                Assert.True(Empty());
                s.Shot("old-pitch-1-shown");
                Assert.True(Empty());

                var convert = s.PianoRoll.ViewModel.NoteBatchEdits
                    .Single(item => item.CommandParameter is Core.Editing.NotePitchToCurve
                        && (string?)item.Header == Text("pianoroll.menu.notes.pitchtocurve"));
                var selection = s.PianoRoll.ViewModel.NotesViewModel.Selection;
                void Convert() {
                    convert.Command!.Execute(convert.CommandParameter);
                    Flush();
                }
                bool Plain(UNote note) => note.vibrato.length == 0 && note.pitch.data.All(p => p.Y == 0);

                // Two notes only.
                selection.Select(new List<UNote> { notes[1], notes[2] });
                Convert();
                Assert.Equal(new[] { notes[1], notes[2] }, notes.Where(Plain));
                Assert.True(Pitd()!.Sample(notes[2].position + 20) > 150);
                Assert.Equal(0, Pitd()!.Sample(notes[4].position + 20));
                s.Shot("old-pitch-2-two-notes");

                // One undo brings everything back.
                DocManager.Inst.Undo();
                Flush();
                Assert.True(Empty());
                Assert.DoesNotContain(notes, Plain);

                selection.SelectNone();
                Convert();
                Assert.All(notes, note => Assert.True(Plain(note)));
                s.Shot("old-pitch-3-all");
                DocManager.Inst.Undo();
                DocManager.Inst.Redo();
                Flush();
                Assert.All(notes, note => Assert.True(Plain(note)));
                Assert.False(Empty());
                DocManager.Inst.Undo();
                Flush();
                Assert.True(Empty());

                // The empty PITD that is left can be moved with its note (it once showed an error).
                Assert.NotNull(Pitd());
                selection.SelectNone();
                Flush();
                int from = notes[5].position;
                s.Drag(s.OnNote(notes[5]), s.OnNote(notes[5], 960));
                Assert.InRange(notes[5].position, from + 900, from + 1020);
                Assert.True(Empty());
                Assert.DoesNotContain(notes, Plain);
            });
        }

        [Fact]
        public void CopyAndPasteAtThePlayhead() {
            WithPianoRoll(s => {
                s.Tool(CurveTools.CurveLineTool);
                s.Drag(s.P(480, 60), s.P(960, 60));
                s.Tool(CurveTools.CurveSelectTool);
                s.Drag(s.P(470, 0), s.P(970, 0));
                s.Key(PhysicalKey.C, RawInputModifiers.Control);
                DocManager.Inst.ExecuteCmd(new SeekPlayPosTickNotification(2400));
                s.Key(PhysicalKey.V, RawInputModifiers.Control);
                Assert.InRange(s.At(2600), 58, 62);
                Assert.InRange(s.At(700), 58, 62);
                // Ready to be dragged on.
                Assert.True(s.Curves.IsInSelection(Dyn, 2600));
                Assert.False(s.Curves.IsInSelection(Dyn, 700));
            });
        }

        /// <summary>Audio output that is at whatever time the test says.</summary>
        class FakeOutput : IAudioOutput {
            public double Ms;
            public int Starts;
            public PlaybackState PlaybackState { get; set; } = PlaybackState.Stopped;
            public int DeviceNumber => 0;
            public void SelectDevice(Guid guid, int deviceNumber) { }
            public void Init(ISampleProvider sampleProvider) => Ms = 0;
            public void Pause() => PlaybackState = PlaybackState.Paused;
            public void Play() { PlaybackState = PlaybackState.Playing; Starts++; }
            public void Stop() => PlaybackState = PlaybackState.Stopped;
            public long GetPosition() => (long)(Ms * 44.1) * sizeof(float);
            public List<AudioOutputDevice> GetOutputDevices() => new List<AudioOutputDevice>();
        }

        [Fact]
        public void RepeatStartsOver() {
            WithPianoRoll(s => {
                var manager = PlaybackManager.Inst;
                var doc = DocManager.Inst;
                var oldOutput = manager.AudioOutput;
                var audio = new FakeOutput();
                var playback = ((MainWindowViewModel)s.Main.DataContext!).PlaybackViewModel;
                void WaitForStart(int starts) {
                    for (int i = 0; i < 200 && (audio.Starts < starts || manager.StartingToPlay); i++) {
                        Flush();
                    }
                    Assert.Equal(starts, audio.Starts);
                }
                // 120 BPM: 480 ticks are 500 ms.
                void PlayTo(int tick, int from) {
                    audio.Ms = (tick - from) * 500.0 / 480;
                    manager.UpdatePlayPos();
                }
                try {
                    manager.AudioOutput = audio;
                    playback.LoopPlayback = true;
                    playback.PlayOrPause(tick: 0);
                    WaitForStart(1);
                    // The range is marked while it plays.
                    PlayTo(600, 0);
                    doc.ExecuteCmd(new SetRangeSelectionNotification(480, 960));
                    PlayTo(900, 0);
                    Assert.Equal(1, audio.Starts);
                    Assert.InRange(doc.playPosTick, 895, 905);
                    PlayTo(970, 0);
                    WaitForStart(2);
                    PlayTo(490, 480);
                    Assert.InRange(doc.playPosTick, 480, 500);
                    // And again.
                    PlayTo(965, 480);
                    WaitForStart(3);
                    Assert.True(manager.PlayingMaster);
                    // Off: it ends at the end of the range.
                    playback.LoopPlayback = false;
                    PlayTo(965, 480);
                    Flush();
                    Assert.False(manager.PlayingMaster);
                    Assert.Equal(3, audio.Starts);
                    // Without a range: the whole song, from its start.
                    doc.ExecuteCmd(new SetRangeSelectionNotification(0, 0));
                    playback.LoopPlayback = true;
                    playback.PlayOrPause(tick: 1920);
                    WaitForStart(4);
                    audio.PlaybackState = PlaybackState.Stopped; // All of it was played.
                    manager.UpdatePlayPos();
                    WaitForStart(5);
                    PlayTo(10, 0);
                    Assert.InRange(doc.playPosTick, 0, 20);
                } finally {
                    manager.StopPlayback();
                    manager.AudioOutput = oldOutput;
                    doc.ExecuteCmd(new SetRangeSelectionNotification(0, 0));
                }
            });
        }

        [Fact]
        public void DawStopGoesBack() {
            WithPianoRoll(s => {
                var manager = PlaybackManager.Inst;
                var doc = DocManager.Inst;
                var oldOutput = manager.AudioOutput;
                var audio = new FakeOutput();
                var playback = ((MainWindowViewModel)s.Main.DataContext!).PlaybackViewModel;
                try {
                    manager.AudioOutput = audio;
                    playback.LoopPlayback = false;
                    playback.PlayOrPause(tick: 480);
                    for (int i = 0; i < 200 && (audio.Starts < 1 || manager.StartingToPlay); i++) {
                        Flush();
                    }
                    Assert.Equal(1, audio.Starts);
                    // 120 BPM: 480 ticks are 500 ms. Play on to tick 1200 (bar 1, beat 3, tick 240).
                    audio.Ms = 720 * 500.0 / 480;
                    manager.UpdatePlayPos();
                    Flush();
                    Assert.InRange(doc.playPosTick, 1195, 1205);
                    Assert.StartsWith("1.3.", playback.PlayPosBarBeat);
                    playback.Stop();
                    Flush();
                    Assert.False(manager.PlayingMaster);
                    Assert.Equal(480, doc.playPosTick);
                    Assert.Equal("1.2.000", playback.PlayPosBarBeat);
                } finally {
                    manager.StopPlayback();
                    manager.AudioOutput = oldOutput;
                }
            });
        }

        [Fact]
        public void TransportBar() {
            WithPianoRoll(s => {
                var defaults = new Preferences.SerializablePreferences();
                Assert.Equal((1, 1), (defaults.TransportPosition, defaults.TransportStyle));
                var main = s.Main;
                ((MainWindowViewModel)main.DataContext!).Page = 1;
                main.Activate();
                Flush();
                var strip = main.FindControl<StackPanel>("TransportStrip")!;
                var options = main.FindControl<Button>("TransportOptionsButton")!;
                var bar = (Border)((Control)strip.Parent!).Parent!;
                var menu = main.GetVisualDescendants().OfType<Menu>().First();
                void Choose(string handler, int tag) {
                    typeof(MainWindow).GetMethod(handler, Any)!.Invoke(main, new object[] { new MenuItem { Tag = tag.ToString() }, new RoutedEventArgs() });
                    Flush();
                }
                double Left() => bar.TranslatePoint(default, main)!.Value.X;
                double MenuRight() => menu.TranslatePoint(new Point(menu.Bounds.Width, 0), main)!.Value.X;
                // The DAW Player: a Stop button and a display in place of the value strips.
                var stop = strip.Children.OfType<Button>().Single(b => b.Classes.Contains("stopChip"));
                var display = main.FindControl<Border>("DawDisplay")!;
                var strips = main.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("appTopBarValueStrip")).ToList();
                Assert.NotEmpty(strips);
                Choose("OnTransportStyle", 2);
                Assert.True(stop.IsVisible && display.IsVisible);
                Assert.All(strips, b => Assert.False(b.IsVisible));
                Assert.Contains(display.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "1.1.000");
                Choose("OnTransportStyle", 1);
                Assert.False(stop.IsVisible || display.IsVisible);
                Assert.All(strips, b => Assert.True(b.IsVisible));
                foreach (var style in new[] { 2, 1, 0 }) {
                    Choose("OnTransportStyle", style);
                    var lefts = new List<double>();
                    for (int position = 0; position < 3; position++) {
                        Choose("OnTransportPosition", position);
                        lefts.Add(Left());
                        Assert.True(Left() >= MenuRight(), "covers the menus");
                        HeadlessUi.SaveScreenshot(main, $"transport-{style}-{position}");
                    }
                    Assert.Equal(lefts.OrderBy(x => x).Distinct(), lefts);
                    Assert.True(lefts[0] - MenuRight() < 40);
                    Assert.True(main.Bounds.Width - lefts[2] - bar.Bounds.Width < 20);
                }
                Choose("OnTransportStyle", 1);
                Choose("OnTransportPosition", 1);
                // The settings page shows the same.
                Assert.Equal(1, s.PianoRoll.ViewModel.AppearancePreferences.TransportPosition);
                s.PianoRoll.ViewModel.AppearancePreferences.TransportPosition = 2;
                Flush();
                Assert.Equal(HorizontalAlignment.Right, bar.HorizontalAlignment);
                s.PianoRoll.ViewModel.AppearancePreferences.TransportPosition = 1;
                Flush();

                // Repeat, by mouse.
                var repeat = strip.Children.OfType<ToggleButton>().Single(b => b.Classes.Contains("repeatChip"));
                var metronome = strip.Children.OfType<ToggleButton>().Single(b => b.Classes.Contains("metronomeChip"));
                metronome.IsChecked = true;
                Assert.False(PlaybackManager.Inst.LoopPlayback);
                var p = repeat.TranslatePoint(new Point(16, 16), main)!.Value;
                main.MouseMove(p);
                main.MouseDown(p, MouseButton.Left);
                main.MouseUp(p, MouseButton.Left);
                main.MouseMove(new Point(640, 500));
                Flush();
                Assert.True(PlaybackManager.Inst.LoopPlayback);
                foreach (var theme in new[] { "Dark", "Light" }) {
                    Preferences.Default.ThemeName = theme;
                    App.App.SetTheme();
                    foreach (var color in new[] { "Blue", "Banana", "BRAT", "Violet", "Flamingo" }) {
                        typeof(PianoRoll).Assembly.GetType("OpenUtau.App.ThemeManager")!
                            .GetMethod("ChangePianorollColor")!.Invoke(null, new object[] { color });
                        System.Threading.Thread.Sleep(200);
                        Flush();
                        HeadlessUi.SaveScreenshot(main, $"transport-on-{theme}-{color}");
                        Choose("OnTransportStyle", 2);
                        HeadlessUi.SaveScreenshot(main, $"transport-daw-{theme}-{color}");
                        Choose("OnTransportStyle", 1);
                    }
                }
                options.Flyout!.ShowAt(options);
                Flush();
                HeadlessUi.SaveScreenshot(main, "transport-menu");
                options.Flyout.Hide();
                main.Width = 900;
                Flush();
                HeadlessUi.SaveScreenshot(main, "transport-narrow");
            });
        }
    }
}
