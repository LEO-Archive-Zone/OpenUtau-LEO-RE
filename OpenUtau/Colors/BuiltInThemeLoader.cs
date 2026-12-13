namespace OpenUtau.Colors;

using System;
using Avalonia.Media;

/// <summary>
/// Built-in theme snapshots. Values must stay in sync with DarkTheme.axaml / LightTheme.axaml.
/// ResourceInclude dictionaries are not enumerable reliably at theme-creation time.
/// </summary>
public static class BuiltInThemeLoader {
    public const string LightThemeName = "Light";
    public const string DarkThemeName = "Dark";
    public const string OriginalLightThemeName = "OriginalLight";
    public const string OriginalDarkThemeName = "OriginalDark";
    /// <summary>OpenUtau-LEO's own themes. Twilight Dark is LEO's default.</summary>
    public const string TwilightDarkThemeName = "TwilightDark";
    public const string TwilightLightThemeName = "TwilightLight";
    /// <summary>OpenUtau-LEO's neon themes (80s Miami sunset look).</summary>
    public const string MiamiNeonClubThemeName = "MiamiNeonClub";
    public const string NeonSunsetNevadaThemeName = "NeonSunsetNevada";
    public const string FloridaGreenCityThemeName = "FloridaGreenCity";

    public static readonly string[] BaseThemeNames = [
        TwilightDarkThemeName,
        TwilightLightThemeName,
        MiamiNeonClubThemeName,
        NeonSunsetNevadaThemeName,
        FloridaGreenCityThemeName,
        LightThemeName,
        DarkThemeName,
    ];

    public static readonly string[] BuiltInCustomThemeNames = [
        OriginalLightThemeName,
        OriginalDarkThemeName,
    ];

    public static ThemeYaml CreateFromBuiltIn(string baseTheme, string name) {
        baseTheme = OpenUtau.Core.Util.Preferences.MigrateLeoThemeName(baseTheme);
        foreach (var leo in new[] { MiamiNeonClubThemeName, NeonSunsetNevadaThemeName, FloridaGreenCityThemeName }) {
            if (string.Equals(baseTheme, leo, System.StringComparison.OrdinalIgnoreCase)
                    && TryCreateThemeByName(leo, out var neon)) {
                neon.Name = name;
                return neon;
            }
        }
        var yaml = string.Equals(baseTheme, TwilightDarkThemeName, System.StringComparison.OrdinalIgnoreCase)
            ? CreateTwilightDark()
            : string.Equals(baseTheme, TwilightLightThemeName, System.StringComparison.OrdinalIgnoreCase)
            ? CreateTwilightLight()
            : string.Equals(baseTheme, DarkThemeName, System.StringComparison.OrdinalIgnoreCase)
            ? CreateDark()
            : CreateLight();
        yaml.Name = name;
        return yaml;
    }

    public static bool IsBuiltInTheme(string? name) {
        return TryCreateThemeByName(name, out _);
    }

    public static bool TryCreateThemeByName(string? name, out ThemeYaml yaml) {
        if (name != null) {
            name = OpenUtau.Core.Util.Preferences.MigrateLeoThemeName(name);
        }
        switch (name) {
            case LightThemeName:
                yaml = CreateLight();
                return true;
            case DarkThemeName:
                yaml = CreateDark();
                return true;
            case OriginalLightThemeName:
                yaml = CreateOriginalLight();
                return true;
            case OriginalDarkThemeName:
                yaml = CreateOriginalDark();
                return true;
            case TwilightDarkThemeName:
                yaml = CreateTwilightDark();
                return true;
            case TwilightLightThemeName:
                yaml = CreateTwilightLight();
                return true;
            case MiamiNeonClubThemeName:
                yaml = CreateMiamiNeonClub();
                return true;
            case NeonSunsetNevadaThemeName:
                yaml = CreateNeonSunsetNevada();
                return true;
            case FloridaGreenCityThemeName:
                yaml = CreateFloridaGreenCity();
                return true;
            default:
                yaml = default!;
                return false;
        }
    }

