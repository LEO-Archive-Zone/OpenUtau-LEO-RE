using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using OpenUtau.App.ViewModels;
using OpenUtau.App.Views;
using OpenUtau.Core;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// LEO: the welcome page's catalog of installed singers. A click on a singer starts a new project with it.
    /// </summary>
    public partial class SingerCatalog : UserControl {
        readonly SingerCatalogViewModel viewModel;

        public SingerCatalog() {
            InitializeComponent();
            DataContext = viewModel = new SingerCatalogViewModel();
            ApplyDesign();
        }

        MainWindow? Main => TopLevel.GetTopLevel(this) as MainWindow;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
            base.OnAttachedToVisualTree(e);
            DocManager.Inst.AddSubscriber(viewModel);
            viewModel.Rebuild();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
            DocManager.Inst.RemoveSubscriber(viewModel);
            base.OnDetachedFromVisualTree(e);
        }

        void ApplyDesign() {
            var (template, width) = viewModel.Design switch {
                SingerCatalogDesign.List => ("CatalogListItem", double.PositiveInfinity),
                SingerCatalogDesign.Featured => ("CatalogListItem", 240.0),
                _ => ("CatalogCardItem", 104.0),
            };
            CatalogItems.ItemsPanel = new FuncTemplate<Panel?>(() => new CatalogPanel {
                MinItemWidth = width,
                Spacing = viewModel.Design == SingerCatalogDesign.Cards ? 8 : 4,
            });
            CatalogItems.ItemTemplate = (IDataTemplate)Resources[template]!;
            CatalogScroller.Offset = default;
        }

        void SetDesign(SingerCatalogDesign design) {
            viewModel.SetDesign(design);
            ApplyDesign();
        }

        void ListClicked(object? sender, RoutedEventArgs e) => SetDesign(SingerCatalogDesign.List);
        void CardsClicked(object? sender, RoutedEventArgs e) => SetDesign(SingerCatalogDesign.Cards);
        void FeaturedClicked(object? sender, RoutedEventArgs e) => SetDesign(SingerCatalogDesign.Featured);

        void HiddenClicked(object? sender, RoutedEventArgs e) {
            viewModel.ShowHidden = !viewModel.ShowHidden;
        }

        void TypeChipClicked(object? sender, RoutedEventArgs e) {
            if (sender is Control { DataContext: SingerTypeChipViewModel chip }) {
                viewModel.ToggleTypeFilter(chip.Type);
            }
        }

        void ItemClicked(object? sender, RoutedEventArgs e) {
            if (sender is Control { DataContext: SingerCatalogItemViewModel item }) {
                Main?.NewProjectWithSinger(item.Singer);
            }
        }

        void StarPressed(object? sender, PointerPressedEventArgs e) {
            // Handled, so the card under the star doesn't start a project.
            if (sender is Control { DataContext: SingerCatalogItemViewModel item } star &&
                e.GetCurrentPoint(star).Properties.IsLeftButtonPressed) {
                e.Handled = true;
                viewModel.ToggleFavourite(item);
            }
        }

        void ItemContextRequested(object? sender, ContextRequestedEventArgs e) {
            e.Handled = true;
            if (sender is Control { DataContext: SingerCatalogItemViewModel item } control) {
                new ContextMenu { ItemsSource = BuildMenu(item) }.Open(control);
            }
        }

        public List<MenuItem> BuildMenu(SingerCatalogItemViewModel item) {
            MenuItem Item(string key, Action onClick) {
                var menuItem = new MenuItem { Header = ThemeManager.GetString(key) };
                menuItem.Click += (_, _) => onClick();
                return menuItem;
            }
            return new List<MenuItem> {
                Item("welcome.catalog.newproject", () => Main?.NewProjectWithSinger(item.Singer)),
                Item(item.IsFavourite ? "welcome.catalog.favourite.remove" : "welcome.catalog.favourite.add",
                    () => viewModel.ToggleFavourite(item)),
                Item("welcome.catalog.info", () => _ = Main?.OpenSingersWindowAsync(item.Singer)),
                Item("tracks.openlocation", () => SingersViewModel.OpenSingerLocation(item.Singer)),
                Item(item.IsHidden ? "welcome.catalog.unhide" : "welcome.catalog.hide",
                    () => viewModel.SetHidden(item, !item.IsHidden)),
            };
        }

        void InstallClicked(object? sender, RoutedEventArgs e) => Main?.InstallSinger();

        void ChooseFolderClicked(object? sender, RoutedEventArgs e) => Main?.ChooseSingerFolder();
    }
}
