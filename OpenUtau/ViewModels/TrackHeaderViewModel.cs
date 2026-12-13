using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using OpenUtau.Api;
using OpenUtau.App;
using OpenUtau.App.Views;
using OpenUtau.Core;
using OpenUtau.Core.DiffSinger;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.SourceGenerators;
using Serilog;

namespace OpenUtau.App.ViewModels {
    public partial class TrackHeaderViewModel : ViewModelBase, IActivatableViewModel {
        public int TrackNo => track.TrackNo + 1;
        public USinger Singer => track.Singer;
        public Phonemizer Phonemizer => track.Phonemizer;
        public string PhonemizerTag => track.Phonemizer.Tag;
        public IReadOnlyList<MenuItemViewModel>? SingerMenuItems { get; set; }
        public ReactiveCommand<USinger, RxVoid> SelectSingerCommand { get; }
        public ReactiveCommand<USinger?, RxVoid> AllSetSingerCommand { get; }
        public IReadOnlyList<MenuItemViewModel>? PhonemizerMenuItems { get; set; }
        public ReactiveCommand<PhonemizerFactory, RxVoid> SelectPhonemizerCommand { get; }
        public ReactiveCommand<PhonemizerFactory, RxVoid> AllSetPhonemizerCommand { get; }
        [Reactive] public partial string TrackName { get; set; } = string.Empty;
        [Reactive] public partial SolidColorBrush TrackAccentColor { get; set; } = ThemeManager.GetTrackColor("Blue").AccentColor;
        [Reactive] public partial TrackColor TrackColor { get; set; } = ThemeManager.GetTrackColor("Blue");
        [Reactive] public partial double Volume { get; set; }
        [Reactive] public partial double Pan { get; set; }
        [Reactive] public partial bool Mute { get; set; }
        [Reactive] public partial bool Muted { get; set; }
        [Reactive] public partial bool Solo { get; set; }
        [Reactive] public partial bool IsSelected { get; set; }
        [Reactive] public partial bool IsOpenInPianoRoll { get; set; }
        [Reactive] public partial Bitmap? Avatar { get; set; }
        [Reactive] public partial bool IsSingerVisible { get; set; }
        [Reactive] public partial bool IsPhonemizerVisible { get; set; }
        [Reactive] public partial bool IsTrackSettingsVisible { get; set; }
        [Reactive] public partial bool MixFxEnabled { get; set; }
        [Reactive] public partial IBrush HeaderBorderBrush { get; set; } = ThemeManager.NeutralAccentBrushSemi;
        [Reactive] public partial IBrush HeaderBackgroundBrush { get; set; } = Brushes.Transparent;
        // LEO selected look: lifted rounded card + glowing frame + avatar ring.
        [Reactive] public partial CornerRadius HeaderCornerRadius { get; set; } = new CornerRadius(6, 0, 0, 6);
        [Reactive] public partial Thickness HeaderBorderThickness { get; set; }
        [Reactive] public partial BoxShadows HeaderBoxShadow { get; set; }
        [Reactive] public partial IBrush AvatarRingBrush { get; set; } = Brushes.Transparent;
        // LEO stand-in avatars: a letter tile, a microphone (no singer) or a waveform (audio track).
        [Reactive] public partial bool ShowAvatarImage { get; set; }
        [Reactive] public partial bool ShowLetterAvatar { get; set; }
        [Reactive] public partial bool ShowMicAvatar { get; set; }
        [Reactive] public partial bool ShowAudioAvatar { get; set; }
        [Reactive] public partial string AvatarLetter { get; set; } = string.Empty;
        [Reactive] public partial IBrush AvatarTileBrush { get; set; } = Brushes.Transparent;
        [Reactive] public partial IBrush AvatarIconBrush { get; set; } = Brushes.White;
        [Reactive] public partial bool IsAudioTrack { get; set; }
        /// <summary>Audio-only track with no singer: show "Audio track" instead of the singer/phonemizer lines.</summary>
        [Reactive] public partial bool ShowAudioLabel { get; set; }
        bool hasVoiceParts;
        bool hasWaveParts;

        public ViewModelActivator Activator { get; }

        private readonly UTrack track;
        // Parameterless constructor for Avalonia preview only.
        public TrackHeaderViewModel() {
            SelectSingerCommand = ReactiveCommand.Create<USinger>(_ => { });
            AllSetSingerCommand = ReactiveCommand.Create<USinger?>(_ => { });
            SelectPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(_ => { });
            AllSetPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(_ => { });
            Activator = new ViewModelActivator();
            track = new UTrack(DocManager.Inst.Project);
            SubscribeSelectionStyle();
            RefreshSelectionStyle();
        }