    /// <summary>OpenUtau-LEO default: deep onyx near-black, purple accent, midnight-blue notes, amber highlight.</summary>
    public static ThemeYaml CreateTwilightDark() {
        return new ThemeYaml {
            Name = TwilightDarkThemeName,
            IsDarkMode = true,
            // Onyx near-black surfaces (not pure black, easy on the eyes),
            // with a slight midnight-blue undertone, a purple accent,
            // midnight-blue notes and an amber highlight.
            BackgroundColor = "#17181C",
            BackgroundColorPointerOver = "#272A30",
            TransportToolbarOffHoverColor = "#30333A",
            BackgroundColorPressed = "#272A30",
            BackgroundColorDisabled = "#17181C",
            ForegroundColor = "#ECECEE",
            ForegroundColorPointerOver = "#FAFAFB",
            ForegroundColorPressed = "#FAFAFB",
            ForegroundColorDisabled = "#9A9DA3",
            TextControlBorderColorDisabled = "#404349",
            BorderColor = "#D8D8DC",
            BorderColorPointerOver = "#FAFAFB",
            SystemAccentColor = "#9B5DE5",
            SystemAccentColorLight1 = "#E0DEEA",
            SystemAccentColorDark1 = "#B8B6C4",
            NeutralAccentColor = "#F4F4F6",
            NeutralAccentColorPointerOver = "#FAFAFB",
            AccentColor1 = "#E2E0EA",
            AccentColor1Note = "#2C3A8F",
            AccentColor2 = "#9B5DE5",
            AccentColor3 = "#FFB86B",
            NoteBorderColor = "#B08AF0",
            NoteBorderColorPressed = "#D2BDF8",
            TickLineColor = "#08080A",
            BarNumberColor = "#D0D0D6",
            FinalPitchColor = "#CAFFFFFF",
            TrackBackgroundAltColor = "#1D1F23",
            WarningColor = "#433519",
            ToolbarCheckedHoverColor = "#D8D8DC",
            ToolTipForegroundColor = "#FFFFFF",
            WorkspaceCanvasColor = "#0E0F12",
            WorkspaceCardColor = "#17181C",
            WorkspaceElevatedSurfaceColor = "#212328",
            MutedIconColor = "#7E8186",
            PianoRollWaveformPeakColor = "#3BFFFFFF",
            PianoRollToolbarStripColor = "#15161A",
            PianoRollToolbarButtonHoverColor = "#272A30",
            PianoRollTimelineStripColor = "#111216",
            AppTopBarTransportStripColor = "#2E3036",
            AppTopBarTransportHoverColor = "#3B3E45",
            AppTopBarValueStripColor = "#121317",
            AppTopBarValueDividerColor = "#34373E",
            WhiteKeyColorLeft = "#C8C8CC",
            WhiteKeyColorRight = "#E2E2E6",
            WhiteKeyNameColor = "#17181C",
            CenterKeyColorLeft = "#6F7FD8",
            CenterKeyColorRight = "#C3A6F5",
            CenterKeyNameColor = "#1A1446",
            BlackKeyColorLeft = "Transparent",
            BlackKeyColorRight = "Transparent",
            BlackKeyNameColor = "#F4F4F6",
        };
    }

