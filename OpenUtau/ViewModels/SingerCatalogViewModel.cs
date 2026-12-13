using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.SourceGenerators;

namespace OpenUtau.App.ViewModels {
    public enum SingerCatalogDesign {
        List = 0,
        Cards = 1,
        Featured = 2,
    }

    /// <summary>A singer in the welcome page's catalog.</summary>
    public partial class SingerCatalogItemViewModel : ViewModelBase {
        // Tiles for singers without a picture.
        static readonly Color[] LetterColors = new[] {
            "#3D4FC8", "#9B59D9", "#C458C4", "#E85D96", "#E06A58", "#D08A2C",
            "#3C9CC0", "#4FA870", "#6E64E6", "#78A040", "#C85A5A", "#5A82DC",
        }.Select(Color.Parse).ToArray();

        public USinger Singer { get; }
        public string Name => Singer.LocalizedName;
        public string TypeLabel { get; }
        public string VersionLabel { get; }
        public bool HasVersion => VersionLabel.Length > 0;
        public string Letter { get; }
        public IBrush LetterBrush { get; }
        public bool IsHidden { get; }
        public IReadOnlyList<string> SearchTerms { get; }
        public string NewProjectLabel { get; }
        [Reactive] public partial Bitmap? Avatar { get; set; }
        public bool IsFavourite => Singer.IsFavourite;

        public SingerCatalogItemViewModel(USinger singer, bool isHidden) {
            Singer = singer;
            IsHidden = isHidden;
            TypeLabel = SingerFlyoutViewModel.DisplayName(singer.SingerType);
            VersionLabel = FormatVersion(singer.Version);
            Letter = TrackHeaderViewModel.FirstLetter(singer.LocalizedName);
            LetterBrush = BuildLetterBrush(singer.Id);
            SearchTerms = SingerTileViewModel.BuildSearchTerms(singer);
            NewProjectLabel = string.Format(ThemeManager.GetString("welcome.catalog.newprojectwith"), Name);
            Avatar = SingerAvatarCache.Get(singer, bitmap => Avatar = bitmap);
        }

        /// <summary>"1.2" becomes "v1.2"; versions that already say what they are stay as they are.</summary>
        public static string FormatVersion(string? version) {
            var trimmed = version?.Trim();
            if (string.IsNullOrEmpty(trimmed)) {
                return string.Empty;
            }
            return char.IsDigit(trimmed[0]) ? $"v{trimmed}" : trimmed;
        }

        static IBrush BuildLetterBrush(string? id) {
            uint hash = 2166136261;
            foreach (char c in id ?? string.Empty) {
                hash = unchecked((hash ^ c) * 16777619);
            }
            var color = LetterColors[hash % (uint)LetterColors.Length];
            return new LinearGradientBrush {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = {
                    new GradientStop(color, 0),
                    new GradientStop(ThemeManager.BlendColorsWeighted(color, Color.FromRgb(16, 16, 22), 0.5), 1),
                },
            };
        }
    }

    /// <summary>
    /// The singer catalog of the welcome page: all installed singers, in one of three designs.
    /// Favourites come first, then the recently used singers, then the rest from A to Z.
    /// </summary>
    public partial class SingerCatalogViewModel : ViewModelBase, ICmdSubscriber {
        [Reactive] public partial IReadOnlyList<SingerCatalogItemViewModel> Items { get; set; }
            = Array.Empty<SingerCatalogItemViewModel>();
        /// <summary>The big card on top of the featured design: the last used singer. Null in the other designs.</summary>
        [Reactive] public partial SingerCatalogItemViewModel? Featured { get; set; }
        [Reactive] public partial IReadOnlyList<SingerTypeChipViewModel> TypeChips { get; set; }
            = Array.Empty<SingerTypeChipViewModel>();
        [Reactive] public partial USingerType? TypeFilter { get; set; }
        [Reactive] public partial string SearchText { get; set; } = string.Empty;
        [Reactive] public partial SingerCatalogDesign Design { get; set; }
        /// <summary>Also show the singers hidden from the catalog, to bring them back.</summary>
        [Reactive] public partial bool ShowHidden { get; set; }

        /// <summary>False on a fresh download: show how to get singers instead of the catalog.</summary>
        [Reactive] public partial bool HasSingers { get; set; }
        [Reactive] public partial bool ShowTypeFilter { get; set; }
        [Reactive] public partial bool HasHidden { get; set; }
        [Reactive] public partial string HiddenLabel { get; set; } = string.Empty;
        [Reactive] public partial string CountLabel { get; set; } = string.Empty;
        /// <summary>There are singers, but none to show: nothing matches, or all are hidden.</summary>
        [Reactive] public partial bool NothingToShow { get; set; }

        public bool IsList => Design == SingerCatalogDesign.List;
        public bool IsCards => Design == SingerCatalogDesign.Cards;
        public bool IsFeatured => Design == SingerCatalogDesign.Featured;

        // All singers in catalog order, hidden ones included.
        List<SingerCatalogItemViewModel> all = new();

