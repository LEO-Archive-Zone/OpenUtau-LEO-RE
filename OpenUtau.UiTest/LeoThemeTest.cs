using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Colors;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// OpenUtau-LEO's own themes: Twilight Dark (the default) and Twilight Light.
    /// Lunai Dark and Light stay selectable.
    /// </summary>
    public class LeoThemeTest {
        [Fact]
        public void TwilightThemesAreBuiltInAndTwilightDarkIsTheDefault() {
            HeadlessUi.Run(() => {
                Assert.Equal("TwilightDark", new Preferences.SerializablePreferences().ThemeName);
                Assert.Equal(new[] { "TwilightDark", "TwilightLight", "MiamiNeonClub", "NeonSunsetNevada", "FloridaGreenCity", "Light", "Dark" },
                    BuiltInThemeLoader.BaseThemeNames);
                Assert.True(BuiltInThemeLoader.IsBuiltInTheme("TwilightDark"));
                Assert.True(BuiltInThemeLoader.IsBuiltInTheme("TwilightLight"));
                Assert.True(BuiltInThemeLoader.CreateTwilightDark().IsDarkMode);
                Assert.False(BuiltInThemeLoader.CreateTwilightLight().IsDarkMode);
                // A new custom theme can start from a twilight theme.
                Assert.Equal("#0E0F12", BuiltInThemeLoader.CreateFromBuiltIn("TwilightDark", "Mine").WorkspaceCanvasColor);
                // Every color in both themes is a real color.
                foreach (var yaml in new[] { BuiltInThemeLoader.CreateTwilightDark(), BuiltInThemeLoader.CreateTwilightLight(),
                        BuiltInThemeLoader.CreateMiamiNeonClub(), BuiltInThemeLoader.CreateNeonSunsetNevada(), BuiltInThemeLoader.CreateFloridaGreenCity() }) {
                    foreach (var field in typeof(ThemeYaml).GetFields().Where(f => f.FieldType == typeof(string)
                            && f.Name != nameof(ThemeYaml.Name) && f.Name != nameof(ThemeYaml.Author))) {
                        var value = (string)field.GetValue(yaml)!;
                        Assert.True(Color.TryParse(value, out _), $"{yaml.Name}.{field.Name} = {value}");
                    }
                }
                var names = BuiltInThemeLoader.BaseThemeNames
                    .Select(n => ThemePickerItemViewModel.FromThemeName(n).DisplayName).ToArray();
                Assert.Equal(new[] { "Twilight Dark", "Twilight Light", "Miami Neon Club", "Neon Sunset Nevada", "Florida Green City", "Lunai Light", "Lunai Dark" }, names);
                Assert.True(BuiltInThemeLoader.CreateMiamiNeonClub().IsDarkMode);
                Assert.True(BuiltInThemeLoader.CreateNeonSunsetNevada().IsDarkMode);
                Assert.False(BuiltInThemeLoader.CreateFloridaGreenCity().IsDarkMode);
                Assert.Equal("#FF2E88", BuiltInThemeLoader.CreateFromBuiltIn("MiamiNeonClub", "Mine").AccentColor2);
                Assert.Equal("Mine", BuiltInThemeLoader.CreateFromBuiltIn("MiamiNeonClub", "Mine").Name);
            });
        }

        [Fact]
        public void TwilightThemesApplyToTheApp() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                HeadlessUi.Errors.Clear();
                var prefs = Preferences.Default;
                var oldTheme = prefs.ThemeName;
                var main = new MainWindow { Width = 1280, Height = 800 };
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
                    for (int i = 0; i < 2; i++) {
                        vm.TracksViewModel.AddTrack();
                    }
                    var project = DocManager.Inst.Project;
                    var part = new UVoicePart() { trackNo = 0, position = 0, name = "Test", Duration = 1920 * 2 };
                    DocManager.Inst.StartUndoGroup("test");
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(project, part));
                    for (int i = 0; i < 4; i++) {
                        var note = project.CreateNote(62 + i * 2, i * 480, 480);
                        note.lyric = "la";
                        DocManager.Inst.ExecuteCmd(new AddNoteCommand(part, note));
                    }
                    DocManager.Inst.EndUndoGroup();
                    HeadlessUi.Flush();

                    var pianoRoll = new App.Controls.PianoRoll(new PianoRollViewModel());
                    pianoRoll.ViewModel.PlaybackViewModel = vm.PlaybackViewModel;
                    host = new Window { Width = 1280, Height = 800, Content = pianoRoll };
                    host.Show();
                    HeadlessUi.Flush();
                    DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                    HeadlessUi.Flush();

                    foreach (var (theme, canvas, dark) in new[] {
                            ("TwilightDark", "#0E0F12", true), ("TwilightLight", "#ECE9F6", false),
                            ("MiamiNeonClub", "#0C0A1C", true), ("NeonSunsetNevada", "#120B10", true), ("FloridaGreenCity", "#FCE4EF", false),
                            // Lunai's own themes still work.
                            ("Dark", "#141414", true), ("Light", "#E4E4E8", false) }) {
                        prefs.ThemeName = theme;
                        // The neon themes are shown with neon track colors, as a user would pick them.
                        var neon = theme is "MiamiNeonClub" or "NeonSunsetNevada" or "FloridaGreenCity";
                        var colors = neon ? new[] { "Hot Pink", "Aqua", "Sunset Orange" }
                            : new[] { "Midnight Blue", "Twilight Violet", "Orchid" };
                        DocManager.Inst.StartUndoGroup("test");
                        for (int i = 0; i < 3; i++) {
                            DocManager.Inst.ExecuteCmd(new ChangeTrackColorCommand(project, project.tracks[i], colors[i]));
                        }
                        DocManager.Inst.EndUndoGroup();
                        DocManager.Inst.ExecuteCmd(new LoadPartNotification(part, project, 0));
                        App.App.SetTheme();
                        System.Threading.Thread.Sleep(200);
                        HeadlessUi.Flush();
                        var app = Application.Current!;
                        Assert.Equal(dark ? ThemeVariant.Dark : ThemeVariant.Light, app.RequestedThemeVariant);
                        Assert.True(app.TryGetResource("WorkspaceCanvasColor", app.ActualThemeVariant, out var value));
                        Assert.Equal(Color.Parse(canvas), (Color)value!);
                        Assert.True(HeadlessUi.CountRenderedColors(main) > 10, $"{theme}: the window looks blank");
                        HeadlessUi.SaveScreenshot(main, $"leo-theme-{theme}-tracks");
                        HeadlessUi.SaveScreenshot(host, $"leo-theme-{theme}-pianoroll");
                    }
                    // (The piano roll hosted alone, as in PianoRollEditTest, reports binding
                    // errors that have nothing to do with themes, so errors are only checked for theme loading.)
                    var errors = HeadlessUi.Errors.Snapshot().Where(e => e.Contains("theme", System.StringComparison.OrdinalIgnoreCase)).ToList();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    prefs.ThemeName = oldTheme;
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
