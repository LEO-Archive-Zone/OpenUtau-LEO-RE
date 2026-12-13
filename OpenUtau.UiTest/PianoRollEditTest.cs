using System;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using ReactiveUI;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// 2.1.578: mouse edits in Lunai's piano roll must never stay "stuck" (which blocked the
    /// playhead, the selection box and the lyric box), and typing a lyric must type it.
    /// </summary>
    public class PianoRollEditTest {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        readonly ITestOutputHelper output;
        public PianoRollEditTest(ITestOutputHelper output) { this.output = output; }

        sealed class Setup {
            public Window Window = null!;
            public PianoRoll PianoRoll = null!;
            public Control Canvas = null!;
            public UVoicePart Part = null!;
            public object? EditState => typeof(PianoRoll).GetField("editState", Any)!.GetValue(PianoRoll);
            public bool UndoGroupOpen => DocManager.Inst.HasOpenUndoGroup;

            public Point PointOnNote(UNote note) {
                var vm = PianoRoll.ViewModel.NotesViewModel;
                var hitTest = vm.GetType().GetField("HitTest", Any)!.GetValue(vm)!;
                var hitNote = hitTest.GetType().GetMethod("HitTestNote", Any, new[] { typeof(Point) })!;
                double x = vm.TickToneToPoint(note.position + note.duration / 2.0, note.tone).X;
                for (double y = 0; y < Canvas.Bounds.Height; y += 2) {
                    var hit = hitNote.Invoke(hitTest, new object[] { new Point(x, y) })!;
                    if ((bool)hit.GetType().GetField("hitBody")!.GetValue(hit)! &&
                        ReferenceEquals(hit.GetType().GetField("note")!.GetValue(hit), note)) {
                        return Canvas.TranslatePoint(new Point(x, y), Window)!.Value;
                    }
                }
                throw new InvalidOperationException("note not found on the canvas");
            }

            // An empty spot of the canvas (no note there).
            public Point EmptySpot => Canvas.TranslatePoint(new Point(Canvas.Bounds.Width * 0.8, 20), Window)!.Value;
        }

        static void Flush() {
            for (int i = 0; i < 4; i++) {
                HeadlessUi.Flush();
                System.Threading.Thread.Sleep(15);
            }
        }

        static void WithPianoRoll(Action<Setup> test) {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var main = new MainWindow { Width = 1280, Height = 800 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    var project = DocManager.Inst.Project;
                    var part = new UVoicePart() { trackNo = 0, position = 0, name = "Test", Duration = 1920 * 2 };
                    DocManager.Inst.StartUndoGroup("test");
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                    for (int i = 0; i < 3; i++) {
                        var note = project.CreateNote(60 + i, i * 480, 480);
                        note.lyric = "la";
                        DocManager.Inst.ExecuteCmd(new AddNoteCommand(part, note));
                    }
                    DocManager.Inst.EndUndoGroup();
                    // As the main window does on a double-click on a part, without the loading popup.
                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = ((MainWindowViewModel)main.DataContext!).PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 800, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                    Flush();
                    test(new Setup {
                        Window = host,
                        PianoRoll = pianoRoll,
                        Canvas = pianoRoll.FindControl<Control>("NotesCanvas")!,
                        Part = part,
                    });
                } finally {
                    HeadlessUi.Flush();
                    host?.Close();
                    // Leave a fresh, unmodified project for the next tests (else "New project" asks to save).
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        string TypeLyric(Setup s, UNote note, string text) {
            var p = s.PointOnNote(note);
            s.Window.MouseDown(p, MouseButton.Left);
            s.Window.MouseUp(p, MouseButton.Left);
            HeadlessUi.Flush();
            s.Window.MouseDown(p, MouseButton.Left);
            s.Window.MouseUp(p, MouseButton.Left);
            Flush();
            var lyricBox = s.PianoRoll.FindControl<LyricBox>("LyricBox")!;
            Assert.True(lyricBox.IsVisible, "double-clicking a note opens the lyric box");
            var box = lyricBox.FindControl<TextBox>("PART_Box")!;
            foreach (var ch in text) {
                s.Window.KeyTextInput(ch.ToString());
                Flush();
                output.WriteLine($"typed '{ch}': '{box.Text}' sel {box.SelectionStart}-{box.SelectionEnd}");
            }
            return box.Text ?? string.Empty;
        }

        // 2.1.579: after zooming or scrolling, the selection box stayed a thin strip and the playhead
        // would not go past the left part of the view, until the window was maximized/restored.
        // The hidden expression panel's grid still drew (Avalonia 12) and refilled the shared snap
        // list using the width it had when it was hidden, so the list ended near the left edge.
        [Fact]
        public void SelectionBoxFollowsTheMouseAfterZoom() {
            WithPianoRoll(s => {
                var vm = s.PianoRoll.ViewModel.NotesViewModel;
                s.Part.Duration = 1920 * 40;
                // The expression panel is laid out in a narrow window, then hidden, then the window grows.
                vm.ShowExpressions = true;
                s.Window.Width = 400;
                Flush();
                vm.ShowExpressions = false;
                Flush();
                s.Window.Width = 1280;
                Flush();
                var center = s.Canvas.TranslatePoint(new Point(s.Canvas.Bounds.Width / 2, 100), s.Window)!.Value;
                for (int i = 0; i < 4; i++) {
                    s.Window.MouseWheel(center, new Vector(0, -1), RawInputModifiers.Control);
                    Flush();
                }
                double rightTick = vm.TickOffset + vm.TickOrigin + vm.ViewportTicks;
                output.WriteLine($"view {vm.TickOffset + vm.TickOrigin:0}..{rightTick:0}, snap list {vm.SnapTicks.FirstOrDefault()}..{vm.SnapTicks.LastOrDefault()} ({vm.SnapTicks.Count})");
                Assert.True(vm.SnapTicks.Count > 0 && vm.SnapTicks.Last() >= rightTick,
                    $"the snap grid covers the whole view (ends at {vm.SnapTicks.LastOrDefault()}, view ends at {rightTick:0})");

                var box = s.PianoRoll.FindControl<Avalonia.Controls.Shapes.Rectangle>("SelectionBox")!;
                double w = s.Canvas.Bounds.Width;
                var from = s.Canvas.TranslatePoint(new Point(w * 0.1, 40), s.Window)!.Value;
                var to = s.Canvas.TranslatePoint(new Point(w * 0.9, 200), s.Window)!.Value;
                s.Window.MouseDown(from, MouseButton.Left);
                Flush();
                s.Window.MouseMove(to);
                Flush();
                Assert.True(box.Width >= w * 0.7, $"the selection box follows the mouse (width {box.Width:0} of {w:0})");
                s.Window.MouseUp(to, MouseButton.Left);
                Flush();
            });
        }

        // 2.1.580: the orange DiffSinger pitch line (Lunai's acoustic F0 patch preview) has its own piano roll
        // button, "Diffsinger Acoustic Pitch Line"; the final pitch button stays as it was.
        [Fact]
        public void AcousticPitchLineButton() {
            WithPianoRoll(s => {
                var buttons = s.PianoRoll.GetVisualDescendants().OfType<ToggleButton>()
                    .Where(b => b.Name == "AcousticPitchToggle").ToList();
                Assert.NotEmpty(buttons);
                Assert.Equal("Diffsinger Acoustic Pitch Line", Application.Current!.FindResource("pianoroll.toggle.acousticpitch"));
                Assert.Equal("View Final Pitch to Render", Application.Current!.FindResource("pianoroll.toggle.finalpitch"));
                bool before = Core.Util.Preferences.Default.DiffSingerShowAcousticF0PatchPreview;
                try {
                    var button = buttons.FirstOrDefault(b => b.IsEffectivelyVisible) ?? buttons[0];
                    button.ApplyTemplate();
                    button.IsChecked = true;
                    Flush();
                    Assert.True(Core.Util.Preferences.Default.DiffSingerShowAcousticF0PatchPreview);
                    // Switched on, it lights up in the line's orange like the other side toolbar buttons glow.
                    var presenter = button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                        .First(p => p.Name == "PART_ContentPresenter");
                    var glow = Application.Current!.FindResource("PianoRollSideAccentAcousticPitchCheckedBrush");
                    Assert.NotNull(glow);
                    Assert.Same(glow, presenter.Background);
                    button.IsChecked = false;
                    Flush();
                    Assert.False(Core.Util.Preferences.Default.DiffSingerShowAcousticF0PatchPreview);
                } finally {
                    Core.Util.Preferences.Default.DiffSingerShowAcousticF0PatchPreview = before;
                }
            });
        }

        // 2.1.581: "Piano Key Style" in the View menu and the appearance preferences.
        [Fact]
        public void PianoKeyStyles() {
            WithPianoRoll(s => {
                var prefs = Core.Util.Preferences.Default;
                var vm = s.PianoRoll.ViewModel;
                var (style, degree, theme) = (prefs.PianoKeyStyle, prefs.DegreeStyle, prefs.ThemeName);
                Assert.Equal(0, new Core.Util.Preferences.SerializablePreferences().PianoKeyStyle);
                var keys = s.PianoRoll.FindControl<Control>("PianoKeyboard")!;
                int? Pressed() => (int?)keys.GetType().GetProperty("PressedTone")!.GetValue(keys);
                // height: in rows from the bottom of tone 0; tone t's row is t to t + 1.
                Point At(double height, double x) => keys.TranslatePoint(new Point(x * keys.Bounds.Width,
                    (ViewMaxTone - height - vm.NotesViewModel.TrackOffset) * vm.NotesViewModel.TrackHeight), s.Window)!.Value;
                int? Click(double height, double x) {
                    s.Window.MouseDown(At(height, x), MouseButton.Left);
                    var tone = Pressed();
                    s.Window.MouseUp(At(height, x), MouseButton.Left);
                    Assert.Null(Pressed());
                    return tone;
                }
                void Menu(int tag) => typeof(PianoRoll).GetMethod("OnMenuPianoKeyStyle", Any)!
                    .Invoke(s.PianoRoll, new object[] { new MenuItem { Tag = tag.ToString() }, new RoutedEventArgs() });
                try {
                    vm.NotesViewModel.TrackOffset = ViewMaxTone - 74;
                    Menu(0);
                    Flush();
                    for (int tone = 60; tone < 72; tone++) { // Legacy: one row per key, at any width.
                        Assert.Equal(tone, Click(tone + 0.1, 0.1));
                        Assert.Equal(tone, Click(tone + 0.9, 0.9));
                    }
                    HeadlessUi.SaveScreenshot(s.Window, "piano-keys-legacy");

                    Menu(1);
                    Flush();
                    Assert.Equal(1, prefs.PianoKeyStyle);
                    Assert.True(vm.PianoKeyStyle1);
                    Assert.False(vm.PianoKeyStyle0);
                    Assert.Equal(1, vm.AppearancePreferences.PianoKeyStyle);
                    for (int tone = 60; tone < 72; tone++) { // Modern: the middle of a row still is its own key.
                        Assert.Equal(tone, Click(tone + 0.5, 0.2));
                    }
                    // Beside a black key there are only white keys.
                    Assert.Equal(60, Click(61.4, 0.9));
                    Assert.Equal(62, Click(61.9, 0.9));
                    Assert.Equal(69, Click(70.1, 0.9));
                    Assert.Equal(71, Click(70.5, 0.9));
                    // E/F and B/C meet on the grid line.
                    Assert.Equal(64, Click(64.9, 0.9));
                    Assert.Equal(65, Click(65.1, 0.9));
                    Assert.Equal(71, Click(71.9, 0.9));
                    Assert.Equal(72, Click(72.1, 0.9));

                    // A key whose mouse release is lost does not stay pressed.
                    IPointer? pointer = null;
                    keys.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Bubble, true);
                    s.Window.MouseDown(At(64.5, 0.5), MouseButton.Left);
                    Assert.Equal(64, Pressed());
                    pointer!.Capture(null);
                    Assert.Null(Pressed());
                    s.Window.MouseUp(At(64.5, 0.5), MouseButton.Left);
                    Assert.Equal(66, Click(66.5, 0.2));

                    // The C keys have the track's color, as in legacy.
                    foreach (var color in new[] { "Barbie", "Mint", "Gold", "Blue" }) {
                        DocManager.Inst.Project.tracks[0].TrackColor = color;
                        MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                        foreach (var tag in new[] { 0, 1 }) {
                            Menu(tag);
                            if (tag == 1) {
                                s.Window.MouseDown(At(60.5, 0.5), MouseButton.Left);
                            }
                            Flush();
                            HeadlessUi.SaveScreenshot(s.Window, $"piano-keys-c-{color}-{tag}");
                            s.Window.MouseUp(At(60.5, 0.5), MouseButton.Left);
                        }
                    }

                    // Every built-in theme, with scale degrees, a white and a black key held.
                    foreach (var name in new[] { "Dark", "Light", "OriginalLight", "OriginalDark" }) {
                        prefs.ThemeName = name;
                        App.App.SetTheme();
                        prefs.DegreeStyle = 1;
                        Flush();
                        s.Window.MouseDown(At(name.EndsWith("Light") ? 66.5 : 64.5, 0.2), MouseButton.Left);
                        keys.InvalidateVisual();
                        Flush();
                        HeadlessUi.SaveScreenshot(s.Window, "piano-keys-modern-" + name.Replace(' ', '-'));
                        s.Window.MouseUp(At(64.5, 0.2), MouseButton.Left);
                    }
                    keys.GetType().GetProperty("Key")!.SetValue(keys, 11);
                    Flush();
                    HeadlessUi.SaveScreenshot(s.Window, "piano-keys-modern-key-of-B");
                    prefs.ThemeName = "Dark";
                    App.App.SetTheme();
                    foreach (var height in new[] { 8, 12, 40 }) {
                        vm.NotesViewModel.TrackHeight = height;
                        vm.NotesViewModel.TrackOffset = ViewMaxTone - 74.4;
                        Flush();
                        HeadlessUi.SaveScreenshot(s.Window, "piano-keys-modern-height-" + height);
                    }
                    foreach (var pane in new Control[] { new AppearancePreferencesPane(), new PreferencesAppearancePane() }) {
                        pane.DataContext = vm.AppearancePreferences;
                        var paneWindow = new Window { Width = 420, Height = 1500, Content = pane };
                        paneWindow.Show();
                        Flush();
                        Assert.Contains(pane.GetVisualDescendants().OfType<ComboBox>(),
                            c => c.SelectedIndex == 1 && c.SelectedItem is ComboBoxItem { Content: "Modern" });
                        HeadlessUi.SaveScreenshot(paneWindow, "piano-keys-" + pane.GetType().Name);
                        paneWindow.Close();
                    }

                    // And back, from the preferences this time.
                    vm.AppearancePreferences.PianoKeyStyle = 0;
                    Flush();
                    Assert.Equal(0, prefs.PianoKeyStyle);
                    Assert.True(vm.PianoKeyStyle0);
                } finally {
                    (prefs.PianoKeyStyle, prefs.DegreeStyle, prefs.ThemeName) = (style, degree, theme);
                    App.App.SetTheme();
                }
            });
        }
        const int ViewMaxTone = 12 * 11;

        // LEO 0.3.83: clicking a suggestion under the lyric box (e.g. the a->あ hiragana one) did
        // nothing. The July 2026 restyle put each row in a Grid with no background whose texts
        // ignore the mouse, so the click never reached ListBox_PointerPressed.
        [Fact]
        public void ClickingASuggestionChangesTheLyric() {
            WithPianoRoll(s => {
                var note = s.Part.notes.First();
                TypeLyric(s, note, "ka");
                var lyricBox = s.PianoRoll.FindControl<LyricBox>("LyricBox")!;
                // LyricBoxViewModel is internal: reach its suggestion list through reflection.
                var vm = lyricBox.DataContext!;
                var suggestions = (System.Collections.IList)vm.GetType().GetProperty("Suggestions", Any)!.GetValue(vm)!;
                var itemType = vm.GetType().GetNestedType("SuggestionItem", BindingFlags.Public | BindingFlags.NonPublic)!;
                var suggestion = Activator.CreateInstance(itemType)!;
                itemType.GetProperty("Alias")!.SetValue(suggestion, "か");
                itemType.GetProperty("Source")!.SetValue(suggestion, "a->あ");
                suggestions.Clear();
                suggestions.Add(suggestion);
                Flush();
                var listBox = lyricBox.FindControl<ListBox>("PART_Suggestions")!;
                var item = listBox.GetVisualDescendants().OfType<ListBoxItem>().First();
                // Click on empty space in the row, away from the texts, then on the text itself.
                var row = item.Bounds;
                var p = item.TranslatePoint(new Point(row.Width * 0.6, row.Height / 2), s.Window)!.Value;
                s.Window.MouseDown(p, MouseButton.Left);
                s.Window.MouseUp(p, MouseButton.Left);
                Flush();
                Assert.False(lyricBox.IsVisible, "clicking a suggestion closes the lyric box");
                Assert.Equal("か", note.lyric);
            });
        }

        [Fact]
        public void DoubleClickNoteThenTypeLyric() {
            WithPianoRoll(s => {
                Assert.Equal("hello", TypeLyric(s, s.Part.notes.First(), "hello"));
            });
        }

        [Fact]
        public void EditThatLosesTheMouseIsFinished() {
            WithPianoRoll(s => {
                IPointer? pointer = null;
                s.Canvas.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer,
                    RoutingStrategies.Tunnel, true);
                // Start dragging a note, then lose the mouse before the release (Alt+Tab, a popup...).
                var onNote = s.PointOnNote(s.Part.notes.First());
                s.Window.MouseDown(onNote, MouseButton.Left);
                output.WriteLine($"edit: {s.EditState?.GetType().Name}, undo group open: {s.UndoGroupOpen}");
                Assert.NotNull(s.EditState);
                Assert.True(s.UndoGroupOpen);
                pointer!.Capture(null);
                Flush();
                Assert.Null(s.EditState);
                Assert.False(s.UndoGroupOpen, "the stuck edit's undo group is closed");
                s.Window.MouseUp(onNote, MouseButton.Left);
                Flush();

                // The selection box works again...
                s.Window.MouseDown(s.EmptySpot, MouseButton.Left);
                Assert.Equal("NoteSelectionEditState", s.EditState?.GetType().Name);
                s.Window.MouseUp(s.EmptySpot, MouseButton.Left);
                Flush();
                Assert.Null(s.EditState);
                // ...and so does typing a lyric.
                Assert.Equal("hello", TypeLyric(s, s.Part.notes.Last(), "hello"));
            });
        }
    }
}
