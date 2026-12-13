using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using OpenUtau.App.Controls;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.Util;
using SkiaSharp;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>LEO: the singer catalog on the welcome page. All singers here are made up.</summary>
    public class LeoSingerCatalogTest {
        static readonly (string id, string name, string version, string type, bool picture)[] Made = {
            ("aoi", "Aoi Lumen", "2.0", "utau", true),
            ("echo", "Echo", "4.0", "utau", true),
            ("hana", "Hana Ito", "3.1", "diffsinger", true),
            ("kumo", "Kumo", "", "utau", false),
            ("leaf", "Leaf", "", "utau", true),
            ("maro", "Maro", "1.3", "enunu", true),
            ("mira", "Mira", "1.4", "diffsinger", true),
            ("nova", "Nova", "Ver.0.9", "diffsinger", false),
            ("rin", "Rin Asa With A Really Long Name", "2.5", "utau", true),
            ("sora", "Sora Vale", "1.0", "enunu", true),
            ("tsuki", "Tsuki", "1.1", "diffsinger", true),
            ("yuki", "Yuki", "1.2", "utau", true),
        };

        static Point CenterOf(Control c, TopLevel top) =>
            c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), top)!.Value;

        static void Settle() {
            for (int i = 0; i < 12; i++) {
                HeadlessUi.Flush();
                Thread.Sleep(25);
            }
        }

        static void Click(Control c, TopLevel top) {
            var p = CenterOf(c, top);
            top.MouseMove(p);
            top.MouseDown(p, MouseButton.Left);
            top.MouseUp(p, MouseButton.Left);
            Settle();
        }

        static void Paint(string file, int seed) {
            using var bitmap = new SKBitmap(200, 200);
            using (var canvas = new SKCanvas(bitmap)) {
                using var back = new SKPaint {
                    Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 200),
                        new[] { SKColor.FromHsl(seed * 47 % 360, 50, 50), SKColor.FromHsl(seed * 47 % 360, 45, 24) },
                        SKShaderTileMode.Clamp),
                };
                canvas.DrawRect(0, 0, 200, 200, back);
                using var paint = new SKPaint { Color = SKColor.FromHsl(seed * 47 % 360, 60, 78), IsAntialias = true };
                canvas.DrawCircle(100, 82, 38, paint);
                canvas.DrawCircle(100, 210, 84, paint);
            }
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(file, data.ToArray());
        }

        static string MakeSingers() {
            var root = Path.Combine(Path.GetTempPath(), "leo-catalog-test-" + Guid.NewGuid().ToString("N"));
            for (int i = 0; i < Made.Length; i++) {
                var (id, name, version, type, picture) = Made[i];
                var dir = Directory.CreateDirectory(Path.Combine(root, id)).FullName;
                var txt = $"name={name}\r\n" + (version.Length > 0 ? $"version={version}\r\n" : "");
                if (picture) {
                    Paint(Path.Combine(dir, "icon.png"), i + 1);
                    txt += "image=icon.png\r\n";
                }
                File.WriteAllText(Path.Combine(dir, "character.txt"), txt);
                if (type == "diffsinger") {
                    File.WriteAllText(Path.Combine(dir, "dsconfig.yaml"), "phonemes: phonemes.txt\n");
                    File.WriteAllText(Path.Combine(dir, "phonemes.txt"), "SP\na\n");
                }
                File.WriteAllText(Path.Combine(dir, "character.yaml"), $"singer_type: {type}\n");
            }
            return root;
        }

        static void Wait(System.Threading.Tasks.Task task) {
            for (int i = 0; i < 400 && !task.IsCompleted; i++) {
                HeadlessUi.Flush();
                Thread.Sleep(25);
            }
            task.GetAwaiter().GetResult();
        }

        static List<Control> CardsOf(SingerCatalog catalog) => catalog.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("catalogItem") && b.IsEffectivelyVisible)
            .Cast<Control>().ToList();

        static string NameOf(Control card) => ((SingerCatalogItemViewModel)card.DataContext!).Name;

        static void WithWelcomePage(int width, int height, Action<MainWindow, SingerCatalog, string> test, params string[] recentFiles) {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                // As in Program: character.txt files are Shift-JIS.
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                var prefs = Preferences.Default;
                var before = (prefs.AdditionalSingerPath, prefs.SingerCatalogDesign, prefs.SingerCatalogHidden,
                    prefs.RecentSingers, prefs.FavoriteSingers, prefs.RecentFiles);
                prefs.AdditionalSingerPath = string.Empty;
                prefs.SingerCatalogDesign = 1;
                prefs.SingerCatalogHidden = new List<string>();
                prefs.RecentSingers = new List<string> { "mira", "sora" };
                prefs.FavoriteSingers = new List<string> { "yuki" };
                prefs.RecentFiles = recentFiles.ToList();
                SingerManager.Inst.SearchAllSingers();
                var root = MakeSingers();
                var main = new MainWindow { Width = width, Height = height };
                try {
                    main.Show();
                    main.InitProject();
                    Settle();
                    HeadlessUi.Errors.Clear();
                    test(main, main.GetVisualDescendants().OfType<SingerCatalog>().Single(), root);
                    var errors = HeadlessUi.Errors.Snapshot();
                    Assert.True(errors.Count == 0, "Errors reported:\n" + string.Join("\n", errors));
                } finally {
                    (prefs.AdditionalSingerPath, prefs.SingerCatalogDesign, prefs.SingerCatalogHidden,
                        prefs.RecentSingers, prefs.FavoriteSingers, prefs.RecentFiles) = before;
                    Preferences.Save();
                    DocManager.Inst.ExecuteCmd(new LoadProjectNotification(Core.Format.Ustx.Create()));
                    SingerManager.Inst.SearchAllSingers();
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(main);
                    try {
                        Directory.Delete(root, true);
                    } catch (IOException) { }
                }
            });
        }

        static void AddSingers(MainWindow main, string root) {
            var added = ((MainWindowViewModel)main.DataContext!).UseSingerFolderAsync(root);
            Wait(added);
            Assert.True(added.Result);
            Settle();
        }

        [Fact]
        public void FreshDownloadSaysHowToGetSingers() {
            WithWelcomePage(1280, 720, (main, catalog, root) => {
                Assert.Empty(SingerManager.Inst.Singers);
                var install = catalog.FindControl<Button>("InstallButton")!;
                var folder = catalog.FindControl<Button>("FolderButton")!;
                Assert.True(install.IsEffectivelyVisible && folder.IsEffectivelyVisible);
                Assert.False(catalog.FindControl<TextBox>("SearchBox")!.IsEffectivelyVisible);
                Assert.False(catalog.FindControl<Button>("CardsButton")!.IsEffectivelyVisible);
                HeadlessUi.SaveScreenshot(main, "leo-catalog-empty");

                // A folder without singers changes nothing.
                var vm = (MainWindowViewModel)main.DataContext!;
                var none = Path.Combine(root, "..", "leo-catalog-none-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(none);
                var tried = vm.UseSingerFolderAsync(none);
                Wait(tried);
                Directory.Delete(none);
                Assert.False(tried.Result);
                Assert.Equal(string.Empty, Preferences.Default.AdditionalSingerPath);

                // Picking one singer's own folder finds all of them; the catalog fills in right away.
                var picked = vm.UseSingerFolderAsync(Path.Combine(root, "mira"));
                Wait(picked);
                Settle();
                Assert.True(picked.Result);
                Assert.Equal(root, Preferences.Default.AdditionalSingerPath);
                Assert.False(install.IsEffectivelyVisible);
                Assert.Equal(Made.Length, CardsOf(catalog).Count);
            });
        }

        [Theory]
        [InlineData(1280, 720)]
        [InlineData(1536, 816)]
        public void ThreeDesigns(int width, int height) {
            WithWelcomePage(width, height, (main, catalog, root) => {
                AddSingers(main, root);
                var vm = (SingerCatalogViewModel)catalog.DataContext!;
                // Favourite, then recently used, then A to Z.
                var cards = CardsOf(catalog);
                Assert.Equal(new[] { "Yuki", "Mira", "Sora Vale", "Aoi Lumen", "Echo" }, cards.Take(5).Select(NameOf));
                Assert.True(cards.Select(c => c.TranslatePoint(default, catalog)!.Value.Y).Distinct().Count() > 1);
                Assert.True(cards.Count(c => c.TranslatePoint(default, catalog)!.Value.Y ==
                    cards[0].TranslatePoint(default, catalog)!.Value.Y) >= 4, "cards stand side by side");
                var picture = cards[0].GetVisualDescendants().OfType<SquareDecorator>().Single();
                Assert.Equal(picture.Bounds.Width, picture.Bounds.Height, 1);
                // Nothing is cut off.
                Assert.All(cards, c => Assert.True(c.Bounds.Height > picture.Bounds.Height + 40));
                var image = cards[0].GetVisualDescendants().OfType<Image>().Single();
                Assert.True(image.IsEffectivelyVisible && image.Source != null);
                Assert.Equal(picture.Bounds.Width, image.Bounds.Width, 1);
                var texts = cards.SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>())
                    .Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                Assert.Contains("v1.2", texts);
                Assert.Contains("Ver.0.9", texts);
                Assert.Contains("K", texts); // Kumo has no picture.
                main.MouseMove(CenterOf(cards[1], main));
                Settle();
                HeadlessUi.SaveScreenshot(main, $"leo-catalog-cards-{width}");

                Click(catalog.FindControl<Button>("ListButton")!, main);
                cards = CardsOf(catalog);
                Assert.Equal(Made.Length, cards.Count);
                Assert.Single(cards.Select(c => c.TranslatePoint(default, catalog)!.Value.X).Distinct());
                Assert.Equal(0, Preferences.Default.SingerCatalogDesign);
                Assert.All(cards, c => Assert.True(c.Bounds.Height > 44));
                HeadlessUi.SaveScreenshot(main, $"leo-catalog-list-{width}");

                Click(catalog.FindControl<Button>("FeaturedButton")!, main);
                Assert.Equal("Mira", vm.Featured!.Name);
                cards = CardsOf(catalog);
                Assert.Equal(Made.Length - 1, cards.Count);
                Assert.DoesNotContain("Mira", cards.Select(NameOf));
                HeadlessUi.SaveScreenshot(main, $"leo-catalog-featured-{width}");

                // A search looks through all of them.
                vm.SearchText = "mi";
                Settle();
                Assert.Null(vm.Featured);
                Assert.Equal(new[] { "Mira" }, CardsOf(catalog).Select(NameOf));
                vm.SearchText = "nothing like this";
                Settle();
                Assert.True(vm.NothingToShow);
                vm.SearchText = "";
                Click(catalog.FindControl<Button>("CardsButton")!, main);
                Assert.Equal(1, Preferences.Default.SingerCatalogDesign);

                // Type filter.
                var chip = catalog.GetVisualDescendants().OfType<Button>()
                    .Single(b => b.Classes.Contains("catalogChip") && b.Content as string == "DiffSinger");
                Click(chip, main);
                Assert.Equal(4, CardsOf(catalog).Count);
                vm.ToggleTypeFilter(null);
                Settle();

                // Hide one, then bring it back.
                vm.SetHidden(vm.Items.First(i => i.Name == "Echo"), true);
                Settle();
                Assert.DoesNotContain("Echo", CardsOf(catalog).Select(NameOf));
                Assert.Equal("11", vm.CountLabel);
                var hidden = catalog.FindControl<Button>("HiddenChip")!;
                Assert.True(hidden.IsEffectivelyVisible);
                Click(hidden, main);
                Assert.Contains("Echo", CardsOf(catalog).Select(NameOf));
                Assert.Equal(5, catalog.BuildMenu(vm.Items.First(i => i.Name == "Echo")).Count);
                HeadlessUi.SaveScreenshot(main, $"leo-catalog-hidden-{width}");
                vm.SetHidden(vm.Items.First(i => i.Name == "Echo"), false);
                Settle();
                Assert.False(hidden.IsEffectivelyVisible);
                Assert.Equal(Made.Length, CardsOf(catalog).Count);
            });
        }

        [Fact]
        public void ClickStartsAProjectWithTheSingerButTheStarDoesNot() {
            WithWelcomePage(1280, 720, (main, catalog, root) => {
                AddSingers(main, root);
                var vm = (MainWindowViewModel)main.DataContext!;
                var aoi = CardsOf(catalog).First(c => NameOf(c) == "Aoi Lumen");
                var star = aoi.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("star"));
                Click(star, main);
                Assert.Equal(0, vm.Page);
                Assert.Contains("aoi", Preferences.Default.FavoriteSingers);
                Assert.Equal("Aoi Lumen", NameOf(CardsOf(catalog)[0]));

                // The File menu works here for what makes sense without a project.
                var file = main.GetVisualDescendants().OfType<MenuItem>()
                    .First(m => m.Header as string == main.FindResource("menu.file") as string);
                Assert.True(file.IsEffectivelyEnabled);
                bool Enabled(string key) => file.Items.OfType<MenuItem>()
                    .First(m => m.Header as string == main.FindResource(key) as string).IsEnabled;
                Assert.True(Enabled("menu.file.newfromtemplate"));
                Assert.False(Enabled("menu.file.save"));

                Click(CardsOf(catalog).First(c => NameOf(c) == "Echo"), main);
                Assert.Equal(1, vm.Page);
                Assert.Equal("echo", DocManager.Inst.Project.tracks[0].Singer.Id);
                Assert.Equal("echo", Preferences.Default.RecentSingers[0]);
                Assert.True(Enabled("menu.file.save"));
                HeadlessUi.SaveScreenshot(main, "leo-catalog-project");
            });
        }

        /// <summary>Makes the README screenshots (ui-screenshots/readme-catalog-*.png): only made-up singers and songs.</summary>
        [Fact]
        public void MakeReadmeScreenshots() {
            WithWelcomePage(1280, 720, (main, catalog, root) => {
                var theme = Preferences.Default.ThemeName;
                try {
                    Preferences.Default.ThemeName = "TwilightDark";
                    App.App.SetTheme();
                    Settle();
                    HeadlessUi.SaveScreenshot(main, "readme-catalog-empty");
                    Directory.Delete(Path.Combine(root, "rin"), true);
                    AddSingers(main, root);
                    Assert.Equal(Made.Length - 1, CardsOf(catalog).Count);
                    main.MouseMove(new Point(300, 600));
                    Settle();
                    HeadlessUi.SaveScreenshot(main, "readme-catalog-cards");
                    Click(catalog.FindControl<Button>("ListButton")!, main);
                    main.MouseMove(new Point(300, 600));
                    Settle();
                    HeadlessUi.SaveScreenshot(main, "readme-catalog-list");
                    Click(catalog.FindControl<Button>("FeaturedButton")!, main);
                    main.MouseMove(new Point(300, 600));
                    Settle();
                    HeadlessUi.SaveScreenshot(main, "readme-catalog-featured");
                } finally {
                    Preferences.Default.ThemeName = theme;
                    App.App.SetTheme();
                    HeadlessUi.Flush();
                }
            }, @"D:\Songs\Starlight.ustx", @"D:\Songs\Morning Sun.ustx", @"D:\Songs\City Lights.ustx",
                @"D:\Songs\Demo\First Song.ustx", @"D:\Songs\Demo\Harmony.ustx");
        }
    }
}