    /// <summary>OpenUtau-LEO light: soft lavender paper, purple accent, rose highlight.</summary>
    public static ThemeYaml CreateTwilightLight() {
        return new ThemeYaml {
            Name = TwilightLightThemeName,
            IsDarkMode = false,
            BackgroundColor = "#FBFAFF",
            BackgroundColorPointerOver = "#F0EDFA",
            TransportToolbarOffHoverColor = "#F4F1FC",
            BackgroundColorPressed = "#E2DDF2",
            BackgroundColorDisabled = "#D6D1E6",
            ForegroundColor = "#1B1730",
            ForegroundColorPointerOver = "#1B1730",
            ForegroundColorPressed = "#2B2545",
            ForegroundColorDisabled = "#827C9C",
            TextControlBorderColorDisabled = "#C2BCD6",
            BorderColor = "#6E6890",
            BorderColorPointerOver = "#AFA8CC",
            SystemAccentColor = "#7B3FC4",
            SystemAccentColorLight1 = "#3B3260",
            SystemAccentColorDark1 = "#2B2448",
            NeutralAccentColor = "#A6A0C2",
            NeutralAccentColorPointerOver = "#8E88AC",
            AccentColor1 = "#B79BE8",
            AccentColor1Note = "#B79BE8",
            AccentColor2 = "#7B3FC4",
            AccentColor3 = "#E2609A",
            NoteBorderColor = "#8F5BD6",
            NoteBorderColorPressed = "#4A2A8A",
            TickLineColor = "#C9C3DD",
            BarNumberColor = "#4A4270",
            FinalPitchColor = "#FF8979FF",
            TrackBackgroundAltColor = "#F3F0FB",
            WarningColor = "#FFF1D6",
            ToolbarCheckedHoverColor = "#E2DDF2",
            ToolTipForegroundColor = "#1B1730",
            WorkspaceCanvasColor = "#ECE9F6",
            WorkspaceCardColor = "#FBFAFF",
            WorkspaceElevatedSurfaceColor = "#E9E5F5",
            MutedIconColor = "#827C9C",
            PianoRollWaveformPeakColor = "#59999999",
            PianoRollToolbarStripColor = "#221D3A",
            PianoRollToolbarButtonHoverColor = "#332B57",
            PianoRollTimelineStripColor = "#DDD8EE",
            AppTopBarTransportStripColor = "#E9E5F5",
            AppTopBarTransportHoverColor = "#F4F1FC",
            AppTopBarValueStripColor = "#DDD8EE",
            AppTopBarValueDividerColor = "#C4BDDB",
            WhiteKeyColorLeft = "#FFFFFF",
            WhiteKeyColorRight = "#FFFFFF",
            WhiteKeyNameColor = "#3B3260",
            CenterKeyColorLeft = "#A9B4EC",
            CenterKeyColorRight = "#D8C6F7",
            CenterKeyNameColor = "#1B1730",
            BlackKeyColorLeft = "#3B3260",
            BlackKeyColorRight = "#3B3260",
            BlackKeyNameColor = "#FBFAFF",
        };
    }