        public TrackHeaderViewModel(UTrack track) {
            this.track = track;
            SelectSingerCommand = ReactiveCommand.Create<USinger>(singer => {
                SelectSinger(track, singer);
                this.RaisePropertyChanged(nameof(Singer));
                RefreshAvatar();
                UpdateTrackSettingsVisibility();
            });
            AllSetSingerCommand = ReactiveCommand.Create<USinger?>(singer => {
                var targetTracks = GetBatchTargetTracks();
                DocManager.Inst.StartUndoGroup("command.track.singer");
                foreach (var targetTrack in targetTracks) {
                    ApplySingerToTrack(targetTrack, singer);
                }
                DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(-1, true));
                DocManager.Inst.EndUndoGroup();
                UpdateRecentSingers(singer);
                Preferences.Save();
                MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                MessageBus.Current.SendMessage(new TracksRefreshEvent());
                this.RaisePropertyChanged(nameof(Singer));
                RefreshAvatar();
                UpdateTrackSettingsVisibility();
            });
            SelectPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(factory => {
                if (track.Phonemizer.GetType() != factory.type) {
                    DocManager.Inst.StartUndoGroup("command.track.setting");
                    var phonemizer = factory.Create();
                    Log.Information($"Loading Phonemizer: {phonemizer.ToString()}");
                    DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(DocManager.Inst.Project, track, phonemizer));
                    DocManager.Inst.EndUndoGroup();
                    var name = phonemizer.GetType().FullName!;
                    if (!string.IsNullOrEmpty(Singer?.Id) && phonemizer != null) {
                        Preferences.Default.SingerPhonemizers[Singer.Id] = name;
                    }
                    Preferences.Default.RecentPhonemizers.Remove(name);
                    Preferences.Default.RecentPhonemizers.Insert(0, name);
                    while (Preferences.Default.RecentPhonemizers.Count > 8) {
                        Preferences.Default.RecentPhonemizers.RemoveRange(
                            8, Preferences.Default.RecentPhonemizers.Count - 8);
                    }
                    Preferences.Save();
                }
                this.RaisePropertyChanged(nameof(Phonemizer));
                this.RaisePropertyChanged(nameof(PhonemizerTag));
            });
            AllSetPhonemizerCommand = ReactiveCommand.Create<PhonemizerFactory>(factory => {
                if (factory == null) {
                    return;
                }
                var name = factory.type.FullName!;
                Log.Information($"Loading Phonemizer: {factory}");
                var targetTracks = GetBatchTargetTracks();
                DocManager.Inst.StartUndoGroup("command.track.setting");
                foreach (var targetTrack in targetTracks) {
                    if (!IsPhonemizerAllowedForTrack(factory, targetTrack)) {
                        continue;
                    }
                    var phonemizer = factory.Create();
                    if (phonemizer != null) {
                        DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(DocManager.Inst.Project, targetTrack, phonemizer));
                    }
                    var targetSingerId = targetTrack.Singer?.Id;
                    if (!string.IsNullOrEmpty(targetSingerId) && targetTrack.Singer?.Found == true && phonemizer != null) {
                        Preferences.Default.SingerPhonemizers[targetSingerId] = name;
                    }
                }
                Preferences.Default.RecentPhonemizers.Remove(name);
                Preferences.Default.RecentPhonemizers.Insert(0, name);
                DocManager.Inst.EndUndoGroup();
                Preferences.Save();
                MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                MessageBus.Current.SendMessage(new TracksRefreshEvent());
                this.RaisePropertyChanged(nameof(Phonemizer));
                this.RaisePropertyChanged(nameof(PhonemizerTag));
            });
            Activator = new ViewModelActivator();

            TrackName = track.TrackName;
            TrackAccentColor = ThemeManager.GetTrackColor(track.TrackColor).AccentColor;
            TrackColor = Preferences.Default.UseTrackColor
                ? ThemeManager.GetTrackColor(track.TrackColor)
                : ThemeManager.GetTrackColor("Blue");
            Volume = track.Volume;
            Pan = track.Pan;
            Mute = track.Mute;
            Muted = track.Muted;
            Solo = track.Solo;
            MixFxEnabled = track.MixFx?.Enabled ?? false;
            this.WhenAnyValue(x => x.Volume)
                .Subscribe(volume => {
                    track.Volume = volume;
                    DocManager.Inst.ExecuteCmd(new VolumeChangeNotification(track.TrackNo, Muted ? -24 : volume));
                });
            this.WhenAnyValue(x => x.Pan)
                .Subscribe(pan => {
                    track.Pan = pan;
                    DocManager.Inst.ExecuteCmd(new PanChangeNotification(track.TrackNo, pan));
                });
            this.WhenAnyValue(x => x.Mute)
                .Subscribe(mute => {
                    track.Mute = mute;
                });
            this.WhenAnyValue(x => x.Muted)
                .Subscribe(muted => {
                    track.Muted = muted;
                    DocManager.Inst.ExecuteCmd(new VolumeChangeNotification(track.TrackNo, muted ? -24 : Volume));
                });
            this.WhenAnyValue(x => x.Solo)
                .Subscribe(solo => {
                    track.Solo = solo;
                });
            this.WhenAnyValue(x => x.MixFxEnabled)
                .Subscribe(enabled => {
                    if (track.MixFx != null) {
                        track.MixFx.Enabled = enabled;
                    } else if (enabled) {
                        track.MixFx = new UMixFx { Enabled = true };
                    }
                });
            SubscribeSelectionStyle();

            RefreshAvatar();
            RefreshSelectionStyle();
            UpdateTrackSettingsVisibility();
        }

        void SubscribeSelectionStyle() {
            this.WhenAnyValue(x => x.IsOpenInPianoRoll, x => x.IsSelected, x => x.TrackAccentColor)
                .Subscribe(_ => {
                    RefreshSelectionStyle();
                    RefreshAvatarKind();
                });
            this.WhenAnyValue(x => x.Avatar)
                .Subscribe(_ => RefreshAvatarKind());
            MessageBus.Current.Listen<ThemeChangedEvent>()
                .Subscribe(_ => {
                    RefreshSelectionStyle();
                    RefreshAvatarKind();
                });
            MessageBus.Current.Listen<PianoRollOpenPartChangedEvent>()
                .Subscribe(e => IsOpenInPianoRoll = e.Part?.trackNo == track.TrackNo);
        }

        public void RefreshSelectionStyle() {
            var baseBrush = IsOpenInPianoRoll
                ? ThemeManager.TrackBackgroundAltBrush
                : ThemeManager.WorkspaceCardBrush;
            if (!IsSelected) {
                HeaderBackgroundBrush = baseBrush;
                HeaderCornerRadius = new CornerRadius(6, 0, 0, 6);
                HeaderBorderThickness = new Thickness(0);
                HeaderBorderBrush = Brushes.Transparent;
                HeaderBoxShadow = default;
                AvatarRingBrush = Brushes.Transparent;
                return;
            }
            // LEO: the selected track lifts up as a rounded card with a glowing frame in its own color.
            var accent = TrackAccentColor.Color;
            var card = (baseBrush as ISolidColorBrush)?.Color ?? Color.FromRgb(27, 28, 33);
            var lift = ThemeManager.IsDarkMode ? Avalonia.Media.Colors.White : Avalonia.Media.Colors.Black;
            var bg = Mix(Mix(card, lift, ThemeManager.IsDarkMode ? 0.07 : 0.03), accent, 0.06);
            HeaderBackgroundBrush = new SolidColorBrush(bg);
            HeaderCornerRadius = new CornerRadius(10);
            HeaderBorderThickness = new Thickness(1.5);
            HeaderBorderBrush = new SolidColorBrush(Mix(accent, Avalonia.Media.Colors.White, 0.3));
            HeaderBoxShadow = new BoxShadows(
                new BoxShadow { Blur = 14, Spread = 2, Color = Color.FromArgb(220, accent.R, accent.G, accent.B) },
                new[] { new BoxShadow { OffsetY = 4, Blur = 10, Color = Color.FromArgb(170, 0, 0, 0) } });
            AvatarRingBrush = new SolidColorBrush(accent);
        }

        /// <summary>Blends <paramref name="t"/> of <paramref name="b"/> into <paramref name="a"/>.</summary>
        static Color Mix(Color a, Color b, double t) => ThemeManager.BlendColorsWeighted(a, b, 1 - t);

        /// <summary>Called by the track header canvas when the track's parts change.</summary>
        public void SetPartKinds(bool voice, bool wave) {
            if (voice == hasVoiceParts && wave == hasWaveParts) {
                return;
            }
            hasVoiceParts = voice;
            hasWaveParts = wave;
            RefreshAvatarKind();
        }

        /// <summary>
        /// LEO: picks what the avatar spot shows. An audio-only track gets a waveform, a track with
        /// no (found) singer a microphone, and a singer without a picture its first letter.
        /// </summary>
        public void RefreshAvatarKind() {
            var singer = track?.Singer;
            bool audio = hasWaveParts && !hasVoiceParts;
            bool hasSinger = singer != null && singer.Found;
            IsAudioTrack = audio;
            ShowAudioLabel = audio && !hasSinger;
            ShowAudioAvatar = audio;
            ShowAvatarImage = !audio && Avatar != null;
            ShowLetterAvatar = !audio && Avatar == null && hasSinger;
            ShowMicAvatar = !audio && Avatar == null && !hasSinger;
            AvatarLetter = ShowLetterAvatar ? FirstLetter(singer!.Name) : string.Empty;
            var accent = TrackAccentColor.Color;
            var card = (ThemeManager.WorkspaceCardBrush as ISolidColorBrush)?.Color ?? Color.FromRgb(27, 28, 33);
            var start = new RelativePoint(0, 0, RelativeUnit.Relative);
            var end = new RelativePoint(0, 1, RelativeUnit.Relative);
            if (ShowLetterAvatar) {
                AvatarTileBrush = new LinearGradientBrush {
                    StartPoint = start, EndPoint = end,
                    GradientStops = {
                        new GradientStop(Mix(accent, Avalonia.Media.Colors.White, 0.18), 0),
                        new GradientStop(Mix(accent, Color.FromRgb(12, 12, 16), 0.6), 1),
                    },
                };
                AvatarIconBrush = Brushes.White;
            } else {
                AvatarTileBrush = new LinearGradientBrush {
                    StartPoint = start, EndPoint = end,
                    GradientStops = {
                        new GradientStop(Mix(card, accent, 0.22), 0),
                        new GradientStop(Mix(card, accent, 0.08), 1),
                    },
                };
                AvatarIconBrush = new SolidColorBrush(ThemeManager.IsDarkMode
                    ? Mix(accent, Avalonia.Media.Colors.White, 0.35)
                    : Mix(accent, Avalonia.Media.Colors.Black, 0.15));
            }
        }

        public static string FirstLetter(string? name) {
            if (string.IsNullOrWhiteSpace(name)) {
                return "?";
            }
            var trimmed = name.Trim();
            var e = System.Globalization.StringInfo.GetTextElementEnumerator(trimmed);
            return e.MoveNext() ? ((string)e.Current).ToUpperInvariant() : "?";
        }

        public void ToggleSolo() {
            MessageBus.Current.SendMessage(new TracksSoloEvent(track.TrackNo, !track.Solo, false));
        }

        public void SoloAdditionally() {
            MessageBus.Current.SendMessage(new TracksSoloEvent(track.TrackNo, !track.Solo, true));
        }

        public void UnsoloAll() {
            MessageBus.Current.SendMessage(new TracksSoloEvent(-1, false, false));
        }

        public void ToggleMute() {
            if (!Mute) {
                Mute = true;
            } else {
                Mute = false;
            }
            this.RaisePropertyChanged(nameof(Mute));
            JudgeMuted();
        }

        // Avalonia 12 cannot bind a command to an overloaded method, so this one has its own name (as upstream).
        public void ToggleMuteWithBool(bool mute) {
            if (mute) {
                Mute = true;
            } else {
                Mute = false;
            }
            this.RaisePropertyChanged(nameof(Mute));
            JudgeMuted();
        }

        public void MuteOnly() {
            MessageBus.Current.SendMessage(new TracksMuteEvent(-1, false));
            ToggleMute();
        }

        public void MuteAllOthers() {
            MessageBus.Current.SendMessage(new TracksMuteEvent(-1, true));
            ToggleMute();
        }

        public void UnmuteAll() {
            MessageBus.Current.SendMessage(new TracksMuteEvent(-1, false));
        }

        public void JudgeMuted() {
            if (Solo) {
                Muted = false;
            } else if (Mute) {
                Muted = true;
            } else if (DocManager.Inst.Project.SoloTrackExist) {
                Muted = true;
            } else {
                Muted = false;
            }
            this.RaisePropertyChanged(nameof(Muted));
        }

        static bool IsTrackSelected(UTrack projectTrack) {
            var tracksViewModel = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                ?.MainWindow?.DataContext as MainWindowViewModel;
            return tracksViewModel?.TracksViewModel.SelectedTracks.Contains(projectTrack) == true;
        }

        List<UTrack> GetBatchTargetTracks() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count <= 1) {
                targetTracks = DocManager.Inst.Project.tracks.ToList();
            }
            return targetTracks;
        }

        /// <summary>Sets the singer of a track and remembers it as recently used.</summary>
        public static void SelectSinger(UTrack track, USinger singer) {
            if (track.Singer != singer) {
                DocManager.Inst.StartUndoGroup("command.track.singer");
                ApplySingerToTrack(track, singer);
                DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(track.TrackNo, true));
                DocManager.Inst.EndUndoGroup();
                UpdateRecentSingers(singer);
                Preferences.Save();
                MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
            }
            MessageBus.Current.SendMessage(new TracksRefreshEvent());
        }

        private static void ApplySingerToTrack(UTrack targetTrack, USinger? singer) {
            if (singer is USinger selectedSinger) {
                Log.Information($"Loading Singer: {selectedSinger.Name}");
                DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(DocManager.Inst.Project, targetTrack, selectedSinger));
                if (!string.IsNullOrEmpty(selectedSinger.Id) &&
                    Preferences.Default.SingerPhonemizers.TryGetValue(selectedSinger.Id, out var phonemizerName) &&
                    TryChangePhonemizer(targetTrack, phonemizerName)) {
                } else if (!string.IsNullOrEmpty(selectedSinger.DefaultPhonemizer)) {
                    TryChangePhonemizer(targetTrack, selectedSinger.DefaultPhonemizer);
                }
                if (!selectedSinger.Found || selectedSinger.SingerType != targetTrack.RendererSettings.Renderer?.SingerType) {
                    var settings = new URenderSettings();
                    if (selectedSinger.Found) {
                        settings = new URenderSettings {
                            renderer = Core.Render.Renderers.GetDefaultRenderer(selectedSinger.SingerType),
                        };
                    }
                    DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(DocManager.Inst.Project, targetTrack, settings));
                }
            } else {
                DocManager.Inst.ExecuteCmd(new TrackChangeSingerCommand(DocManager.Inst.Project, targetTrack, USinger.CreateMissing(string.Empty)));
                var settings = new URenderSettings();
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(DocManager.Inst.Project, targetTrack, settings));
            }
        }

        private static void UpdateRecentSingers(USinger? singer) {
            if (!string.IsNullOrEmpty(singer?.Id) && singer.Found) {
                Preferences.Default.RecentSingers.Remove(singer.Id);
                Preferences.Default.RecentSingers.Insert(0, singer.Id);
                if (Preferences.Default.RecentSingers.Count > 16) {
                    Preferences.Default.RecentSingers.RemoveRange(
                        16, Preferences.Default.RecentSingers.Count - 16);
                }
            }
        }

        private SingerMenuItemViewModel CreateSingerMenuItem(USinger singer) {
            return new SingerMenuItemViewModel() {
                Header = singer.LocalizedName,
                Command = SelectSingerCommand,
                SecondaryCommand = AllSetSingerCommand,
                CommandParameter = singer,
            };
        }

        private static bool TryChangePhonemizer(UTrack targetTrack, string phonemizerName) {
            try {
                var factory = FindPhonemizerByName(phonemizerName);
                if (!IsPhonemizerAllowedForTrack(factory, targetTrack)) {
                    factory = null;
                }
                factory ??= GetFallbackPhonemizerFactory(targetTrack);
                var phonemizer = factory?.Create();
                if (phonemizer != null) {
                    DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(DocManager.Inst.Project, targetTrack, phonemizer));
                    return true;
                }
            } catch (Exception e) {
                Log.Error(e, $"Failed to load phonemizer {phonemizerName}");
            }
            return false;
        }

        static bool IsPhonemizerAllowedForTrack(PhonemizerFactory? factory, UTrack targetTrack) {
            if (factory == null) {
                return false;
            }
            return PhonemizerFactory.EnumerateForSinger(targetTrack.Singer).Any(f => f.type == factory.type);
        }

        static PhonemizerFactory? GetFallbackPhonemizerFactory(UTrack targetTrack) {
            var singer = targetTrack.Singer;
            if (singer != null && singer.Found && !string.IsNullOrEmpty(singer.DefaultPhonemizer)) {
                var singerDefault = PhonemizerFactory.Get(singer.DefaultPhonemizer);
                if (IsPhonemizerAllowedForTrack(singerDefault, targetTrack)) {
                    return singerDefault;
                }
            }
            var firstForSinger = PhonemizerFactory.EnumerateForSinger(singer).FirstOrDefault();
            if (firstForSinger != null) {
                return firstForSinger;
            }
            return singer?.SingerType switch {
                USingerType.DiffSinger => PhonemizerFactory.Get(typeof(DiffSingerPhonemizer)),
                USingerType.Voicevox => PhonemizerFactory.Get(typeof(Core.Voicevox.VoicevoxPhonemizer)),
                _ => PhonemizerFactory.Get(typeof(DefaultPhonemizer)),
            };
        }

        static MenuSeparatorViewModel SingerMenuSeparator() => new();

        static MenuItemViewModel MenuLineSeparator() => new PhonemizerMenuSeparatorViewModel();

        public void RefreshSingers() {
            var items = new List<MenuItemViewModel>();
            var groupItems = new List<MenuItemViewModel>();
            if (SingerManager.Inst.Singers.Count > 0) {
                var recentItems = Preferences.Default.RecentSingers
                    .Select(id => SingerManager.Inst.Singers.Values.FirstOrDefault(singer => singer.Id == id))
                    .OfType<USinger>()
                    .Select(CreateSingerMenuItem)
                    .ToList();
                items.AddRange(recentItems);

                groupItems.Add(new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.favorite") + " ...",
                    Items = Preferences.Default.FavoriteSingers
                        .Select(id => SingerManager.Inst.Singers.Values.FirstOrDefault(singer => singer.Id == id))
                        .OfType<USinger>()
                        .LocalizedOrderBy(singer => singer.LocalizedName)
                        .Select(CreateSingerMenuItem).ToArray(),
                });
                var keys = SingerManager.Inst.SingerGroups.Keys.OrderBy(k => k);
                foreach (var key in keys) {
                    groupItems.Add(new MenuItemViewModel() {
                        Header = $"{key} ...",
                        Items = SingerManager.Inst.SingerGroups[key]
                            .Select(CreateSingerMenuItem).ToArray(),
                    });
                }

                if (groupItems.Count > 0) {
                    if (items.Count > 0) {
                        items.Add(SingerMenuSeparator());
                    }
                    items.AddRange(groupItems);
                }
            } else {
                items.Add(new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.nosinger"),
                    IsEnabled = false
                });
            }

            if (items.Count > 0) {
                items.Add(SingerMenuSeparator());
            }
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.installsinger"),
                Command = ReactiveCommand.Create(async () => {
                    var mainWindow = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                        ?.MainWindow as MainWindow;
                    if (mainWindow == null) {
                        return;
                    }
                    var file = await FilePicker.OpenFileAboutSinger(
                        mainWindow, "menu.tools.singer.install", FilePicker.ArchiveFiles);
                    if (file == null) {
                        return;
                    }
                    try {
                        if (file.EndsWith(Core.Vogen.VogenSingerInstaller.FileExt)) {
                            Core.Vogen.VogenSingerInstaller.Install(file);
                            return;
                        }
                        if (file.EndsWith(PackageManager.OudepExt)) {
                            await PackageManager.Inst.InstallFromFileAsync(file);
                            return;
                        }

                        var setup = new SingerSetupDialog() {
                            DataContext = new SingerSetupViewModel() {
                                ArchiveFilePath = file,
                            },
                        };
                        _ = setup.ShowDialog(mainWindow);
                        if (setup.Position.Y < 0) {
                            setup.Position = setup.Position.WithY(0);
                        }
                    } catch (Exception e) {
                        Log.Error(e, $"Failed to install singer {file}");
                        _ = await MessageBox.ShowError(mainWindow, new MessageCustomizableException($"Failed to install singer {file}", $"<translate:errors.failed.installsinger>: {file}", e));
                    }
                })
            });
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("tracks.opensingers"),
                Command = ReactiveCommand.Create(() => {
                    try {
                        OS.OpenFolder(PathManager.Inst.SingersPath);
                    } catch (Exception e) {
                        DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
                    }
                })
            });
            if (!string.IsNullOrWhiteSpace(PathManager.Inst.AdditionalSingersPath) && Directory.Exists(PathManager.Inst.AdditionalSingersPath)) {
                items.Add(new MenuItemViewModel() {
                    Header = ThemeManager.GetString("tracks.openaddsingers"),
                    Command = ReactiveCommand.Create(() => {
                        try {
                            OS.OpenFolder(PathManager.Inst.AdditionalSingersPath);
                        } catch (Exception e) {
                            DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
                        }
                    })
                });
            }
            items.Add(SingerMenuSeparator());
            items.Add(new MenuItemViewModel() {
                Header = ThemeManager.GetString("singers.refresh"),
                Command = ReactiveCommand.Create(() => {
                    DocManager.Inst.ExecuteCmd(new LoadingNotification(typeof(MainWindow), true, "singer"));
                    SingerManager.Inst.SearchAllSingers();
                    DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
                    DocManager.Inst.ExecuteCmd(new LoadingNotification(typeof(MainWindow), false, "singer"));
                })
            });

            SingerMenuItems = items;
            this.RaisePropertyChanged(nameof(SingerMenuItems));
        }

        public string GetPhonemizerGroupHeader(string key) {
            if (key is null) {
                return "General";
            }
            if (ThemeManager.TryGetString($"languages.{key.ToLowerInvariant()}", out var value)) {
                return $"{key}: {value}";
            }
            return key;
        }

        static PhonemizerFactory? FindPhonemizerByName(string name) {
            return PhonemizerFactory.Get(name);
        }

        public void RefreshPhonemizers() {
            var items = new List<MenuItemViewModel>();
            var available = PhonemizerFactory.EnumerateForSinger(track.Singer).ToArray();
            var availableTypes = available.Select(factory => factory.type).ToHashSet();
            bool flatMenu = PhonemizerFactory.UsesFlatPhonemizerMenu(track.Singer);
            //Singer default
            if (track.Singer != null && track.Singer.Found) {
                var factory = FindPhonemizerByName(track.Singer.DefaultPhonemizer);
                if (factory != null && availableTypes.Contains(factory.type)) {
                    items.Add(new PhonemizerMenuItemViewModel(
                        factory,
                        SelectPhonemizerCommand,
                        ThemeManager.GetString("tracks.singerdefault"),
                        AllSetPhonemizerCommand));
                }
            }
            //Recently used phonemizers
            var recentItems = Preferences.Default.RecentPhonemizers
                .Select(name => FindPhonemizerByName(name))
                .Where(factory => factory != null && availableTypes.Contains(factory.type))
                .OrderBy(factory => factory!.tag)
                .Select(factory => new PhonemizerMenuItemViewModel(factory!, SelectPhonemizerCommand, null, AllSetPhonemizerCommand))
                .ToArray();
            items.AddRange(recentItems);
            if (flatMenu) {
                var listed = items
                    .Select(item => item.CommandParameter)
                    .OfType<PhonemizerFactory>()
                    .Select(factory => factory.type)
                    .ToHashSet();
                var remaining = available
                    .Where(factory => !listed.Contains(factory.type))
                    .OrderBy(factory => factory.tag)
                    .ThenBy(factory => factory.name)
                    .Select(factory => new PhonemizerMenuItemViewModel(factory, SelectPhonemizerCommand, null, AllSetPhonemizerCommand))
                    .ToArray();
                if (remaining.Length > 0 && items.Count > 0) {
                    items.Add(MenuLineSeparator());
                }
                items.AddRange(remaining);
            } else {
                // Classic UTAU: language groups directly under the menu
                if (items.Count > 0) {
                    items.Add(MenuLineSeparator());
                }
                items.AddRange(available.GroupBy(factory => factory.language)
                    .OrderBy(group => group.Key)
                    .Select(group => new MenuItemViewModel() {
                        Header = GetPhonemizerGroupHeader(group.Key),
                        Items = group.OrderBy(factory => factory.tag).ThenBy(factory => factory.name)
                            .Select(factory => new PhonemizerMenuItemViewModel(factory, SelectPhonemizerCommand, null, AllSetPhonemizerCommand))
                            .ToArray(),
                    }));
            }
            PhonemizerMenuItems = items.ToArray();
            this.RaisePropertyChanged(nameof(PhonemizerMenuItems));
        }

        public void RefreshAvatar() {
            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) {
                Avalonia.Threading.Dispatcher.UIThread.Post(RefreshAvatar);
                return;
            }
            var singer = track?.Singer;
            if (singer == null || singer.AvatarData == null) {
                Avatar = null;
                RefreshAvatarKind();
                return;
            }
            // Decoding here used to scale a temporary bitmap nothing kept alive, and building many
            // headers at once (Import Tracks, a track color change) could crash natively inside
            // SkiaSharp. The shared cache decodes each singer's avatar once, off the UI thread,
            // and keeps the source bitmap alive while scaling. Shared bitmaps must not be disposed.
            Avatar = SingerAvatarCache.Get(singer, bitmap => {
                if (ReferenceEquals(track?.Singer, singer)) {
                    Avatar = bitmap;
                }
            });
            RefreshAvatarKind();
        }

        void UpdateTrackSettingsVisibility() {
            IsTrackSettingsVisible = track.Singer is { Found: true, SingerType: USingerType.Classic };
        }

        public void ManuallyRaise() {
            TrackName = track.TrackName;
            TrackAccentColor = ThemeManager.GetTrackColor(track.TrackColor).AccentColor;
            TrackColor = Preferences.Default.UseTrackColor
                ? ThemeManager.GetTrackColor(track.TrackColor)
                : ThemeManager.GetTrackColor("Blue");
            Mute = track.Mute;
            Muted = track.Muted;
            Solo = track.Solo;
            Volume = track.Volume;
            Pan = track.Pan;
            RefreshSelectionStyle();
            this.RaisePropertyChanged(nameof(Singer));
            this.RaisePropertyChanged(nameof(TrackNo));
            this.RaisePropertyChanged(nameof(TrackName));
            this.RaisePropertyChanged(nameof(TrackAccentColor));
            this.RaisePropertyChanged(nameof(TrackColor));
            this.RaisePropertyChanged(nameof(Phonemizer));
            this.RaisePropertyChanged(nameof(PhonemizerTag));
            UpdateTrackSettingsVisibility();
            this.RaisePropertyChanged(nameof(Mute));
            this.RaisePropertyChanged(nameof(Muted));
            this.RaisePropertyChanged(nameof(Solo));
            MixFxEnabled = track.MixFx?.Enabled ?? false;
            this.RaisePropertyChanged(nameof(MixFxEnabled));
            this.RaisePropertyChanged(nameof(Volume));
            this.RaisePropertyChanged(nameof(Pan));
            RefreshAvatar();
        }

        public void Remove() {
            DocManager.Inst.StartUndoGroup("command.track.delete");
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            }
            foreach (var target in targetTracks) {
                DocManager.Inst.ExecuteCmd(new RemoveTrackCommand(DocManager.Inst.Project, target));
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void MoveUp() {
            if (track == DocManager.Inst.Project.tracks.First()) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.order");
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            } else {
                targetTracks = targetTracks
                    .Where(target => target != DocManager.Inst.Project.tracks.First())
                    .OrderBy(target => target.TrackNo)
                    .ToList();
            }
            foreach (var target in targetTracks) {
                DocManager.Inst.ExecuteCmd(new MoveTrackCommand(DocManager.Inst.Project, target, true));
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void MoveDown() {
            if (track == DocManager.Inst.Project.tracks.Last()) {
                return;
            }
            DocManager.Inst.StartUndoGroup("command.track.order");
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            } else {
                targetTracks = targetTracks
                    .Where(target => target != DocManager.Inst.Project.tracks.Last())
                    .OrderByDescending(target => target.TrackNo)
                    .ToList();
            }
            foreach (var target in targetTracks) {
                DocManager.Inst.ExecuteCmd(new MoveTrackCommand(DocManager.Inst.Project, target, false));
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void Rename() {
            var dialog = new TypeInDialog();
            dialog.Title = ThemeManager.GetString("tracks.rename");
            dialog.SetText(track.TrackName);
            dialog.onFinish = name => {
                if (!string.IsNullOrWhiteSpace(name) && name != track.TrackName) {
                    DocManager.Inst.StartUndoGroup("command.track.setting");
                    var targetTracks = DocManager.Inst.Project.tracks
                        .Where(projectTrack => projectTrack != null)
                        .Where(IsTrackSelected)
                        .ToList();
                    if (targetTracks.Count < 2) {
                        TrackName = name;
                        DocManager.Inst.ExecuteCmd(new RenameTrackCommand(DocManager.Inst.Project, track, name));
                    } else {
                        for (int i = 0; i < targetTracks.Count; i++) {
                            string batchName = $"{name}_{i:000}";
                            DocManager.Inst.ExecuteCmd(new RenameTrackCommand(DocManager.Inst.Project, targetTracks[i], batchName));
                        }
                    }
                    DocManager.Inst.EndUndoGroup();
                }
            };
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null) {
                dialog.ShowDialog(desktop.MainWindow);
            }
        }

        public async void SelectTrackColor() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            }
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
                || desktop.MainWindow == null) {
                return;
            }
            foreach (var target in targetTracks) {
                var dialog = new TrackColorDialog {
                    DataContext = new TrackColorViewModel(target),
                };
                await dialog.ShowDialog(desktop.MainWindow);
            }
            TrackAccentColor = ThemeManager.GetTrackColor(track.TrackColor).AccentColor;
            TrackColor = Preferences.Default.UseTrackColor
                ? ThemeManager.GetTrackColor(track.TrackColor)
                : ThemeManager.GetTrackColor("Blue");
            RefreshSelectionStyle();
        }

        public void Duplicate() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            } else {
                targetTracks = targetTracks
                    .OrderByDescending(target => target.TrackNo)
                    .ToList();
            }
            DocManager.Inst.StartUndoGroup("command.track.duplicate");
            foreach (var source in targetTracks) {
                var sourceTrackNo = source.TrackNo;
                var newTrack = new UTrack(source.TrackName + "_copy") {
                    TrackNo = sourceTrackNo + 1,
                    Singer = source.Singer,
                    Phonemizer = source.Phonemizer,
                    RendererSettings = source.RendererSettings,
                    Mute = source.Mute,
                    Muted = source.Muted,
                    Solo = false,
                    Volume = source.Volume,
                    Pan = source.Pan,
                    TrackColor = source.TrackColor,
                    TrackExpressions = source.TrackExpressions.Select(exp => exp.Clone()).ToList(),
                };
                DocManager.Inst.ExecuteCmd(new AddTrackCommand(DocManager.Inst.Project, newTrack));
                var parts = DocManager.Inst.Project.parts
                    .Where(part => part.trackNo == sourceTrackNo)
                    .Select(part => part.Clone()).ToList();
                foreach (var part in parts) {
                    part.trackNo = newTrack.TrackNo;
                    DocManager.Inst.ExecuteCmd(new AddPartCommand(DocManager.Inst.Project, part));
                }
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void DuplicateSettings() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            } else {
                targetTracks = targetTracks
                    .OrderByDescending(target => target.TrackNo)
                    .ToList();
            }
            DocManager.Inst.StartUndoGroup("command.track.duplicate");
            foreach (var source in targetTracks) {
                DocManager.Inst.ExecuteCmd(new AddTrackCommand(DocManager.Inst.Project, new UTrack(source.TrackName + "_copy") {
                    TrackNo = source.TrackNo + 1,
                    Singer = source.Singer,
                    Phonemizer = source.Phonemizer,
                    RendererSettings = source.RendererSettings,
                    Mute = source.Mute,
                    Muted = source.Muted,
                    Solo = false,
                    Volume = source.Volume,
                    Pan = source.Pan,
                    TrackColor = source.TrackColor,
                    TrackExpressions = source.TrackExpressions.Select(exp => exp.Clone()).ToList(),
                }));
            }
            DocManager.Inst.EndUndoGroup();
        }

        public void StandardizeSettings() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count <= 1) {
                targetTracks = DocManager.Inst.Project.tracks.ToList();
            }
            var phonemizerFactory = PhonemizerFactory.Get(track.Phonemizer.GetType());
            DocManager.Inst.StartUndoGroup("command.track.setting");
            foreach (var targetTrack in targetTracks) {
                if (targetTrack == track) {
                    continue;
                }
                if (track.Singer != targetTrack.Singer) {
                    ApplySingerToTrack(targetTrack, track.Singer);
                }
                if (targetTrack.Phonemizer.GetType() != track.Phonemizer.GetType()) {
                    var phonemizer = phonemizerFactory?.Create();
                    if (phonemizer != null && IsPhonemizerAllowedForTrack(phonemizerFactory, targetTrack)) {
                        DocManager.Inst.ExecuteCmd(new TrackChangePhonemizerCommand(DocManager.Inst.Project, targetTrack, phonemizer));
                    }
                }
                DocManager.Inst.ExecuteCmd(new TrackChangeRenderSettingCommand(
                    DocManager.Inst.Project,
                    targetTrack,
                    track.RendererSettings.Clone()));
                DocManager.Inst.ExecuteCmd(new TrackChangeSettingsCommand(
                    DocManager.Inst.Project,
                    targetTrack,
                    track.Mute,
                    track.Volume,
                    track.Pan));
                DocManager.Inst.ExecuteCmd(new ChangeTrackColorCommand(
                    DocManager.Inst.Project,
                    targetTrack,
                    track.TrackColor));
                DocManager.Inst.ExecuteCmd(new ConfigureExpressionsCommand(
                    DocManager.Inst.Project,
                    DocManager.Inst.Project.expressions.Values.ToArray(),
                    targetTrack,
                    track.TrackExpressions.Select(exp => exp.Clone()).ToArray()));
            }
            DocManager.Inst.EndUndoGroup();
            MessageBus.Current.SendMessage(new TracksRefreshEvent());
            MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
        }

        public void RotateSelectedTrackSingers() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .OrderBy(targetTrack => targetTrack.TrackNo)
                .ToList();
            if (targetTracks.Count <= 1) {
                targetTracks = DocManager.Inst.Project.tracks.ToList();
            }
            var singers = targetTracks
                .Select(targetTrack => targetTrack.Singer)
                .ToList();
            DocManager.Inst.StartUndoGroup("command.track.singer");
            for (int i = 0; i < targetTracks.Count; i++) {
                var singer = singers[(i + 1) % singers.Count];
                ApplySingerToTrack(targetTracks[i], singer);
            }
            DocManager.Inst.EndUndoGroup();
            DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(-1, true));
            MessageBus.Current.SendMessage(new TracksRefreshEvent());
            MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
        }

        public void VoiceColorRemapping() {
            var targetTracks = DocManager.Inst.Project.tracks
                .Where(projectTrack => projectTrack != null)
                .Where(IsTrackSelected)
                .ToList();
            if (targetTracks.Count < 2) {
                targetTracks = new List<UTrack> { track };
            }
            foreach (var target in targetTracks) {
                if (target.Singer != null && target.Singer.Found && target.VoiceColorExp != null) {
                    DocManager.Inst.ExecuteCmd(new VoiceColorRemappingNotification(target.TrackNo, false));
                }
            }
        }

        public void OpenMixFxDialog() {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && desktop.MainWindow != null) {
                var dialog = new MixFxDialog(track);
                dialog.ShowDialog(desktop.MainWindow);
            }
        }
    }
}
