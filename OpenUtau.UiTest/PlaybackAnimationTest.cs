using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using NAudio.Wave;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Audio;
using OpenUtau.Core;
using OpenUtau.Core.Render;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>2.1.582: phonemes on the notes and the modern playback animation.</summary>
    public class PlaybackAnimationTest {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        readonly ITestOutputHelper output;
        public PlaybackAnimationTest(ITestOutputHelper output) { this.output = output; }

        class AhSinger : USinger {
            public AhSinger() { found = true; loaded = true; }
            public override string Id => "ah-singer";
            public override string Name => "Ah";
            public override USingerType SingerType => USingerType.Classic;
            public override IList<USubbank> Subbanks => new USubbank[0];
            public override bool TryGetOto(string phoneme, out UOto oto) {
                oto = UOto.OfDummy(phoneme);
                return true;
            }
            public override bool TryGetMappedOto(string phoneme, int tone, out UOto oto) => TryGetOto(phoneme, out oto);
            public override bool TryGetMappedOto(string phoneme, int tone, string color, out UOto oto) => TryGetOto(phoneme, out oto);
        }

        /// <summary>Audio output that is at whatever time the test says.</summary>
        class FakeOutput : IAudioOutput {
            public double Ms;
            public PlaybackState PlaybackState { get; set; } = PlaybackState.Playing;
            public int DeviceNumber => 0;
            public void SelectDevice(Guid guid, int deviceNumber) { }
            public void Init(ISampleProvider sampleProvider) { }
            public void Pause() => PlaybackState = PlaybackState.Paused;
            public void Play() => PlaybackState = PlaybackState.Playing;
            public void Stop() => PlaybackState = PlaybackState.Stopped;
            public long GetPosition() => (long)(Ms * 44.1) * sizeof(float);
            public List<AudioOutputDevice> GetOutputDevices() => new List<AudioOutputDevice>();
        }

        static NotesViewModel? animated;

        static void Flush(int frames = 4) {
            for (int i = 0; i < frames; i++) {
                // The headless render loop does not always run the piano roll's frame callback.
                animated?.PlaybackAnimationStep(16);
                HeadlessUi.Flush();
                System.Threading.Thread.Sleep(15);
            }
        }

        static void Song(UProject project, UVoicePart part, int repeat) {
            var melody = new[] { (60, 480, "te", "t", "e"), (62, 240, "ru", "r", "u"), (64, 240, "no", "n", "o"), (64, 480, "ni", "n", "i"),
                (67, 240, "ho", "h", "o"), (65, 240, "da", "d", "a"), (69, 960, "sha", "sh", "a"), (62, 480, "re", "r", "e"), (60, 120, "te", "t", "e"), (60, 120, "ki", "k", "i") };
            int position = 480;
            var phonemes = new List<UPhoneme>();
            for (int r = 0; r < repeat; r++) {
                foreach (var (tone, duration, lyric, consonant, vowel) in melody) {
                    var note = project.CreateNote(tone, position, duration);
                    note.lyric = lyric;
                    if (duration == 960) {
                        note.vibrato.length = 60;
                    }
                    part.notes.Add(note);
                    phonemes.Add(new UPhoneme { rawPosition = position - 50, rawPhoneme = "ja/" + consonant, index = 0, Parent = note });
                    phonemes.Add(new UPhoneme { rawPosition = position, rawPhoneme = "ja/" + vowel, index = 1, Parent = note });
                    position += duration;
                }
                position += 480;
            }
            part.Duration = position + 1920;
            part.phonemes.Clear();
            part.phonemes.AddRange(phonemes);
            var track = project.tracks[part.trackNo];
            track.Singer = new AhSinger();
            track.RendererSettings = new URenderSettings { renderer = Renderers.WORLDLINE_R };
            track.RendererSettings.Validate(track);
            // The phonemes are set by hand, so validate without the phonemizer.
            part.Validate(new ValidateOptions { SkipPhonemizer = true }, project, track);
            part.WaitForPhrases();
            var phrases = RenderPhrase.FromPart(project, track, part);
            part.renderPhrases.Clear();
            part.renderPhrases.AddRange(phrases);
            Assert.All(part.phonemes, p => Assert.False(p.Error, p.ErrorException?.ToString()));
            Assert.NotEmpty(part.renderPhrases);
        }

        void WithSong(int repeat, Action<Window, PianoRoll, FakeOutput> test) {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var prefs = Preferences.Default;
                var saved = (prefs.NotePhonemes, prefs.PlaybackAnimation, prefs.DimSungNotes, prefs.PianoKeyStyle, prefs.PlaybackAutoScroll,
                    prefs.ReduceAnimations, prefs.ShowPianoKeyNames, prefs.ThemeName, prefs.ShowPlaybackNoteHighlight);
                var manager = PlaybackManager.Inst;
                var oldOutput = manager.AudioOutput;
                var audio = new FakeOutput();
                var main = new MainWindow { Width = 1280, Height = 800 };
                Window? host = null;
                try {
                    main.Show();
                    main.InitProject();
                    HeadlessUi.Flush();
                    prefs.PlaybackAutoScroll = 0;
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    var project = DocManager.Inst.Project;
                    var part = new UVoicePart() { trackNo = 0, position = 0, name = "Test" };
                    project.parts.Add(part);
                    Song(project, part, repeat);
                    var pianoRoll = new PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = ((MainWindowViewModel)main.DataContext!).PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 800, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                    Flush();
                    pianoRoll.ViewModel.NotesViewModel.TrackOffset = 12 * 11 - 78;
                    pianoRoll.ViewModel.NotesViewModel.TickWidth = 0.25;
                    pianoRoll.ViewModel.NotesViewModel.TickOffset = 0;
                    Flush();
                    manager.AudioOutput = audio;
                    animated = pianoRoll.ViewModel.NotesViewModel;
                    test(host, pianoRoll, audio);
                } finally {
                    animated = null;
                    SetPlaying(manager, false);
                    manager.AudioOutput = oldOutput;
                    (prefs.NotePhonemes, prefs.PlaybackAnimation, prefs.DimSungNotes, prefs.PianoKeyStyle, prefs.PlaybackAutoScroll,
                        prefs.ReduceAnimations, prefs.ShowPianoKeyNames, prefs.ThemeName, prefs.ShowPlaybackNoteHighlight) = saved;
                    App.App.SetTheme();
                    HeadlessUi.Flush();
                    host?.Close();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                }
            });
        }

        static void SetPlaying(PlaybackManager manager, bool playing) {
            typeof(PlaybackManager).GetProperty("PlayingMaster")!.SetValue(manager, playing);
            var mix = typeof(PlaybackManager).GetField("masterMix", Any)!;
            mix.SetValue(manager, playing
                ? Activator.CreateInstance(mix.FieldType, new WaveMix(new List<ISignalSource>()), double.PositiveInfinity)
                : null);
        }

        static void Menu(PianoRoll pianoRoll, string handler, object tag) => typeof(PianoRoll).GetMethod(handler, Any)!
            .Invoke(pianoRoll, new object[] { new MenuItem { Tag = tag.ToString() }, new RoutedEventArgs() });

        [Fact]
        public void PhonemesOnNotes() {
            WithSong(1, (window, pianoRoll, audio) => {
                var vm = pianoRoll.ViewModel;
                Assert.Equal(0, new Preferences.SerializablePreferences().NotePhonemes);
                Menu(pianoRoll, "OnMenuNotePhonemes", 0);
                Flush();
                HeadlessUi.SaveScreenshot(window, "phonemes-off");
                Menu(pianoRoll, "OnMenuNotePhonemes", 1);
                Flush();
                Assert.True(vm.NotePhonemes1);
                Assert.Equal(1, vm.AppearancePreferences.NotePhonemes);
                HeadlessUi.SaveScreenshot(window, "phonemes-above");
                vm.AppearancePreferences.NotePhonemes = 2;
                Flush();
                Assert.Equal(2, Preferences.Default.NotePhonemes);
                Assert.True(vm.NotePhonemes2);
                HeadlessUi.SaveScreenshot(window, "phonemes-below");
                vm.NotesViewModel.TickWidth /= 2.5;
                vm.NotesViewModel.TrackHeight = 16;
                Flush();
                HeadlessUi.SaveScreenshot(window, "phonemes-below-small");
            });
        }

        static List<NotePhonemeLabel> Labels(NotesViewModel notes) => NotePhonemeLabels.Get(notes, 0, 1e6);

        [Fact]
        public void PhonemesOnNotesSitAtTheNote() {
            WithSong(1, (window, pianoRoll, audio) => {
                var notes = pianoRoll.ViewModel.NotesViewModel;
                Menu(pianoRoll, "OnMenuNotePhonemes", 1);
                Flush();
                var before = Labels(notes);
                Assert.Equal(20, before.Count);
                foreach (var group in before.GroupBy(label => label.Note)) {
                    Assert.Equal(new[] { 0, 1 }, group.Select(label => label.Phoneme.index));
                    double noteX = notes.TickToneToPoint(group.Key.position, 0).X;
                    Assert.InRange(group.First().Position.X - noteX, 0, 6);
                    Assert.True(group.Last().Position.X > group.First().Bounds.Right);
                }
                // Their timing belongs to the phoneme view.
                foreach (var phoneme in notes.Part!.phonemes) {
                    phoneme.position += 30;
                }
                Assert.Equal(before.Select(l => l.Position), Labels(notes).Select(l => l.Position));
                foreach (var phoneme in notes.Part!.phonemes) {
                    phoneme.position -= 30;
                }
                // Zoomed out, what does not fit is left out instead of written over the next note.
                notes.TickWidth /= 4;
                Flush();
                var small = Labels(notes);
                Assert.InRange(small.Count, 1, 19);
                foreach (var row in small.GroupBy(label => label.Note.tone)) {
                    var sorted = row.OrderBy(label => label.Position.X).ToArray();
                    Assert.All(sorted.Zip(sorted.Skip(1)), pair => Assert.True(pair.First.Bounds.Right <= pair.Second.Position.X));
                }
                notes.TickWidth *= 4;
                // They go with the phoneme view, and the choice is kept.
                bool show = notes.ShowPhoneme;
                try {
                    notes.ShowPhoneme = false;
                    Flush();
                    Assert.Empty(Labels(notes));
                    Assert.Equal(1, Preferences.Default.NotePhonemes);
                    HeadlessUi.SaveScreenshot(window, "phonemes-view-off");
                    notes.ShowPhoneme = true;
                    Flush();
                    Assert.Equal(20, Labels(notes).Count);
                } finally {
                    notes.ShowPhoneme = show;
                }
            });
        }

        [Fact]
        public void PhonemesOfAWordAreOnTheNoteTheyAreSungOn() {
            var project = new UProject();
            var first = UNote.Create();
            var second = UNote.Create();
            (first.position, first.duration, second.position, second.duration) = (0, 480, 480, 480);
            (first.Next, second.Prev, second.Extends) = (second, first, first);
            // h eh l ow: the l is sung just before the second note.
            var word = new[] { -50, 0, 430, 480 }.Select((position, i) =>
                new UPhoneme { position = position, index = i, Parent = first }).ToArray();
            var length = typeof(UPhoneme).GetProperty("Duration")!;
            foreach (var (phoneme, duration) in word.Zip(new[] { 50, 430, 50, 480 })) {
                length.SetValue(phoneme, duration);
            }
            Assert.Equal(new[] { first, first, second, second }, word.Select(p => NotePhonemeLabels.SungOn(p, true)));
            Assert.Equal(new[] { first, first, first, second }, word.Select(p => NotePhonemeLabels.SungOn(p, false)));
            // One vowel held over both, and one vowel right after the other.
            length.SetValue(word[1], 960);
            Assert.Equal(first, NotePhonemeLabels.SungOn(word[1], true));
            length.SetValue(word[1], 480);
            Assert.Equal(first, NotePhonemeLabels.SungOn(word[1], true));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void PhonemesOnNotesAreEditedByDoubleClick(int tool) {
            WithSong(1, (window, pianoRoll, audio) => {
                var vm = pianoRoll.ViewModel;
                var notes = vm.NotesViewModel;
                Menu(pianoRoll, "OnMenuNotePhonemes", 1);
                int oldTool = vm.ToolIndex;
                try {
                    vm.ToolIndex = tool;
                    Flush();
                    var canvas = pianoRoll.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "NotesCanvas");
                    var box = pianoRoll.GetVisualDescendants().OfType<LyricBox>().First();
                    object? Get(string name) => box.DataContext!.GetType().GetProperty(name)!.GetValue(box.DataContext);
                    var label = Labels(notes).First(l => l.Note.lyric == "ho" && l.Phoneme.index == 1);
                    var note = label.Note;
                    var point = canvas.TranslatePoint(label.Bounds.Center, window)!.Value;
                    int count = notes.Part!.notes.Count;
                    int pitchPoints = notes.Part.notes.Sum(n => n.pitch.data.Count);
                    window.MouseMove(point);
                    for (int i = 0; i < 2; i++) {
                        window.MouseDown(point, MouseButton.Left);
                        window.MouseUp(point, MouseButton.Left);
                        if (i == 0) {
                            Assert.False((bool)Get("IsVisible")!);
                        }
                    }
                    HeadlessUi.Flush();
                    Assert.True((bool)Get("IsVisible")!);
                    Assert.True((bool)Get("IsAliasBox")!);
                    Assert.Equal("ja/o", Get("Text"));
                    HeadlessUi.SaveScreenshot(window, "phonemes-edit-" + tool);
                    box.DataContext!.GetType().GetProperty("Text")!.SetValue(box.DataContext, "ja/u");
                    box.EndEdit(true);
                    Assert.Equal(count, notes.Part.notes.Count);
                    Assert.Equal(pitchPoints, notes.Part.notes.Sum(n => n.pitch.data.Count));
                    Assert.Equal("ja/u", note.phonemeOverrides.Single(o => o.index == 1).phoneme);
                    DocManager.Inst.Undo();
                    Assert.DoesNotContain(note.phonemeOverrides, o => o.phoneme != null);
                } finally {
                    vm.ToolIndex = oldTool;
                }
            });
        }

        [Fact]
        public void ModernPlaybackAnimation() {
            WithSong(1, (window, pianoRoll, audio) => {
                var vm = pianoRoll.ViewModel;
                var notes = vm.NotesViewModel;
                Assert.Equal(0, new Preferences.SerializablePreferences().PlaybackAnimation);
                Menu(pianoRoll, "OnMenuNotePhonemes", 1);
                Menu(pianoRoll, "OnMenuPianoKeyStyle", 1);
                var project = DocManager.Inst.Project;
                var ni = notes.Part!.notes.First(n => n.lyric == "ni");
                audio.Ms = ni.PositionMs + 200;

                // Legacy: nothing of it.
                Menu(pianoRoll, "OnMenuPlaybackAnimation", 0);
                SetPlaying(PlaybackManager.Inst, true);
                Flush(20);
                Assert.False(notes.PlaybackFrame.IsActive);
                Assert.Null(notes.PlayingTone);
                HeadlessUi.SaveScreenshot(window, "playback-legacy");

                Menu(pianoRoll, "OnMenuPlaybackAnimation", 1);
                Flush(20);
                Assert.True(notes.PlaybackFrame.IsActive);
                Assert.Equal(1, notes.PlaybackFrame.Amount);
                Assert.InRange(notes.PlaybackFrame.Tick, ni.position + 150, ni.position + 250);
                Assert.Equal(ni.tone, notes.PlayingTone);
                var frame = notes.PlaybackFrame;
                var before = ni.Prev;
                Assert.Equal(1, frame.GetLight(ni, audio.Ms));
                Assert.Equal(1, frame.GetSungOpacity(ni, audio.Ms));
                Assert.InRange(frame.GetLight(before, audio.Ms), 0.01, 0.99);
                Assert.InRange(frame.GetSungOpacity(before, audio.Ms), 0.5, 0.9);
                Assert.Equal(0.4, frame.GetSungOpacity(notes.Part.notes.First(), audio.Ms), 3);
                Assert.Equal(0, frame.GetLight(ni.Next, audio.Ms));
                HeadlessUi.SaveScreenshot(window, "playback-modern");
                foreach (var ms in new[] { 400, 700, 1300 }) {
                    audio.Ms = ni.PositionMs + ms;
                    Flush(6);
                    HeadlessUi.SaveScreenshot(window, $"playback-modern-{ms}");
                }
                Menu(pianoRoll, "OnMenuDimSungNotes", "");
                Flush(6);
                Assert.Equal(1, notes.PlaybackFrame.GetSungOpacity(notes.Part.notes.First(), audio.Ms));
                HeadlessUi.SaveScreenshot(window, "playback-modern-no-dim");
                Menu(pianoRoll, "OnMenuDimSungNotes", "");
                foreach (var theme in new[] { "Light", "OriginalLight", "OriginalDark" }) {
                    Preferences.Default.ThemeName = theme;
                    App.App.SetTheme();
                    Flush(6);
                    HeadlessUi.SaveScreenshot(window, "playback-modern-" + theme);
                }
                Preferences.Default.ThemeName = "Dark";
                App.App.SetTheme();
                Menu(pianoRoll, "OnMenuPianoKeyStyle", 0);
                Flush(6);
                HeadlessUi.SaveScreenshot(window, "playback-modern-legacy-keys");

                // Jumping back: the notes ahead are as new.
                audio.Ms = ni.PositionMs + 10;
                Flush(4);
                Assert.Equal(1, notes.PlaybackFrame.GetSungOpacity(ni.Next.Next, audio.Ms));

                // Stopped: everything is back to normal.
                SetPlaying(PlaybackManager.Inst, false);
                Flush(30);
                Assert.False(notes.PlaybackFrame.IsActive);
                Assert.Null(notes.PlayingTone);
                Assert.Equal(1, notes.PlaybackFrame.PitchOpacity);
                HeadlessUi.SaveScreenshot(window, "playback-modern-stopped");
            });
        }

        [Fact]
        public void BigProjectFrameTime() {
            WithSong(200, (window, pianoRoll, audio) => {
                var notes = pianoRoll.ViewModel.NotesViewModel;
                Preferences.Default.PlaybackAutoScroll = 1;
                Menu(pianoRoll, "OnMenuNotePhonemes", 1);
                double ms = 100000;
                double Measure(int animation) {
                    Menu(pianoRoll, "OnMenuPlaybackAnimation", animation);
                    SetPlaying(PlaybackManager.Inst, true);
                    audio.Ms = ms;
                    Flush(20);
                    double from = notes.TickOffset;
                    var watch = Stopwatch.StartNew();
                    const int Frames = 60;
                    for (int i = 0; i < Frames; i++) {
                        audio.Ms = ms += 16.7;
                        notes.PlaybackAnimationStep(16.7);
                        notes.SmoothScrollStep(16.7);
                        HeadlessUi.Flush();
                    }
                    output.WriteLine($"scrolled {notes.TickOffset - from:0} ticks");
                    return watch.Elapsed.TotalMilliseconds / Frames;
                }
                Measure(1);
                double legacy = Measure(0);
                double modern = Measure(1);
                output.WriteLine($"{notes.Part!.notes.Count} notes, per frame: legacy {legacy:0.0} ms, modern {modern:0.0} ms");
                HeadlessUi.SaveScreenshot(window, "playback-modern-big");
            });
        }

        [Fact]
        public void NoteNamesOnModernKeys() {
            WithSong(1, (window, pianoRoll, audio) => {
                var vm = pianoRoll.ViewModel;
                Assert.True(new Preferences.SerializablePreferences().ShowPianoKeyNames);
                Preferences.Default.ShowPianoKeyNames = true;
                Menu(pianoRoll, "OnMenuPianoKeyStyle", 1);
                Menu(pianoRoll, "OnMenuShowPianoKeyNames", "");
                Flush();
                Assert.False(vm.ShowPianoKeyNames);
                Assert.False(vm.AppearancePreferences.ShowPianoKeyNames);
                HeadlessUi.SaveScreenshot(window, "key-names-off");
                foreach (var pane in new Control[] { new AppearancePreferencesPane(), new PreferencesAppearancePane() }) {
                    pane.DataContext = vm.AppearancePreferences;
                    var paneWindow = new Window { Width = 420, Height = 1700, Content = pane };
                    paneWindow.Show();
                    Flush();
                    HeadlessUi.SaveScreenshot(paneWindow, "options-" + pane.GetType().Name);
                    paneWindow.Close();
                }
                vm.AppearancePreferences.ShowPianoKeyNames = true;
                Assert.True(Preferences.Default.ShowPianoKeyNames);
            });
        }

        [Fact]
        public void DockedPianoRollHasNoProgressLineOfItsOwn() {
            WithSong(1, (window, pianoRoll, audio) => {
                bool detached = Preferences.Default.DetachPianoRoll;
                try {
                    var panel = pianoRoll.GetVisualDescendants().OfType<RenderProgressPanel>().Single();
                    Preferences.Default.DetachPianoRoll = false;
                    pianoRoll.ViewModel.PianoRollFullscreen = true;
                    pianoRoll.ViewModel.RaisePropertyChanged("PianoRollDetached");
                    Flush();
                    Assert.False(panel.IsVisible);
                    Preferences.Default.DetachPianoRoll = true;
                    pianoRoll.ViewModel.RaisePropertyChanged("PianoRollDetached");
                    Flush();
                    Assert.True(panel.IsVisible);
                } finally {
                    Preferences.Default.DetachPianoRoll = detached;
                }
            });
        }
    }

    static class PartExtensions {
        public static void WaitForPhrases(this UVoicePart part) => typeof(UVoicePart)
            .GetMethod("WaitPhraseSource", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(part, new object[] { TimeSpan.FromSeconds(10) });
    }
}