    /// <summary>OpenUtau-LEO neon: midnight night sky, hot pink accent, aqua highlight.</summary>
    public static ThemeYaml CreateMiamiNeonClub() {
        return new ThemeYaml {
            Name = MiamiNeonClubThemeName,
            IsDarkMode = true,
            BackgroundColor = "#151229",
            BackgroundColorPointerOver = "#231E40",
            TransportToolbarOffHoverColor = "#2C2650",
            BackgroundColorPressed = "#231E40",
            BackgroundColorDisabled = "#151229",
            ForegroundColor = "#F2EEF8",
            ForegroundColorPointerOver = "#FFFFFF",
            ForegroundColorPressed = "#FFFFFF",
            ForegroundColorDisabled = "#9D97B5",
            TextControlBorderColorDisabled = "#3A3266",
            BorderColor = "#DCDCE2",
            BorderColorPointerOver = "#FFFFFF",
            SystemAccentColor = "#FF2E88",
            SystemAccentColorLight1 = "#E4E2EC",
            SystemAccentColorDark1 = "#B9B7C6",
            NeutralAccentColor = "#F5F5F7",
            NeutralAccentColorPointerOver = "#FFFFFF",
            AccentColor1 = "#E4E2EC",
            AccentColor1Note = "#B3206A",
            AccentColor2 = "#FF2E88",
            AccentColor3 = "#19E3D0",
            NoteBorderColor = "#FF6FAE",
            NoteBorderColorPressed = "#FFC2DD",
            TickLineColor = "#07070A",
            BarNumberColor = "#D8D2EE",
            FinalPitchColor = "#CAFFFFFF",
            TrackBackgroundAltColor = "#1A1631",
            WarningColor = "#433519",
            ToolbarCheckedHoverColor = "#DCDCE2",
            ToolTipForegroundColor = "#FFFFFF",
            WorkspaceCanvasColor = "#0C0A1C",
            WorkspaceCardColor = "#151229",
            WorkspaceElevatedSurfaceColor = "#1E1A38",
            MutedIconColor = "#837CA3",
            PianoRollWaveformPeakColor = "#3BFFFFFF",
            PianoRollToolbarStripColor = "#120F25",
            PianoRollToolbarButtonHoverColor = "#231E40",
            PianoRollTimelineStripColor = "#100D21",
            AppTopBarTransportStripColor = "#28224A",
            AppTopBarTransportHoverColor = "#352D5E",
            AppTopBarValueStripColor = "#0F0C1F",
            AppTopBarValueDividerColor = "#3A3266",
            WhiteKeyColorLeft = "#CFCBE0",
            WhiteKeyColorRight = "#E8E5F2",
            WhiteKeyNameColor = "#151229",
            CenterKeyColorLeft = "#FF6FAE",
            CenterKeyColorRight = "#5CEDE0",
            CenterKeyNameColor = "#2A0A1E",
            BlackKeyColorLeft = "Transparent",
            BlackKeyColorRight = "Transparent",
            BlackKeyNameColor = "#F5F5F7",
        };
    }

    /// <summary>OpenUtau-LEO neon: warm dusk, sunset orange accent, hot pink highlight.</summary>
    public static ThemeYaml CreateNeonSunsetNevada() {
        return new ThemeYaml {
            Name = NeonSunsetNevadaThemeName,
            IsDarkMode = true,
            BackgroundColor = "#1C1219",
            BackgroundColorPointerOver = "#2C1D27",
            TransportToolbarOffHoverColor = "#382432",
            BackgroundColorPressed = "#2C1D27",
            BackgroundColorDisabled = "#1C1219",
            ForegroundColor = "#F8EEEE",
            ForegroundColorPointerOver = "#FFFFFF",
            ForegroundColorPressed = "#FFFFFF",
            ForegroundColorDisabled = "#B09A9F",
            TextControlBorderColorDisabled = "#45303F",
            BorderColor = "#DCDCE2",
            BorderColorPointerOver = "#FFFFFF",
            SystemAccentColor = "#FF7A3D",
            SystemAccentColorLight1 = "#E4E2EC",
            SystemAccentColorDark1 = "#B9B7C6",
            NeutralAccentColor = "#F5F5F7",
            NeutralAccentColorPointerOver = "#FFFFFF",
            AccentColor1 = "#E4E2EC",
            AccentColor1Note = "#B5482A",
            AccentColor2 = "#FF7A3D",
            AccentColor3 = "#FF2E88",
            NoteBorderColor = "#FFA06E",
            NoteBorderColorPressed = "#FFD2B8",
            TickLineColor = "#07070A",
            BarNumberColor = "#EED8D6",
            FinalPitchColor = "#CAFFFFFF",
            TrackBackgroundAltColor = "#22161F",
            WarningColor = "#433519",
            ToolbarCheckedHoverColor = "#DCDCE2",
            ToolTipForegroundColor = "#FFFFFF",
            WorkspaceCanvasColor = "#120B10",
            WorkspaceCardColor = "#1C1219",
            WorkspaceElevatedSurfaceColor = "#271A24",
            MutedIconColor = "#937F86",
            PianoRollWaveformPeakColor = "#3BFFFFFF",
            PianoRollToolbarStripColor = "#180F16",
            PianoRollToolbarButtonHoverColor = "#2C1D27",
            PianoRollTimelineStripColor = "#150D13",
            AppTopBarTransportStripColor = "#33202D",
            AppTopBarTransportHoverColor = "#43293B",
            AppTopBarValueStripColor = "#140C12",
            AppTopBarValueDividerColor = "#45303F",
            WhiteKeyColorLeft = "#DCCFCF",
            WhiteKeyColorRight = "#F0E6E4",
            WhiteKeyNameColor = "#1C1219",
            CenterKeyColorLeft = "#FF9A5C",
            CenterKeyColorRight = "#FF6FAE",
            CenterKeyNameColor = "#2E0E08",
            BlackKeyColorLeft = "Transparent",
            BlackKeyColorRight = "Transparent",
            BlackKeyNameColor = "#F5F5F7",
        };
    }

