using System.Linq;
using Avalonia.Controls;
using Avalonia.VisualTree;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;
using Xunit;

namespace OpenUtau.UiTest {
    /// <summary>
    /// OpenUtau-LEO: its own name, logo and loading screen; no Singer Hub; problems go to its own GitHub page.
    /// </summary>
    public class LeoBrandTest {
        [Fact]
        public void LoadingScreenShowsTheLeoLogo() {
            HeadlessUi.Run(() => {
                // Headless there are no screens, so the splash never starts loading: only its look is shown.
                var splash = new SplashWindow();
                try {
                    splash.Show();
                    HeadlessUi.Flush();
                    Assert.True(splash.FindControl<Image>("LogoTypeDark")!.IsVisible);
                    Assert.False(splash.FindControl<Image>("LogoTypeLight")!.IsVisible);
                    Assert.True(HeadlessUi.CountRenderedColors(splash) > 10, "The loading screen looks blank");
                    // Regulus Edition: the tagline image and a twinkling star field.
                    Assert.True(splash.FindControl<Image>("EditionTagline")!.Source != null);
                    var stars = splash.FindControl<Canvas>("StarField")!;
                    Assert.True(stars.Children.Count > 50, $"only {stars.Children.Count} stars");
                    var first = stars.Children[0].Opacity;
                    System.Threading.Thread.Sleep(700);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    HeadlessUi.Flush();
                    Assert.True(stars.Children.Any(c => c.Opacity != first), "the stars do not twinkle");
                    HeadlessUi.SaveScreenshot(splash, "leo-splash");
                } finally {
                    splash.Close();
                    splash.Dispose();
                }
            });
        }

        [Fact]
        public void NameWelcomePageAndNoReportIssue() {
            HeadlessUi.Run(() => {
                MainWindowTest.InitCore();
                var window = new MainWindow { Width = 1280, Height = 800 };
                try {
                    window.Show();
                    window.InitProject();
                    ((MainWindowViewModel)window.DataContext!).Page = 0;
                    HeadlessUi.Flush();
                    Assert.StartsWith("OpenUtau-LEO v", ((MainWindowViewModel)window.DataContext!).AppVersion);
                    Assert.EndsWith(" omega", ((MainWindowViewModel)window.DataContext!).AppVersion);
                    Assert.Equal("omega", App.LeoVersion.Edition);
                    Assert.Equal("OpenUtau-LEO", PathManager.AppDataFolderName);
                    // No Singer Hub: not in the menus, not on the welcome page.
                    var menu = window.GetVisualDescendants().OfType<Menu>().First();
                    var headers = menu.Items.OfType<MenuItem>()
                        .SelectMany(m => m.Items.OfType<MenuItem>())
                        .Select(m => m.Header?.ToString() ?? "").ToList();
                    Assert.NotEmpty(headers);
                    Assert.DoesNotContain(headers, h => h.Contains("Singer Hub"));
                    Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(),
                        b => b.Classes.Contains("welcomeHubShell"));
                    HeadlessUi.SaveScreenshot(window, "leo-welcome");

                    // About texts name OpenUtau-LEO and still thank OpenUtau and Lunai.
                    Assert.True(Avalonia.Application.Current!.TryGetResource("dialogs.about.leo.message", null, out var text));
                    var about = (string)text!;
                    Assert.Contains("OpenUtau-LEO", about);
                    Assert.Contains("OpenUtau Lunai", about);

                    // No Report Issue: issue reports are not accepted (public release).
                    Assert.DoesNotContain(headers, h => h.Contains("Report Issue"));
                    // Updates come from the public repository.
                    Assert.Equal("LEO-Archive-Zone/OpenUtau-LEO-RE", UpdaterViewModel.LeoRepository);
                    Assert.Equal("https://api.github.com/repos/LEO-Archive-Zone/OpenUtau-LEO-RE/releases", UpdaterViewModel.LeoReleasesApi);
                    Assert.Equal("https://github.com/LEO-Archive-Zone/OpenUtau-LEO-RE/releases", UpdaterViewModel.LeoReleasesUrl);
                    Assert.Equal("https://github.com/LEO-Archive-Zone/OpenUtau-LEO-RE", UpdaterViewModel.LeoRepoUrl);
                } finally {
                    HeadlessUi.Flush();
                    HeadlessUi.CloseMainWindow(window);
                }
            });
        }
    }
}
