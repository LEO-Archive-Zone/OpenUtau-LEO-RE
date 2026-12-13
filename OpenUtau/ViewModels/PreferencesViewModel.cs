using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenUtau.App;
using OpenUtau.Audio;
using OpenUtau.Classic;
using OpenUtau.Core;
using OpenUtau.Core.Render;
using OpenUtau.Core.SignalChain;
using OpenUtau.Core.Util;
using OpenUtau.Colors;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.SourceGenerators;
using Serilog;
using Avalonia.Input;
using System.Collections.ObjectModel;
using System.Reactive;
using OpenUtau.Core.Editing;
using Avalonia.Media;

namespace OpenUtau.App.ViewModels {
    public partial class LyricsHelperOption {
        public readonly Type klass;
        public LyricsHelperOption(Type klass) {
            this.klass = klass;
        }
        public override string ToString() {
            return klass.Name;
        }
    }
    public partial class ShortcutsRefreshEvent { }
    public partial class ShortcutItemViewModel : ViewModelBase {
        public string ActionName { get; set; } = string.Empty;
        public string ActionId { get; set; } = string.Empty;
        
        [Reactive] public partial Key Key { get; set; }
        [Reactive] public partial KeyModifiers Modifiers { get; set; }
        [Reactive] public partial bool IsListening { get; set; }

        public string DisplayString {
            get {
                if (IsListening) return ThemeManager.GetString("prefs.shortcuts.listening") ?? "Press keys...";
                string mods = KeyTranslator.GetFriendlyModifiersName(Modifiers);
                string friendlyKey = KeyTranslator.GetFriendlyName(Key.ToString());
                if (!string.IsNullOrEmpty(mods)) {
                    return KeyTranslator.IsMac ? $"{mods}{friendlyKey}" : $"{mods} + {friendlyKey}";
                }
                
                return friendlyKey;
            }
        }

        public void RefreshDisplay() {
            this.RaisePropertyChanged(nameof(DisplayString));
        }
    }
    public partial class PreferencesViewModel : ViewModelBase {
        // General
        private CultureInfo? language;
        private CultureInfo? sortingOrder;

        public List<CultureInfo>? Languages { get; }
        public CultureInfo? Language {
            get => language;
            set => this.RaiseAndSetIfChanged(ref language, value);
        }
        public List<CultureInfo>? SortingOrders { get; }
        public CultureInfo? SortingOrder {
            get => sortingOrder;
            set => this.RaiseAndSetIfChanged(ref sortingOrder, value);
        }
        // Release channel index: 0 = stable, 1 = beta, 2 = alpha.
        [Reactive] public partial int Channel { get; set; }

        // Playback
        private List<AudioOutputDevice>? audioOutputDevices;
        private AudioOutputDevice? audioOutputDevice;

        public List<AudioOutputDevice>? AudioOutputDevices {
            get => audioOutputDevices;
            set => this.RaiseAndSetIfChanged(ref audioOutputDevices, value);
        }
        public AudioOutputDevice? AudioOutputDevice {
            get => audioOutputDevice;
            set => this.RaiseAndSetIfChanged(ref audioOutputDevice, value);
        }
        [Reactive] public partial bool UseSystemDefaultDevice { get; set; }
        [Reactive] public partial int PreferPortAudio { get; set; }
        [Reactive] public partial int LockStartTime { get; set; }
        [Reactive] public partial int PlaybackAutoScroll { get; set; }
        [Reactive] public partial double PlayPosMarkerMargin { get; set; }
        [Reactive] public partial bool UseModernPlayhead { get; set; }
        [Reactive] public partial bool PlaybackPitchFollowEnabled { get; set; }
        [Reactive] public partial int PlaybackPitchFollowSemitoneThreshold { get; set; }
        [Reactive] public partial double PlaybackPitchFollowVerticalPosition { get; set; }
        [Reactive] public partial double PlaybackPitchFollowFrameSmoothing { get; set; }
        [Reactive] public partial bool PlaybackPitchFollowShowPath { get; set; }
        [Reactive] public partial bool ExperimentalInvalidatePlaybackOnEdit { get; set; }

        // Paths
        public string SingerPath => PathManager.Inst.SingersPath;
        public string AdditionalSingersPath => PathManager.Inst.AdditionalSingersPath;
        [Reactive] public partial bool InstallToAdditionalSingersPath { get; set; }
        [Reactive] public partial bool LoadDeepFolders { get; set; }

        // Editing
        public List<LyricsHelperOption> LyricsHelpers { get; } =
            ActiveLyricsHelper.Inst.Available
                .Select(klass => new LyricsHelperOption(klass))
                .ToList();
        [Reactive] public partial LyricsHelperOption? LyricsHelper { get; set; }
        [Reactive] public partial bool LyricsHelperBrackets { get; set; }
        [Reactive] public partial bool PenPlusDefault { get; set; }

        // Render
        [Reactive] public partial bool PreRender { get; set; }
        [Reactive] public partial int NumRenderThreads { get; set; }
        public int LogicalCoreCount {
            get => Environment.ProcessorCount;
        }
        public bool HighThreads => highThreads.Value;
        public int SafeMaxThreadCount {
            get => Math.Min(8, LogicalCoreCount / 2);
        }
        [Reactive] public partial bool SkipRenderingMutedTracks { get; set; }
        [Reactive] public partial bool ClearCacheOnQuit { get; set; }
        public List<string> OnnxRunnerOptions { get; set; }
        [Reactive] public partial string OnnxRunner { get; set; }
        public List<GpuInfo> OnnxGpuOptions { get; set; }
        [Reactive] public partial GpuInfo OnnxGpu { get; set; }
        public bool ShowOnnxGpu => showOnnxGpu.Value;

        public List<string> MergePhrasesSecs { get; } = new List<string> { "Auto", "2.5", "5", "7.5", "10" };
        [Reactive] public partial int MergePhrasesSecIndex { get; set; }

        // GAME backend (onnx / ggml)
        public List<string> GameBackendOptions { get; } = new() { "ONNX", "GGML" };
        [Reactive] public partial string GameBackend { get; set; }