    /// <summary>OpenUtau-LEO neon, light: pastel pink daytime, teal accent, hot pink highlight.</summary>
    public static ThemeYaml CreateFloridaGreenCity() {
        return new ThemeYaml {
            Name = FloridaGreenCityThemeName,
            IsDarkMode = false,
            BackgroundColor = "#FFF8FB",
            BackgroundColorPointerOver = "#FCEAF2",
            TransportToolbarOffHoverColor = "#FDF0F6",
            BackgroundColorPressed = "#F6D9E7",
            BackgroundColorDisabled = "#E9DCE2",
            ForegroundColor = "#1C1628",
            ForegroundColorPointerOver = "#1C1628",
            ForegroundColorPressed = "#2A2238",
            ForegroundColorDisabled = "#8C8196",
            TextControlBorderColorDisabled = "#D8C8D2",
            BorderColor = "#6D6178",
            BorderColorPointerOver = "#B7A8BF",
            SystemAccentColor = "#00A3A3",
            SystemAccentColorLight1 = "#173A44",
            SystemAccentColorDark1 = "#0F2A33",
            NeutralAccentColor = "#A99CB3",
            NeutralAccentColorPointerOver = "#9083A0",
            AccentColor1 = "#7FD8D2",
            AccentColor1Note = "#7FD8D2",
            AccentColor2 = "#00A3A3",
            AccentColor3 = "#FF3E8A",
            NoteBorderColor = "#009090",
            NoteBorderColorPressed = "#005F66",
            TickLineColor = "#E6CFDC",
            BarNumberColor = "#4B3B5C",
            FinalPitchColor = "#FFFF3E8A",
            TrackBackgroundAltColor = "#FFEFF6",
            WarningColor = "#FFF1D6",
            ToolbarCheckedHoverColor = "#F6D9E7",
            ToolTipForegroundColor = "#1C1628",
            WorkspaceCanvasColor = "#FCE4EF",
            WorkspaceCardColor = "#FFF8FB",
            WorkspaceElevatedSurfaceColor = "#F9E3EE",
            MutedIconColor = "#8C8196",
            PianoRollWaveformPeakColor = "#59999999",
            PianoRollToolbarStripColor = "#1E2A44",
            PianoRollToolbarButtonHoverColor = "#2C3A5C",
            PianoRollTimelineStripColor = "#F6D9E7",
            AppTopBarTransportStripColor = "#E0F7F5",
            AppTopBarTransportHoverColor = "#F0FBFA",
            AppTopBarValueStripColor = "#F6D9E7",
            AppTopBarValueDividerColor = "#E2C0D2",
            WhiteKeyColorLeft = "#FFFFFF",
            WhiteKeyColorRight = "#FFFFFF",
            WhiteKeyNameColor = "#3A2E48",
            CenterKeyColorLeft = "#7FD8D2",
            CenterKeyColorRight = "#FFA8CB",
            CenterKeyNameColor = "#1C1628",
            BlackKeyColorLeft = "#1E3A5C",
            BlackKeyColorRight = "#1E3A5C",
            BlackKeyNameColor = "#FFF8FB",
        };
    }