        public SingerCatalogViewModel() {
            Design = Enum.IsDefined(typeof(SingerCatalogDesign), Preferences.Default.SingerCatalogDesign)
                ? (SingerCatalogDesign)Preferences.Default.SingerCatalogDesign
                : SingerCatalogDesign.Cards;
            this.WhenAnyValue(x => x.SearchText, x => x.ShowHidden)
                .Subscribe(_ => Publish());
            this.WhenAnyValue(x => x.TypeFilter)
                .Subscribe(_ => {
                    BuildTypeChips();
                    Publish();
                });
        }

        /// <summary>Switches the design and remembers it.</summary>
        public void SetDesign(SingerCatalogDesign design) {
            if (Design == design) {
                return;
            }
            Design = design;
            this.RaisePropertyChanged(nameof(IsList));
            this.RaisePropertyChanged(nameof(IsCards));
            this.RaisePropertyChanged(nameof(IsFeatured));
            Publish();
            Preferences.Default.SingerCatalogDesign = (int)design;
            Preferences.Save();
        }

        public void ToggleTypeFilter(USingerType? type) {
            TypeFilter = type == null || TypeFilter == type ? null : type;
        }

        public void ToggleFavourite(SingerCatalogItemViewModel item) {
            item.Singer.IsFavourite = !item.Singer.IsFavourite;
            Rebuild();
        }

        public void SetHidden(SingerCatalogItemViewModel item, bool hidden) {
            var ids = Preferences.Default.SingerCatalogHidden;
            ids.Remove(item.Singer.Id);
            if (hidden) {
                ids.Add(item.Singer.Id);
            }
            Preferences.Save();
            Rebuild();
        }

        /// <summary>Reads the singers again. Call on the UI thread.</summary>
        public void Rebuild() {
            var singers = SingerManager.Inst.Singers.Values
                .Where(s => s != null && s.Found)
                .ToList();
            var hidden = Preferences.Default.SingerCatalogHidden;
            all = Order(singers, Preferences.Default.RecentSingers)
                .Select(s => new SingerCatalogItemViewModel(s, hidden.Contains(s.Id)))
                .ToList();
            HasSingers = all.Count > 0;
            int hiddenCount = all.Count(i => i.IsHidden);
            HasHidden = hiddenCount > 0;
            HiddenLabel = string.Format(ThemeManager.GetString("welcome.catalog.hidden"), hiddenCount);
            CountLabel = (all.Count - hiddenCount).ToString(CultureInfo.InvariantCulture);
            if (!HasHidden) {
                ShowHidden = false;
            }
            BuildTypeChips();
            Publish();
        }

        public static List<USinger> Order(IEnumerable<USinger> singers, IEnumerable<string> recentIds) {
            var (recent, others) = SingerFlyoutViewModel.OrderSingers(singers, recentIds);
            var inOrder = recent.Concat(others).ToList();
            return inOrder.Where(s => s.IsFavourite).LocalizedOrderBy(s => s.LocalizedName)
                .Concat(inOrder.Where(s => !s.IsFavourite))
                .ToList();
        }

        void BuildTypeChips() {
            var types = all.Where(i => !i.IsHidden)
                .Select(i => i.Singer.SingerType)
                .Distinct()
                .OrderBy(t => Array.IndexOf(SingerFlyoutViewModel.TypeFilterOrder, t))
                .ToList();
            ShowTypeFilter = types.Count > 1;
            if (TypeFilter is { } filter && !(ShowTypeFilter && types.Contains(filter))) {
                TypeFilter = null; // Comes back here.
                return;
            }
            var chips = new List<SingerTypeChipViewModel> {
                new SingerTypeChipViewModel(null,
                    ThemeManager.GetString("tracks.filtertype.all"), TypeFilter == null,
                    ThemeManager.GetString("tracks.filtertype.all.tip")),
            };
            foreach (var type in types) {
                var label = SingerFlyoutViewModel.DisplayName(type);
                chips.Add(new SingerTypeChipViewModel(type, label, TypeFilter == type,
                    string.Format(ThemeManager.GetString("tracks.filtertype.only"), label)));
            }
            TypeChips = chips;
        }

        void Publish() {
            var query = SearchText?.Trim() ?? string.Empty;
            var shown = all
                .Where(i => ShowHidden || !i.IsHidden)
                .Where(i => TypeFilter is not { } filter || i.Singer.SingerType == filter)
                .Where(i => SingerTileViewModel.Matches(i.SearchTerms, query))
                .ToList();
            SingerCatalogItemViewModel? featured = null;
            if (Design == SingerCatalogDesign.Featured && query.Length == 0 && TypeFilter == null) {
                featured = Preferences.Default.RecentSingers
                    .Select(id => shown.Find(i => i.Singer.Id == id && !i.IsHidden))
                    .FirstOrDefault(i => i != null)
                    ?? shown.Find(i => !i.IsHidden);
                if (featured != null) {
                    shown.Remove(featured);
                }
            }
            Featured = featured;
            Items = shown;
            NothingToShow = HasSingers && featured == null && shown.Count == 0;
        }

        public void OnNext(UCommand cmd, bool isUndo) {
            if (cmd is SingersChangedNotification ||
                cmd is SingersRefreshedNotification { singer: null }) {
                Dispatcher.UIThread.Post(Rebuild);
            }
        }
    }
}