        // Appearance
        [Reactive] public partial string ThemeName { get; set; }
        /// <summary>-100 cold … 0 … +100 warm. Stored as Preferences.ThemeTemperature.</summary>
        [Reactive] public partial int ThemeColorTemperature { get; set; }
        /// <summary>0…100 blend toward ThemeTintColor.</summary>
        [Reactive] public partial int ThemeTintAmount { get; set; }
        [Reactive] public partial Color ThemeTintColor { get; set; }
        [Reactive] public partial int DegreeStyle { get; set; }
        [Reactive] public partial int PianoKeyStyle { get; set; }
        [Reactive] public partial bool ShowPianoKeyNames { get; set; }
        [Reactive] public partial int PianoSound { get; set; }
        [Reactive] public partial int NotePhonemes { get; set; }
        [Reactive] public partial int PlaybackAnimation { get; set; }
        [Reactive] public partial int TransportPosition { get; set; }
        /// <summary>Curves that go along with notes: none, pitch, all.</summary>
        [Reactive] public partial int CurveFollow { get; set; }
        public bool CurveFollowOff => CurveFollow == 0;
        public bool CurveFollowPitch => CurveFollow == 1;
        public bool CurveFollowAll => CurveFollow == 2;
        public bool CurveFollowOn => CurveFollow != 0;
        [Reactive] public partial int TransportStyle { get; set; }
        [Reactive] public partial bool DimSungNotes { get; set; }
        public bool IsModernPianoKeyStyle => PianoKeyStyle == 1;
        public bool IsModernPlaybackAnimation => PlaybackAnimation == 1;
        [Reactive] public partial bool UseTrackColor { get; set; }
        [Reactive] public partial bool TintPianoRollBackgroundWithTrackColor { get; set; }
        [Reactive] public partial bool CycleTwilightTrackColors { get; set; }
        [Reactive] public partial TrackColor DefaultTrackColor { get; set; }
        [Reactive] public partial bool ShowPortrait { get; set; }
        [Reactive] public partial bool ShowIcon { get; set; }
        [Reactive] public partial bool ShowGhostNotes { get; set; }
        // Upstream 0.1.576 appearance options.
        [Reactive] public partial bool NoteHoverGlow { get; set; }
        [Reactive] public partial bool ReduceAnimations { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteHighlight { get; set; }
        [Reactive] public partial bool ShowPlaybackNoteBounce { get; set; }
        [Reactive] public partial bool DetachPianoRoll { get; set; }
        // Upstream 0.1.576 playback options: audio back end and metronome.
        [Reactive] public partial uint AudioBackEnd { get; set; }
        [Reactive] public partial int MetronomeVolume { get; set; }
        [Reactive] public partial int MetronomeHighFrequency { get; set; }
        [Reactive] public partial int MetronomeLowFrequency { get; set; }
        [Reactive] public partial bool ShowNoteBorder { get; set; }
        [Reactive] public partial double NoteBorderThickness { get; set; }
        [Reactive] public partial bool SolidTickGridLines { get; set; }
        [Reactive] public partial bool SolidExpPanelGridLines { get; set; }
        [Reactive] public partial double NoteOpacity { get; set; }
        [Reactive] public partial double NoteCornerRadius { get; set; }
        [Reactive] public partial int NoteStyle { get; set; }
        [Reactive] public partial int NoteShape { get; set; }
        /// <summary>The note opacity slider only matters for Gas notes.</summary>
        public bool IsGasNoteStyle => NoteStyle == 2;
        /// <summary>The corner slider only matters for Rounded notes.</summary>
        public bool IsRoundedNoteShape => NoteShape == 0;
        [Reactive] public partial bool ThemeEditable { get; set; }
        public List<string> ThemeItems => ThemeManager.GetAvailableThemes();
        public ObservableCollection<ThemePickerItemViewModel> BuiltInThemePickerItems { get; } = new();
        public ObservableCollection<ThemePickerItemViewModel> BuiltInCustomThemePickerItems { get; } = new();
        public ObservableCollection<ThemePickerItemViewModel> HubThemePickerItems { get; } = new();
        public ObservableCollection<ThemePickerItemViewModel> CustomThemePickerItems { get; } = new();
        public bool IsThemeEditorOpen => Views.ThemeEditorWindow.IsOpen || ThemeEditorDockState.IsOpen;

        // UTAU
        public List<string> DefaultRendererOptions { get; set; }
        [Reactive] public partial string DefaultRenderer { get; set; }
        [Reactive] public partial int OtoEditor { get; set; }
        public string VLabelerPath => Preferences.Default.VLabelerPath;
        public string SetParamPath => Preferences.Default.SetParamPath;

        // Diffsinger
        public static readonly List<int> DiffSingerStepsChoices = new List<int> {
            1, 2, 5, 10, 20, 30, 40, 50, 100, 200, 500, 1000,
        };
        public List<int> DiffSingerStepsOptions { get; } = DiffSingerStepsChoices;
        public List<int> DiffSingerStepsVarianceOptions { get; } = DiffSingerStepsChoices;
        public List<int> DiffSingerStepsPitchOptions { get; } = DiffSingerStepsChoices;
        [Reactive] public partial int DiffSingerSteps { get; set; }
        [Reactive] public partial int DiffSingerStepsVariance { get; set; }
        [Reactive] public partial int DiffSingerStepsPitch { get; set; }
        [Reactive] public partial double DiffSingerDepth { get; set; }
        [Reactive] public partial bool DiffSingerTensorCache { get; set; }
        [Reactive] public partial bool DiffSingerVarianceLocalPitchPatch { get; set; }
        [Reactive] public partial bool DiffSingerUnvoicedConsonantAcousticF0Interpolate { get; set; }
        [Reactive] public partial bool DiffSingerShowAcousticF0PatchPreview { get; set; }
        [Reactive] public partial bool DiffSingerLangCodeHide { get; set; }
        [Reactive] public partial bool DiffSingerPhonemePanelMode { get; set; }
        [Reactive] public partial bool DiffSingerPhonemePanelAuto { get; set; }
        [Reactive] public partial bool DiffSingerLocalRetaking { get; set; }
        [Reactive] public partial bool DiffSingerShowRenderPhraseBoundaries { get; set; }

        // Advanced
        [Reactive] public partial bool RememberMid { get; set; }
        [Reactive] public partial bool RememberUst { get; set; }
        [Reactive] public partial bool RememberVsqx { get; set; }
        [Reactive] public partial bool Wayland { get; set; }
        public string WinePath => Preferences.Default.WinePath;
        [Reactive] public partial bool DefaultSnapCurve { get; set; }

        private readonly ObservableAsPropertyHelper<bool> highThreads;
        private readonly ObservableAsPropertyHelper<bool> showOnnxGpu;

        // WhenAnyValue emits the current value immediately on subscribe, not just on
        // change. For preferences that just need to persist changes to disk, that
        // means every subscription below would call Preferences.Save() once during
        // construction with the value that was just loaded from disk - Skip(1) drops
        // that redundant initial emission and keeps only real changes.
        void PersistOn<T>(IObservable<T> source, Action<T> assign) where T : notnull {
            source.Skip(1).Subscribe(v => {
                assign(v);
                Preferences.Save();
            });
        }

        // Shortcuts
        [Reactive] public partial ShortcutItemViewModel? ActiveShortcut { get; set; }
        public void ListenForShortcut(ShortcutItemViewModel item) {
            // Cancel any existing listening item
            if (ActiveShortcut != null) {
                ActiveShortcut.IsListening = false;
                ActiveShortcut.RefreshDisplay();
            }

            ActiveShortcut = item;
            ActiveShortcut.IsListening = true;
            ActiveShortcut.RefreshDisplay();
        }

        private void SaveShortcuts() {
            Preferences.Default.Shortcuts.Clear();
            foreach (var sc in allShortcuts) { 
                Preferences.Default.Shortcuts.Add(new Preferences.ShortcutBinding {
                    ActionId = sc.ActionId,
                    KeyName = sc.Key.ToString(),
                    ModifiersName = sc.Modifiers.ToString()
                });
            }
            Preferences.Save();
            MessageBus.Current.SendMessage(new ShortcutsRefreshEvent());
        }

        public void AssignShortcut(Key key, KeyModifiers modifiers) {
            if (ActiveShortcut == null) return;
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin) {
                return;
            }

            var duplicate = allShortcuts.FirstOrDefault(s => s != ActiveShortcut && s.Key == key && s.Modifiers == modifiers);
            
            if (duplicate != null) {
                ActiveShortcut.IsListening = false;
                ActiveShortcut.RefreshDisplay();
                ActiveShortcut = null;
                string formatString = ThemeManager.GetString("prefs.shortcuts.duplicate") ?? "The shortcut '{0}' is already assigned to '{1}'.";
                string message = string.Format(formatString, duplicate.DisplayString, duplicate.ActionName);
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(message));
                return; 
            }
            ActiveShortcut.Key = key;
            ActiveShortcut.Modifiers = modifiers;
            ActiveShortcut.IsListening = false;
            ActiveShortcut.RefreshDisplay();
            ActiveShortcut = null;
            SaveShortcuts();
        }