    public static ThemeYaml CreateDark() {
        return new ThemeYaml {
            IsDarkMode = true,
            BackgroundColor = "#212121",
            BackgroundColorPointerOver = "#2F2F2F",
            TransportToolbarOffHoverColor = "#3A3A3A",
            BackgroundColorPressed = "#2F2F2F",
            BackgroundColorDisabled = "#212121",
            ForegroundColor = "#F0F0F0",
            ForegroundColorPointerOver = "#FCFCFC",
            ForegroundColorPressed = "#FCFCFC",
            ForegroundColorDisabled = "#A6A6A6",
            TextControlBorderColorDisabled = "#4D4D4D",
            BorderColor = "#E0E0E0",
            BorderColorPointerOver = "#FCFCFC",
            SystemAccentColor = "#7271C9",
            SystemAccentColorLight1 = "#E0E0E0",
            SystemAccentColorDark1 = "#B6B6B6",
            NeutralAccentColor = "#FCFCFC",
            NeutralAccentColorPointerOver = "#FCFCFC",
            AccentColor1 = "#E0E0E0",
            AccentColor1Note = "#4C4C7A",
            AccentColor2 = "#7271C9",
            AccentColor3 = "#FCFCFC",
            NoteBorderColor = "#7B79D9",
            NoteBorderColorPressed = "#ADACFC",
            TickLineColor = "#060606",
            BarNumberColor = "#E0E0E0",
            FinalPitchColor = "#CAFFFFFF",
            TrackBackgroundAltColor = "#2A2A2A",
            WarningColor = "#433519",
            ToolbarCheckedHoverColor = "#D8D8D8",
            ToolTipForegroundColor = "#FFFFFF",
            WorkspaceCanvasColor = "#141414",
            WorkspaceCardColor = "#212121",
            WorkspaceElevatedSurfaceColor = "#2B2B2B",
            MutedIconColor = "#808080",
            PianoRollWaveformPeakColor = "#3BFFFFFF",
            PianoRollToolbarStripColor = "#1F1F1F",
            PianoRollToolbarButtonHoverColor = "#313131",
            PianoRollTimelineStripColor = "#191919",
            AppTopBarTransportStripColor = "#323232",
            AppTopBarTransportHoverColor = "#454545",
            AppTopBarValueStripColor = "#1C1C1C",
            AppTopBarValueDividerColor = "#3A3A3A",
            WhiteKeyColorLeft = "#C0C0C0",
            WhiteKeyColorRight = "#E0E0E0",
            WhiteKeyNameColor = "#212121",
            CenterKeyColorLeft = "#A9A6CD",
            CenterKeyColorRight = "#D3CFFF",
            CenterKeyNameColor = "#4433FF",
            BlackKeyColorLeft = "Transparent",
            BlackKeyColorRight = "Transparent",
            BlackKeyNameColor = "#FCFCFC",
        };
    }

