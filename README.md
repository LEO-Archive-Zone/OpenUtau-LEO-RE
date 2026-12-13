<p align="center">
  <img src="Logo/leo/openutau-leo-banner-animated.svg" alt="OpenUtau-LEO" width="640">
</p>

# OpenUtau-LEO

**OpenUtau-LEO** is a free community fork of [OpenUtau](https://github.com/stakira/OpenUtau) and
[OpenUtau Lunai](https://github.com/keirokeer/OpenUtau-lunai). It keeps everything OpenUtau and Lunai can do
(classic UTAU, DiffSinger, ENUNU and the other voicebank types) and adds its own features.

The name comes from the constellation **Leo**; its brightest star, **Regulus**, shines beside the note in the logo.

**Current version: 0.3.83 omega, Regulus Edition**

## Read before you download

| Version | Status | Download? |
|---|---|---|
| **0.3.83 omega** (Regulus Edition) | Stable | **Yes, recommended** |

> [!IMPORTANT]
> **Mac, Linux and ARM:** OpenUtau-LEO runs on Windows (64-bit) only for now. There is no date or plan yet for macOS,
> Linux or ARM computers and laptops. Supporting each of them is a big project, and every system needs its own work
> and testing. It may come later, when there is time for it.

> [!IMPORTANT]
> **Download and use OpenUtau-LEO responsibly, at your own risk.**
> - **No warranty:** it is provided "as is". To the extent the law allows, the maker of OpenUtau-LEO is not responsible for
>   any damage, such as crashes, lost projects or lost files. Back up your projects first.
> - **No support:** issue reports and requests are not accepted, and there is no obligation to reply or to fix problems.
> - **Not the responsibility of OpenUtau or Lunai:** their teams did not make OpenUtau-LEO and do not support it.
>   Please do not report its problems to them.

## Screenshots

**Twilight Dark** (the default theme): twilight track colors, the selected track lifted as a glowing card,
round pan knobs and the DAW Player.

![OpenUtau-LEO main window in Twilight Dark](Misc/screenshots/twilight-dark.png)

**Piano roll** in Twilight Dark.

![OpenUtau-LEO piano roll in Twilight Dark](Misc/screenshots/twilight-dark-piano-roll.png)

**Neon themes**: Miami Neon Club, Neon Sunset Nevada and Florida Green City, with neon track colors.

![OpenUtau-LEO neon themes](Misc/screenshots/neon-themes.png)

**DAW Player**: Start, Stop, Play, End, Repeat and Metronome, with a display for position, time, BPM, time signature and key.

![OpenUtau-LEO DAW Player](Misc/screenshots/daw-player.png)

## Features

### New in 0.3.83 omega (Regulus Edition): faster and lighter
0.3.83 is a speed and memory update. LEO now makes far less short-lived memory "garbage", so it pauses less
often to clean up while you render and edit, and the sound is the same: every change was checked against the old code.

- **DiffSinger**: voice color (speaker) mixing is about 30 times faster with about 60 times less garbage; huge
  dictionaries load from a fast copy after the first time (seconds become under a second); voice models are read
  from their files instead of being copied into memory; the render cache works without growing buffers.
- **Audio files**: wave files are read without extra copies; MP3 decoding makes far less garbage, and 24 kHz stereo
  MP3 files that could not be read before now load.
- **UTAU**: loading a singer makes about 10 times less garbage; the built-in hifisampler's analysis no longer makes
  big temporary tables (about 16 GB less garbage in a long render session); the EN/ES/KO to JA phonemizers and
  the a->あ lyric helper no longer copy their kana table on every syllable.
- **Editing**: drawing an expression curve's fill no longer makes new objects on every frame.
- **Fix**: clicking a suggestion under the lyric box (for example the hiragana one) changes the lyric again.

In tests with a long English-to-Japanese UTAU render, the time LEO spent paused for memory clean-up went from
about 39 seconds to about 9 seconds.

### New in 0.2.83 omega (Regulus Edition)

#### Singer Catalog
The welcome page shows the singers you have, with their picture, name, type and version.

![OpenUtau-LEO welcome page with the Singer Catalog](Misc/screenshots/singer-catalog.png)

> [!IMPORTANT]
> **OpenUtau-LEO has no voicebank downloads of its own.** The Singer Catalog only shows the singers already on your
> computer. Find and download voicebanks yourself, from their creators or the community, and follow their terms of use.

- **Three designs** (buttons at the top right): list, picture cards, or the last used singer with a list.
- **Click a singer** to start a new project with it. **Right-click** to add it to favorites or hide it from the catalog.
- **No singers yet?** Install one you downloaded, or choose the folder where you keep your singers.
- Project templates are now in File > New From Template.

List, last used singer, and a fresh download without singers (the singers in these pictures are made up):

![The other Singer Catalog designs](Misc/screenshots/singer-catalog-designs.png)

#### More new features
- **Note looks** (piano roll View menu or Preferences > Appearance):
  Note style **Solid** (hides other tracks' notes behind it), **Liquid** (liquid glass: blurs and bends what is behind)
  or **Gas** (the see-through Lunai look), and Note shape **Rounded**, **Box**, **Capsule**, **Bevel** or **Leaf**.
  The default is Solid + Rounded.
- **Selected track**: the header lifts up as a rounded card with a glowing frame in the track color;
  rounded avatars, with a ring on the selected one.
- **Stand-in avatars**: the first letter of a singer without a picture, a microphone for a track without a singer
  (click it to pick one), and a waveform with "Audio track" for audio-only tracks.
- **Activity dot** next to each track name: pulses while the track plays, stays still when paused,
  and disappears when the track won't sound (muted, not the solo track, between parts, after its last part).
- **Drag a track header** to move the track (its parts move with it). The list scrolls near the edges; Esc cancels.
- **Imported tracks** (UST, MIDI, VSQX, SVP, USTX) continue the twilight track colors.
- **Blue fx button** while a track's effects are on, like the red Mute and the green Solo.
- **Regulus Edition** loading screen with twinkling stars.
- Fixes: the vertical zoom control is visible again with overlay scrollbars, the track settings (gear) button works
  again on UTAU tracks, importing tracks no longer crashes or freezes the window, and the Overwrite Pitch button
  is also there when the piano roll is expanded.

### Playback bar
- Three player styles: **Legacy Player**, **Music Player** and **DAW Player**
  (three dots at the end of the playback bar, the View menu, or Preferences > Appearance).
- **DAW Player**: square buttons with rounded corners (Start, Stop, Play, End, Repeat, Metronome), the active one lit
  in the track color, and a dark display with bar.beat.tick, time, BPM, time signature and key.
- **Stop** goes back to where playback started; **Repeat** plays the marked range (or the whole song) again and again.
- Playback bar position: Left, Center or Right.

### Chinese phonemizers (built in)
- **JA to ZH**: Japanese lyrics (hiragana, katakana or romaji) with a Chinese (Mandarin) UTAU voicebank.
- **EN to ZH**: English lyrics with a Chinese (Mandarin) UTAU voicebank.
- Both work with VCV, CVVC and CV/CVV voicebanks.

### Pitch and expression editing
- **Curves follow notes**: the drawn pitch (PITD) moves with the notes (move, copy, cut, paste, delete).
- **Point tool** for expressions: add, drag and shape dots.
- PITD panel: a faint line of the notes' own pitch, and zoom with Ctrl + mouse wheel.
- Batch Edits: convert pitch points (and vibrato) to PITD.
- New expression tools: Line, S-Curve, Sine Wave and Smoothen; a movable expression selection.
- UST import: the pitch of very old USTs (UTAU Mode 1) is loaded as PITD.

### Piano roll
- Piano Key Style (Legacy / Modern), Piano Sound (Legacy, Modern Synth, Classical Piano, Voicebank Sound),
  note names, phonemes on notes, playback animation, DiffSinger acoustic pitch line, singer picker.

### Look (since 0.1.83 omega)
- **Themes**: Twilight Dark (the default: onyx near-black with purple and midnight blue), Twilight Light,
  and the neon themes Miami Neon Club, Neon Sunset Nevada and Florida Green City. Lunai Dark and Lunai Light are still there.
- **Track colors**: each new track takes the next twilight color (Midnight Blue, Twilight Violet, Orchid, Rose,
  Coral, Amber, Regulus Gold); Preferences > Appearance can switch back to one default color.
  Neon track colors too: Hot Pink, Sunset Orange, Aqua, Neon Purple, Palm Yellow, Ocean Blue.
- **Pan knob**: the track's pan is a round knob in the track color (drag up/down, Shift for small steps,
  mouse wheel, double-click to center, double-click the label to type a value).

### Bug fixes
- Stuck mouse edits in the piano roll, menu tick boxes, the "'pitd' was not present" error, render glitches and more.

All new settings start as before (Legacy / Off), so the program looks and works like the original until you change them.

## Download and start (Windows 64-bit)
1. Download the **0.3.83 omega** zip from Releases (see [Read before you download](#read-before-you-download))
   and unzip the whole folder.
2. Run `OpenUtau-LEO.exe`.

It is portable: settings, cache and logs stay inside its folder, and it can run next to OpenUtau and OpenUtau Lunai.

## Building
.NET SDK 10:
```
dotnet publish OpenUtau -c Release -r win-x64 --self-contained true -o <folder>
```

## License and credits
OpenUtau-LEO is free software under the [MIT License](LICENSE.txt).

- Copyright (c) 2014 StAkira and the OpenUtau contributors
- Copyright (c) the OpenUtau Lunai team and contributors

Credits:
- **OpenUtau**: original creator StAkira and all OpenUtau contributors (see Help > About in the app).
- **OpenUtau Lunai**: the Lunai team and contributors.
- Logo: based on the OpenUtau logo by StAkira (MIT); lettering in Space Grotesk (SIL Open Font License),
  see [Logo/leo/CREDITS.txt](Logo/leo/CREDITS.txt).
- Classical Piano sound: Salamander Grand Piano by Alexander Holm, CC BY 3.0.

Voicebanks are not included; every voicebank has its own terms of use set by its creator.