        public void ResetShortcut(ShortcutItemViewModel item) {
            var defaults = new Preferences.SerializablePreferences().Shortcuts;
            var defaultBinding = defaults.FirstOrDefault(s => s.ActionId == item.ActionId);
            
            if (defaultBinding != null && 
                Enum.TryParse<Key>(defaultBinding.KeyName, out var defKey) && 
                Enum.TryParse<KeyModifiers>(defaultBinding.ModifiersName, out var defMods)) {
                
                item.Key = defKey;
                item.Modifiers = defMods;
            } else {
                item.Key = Key.None;
                item.Modifiers = KeyModifiers.None;
            }
            item.IsListening = false;
            item.RefreshDisplay();
            SaveShortcuts();
        }

        public void ResetAllShortcuts() {
            var defaults = new Preferences.SerializablePreferences().Shortcuts;

            Preferences.Default.Shortcuts = defaults.ToList(); 
            Preferences.Save(); 
            foreach (var item in allShortcuts) {
                var defaultBinding = defaults.FirstOrDefault(s => s.ActionId == item.ActionId);
                
                if (defaultBinding != null && 
                    Enum.TryParse<Key>(defaultBinding.KeyName, out var defKey) && 
                    Enum.TryParse<KeyModifiers>(defaultBinding.ModifiersName, out var defMods)) {
                    
                    item.Key = defKey;
                    item.Modifiers = defMods;
                } else {
                    item.Key = Key.None;
                    item.Modifiers = KeyModifiers.None;
                }
                
                item.IsListening = false;
                item.RefreshDisplay();
            }
            SaveShortcuts(); 
        }
        private List<ShortcutItemViewModel> allShortcuts = new List<ShortcutItemViewModel>();
        public ObservableCollection<ShortcutItemViewModel> FilteredShortcuts { get; } = new ObservableCollection<ShortcutItemViewModel>();
        [Reactive] public partial string ShortcutSearchText { get; set; } = string.Empty;
        public ReactiveCommand<ShortcutItemViewModel, RxVoid> ListenForShortcutCommand { get; }