    public static ThemeYaml CreateLight() {
        return new ThemeYaml {
            IsDarkMode = false,
            BackgroundColor = "#FCFCFC",
            BackgroundColorPointerOver = "#F0F0F0",
            TransportToolbarOffHoverColor = "#F6F6F6",
            BackgroundColorPressed = "#E0E0E0",
            BackgroundColorDisabled = "#D0D0D0",
            ForegroundColor = "#111111",
            ForegroundColorPointerOver = "#111111",
            ForegroundColorPressed = "#202020",
            ForegroundColorDisabled = "#808080",
            TextControlBorderColorDisabled = "#BDBDBD",
            BorderColor = "#707070",
            BorderColorPointerOver = "#B0B0B0",
            SystemAccentColor = "#635EA6",
            SystemAccentColorLight1 = "#393957",
            SystemAccentColorDark1 = "#2B2B46",
            NeutralAccentColor = "#A1A1B3",
            NeutralAccentColorPointerOver = "#8A8A9A",
            AccentColor1 = "#A9A6CD",
            AccentColor1Note = "#A9A6CD",
            AccentColor2 = "#635EA6",
            AccentColor3 = "#736DC1",
            NoteBorderColor = "#7B79D9",
            NoteBorderColorPressed = "#4C4B98",
            TickLineColor = "#C0C0CA",
            BarNumberColor = "#4F4F6E",
            FinalPitchColor = "#FF8979FF",
            TrackBackgroundAltColor = "#F0F0F0",
            WarningColor = "#FFF4CE",
            ToolbarCheckedHoverColor = "#E0E0E0",
            ToolTipForegroundColor = "#111111",
            WorkspaceCanvasColor = "#E4E4E8",
            WorkspaceCardColor = "#FCFCFC",
            WorkspaceElevatedSurfaceColor = "#E8E8EC",
            MutedIconColor = "#808080",
            PianoRollWaveformPeakColor = "#59999999",
            PianoRollToolbarStripColor = "#202020",
            PianoRollToolbarButtonHoverColor = "#313131",
            PianoRollTimelineStripColor = "#D8D8DE",
            AppTopBarTransportStripColor = "#E8E8EC",
            AppTopBarTransportHoverColor = "#F4F4F8",
            AppTopBarValueStripColor = "#D8D8DE",
            AppTopBarValueDividerColor = "#C0C0C8",
            WhiteKeyColorLeft = "#FCFCFC",
            WhiteKeyColorRight = "#FCFCFC",
            WhiteKeyNameColor = "#343434",
            CenterKeyColorLeft = "#A9A6CD",
            CenterKeyColorRight = "#D3CFFF",
            CenterKeyNameColor = "#111111",
            BlackKeyColorLeft = "#45445C",
            BlackKeyColorRight = "#45445C",
            BlackKeyNameColor = "#FCFCFC",
        };
    }

    /// <summary>Classic OpenUtau light palette (stakira/OpenUtau) with fork-only keys filled in.</summary>
    public static ThemeYaml CreateOriginalLight() {
        return new ThemeYaml {
            Name = OriginalLightThemeName,
            IsDarkMode = false,
            BackgroundColor = "#FFFFFF",
            BackgroundColorPointerOver = "#F0F0F0",
            TransportToolbarOffHoverColor = "#F0F0F0",
            BackgroundColorPressed = "#E0E0E0",
            BackgroundColorDisabled = "#D0D0D0",
            ForegroundColor = "#000000",
            ForegroundColorPointerOver = "#000000",
            ForegroundColorPressed = "#202020",
            ForegroundColorDisabled = "#808080",
            TextControlBorderColorDisabled = "#BDBDBD",
            BorderColor = "#707070",
            BorderColorPointerOver = "#B0B0B0",
            SystemAccentColor = "#4EA6EA",
            SystemAccentColorLight1 = "#90CAF9",
            SystemAccentColorDark1 = "#1E88E5",
            NeutralAccentColor = "#ADA1B3",
            NeutralAccentColorPointerOver = "#948A99",
            AccentColor1 = "#4EA6EA",
            AccentColor1Note = "#4EA6EA",
            AccentColor2 = "#FF679D",
            AccentColor3 = "#E62E6E",
            NoteBorderColor = "#4EA6EA",
            NoteBorderColorPressed = "#1E88E5",
            TickLineColor = "#AFA3B5",
            BarNumberColor = "#AFA3B5",
            FinalPitchColor = "#C0C0C0",
            TrackBackgroundAltColor = "#F0F0F0",
            WarningColor = "#FFF4CE",
            ToolbarCheckedHoverColor = "#E0E0E0",
            ToolTipForegroundColor = "#111111",
            WorkspaceCanvasColor = "#E8E8E8",
            WorkspaceCardColor = "#FFFFFF",
            WorkspaceElevatedSurfaceColor = "#F0F0F0",
            MutedIconColor = "#808080",
            PianoRollWaveformPeakColor = "#59999999",
            PianoRollToolbarStripColor = "#202020",
            PianoRollToolbarButtonHoverColor = "#313131",
            PianoRollTimelineStripColor = "#E8E8E8",
            AppTopBarTransportStripColor = "#F0F0F0",
            AppTopBarTransportHoverColor = "#E0E0E0",
            AppTopBarValueStripColor = "#E8E8E8",
            AppTopBarValueDividerColor = "#D0D0D0",
            WhiteKeyColorLeft = "Transparent",
            WhiteKeyColorRight = "Transparent",
            WhiteKeyNameColor = "#FF347C",
            CenterKeyColorLeft = "#FFDDE6",
            CenterKeyColorRight = "#FFCEDC",
            CenterKeyNameColor = "#FF347C",
            BlackKeyColorLeft = "#FF71A3",
            BlackKeyColorRight = "#FF347C",
            BlackKeyNameColor = "#FFFFFF",
        };
    }