        public PreferencesViewModel() {
            // Upstream 0.1.576: derived UI-only state.
            this.WhenAnyValue(vm => vm.NumRenderThreads)
                .Select(n => n > SafeMaxThreadCount)
                .ToProperty(this, vm => vm.HighThreads, out highThreads);
            this.WhenAnyValue(vm => vm.OnnxRunner)
                .Select(runner => runner == "DirectML" || runner == "CUDA")
                .ToProperty(this, vm => vm.ShowOnnxGpu, out showOnnxGpu);
            ListenForShortcutCommand = ReactiveCommand.Create<ShortcutItemViewModel>(ListenForShortcut);

            var validActionIds = new HashSet<string>();
            
            var defaultShortcuts = new Preferences.SerializablePreferences().Shortcuts;
            foreach (var sc in defaultShortcuts) {
                validActionIds.Add(sc.ActionId);
            }
            foreach (var type in DocManager.Inst.ExternalBatchEditTypes) {
                try { if (Activator.CreateInstance(type) is BatchEdit edit) validActionIds.Add(edit.Name); } catch { }
            }
            if (DocManager.Inst.Plugins != null) {
                foreach (var plugin in DocManager.Inst.Plugins) {
                    validActionIds.Add(plugin.Name);
                }
            }
            if (Preferences.Default.Shortcuts != null) {
                var orderedShortcuts = new List<Preferences.ShortcutBinding>();
                bool requiresSave = false;

                foreach (var defaultBinding in defaultShortcuts) {
                    var userBinding = Preferences.Default.Shortcuts.FirstOrDefault(s => s.ActionId == defaultBinding.ActionId);

                    if (userBinding != null) {
                        orderedShortcuts.Add(userBinding);
                    } else {
                        orderedShortcuts.Add(new Preferences.ShortcutBinding {
                            ActionId = defaultBinding.ActionId,
                            KeyName = defaultBinding.KeyName,
                            ModifiersName = defaultBinding.ModifiersName
                        });
                        requiresSave = true;
                    }
                }

                foreach (var userBinding in Preferences.Default.Shortcuts) {
                    bool isDefault = defaultShortcuts.Any(d => d.ActionId == userBinding.ActionId);
                    bool isValidPlugin = validActionIds.Contains(userBinding.ActionId);

                    if (!isDefault && isValidPlugin) {
                        orderedShortcuts.Add(userBinding);
                    }
                }

                if (Preferences.Default.Shortcuts.Count != orderedShortcuts.Count) {
                    requiresSave = true;
                } else {
                    for (int i = 0; i < orderedShortcuts.Count; i++) {
                        if (Preferences.Default.Shortcuts[i].ActionId != orderedShortcuts[i].ActionId) {
                            requiresSave = true;
                            break;
                        }
                    }
                }

                if (requiresSave) {
                    Preferences.Default.Shortcuts = orderedShortcuts;
                    Preferences.Save();
                }
            }

            if (Preferences.Default.Shortcuts != null) {
                foreach (var binding in Preferences.Default.Shortcuts) {
                    
                    Key parsedKey = Key.None;
                    KeyModifiers parsedMods = KeyModifiers.None;
                    
                    if (!string.IsNullOrEmpty(binding.KeyName)) {
                        Enum.TryParse(binding.KeyName, out parsedKey);
                    }
                    if (!string.IsNullOrEmpty(binding.ModifiersName)) {
                        Enum.TryParse(binding.ModifiersName, out parsedMods);
                    }

                    string lookupKey = "shortcut." + binding.ActionId;
                    string displayName = ThemeManager.GetString(lookupKey);
                    
                    if (string.IsNullOrEmpty(displayName) || displayName == lookupKey) {
                        displayName = ThemeManager.GetString(binding.ActionId);
                    }

                    if (string.IsNullOrEmpty(displayName) || displayName == binding.ActionId) {
                        displayName = binding.ActionId;
                    }

                    if (displayName.StartsWith("shortcut.")) {
                        displayName = displayName.Substring(9);
                    }

                    allShortcuts.Add(new ShortcutItemViewModel {
                        ActionId = binding.ActionId,
                        ActionName = displayName,
                        Key = parsedKey,
                        Modifiers = parsedMods
                    });
                }
            }
            
            // external batch edits
            foreach (var type in DocManager.Inst.ExternalBatchEditTypes) {
                try {
                    if (Activator.CreateInstance(type) is BatchEdit edit) {
                        
                        var savedSc = Preferences.Default.Shortcuts?.FirstOrDefault(s => s.ActionId == edit.Name);
                        Key savedKey = Key.None;
                        KeyModifiers savedMods = KeyModifiers.None;
                        
                        if (savedSc != null) {
                            Enum.TryParse(savedSc.KeyName, out savedKey);
                            Enum.TryParse(savedSc.ModifiersName, out savedMods);
                        }

                        string pluginName = edit.Name;
                        if (allShortcuts.Any(s => s.ActionId == pluginName)) {
                            continue; 
                        }
                        
                        string lookupKey = "shortcut." + pluginName;
                        string displayName = ThemeManager.GetString(lookupKey);
                        
                        if (string.IsNullOrEmpty(displayName) || displayName == lookupKey) {
                            displayName = pluginName;
                        }
                        if (displayName.StartsWith("shortcut.")) {
                            displayName = displayName.Substring(9);
                        }

                        allShortcuts.Add(new ShortcutItemViewModel {
                            ActionId = pluginName, 
                            ActionName = displayName,
                            Key = savedKey,
                            Modifiers = savedMods
                        });
                    }
                } catch { 
                }
            }
            
            // legacy plugins
            if (DocManager.Inst.Plugins != null) {
                foreach (var plugin in DocManager.Inst.Plugins) {
                    try {
                        var savedSc = Preferences.Default.Shortcuts?.FirstOrDefault(s => s.ActionId == plugin.Name);
                        
                        Key savedKey = Key.None;
                        KeyModifiers savedMods = KeyModifiers.None;
                        
                        if (savedSc != null) {
                            Enum.TryParse(savedSc.KeyName, out savedKey);
                            Enum.TryParse(savedSc.ModifiersName, out savedMods);
                        }

                        string pluginName = plugin.Name;
                        string lookupKey = "shortcut." + pluginName;
                        string displayName = ThemeManager.GetString(lookupKey);
                        
                        if (string.IsNullOrEmpty(displayName) || displayName == lookupKey) {
                            displayName = pluginName;
                        }

                        if (displayName.StartsWith("shortcut.")) {
                            displayName = displayName.Substring(9);
                        }

                        string legacyTag = ThemeManager.GetString("pianoroll.menu.part.legacypluginexp.shortcuts");
                        if (string.IsNullOrEmpty(legacyTag) || legacyTag == "pianoroll.menu.part.legacypluginexp.shortcuts") {
                            legacyTag = "(legacy)";
                        }

                        var existingItem = allShortcuts.FirstOrDefault(s => s.ActionId == pluginName);
                        if (existingItem != null) {
                            if (!existingItem.ActionName.EndsWith(legacyTag)) {
                                existingItem.ActionName = $"{existingItem.ActionName} {legacyTag}";
                            }
                            continue;
                        }

                        allShortcuts.Add(new ShortcutItemViewModel {
                            ActionId = pluginName, 
                            ActionName = $"{displayName} {legacyTag}",
                            Key = savedKey,
                            Modifiers = savedMods
                        });
                    } catch {
                        
                    }
                }
            }

            var uniqueShortcuts = allShortcuts
                .GroupBy(sc => sc.ActionId)
                .Select(group => group.First())
                .ToList();

            allShortcuts.Clear();
            foreach (var sc in uniqueShortcuts) {
                allShortcuts.Add(sc);
            }

            this.WhenAnyValue(vm => vm.ShortcutSearchText)
            .Subscribe(text => {
                FilteredShortcuts.Clear();
                var lowerText = text?.ToLowerInvariant() ?? string.Empty;
                foreach (var sc in allShortcuts) {
                    if (string.IsNullOrEmpty(lowerText) || 
                        sc.ActionName.ToLowerInvariant().Contains(lowerText) || 
                        sc.DisplayString.ToLowerInvariant().Contains(lowerText)) {
                        FilteredShortcuts.Add(sc);
                    }
                }
            });

            var audioOutput = PlaybackManager.Inst.AudioOutput;
            if (audioOutput != null) {
                AudioOutputDevices = audioOutput.GetOutputDevices();
                int deviceNumber = audioOutput.DeviceNumber;
                var device = AudioOutputDevices.FirstOrDefault(d => d.deviceNumber == deviceNumber);
                if (device != null) {
                    AudioOutputDevice = device;
                }
            }
            UseSystemDefaultDevice = Preferences.Default.UseSystemDefaultAudioDevice;
            AudioBackEnd = Preferences.Default.AudioBackEnd;
            MetronomeVolume = Preferences.Default.MetronomeVolume;
            MetronomeHighFrequency = Preferences.Default.MetronomeHighFrequency;
            MetronomeLowFrequency = Preferences.Default.MetronomeLowFrequency;
            NoteHoverGlow = Preferences.Default.NoteHoverGlow;
            ReduceAnimations = Preferences.Default.ReduceAnimations;
            ShowPlaybackNoteHighlight = Preferences.Default.ShowPlaybackNoteHighlight;
            ShowPlaybackNoteBounce = Preferences.Default.ShowPlaybackNoteBounce;
            DetachPianoRoll = Preferences.Default.DetachPianoRoll;
            Channel = Preferences.Default.Channel switch {
                "beta" => 1,
                "alpha" => 2,
                _ => 0
            };
            PlaybackAutoScroll = Preferences.Default.PlaybackAutoScroll;
            PlayPosMarkerMargin = Preferences.Default.PlayPosMarkerMargin;
            UseModernPlayhead = Preferences.Default.UseModernPlayhead;
            PlaybackPitchFollowEnabled = Preferences.Default.PlaybackPitchFollowEnabled;
            PlaybackPitchFollowSemitoneThreshold = Preferences.Default.PlaybackPitchFollowSemitoneThreshold;
            PlaybackPitchFollowVerticalPosition = Preferences.Default.PlaybackPitchFollowVerticalPosition;
            PlaybackPitchFollowFrameSmoothing = Preferences.Default.PlaybackPitchFollowFrameSmoothing;
            PlaybackPitchFollowShowPath = Preferences.Default.PlaybackPitchFollowShowPath;
            ExperimentalInvalidatePlaybackOnEdit = Preferences.Default.ExperimentalInvalidatePlaybackOnEdit;
            LockStartTime = Preferences.Default.LockStartTime;
            InstallToAdditionalSingersPath = Preferences.Default.InstallToAdditionalSingersPath;
            LoadDeepFolders = Preferences.Default.LoadDeepFolderSinger;
            ToolsManager.Inst.Initialize();
            var pattern = new Regex(@"Strings\.([\w-]+)\.axaml");
            Languages = App.GetLanguages().Keys
                .Select(lang => CultureInfo.GetCultureInfo(lang))
                .ToList();
            Language = string.IsNullOrEmpty(Preferences.Default.Language)
                ? null
                : CultureInfo.GetCultureInfo(Preferences.Default.Language);
            SortingOrders = Languages.ToList();
            SortingOrders.Insert(0, CultureInfo.InvariantCulture);
            SortingOrder = Preferences.Default.SortingOrder == null ? Language
                : string.IsNullOrEmpty(Preferences.Default.SortingOrder) ? CultureInfo.InvariantCulture
                : CultureInfo.GetCultureInfo(Preferences.Default.SortingOrder);
            PreRender = Preferences.Default.PreRender;
            DefaultRendererOptions = Renderers.getRendererOptions();
            DefaultRenderer = String.IsNullOrEmpty(Preferences.Default.DefaultRenderer) ?
               DefaultRendererOptions[0] : Preferences.Default.DefaultRenderer;
            NumRenderThreads = Preferences.Default.NumRenderThreads;
            OnnxRunnerOptions = Onnx.getRunnerOptions();
            OnnxRunner = String.IsNullOrEmpty(Preferences.Default.OnnxRunner) ?
               OnnxRunnerOptions[0] : Preferences.Default.OnnxRunner;
            OnnxGpuOptions = Onnx.getGpuInfo();
            OnnxGpu = OnnxGpuOptions.Count > 0
                ? OnnxGpuOptions.FirstOrDefault(x => x.deviceId == Preferences.Default.OnnxGpu, OnnxGpuOptions[0])
                : new GpuInfo();
            MergePhrasesSecIndex = Math.Max(0, MergePhrasesSecs.IndexOf(
                Preferences.Default.MergePhrasesSec == 0
                    ? "Auto"
                    : Preferences.Default.MergePhrasesSec.ToString()));
            // GAME backend: ONNX is the default, GGML is available when installed.
            // The options list always includes both so the ComboBox UX is stable.
            GameBackend = Preferences.Default.GameBackend switch {
                "ggml" => "GGML",
                _ => "ONNX",  // default / empty / unrecognized all map to ONNX
            };
            DiffSingerDepth = Preferences.Default.DiffSingerDepth * 100;
            DiffSingerSteps = Preferences.Default.DiffSingerSteps;
            DiffSingerStepsVariance = Preferences.Default.DiffSingerStepsVariance;
            DiffSingerStepsPitch = Preferences.Default.DiffSingerStepsPitch;
            DiffSingerTensorCache = Preferences.Default.DiffSingerTensorCache;
            DiffSingerVarianceLocalPitchPatch = Preferences.Default.DiffSingerVarianceLocalPitchPatch;
            DiffSingerUnvoicedConsonantAcousticF0Interpolate = Preferences.Default.DiffSingerUnvoicedConsonantAcousticF0Interpolate;
            DiffSingerShowAcousticF0PatchPreview = Preferences.Default.DiffSingerShowAcousticF0PatchPreview;
            DiffSingerLangCodeHide = Preferences.Default.DiffSingerLangCodeHide;
            DiffSingerPhonemePanelMode = Preferences.Default.DiffSingerPhonemePanelMode;
            DiffSingerPhonemePanelAuto = Preferences.Default.DiffSingerPhonemePanelAuto;
            DiffSingerLocalRetaking = Preferences.Default.DiffSingerLocalRetaking;
            DiffSingerShowRenderPhraseBoundaries = Preferences.Default.DiffSingerShowRenderPhraseBoundaries;
            SkipRenderingMutedTracks = Preferences.Default.SkipRenderingMutedTracks;
            ThemeName = Preferences.Default.ThemeName;
            ThemeColorTemperature = Preferences.Default.ThemeTemperature;
            ThemeTintAmount = Preferences.Default.ThemeTintAmount;
            ThemeTintColor = ThemeTint.ParseOrDefault(Preferences.Default.ThemeTintColor);
            ThemeEditable = !BuiltInThemeLoader.IsBuiltInTheme(ThemeName)
                && !CustomTheme.IsPackageTheme(ThemeName)
                && !CustomTheme.IsHubTheme(ThemeName);
            RefreshThemePickerItems();
            MessageBus.Current.Listen<ThemeHubSyncedEvent>()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(_ => RefreshThemes());
            PenPlusDefault = Preferences.Default.PenPlusDefault;
            DegreeStyle = Preferences.Default.DegreeStyle;
            PianoKeyStyle = Preferences.Default.PianoKeyStyle == 1 ? 1 : 0;
            ShowPianoKeyNames = Preferences.Default.ShowPianoKeyNames;
            PianoSound = (int)PianoSounds.Selected;
            NotePhonemes = Math.Clamp(Preferences.Default.NotePhonemes, 0, 2);
            PlaybackAnimation = Preferences.Default.PlaybackAnimation == 1 ? 1 : 0;
            TransportPosition = Math.Clamp(Preferences.Default.TransportPosition, 0, 2);
            CurveFollow = Math.Clamp(Preferences.Default.CurveFollow, 0, 2);
            TransportStyle = Math.Clamp(Preferences.Default.TransportStyle, 0, 2);
            DimSungNotes = Preferences.Default.DimSungNotes;
            UseTrackColor = Preferences.Default.UseTrackColor;
            TintPianoRollBackgroundWithTrackColor = Preferences.Default.TintPianoRollBackgroundWithTrackColor;
            CycleTwilightTrackColors = Preferences.Default.CycleTwilightTrackColors;
            DefaultTrackColor = ThemeManager.GetTrackColor(Preferences.Default.DefaultTrackColor);
            ShowPortrait = Preferences.Default.ShowPortrait;
            ShowIcon = Preferences.Default.ShowIcon;
            ShowGhostNotes = Preferences.Default.ShowGhostNotes;
            ShowNoteBorder = Preferences.Default.ShowNoteBorder;
            NoteBorderThickness = Math.Clamp(Preferences.Default.NoteBorderThickness, 0.5, 4);
            SolidTickGridLines = Preferences.Default.SolidTickGridLines;
            SolidExpPanelGridLines = Preferences.Default.SolidExpPanelGridLines;
            NoteOpacity = Math.Clamp(Preferences.Default.NoteOpacity, 0.05, 1);
            NoteCornerRadius = Math.Clamp(Preferences.Default.NoteCornerRadius, 0, 12);
            NoteStyle = Math.Clamp(Preferences.Default.NoteStyle, 0, 2);
            NoteShape = Math.Clamp(Preferences.Default.NoteShape, 0, 4);
            LyricsHelper = LyricsHelpers.FirstOrDefault(option => option.klass.Equals(ActiveLyricsHelper.Inst.GetPreferred()));
            LyricsHelperBrackets = Preferences.Default.LyricsHelperBrackets;
            OtoEditor = Preferences.Default.OtoEditor;
            RememberMid = Preferences.Default.RememberMid;
            RememberUst = Preferences.Default.RememberUst;
            RememberVsqx = Preferences.Default.RememberVsqx;
            DefaultSnapCurve = Preferences.Default.DefaultSnapCurve;
            ClearCacheOnQuit = Preferences.Default.ClearCacheOnQuit;
            Wayland = Preferences.Default.UseWayland;

            MessageBus.Current.Listen<ThemeEditorStateChangedEvent>()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsThemeEditorOpen)));

            MessageBus.Current.Listen<ThemeEditorSavedEvent>()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(_ => RefreshThemes());

            MessageBus.Current.Listen<NotesRefreshEvent>()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(_ => {
                    if (DiffSingerPhonemePanelMode != Preferences.Default.DiffSingerPhonemePanelMode) {
                        DiffSingerPhonemePanelMode = Preferences.Default.DiffSingerPhonemePanelMode;
                    }
                });
            
            this.WhenAnyValue(vm => vm.UseSystemDefaultDevice)
                .Subscribe(useDefault => {
                    Preferences.Default.UseSystemDefaultAudioDevice = useDefault;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.AudioOutputDevice)
                .Skip(1)
                .OfType<AudioOutputDevice>()
                .SubscribeOn(AvaloniaScheduler.Instance)
                .Subscribe(device => {
                    if (UseSystemDefaultDevice) {
                        return;
                    }
                    if (PlaybackManager.Inst.AudioOutput != null) {
                        try {
                            PlaybackManager.Inst.AudioOutput.SelectDevice(device.guid, device.deviceNumber);
                        } catch (Exception e) {
                            DocManager.Inst.ExecuteCmd(new ErrorMessageNotification($"Failed to select device {device.name}", e));
                        }
                    }
                });
            this.WhenAnyValue(vm => vm.PreferPortAudio)
                .Subscribe(index => {
                    Preferences.Default.PreferPortAudio = index > 0;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackAutoScroll)
                .Subscribe(autoScroll => {
                    Preferences.Default.PlaybackAutoScroll = autoScroll;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlayPosMarkerMargin)
                .Subscribe(playPosMarkerMargin => {
                    Preferences.Default.PlayPosMarkerMargin = playPosMarkerMargin;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PlaybackPitchFollowEnabled)
                .Subscribe(enabled => {
                    Preferences.Default.PlaybackPitchFollowEnabled = enabled;
                    if (!enabled) {
                        PlaybackPitchFollowShowPath = false;
                        Preferences.Default.PlaybackPitchFollowShowPath = false;
                    }
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PlaybackPitchFollowSettingsChangedEvent());
                });
            this.WhenAnyValue(vm => vm.PlaybackPitchFollowSemitoneThreshold)
                .Subscribe(threshold => {
                    Preferences.Default.PlaybackPitchFollowSemitoneThreshold = Math.Clamp(threshold, 0, 24);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PlaybackPitchFollowSettingsChangedEvent());
                });
            this.WhenAnyValue(vm => vm.PlaybackPitchFollowVerticalPosition)
                .Subscribe(position => {
                    Preferences.Default.PlaybackPitchFollowVerticalPosition = Math.Clamp(position, 0.15, 0.85);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PlaybackPitchFollowSettingsChangedEvent());
                });
            this.WhenAnyValue(vm => vm.PlaybackPitchFollowFrameSmoothing)
                .Subscribe(smoothing => {
                    Preferences.Default.PlaybackPitchFollowFrameSmoothing = Math.Clamp(smoothing, 0.05, 1);
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PlaybackPitchFollowSettingsChangedEvent());
                });
            this.WhenAnyValue(vm => vm.PlaybackPitchFollowShowPath)
                .Subscribe(showPath => {
                    if (!Preferences.Default.PlaybackPitchFollowEnabled) {
                        return;
                    }
                    Preferences.Default.PlaybackPitchFollowShowPath = showPath;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PlaybackPitchFollowSettingsChangedEvent());
                });
            this.WhenAnyValue(vm => vm.UseModernPlayhead)
                .Subscribe(useModernPlayhead => {
                    Preferences.Default.UseModernPlayhead = useModernPlayhead;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesViewModel.PlayheadModeChangedEvent(useModernPlayhead));
                });
            this.WhenAnyValue(vm => vm.ExperimentalInvalidatePlaybackOnEdit)
                .Subscribe(experimentalInvalidatePlaybackOnEdit => {
                    Preferences.Default.ExperimentalInvalidatePlaybackOnEdit = experimentalInvalidatePlaybackOnEdit;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LockStartTime)
                .Subscribe(lockStartTime => {
                    Preferences.Default.LockStartTime = lockStartTime;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.InstallToAdditionalSingersPath)
                .Subscribe(additionalSingersPath => {
                    Preferences.Default.InstallToAdditionalSingersPath = additionalSingersPath;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.LoadDeepFolders)
                .Subscribe(loadDeepFolders => {
                    Preferences.Default.LoadDeepFolderSinger = loadDeepFolders;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.PreRender)
                .Subscribe(preRender => {
                    Preferences.Default.PreRender = preRender;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.Language)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(lang => {
                    Preferences.Default.Language = lang?.Name ?? string.Empty;
                    Preferences.Save();
                    App.SetLanguage(Preferences.Default.Language);
                });
            this.WhenAnyValue(vm => vm.SortingOrder)
                .Skip(1)
                .OfType<CultureInfo>()
                .Subscribe(so => {
                    Preferences.Default.SortingOrder = so?.Name ?? null;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ThemeName)
                .Subscribe(_ => SyncThemePickerSelection());
            this.WhenAnyValue(vm => vm.ThemeName)
                .Skip(1)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(themeName => {
                    ThemeEditable = !BuiltInThemeLoader.IsBuiltInTheme(themeName)
                        && !CustomTheme.IsPackageTheme(themeName)
                        && !CustomTheme.IsHubTheme(themeName);
                    if (!IsThemeEditorOpen) {
                        Preferences.Default.ThemeName = themeName;
                        Preferences.Save();
                        App.SetTheme();
                    }
                });
            this.WhenAnyValue(vm => vm.ThemeColorTemperature)
                .Skip(1)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(temp => {
                    var clamped = ThemeTemperature.Clamp(temp);
                    if (clamped != ThemeColorTemperature) {
                        ThemeColorTemperature = clamped;
                        return;
                    }
                    Preferences.Default.ThemeTemperature = clamped;
                    Preferences.Save();
                    if (!IsThemeEditorOpen) {
                        App.SetTheme();
                        RefreshThemePickerItems();
                    }
                });
            this.WhenAnyValue(vm => vm.ThemeTintAmount)
                .Skip(1)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(amount => {
                    var clamped = ThemeTint.ClampAmount(amount);
                    if (clamped != ThemeTintAmount) {
                        ThemeTintAmount = clamped;
                        return;
                    }
                    Preferences.Default.ThemeTintAmount = clamped;
                    Preferences.Save();
                    if (!IsThemeEditorOpen) {
                        App.SetTheme();
                        RefreshThemePickerItems();
                    }
                });
            this.WhenAnyValue(vm => vm.ThemeTintColor)
                .Skip(1)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(color => {
                    Preferences.Default.ThemeTintColor = ThemeColorStorage.ToStorageString(
                        Color.FromArgb(255, color.R, color.G, color.B));
                    Preferences.Save();
                    if (!IsThemeEditorOpen && Preferences.Default.ThemeTintAmount > 0) {
                        App.SetTheme();
                        RefreshThemePickerItems();
                    }
                });
            this.WhenAnyValue(vm => vm.DegreeStyle)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(degreeStyle => {
                    Preferences.Default.DegreeStyle = degreeStyle;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                });
            // These are in the piano roll's View menu, too: keep both in step.
            void SyncViewOption<T>(IObservable<T> changes, string refreshItem, Func<T> load, Action<T> store, Action<T> show) {
                changes
                    .Skip(1)
                    // -1: the combo box is being rebuilt.
                    .Where(value => !Equals(value, -1) && !Equals(value, load()))
                    .Subscribe(value => {
                        store(value);
                        Preferences.Save();
                        MessageBus.Current.SendMessage(new PianorollRefreshEvent(refreshItem));
                    });
                MessageBus.Current.Listen<PianorollRefreshEvent>()
                    .Where(e => e.refreshItem == refreshItem)
                    .Subscribe(_ => show(load()));
            }
            SyncViewOption(this.WhenAnyValue(vm => vm.NoteStyle), "NoteStyle",
                () => Preferences.Default.NoteStyle, v => {
                    Preferences.Default.NoteStyle = Math.Clamp(v, 0, 2);
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                }, v => NoteStyle = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.NoteShape), "NoteShape",
                () => Preferences.Default.NoteShape, v => {
                    Preferences.Default.NoteShape = Math.Clamp(v, 0, 4);
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                }, v => NoteShape = v);
            this.WhenAnyValue(vm => vm.NoteStyle)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsGasNoteStyle)));
            this.WhenAnyValue(vm => vm.NoteShape)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsRoundedNoteShape)));
            SyncViewOption(this.WhenAnyValue(vm => vm.PianoKeyStyle), "PianoKeyStyle",
                () => Preferences.Default.PianoKeyStyle, v => Preferences.Default.PianoKeyStyle = v, v => PianoKeyStyle = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.ShowPianoKeyNames), "ShowPianoKeyNames",
                () => Preferences.Default.ShowPianoKeyNames, v => Preferences.Default.ShowPianoKeyNames = v, v => ShowPianoKeyNames = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.PianoSound), "PianoSound",
                () => (int)PianoSounds.Selected, v => {
                    PianoSounds.Select((PianoSound)v);
                    PlaybackManager.Inst.PreparePianoSound();
                }, v => PianoSound = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.NotePhonemes), "NotePhonemes",
                () => Preferences.Default.NotePhonemes, v => Preferences.Default.NotePhonemes = v, v => NotePhonemes = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.PlaybackAnimation), "PlaybackAnimation",
                () => Preferences.Default.PlaybackAnimation, v => Preferences.Default.PlaybackAnimation = v, v => PlaybackAnimation = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.TransportPosition), "TransportPosition",
                () => Preferences.Default.TransportPosition, v => Preferences.Default.TransportPosition = v, v => TransportPosition = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.TransportStyle), "TransportStyle",
                () => Preferences.Default.TransportStyle, v => Preferences.Default.TransportStyle = v, v => TransportStyle = v);
            SyncViewOption(this.WhenAnyValue(vm => vm.CurveFollow), "CurveFollow",
                () => Preferences.Default.CurveFollow, v => Preferences.Default.CurveFollow = v, v => CurveFollow = v);
            this.WhenAnyValue(vm => vm.CurveFollow)
                .Subscribe(_ => {
                    this.RaisePropertyChanged(nameof(CurveFollowOff));
                    this.RaisePropertyChanged(nameof(CurveFollowPitch));
                    this.RaisePropertyChanged(nameof(CurveFollowAll));
                    this.RaisePropertyChanged(nameof(CurveFollowOn));
                });
            SyncViewOption(this.WhenAnyValue(vm => vm.DimSungNotes), "DimSungNotes",
                () => Preferences.Default.DimSungNotes, v => Preferences.Default.DimSungNotes = v, v => DimSungNotes = v);
            this.WhenAnyValue(vm => vm.PianoKeyStyle)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsModernPianoKeyStyle)));
            this.WhenAnyValue(vm => vm.PlaybackAnimation)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(IsModernPlaybackAnimation)));
            this.WhenAnyValue(vm => vm.UseTrackColor)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(trackColor => {
                    Preferences.Default.UseTrackColor = trackColor;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                });
            this.WhenAnyValue(vm => vm.TintPianoRollBackgroundWithTrackColor)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(tint => {
                    Preferences.Default.TintPianoRollBackgroundWithTrackColor = tint;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                });
            this.WhenAnyValue(vm => vm.CycleTwilightTrackColors)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(cycle => {
                    Preferences.Default.CycleTwilightTrackColors = cycle;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DefaultTrackColor)
                .Where(trackColor => trackColor != null)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(trackColor => {
                    Preferences.Default.DefaultTrackColor = trackColor.Name;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ShowPortrait)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(showPortrait => {
                    Preferences.Default.ShowPortrait = showPortrait;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Portrait"));
                });
            this.WhenAnyValue(vm => vm.ShowIcon)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(showIcon => {
                    Preferences.Default.ShowIcon = showIcon;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Portrait"));
                });
            this.WhenAnyValue(vm => vm.ShowGhostNotes)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(showGhostNotes => {
                    Preferences.Default.ShowGhostNotes = showGhostNotes;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
                });
            this.WhenAnyValue(vm => vm.ShowNoteBorder)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(showNoteBorder => {
                    Preferences.Default.ShowNoteBorder = showNoteBorder;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteBorderThickness)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(thickness => {
                    var c = Math.Clamp(thickness, 0.5, 4);
                    Preferences.Default.NoteBorderThickness = c;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteOpacity)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(opacity => {
                    var c = Math.Clamp(opacity, 0.05, 1);
                    Preferences.Default.NoteOpacity = c;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("TrackColor"));
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.SolidTickGridLines)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(solid => {
                    Preferences.Default.SolidTickGridLines = solid;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new TickGridLinesStyleChangedEvent());
                });
            this.WhenAnyValue(vm => vm.SolidExpPanelGridLines)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(solid => {
                    Preferences.Default.SolidExpPanelGridLines = solid;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new ExpressionCurveStyleChangedEvent());
                });
            this.WhenAnyValue(vm => vm.NoteCornerRadius)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(r => {
                    var c = Math.Clamp(r, 0, 12);
                    Preferences.Default.NoteCornerRadius = c;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.NoteHoverGlow)
                .Skip(1)
                .Subscribe(noteHoverGlow => {
                    Preferences.Default.NoteHoverGlow = noteHoverGlow;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            PersistOn(this.WhenAnyValue(vm => vm.AudioBackEnd),
                index => Preferences.Default.AudioBackEnd = index);
            PersistOn(this.WhenAnyValue(vm => vm.ReduceAnimations),
                reduceAnimations => Preferences.Default.ReduceAnimations = reduceAnimations);
            PersistOn(this.WhenAnyValue(vm => vm.MetronomeVolume),
                metronomeVolume => Preferences.Default.MetronomeVolume = metronomeVolume);
            PersistOn(this.WhenAnyValue(vm => vm.MetronomeHighFrequency),
                metronomeHighFrequency => Preferences.Default.MetronomeHighFrequency = metronomeHighFrequency);
            PersistOn(this.WhenAnyValue(vm => vm.MetronomeLowFrequency),
                metronomeLowFrequency => Preferences.Default.MetronomeLowFrequency = metronomeLowFrequency);
            PersistOn(this.WhenAnyValue(vm => vm.Wayland),
                wayland => Preferences.Default.UseWayland = wayland);
            this.WhenAnyValue(vm => vm.ShowPlaybackNoteHighlight)
                .Skip(1)
                .Subscribe(showPlaybackNoteHighlight => {
                    Preferences.Default.ShowPlaybackNoteHighlight = showPlaybackNoteHighlight;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("PlaybackNoteHighlight"));
                });
            this.WhenAnyValue(vm => vm.ShowPlaybackNoteBounce)
                .Skip(1)
                .Subscribe(showPlaybackNoteBounce => {
                    Preferences.Default.ShowPlaybackNoteBounce = showPlaybackNoteBounce;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("PlaybackNoteBounce"));
                });
            this.WhenAnyValue(vm => vm.DetachPianoRoll)
                .Skip(1)
                .Subscribe(detachPianoRoll => {
                    Preferences.Default.DetachPianoRoll = detachPianoRoll;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new PianorollRefreshEvent("Attachment"));
                });
            PersistOn(this.WhenAnyValue(vm => vm.Channel), channel => {
                Preferences.Default.Channel = channel switch {
                    1 => "beta",
                    2 => "alpha",
                    _ => "stable"
                };
            });
            this.WhenAnyValue(vm => vm.LyricsHelper)
                .Skip(1)
                .OfType<LyricsHelperOption>()
                .Subscribe(option => {
                    ActiveLyricsHelper.Inst.Set(option?.klass);
                    Preferences.Default.LyricHelper = option?.klass?.Name ?? string.Empty;
                    Preferences.Save();
                });
            PersistOn(this.WhenAnyValue(vm => vm.LyricsHelperBrackets),
                brackets => Preferences.Default.LyricsHelperBrackets = brackets);
            PersistOn(this.WhenAnyValue(vm => vm.OtoEditor),
                index => Preferences.Default.OtoEditor = index);
            PersistOn(this.WhenAnyValue(vm => vm.NumRenderThreads),
                index => Preferences.Default.NumRenderThreads = index);
            PersistOn(this.WhenAnyValue(vm => vm.DefaultRenderer),
                index => Preferences.Default.DefaultRenderer = index);
            PersistOn(this.WhenAnyValue(vm => vm.OnnxRunner),
                index => Preferences.Default.OnnxRunner = index);
            PersistOn(this.WhenAnyValue(vm => vm.OnnxGpu),
                gpu => Preferences.Default.OnnxGpu = gpu.deviceId);
            this.WhenAnyValue(vm => vm.MergePhrasesSecIndex)
                .Skip(1)
                .Subscribe(index => {
                    Preferences.Default.OtoEditor = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.NumRenderThreads)
                .Subscribe(index => {
                    Preferences.Default.NumRenderThreads = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DefaultRenderer)
                .Subscribe(index => {
                    Preferences.Default.DefaultRenderer = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.OnnxRunner)
                .Subscribe(index => {
                    Preferences.Default.OnnxRunner = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.OnnxGpu)
                .Subscribe(index => {
                    Preferences.Default.OnnxGpu = index.deviceId;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberMid)
                .Subscribe(index => {
                    Preferences.Default.RememberMid = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberUst)
                .Subscribe(index => {
                    Preferences.Default.RememberUst = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.RememberVsqx)
                .Subscribe(index => {
                    Preferences.Default.RememberVsqx = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.ClearCacheOnQuit)
                .Subscribe(index => {
                    Preferences.Default.ClearCacheOnQuit = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerSteps)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerSteps = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerStepsVariance)
                 .Subscribe(index => {
                     Preferences.Default.DiffSingerStepsVariance = index;
                     Preferences.Save();
                 });
            this.WhenAnyValue(vm => vm.DiffSingerStepsPitch)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerStepsPitch = index;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerDepth)
                .Subscribe(index => {
                    Preferences.Default.DiffSingerDepth = index / 100;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerTensorCache)
                .Subscribe(useCache => {
                    Preferences.Default.DiffSingerTensorCache = useCache;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerPhonemePanelMode)
                .Subscribe(mode => {
                    Preferences.Default.DiffSingerPhonemePanelMode = mode;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.DiffSingerPhonemePanelAuto)
                .Subscribe(auto => {
                    Preferences.Default.DiffSingerPhonemePanelAuto = auto;
                    Preferences.Save();
                    if (auto) {
                        MessageBus.Current.SendMessage(new DiffSingerPhonemePanelAutoApplyEvent());
                        DiffSingerPhonemePanelMode = Preferences.Default.DiffSingerPhonemePanelMode;
                    }
                });
            this.WhenAnyValue(vm => vm.DiffSingerVarianceLocalPitchPatch)
                .Subscribe(useLocalPatch => {
                    Preferences.Default.DiffSingerVarianceLocalPitchPatch = useLocalPatch;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerUnvoicedConsonantAcousticF0Interpolate)
                .Subscribe(enabled => {
                    Preferences.Default.DiffSingerUnvoicedConsonantAcousticF0Interpolate = enabled;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.DiffSingerShowAcousticF0PatchPreview)
                .Subscribe(show => {
                    Preferences.Default.DiffSingerShowAcousticF0PatchPreview = show;
                    Preferences.Save();
                    // The orange "diffsinger acoustic pitch line" is drawn by the piano roll: show / hide it now.
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.DiffSingerLangCodeHide)
                .Subscribe(useCache => {
                    Preferences.Default.DiffSingerLangCodeHide = useCache;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.DiffSingerLocalRetaking)
                .Subscribe(value => {
                    Preferences.Default.DiffSingerLocalRetaking = value;
                    Preferences.Save();
                });
            this.WhenAnyValue(vm => vm.DiffSingerShowRenderPhraseBoundaries)
                .Subscribe(showBoundaries => {
                    Preferences.Default.DiffSingerShowRenderPhraseBoundaries = showBoundaries;
                    Preferences.Save();
                    MessageBus.Current.SendMessage(new NotesRefreshEvent());
                });
            this.WhenAnyValue(vm => vm.SkipRenderingMutedTracks)
                .Subscribe(skipRenderingMutedTracks => {
                    Preferences.Default.SkipRenderingMutedTracks = skipRenderingMutedTracks;
                    Preferences.Save();
                    DocManager.Inst.ExecuteCmd(new ValidateProjectNotification());
                    DocManager.Inst.ExecuteCmd(new PreRenderNotification());
                });
            PersistOn(this.WhenAnyValue(vm => vm.GameBackend),
                backend => Preferences.Default.GameBackend = backend == "GGML" ? "ggml" : "onnx");
            PersistOn(this.WhenAnyValue(vm => vm.RememberMid),
                value => Preferences.Default.RememberMid = value);
            PersistOn(this.WhenAnyValue(vm => vm.RememberUst),
                value => Preferences.Default.RememberUst = value);
            PersistOn(this.WhenAnyValue(vm => vm.RememberVsqx),
                value => Preferences.Default.RememberVsqx = value);
            PersistOn(this.WhenAnyValue(vm => vm.DefaultSnapCurve),
                value => Preferences.Default.DefaultSnapCurve = value);
            PersistOn(this.WhenAnyValue(vm => vm.ClearCacheOnQuit),
                value => Preferences.Default.ClearCacheOnQuit = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerSteps),
                value => Preferences.Default.DiffSingerSteps = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerStepsVariance),
                value => Preferences.Default.DiffSingerStepsVariance = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerStepsPitch),
                value => Preferences.Default.DiffSingerStepsPitch = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerDepth),
                value => Preferences.Default.DiffSingerDepth = value / 100);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerTensorCache),
                value => Preferences.Default.DiffSingerTensorCache = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerVarianceLocalPitchPatch),
                value => Preferences.Default.DiffSingerVarianceLocalPitchPatch = value);
            PersistOn(this.WhenAnyValue(vm => vm.DiffSingerLangCodeHide),
                value => Preferences.Default.DiffSingerLangCodeHide = value);
            PersistOn(this.WhenAnyValue(vm => vm.SkipRenderingMutedTracks),
                skipRenderingMutedTracks => Preferences.Default.SkipRenderingMutedTracks = skipRenderingMutedTracks);
        }

        public void TestAudioOutputDevice() {
            try {
                PlaybackManager.Inst.PlayTestSound();
            } catch (Exception e) {
                Log.Error(e, "Failed to play test sound.");
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification("Failed to play test sound.", e));
            }
        }
        public void TestMetronome() {
            try {
                PlaybackManager.Inst.PlayMetronomeClick();
            } catch (Exception e) {
                Log.Error(e, "Failed to play metronome preview.");
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification("Failed to play metronome preview.", e));
            }
        }

        public void ResetMetronomeVolume() {
            MetronomeVolume = new Preferences.SerializablePreferences().MetronomeVolume;
        }

        public void ResetMetronomeHighFrequency() {
            MetronomeHighFrequency = new Preferences.SerializablePreferences().MetronomeHighFrequency;
        }

        public void ResetMetronomeLowFrequency() {
            MetronomeLowFrequency = new Preferences.SerializablePreferences().MetronomeLowFrequency;
        }

        public void OpenResamplerLocation() {
            try {
                string path = PathManager.Inst.ResamplersPath;
                Directory.CreateDirectory(path);
                OS.OpenFolder(path);
            } catch (Exception e) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(e));
            }
        }

        public void SetAddlSingersPath(string path) {
            Preferences.Default.AdditionalSingerPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(AdditionalSingersPath));
        }

        public void SetVLabelerPath(string path) {
            Preferences.Default.VLabelerPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(VLabelerPath));
        }

        public void SetSetParamPath(string path) {
            Preferences.Default.SetParamPath = path;
            Preferences.Save();
            this.RaisePropertyChanged(nameof(SetParamPath));
        }

        public void SetWinePath(string path) {
            Preferences.Default.WinePath = path;
            Preferences.Save();
            ToolsManager.Inst.Initialize();
            this.RaisePropertyChanged(nameof(WinePath));
        }

        public void RefreshThemes() {
            Colors.CustomTheme.ListThemes();
            _ = OudepLoaderRegistry.LoadAllAsync();
            this.RaisePropertyChanged(nameof(ThemeItems));
            RefreshThemePickerItems();
        }

        void RefreshThemePickerItems() {
            BuiltInThemePickerItems.Clear();
            foreach (var name in BuiltInThemeLoader.BaseThemeNames) {
                BuiltInThemePickerItems.Add(ThemePickerItemViewModel.FromThemeName(name));
            }

            BuiltInCustomThemePickerItems.Clear();
            foreach (var name in BuiltInThemeLoader.BuiltInCustomThemeNames) {
                BuiltInCustomThemePickerItems.Add(ThemePickerItemViewModel.FromThemeName(name));
            }

            Colors.CustomTheme.ListThemes();

            HubThemePickerItems.Clear();
            foreach (var name in Colors.CustomTheme.HubThemeNames) {
                HubThemePickerItems.Add(ThemePickerItemViewModel.FromThemeName(name));
            }

            CustomThemePickerItems.Clear();
            foreach (var name in Colors.CustomTheme.LocalThemeNames) {
                CustomThemePickerItems.Add(ThemePickerItemViewModel.FromThemeName(name));
            }
            CustomThemePickerItems.Add(ThemePickerItemViewModel.CreateAddTile());
            CustomThemePickerItems.Add(ThemePickerItemViewModel.CreateImportTile());
            SyncThemePickerSelection();
        }

        void SyncThemePickerSelection() {
            foreach (var item in BuiltInThemePickerItems) {
                item.IsSelected = item.Name == ThemeName;
            }
            foreach (var item in BuiltInCustomThemePickerItems) {
                item.IsSelected = item.Name == ThemeName;
            }
            foreach (var item in HubThemePickerItems) {
                item.IsSelected = item.Name == ThemeName;
            }
            foreach (var item in CustomThemePickerItems) {
                item.IsSelected = !item.IsActionTile && item.Name == ThemeName;
            }
        }
    }
}