    /// <summary>Classic OpenUtau dark palette (stakira/OpenUtau) with fork-only keys filled in.</summary>
    public static ThemeYaml CreateOriginalDark() {
        return new ThemeYaml {
            Name = OriginalDarkThemeName,
            IsDarkMode = true,
            BackgroundColor = "#303030",
            BackgroundColorPointerOver = "#505050",
            TransportToolbarOffHoverColor = "#505050",
            BackgroundColorPressed = "#707070",
            BackgroundColorDisabled = "#404040",
            ForegroundColor = "#E0E0E0",
            ForegroundColorPointerOver = "#FCFCFC",
            ForegroundColorPressed = "#FFFFFF",
            ForegroundColorDisabled = "#A0A0A0",
            TextControlBorderColorDisabled = "#505050",
            BorderColor = "#707070",
            BorderColorPointerOver = "#B0B0B0",
            SystemAccentColor = "#4EA6EA",
            SystemAccentColorLight1 = "#90CAF9",
            SystemAccentColorDark1 = "#1E88E5",
            NeutralAccentColor = "#808080",
            NeutralAccentColorPointerOver = "#A0A0A0",
            AccentColor1 = "#4EA6EA",
            AccentColor1Note = "#4EA6EA",
            AccentColor2 = "#FF679D",
            AccentColor3 = "#E62E6E",
            NoteBorderColor = "#4EA6EA",
            NoteBorderColorPressed = "#1E88E5",
            TickLineColor = "#707070",
            BarNumberColor = "#D0D0D0",
            FinalPitchColor = "#D0D0D0",
            TrackBackgroundAltColor = "#404040",
            WarningColor = "#433519",
            ToolbarCheckedHoverColor = "#A0A0A0",
            ToolTipForegroundColor = "#FFFFFF",
            WorkspaceCanvasColor = "#242424",
            WorkspaceCardColor = "#303030",
            WorkspaceElevatedSurfaceColor = "#404040",
            MutedIconColor = "#808080",
            PianoRollWaveformPeakColor = "#3BFFFFFF",
            PianoRollToolbarStripColor = "#252525",
            PianoRollToolbarButtonHoverColor = "#505050",
            PianoRollTimelineStripColor = "#303030",
            AppTopBarTransportStripColor = "#353535",
            AppTopBarTransportHoverColor = "#505050",
            AppTopBarValueStripColor = "#282828",
            AppTopBarValueDividerColor = "#505050",
            WhiteKeyColorLeft = "#CC2A63",
            WhiteKeyColorRight = "#FF347C",
            WhiteKeyNameColor = "#FFFFFF",
            CenterKeyColorLeft = "#CCA5B0",
            CenterKeyColorRight = "#FFCEDC",
            CenterKeyNameColor = "#FF347C",
            BlackKeyColorLeft = "Transparent",
            BlackKeyColorRight = "Transparent",
            BlackKeyNameColor = "#FFFFFF",
        };
    }
}
