using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media.TextFormatting;
using OpenUtau.App.ViewModels;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.App.Controls {
    public readonly record struct NotePhonemeLabel(UPhoneme Phoneme, UNote Note, TextLayout Text, Point Position) {
        public Rect Bounds => new Rect(Position, new Size(Text.Width, Text.Height));
    }

    /// <summary>
    /// "Phonemes on Notes": the phonemes of a note in a row above or below it, from the left edge of the
    /// note on. Their timing does not matter here, it is shown and edited in the phoneme view. Drawing
    /// and hit testing both use this layout.
    /// </summary>
    public static class NotePhonemeLabels {
        const double MinTrackHeight = 14;
        const double Indent = 3;
        const double Gap = 5;
        const double BadgeHeight = 21;
        const double HitMargin = 2;
        // How far a label may reach over the start of a following note at another height.
        const double Overhang = 12;
        const int SameTimeTicks = 5;

        public static List<NotePhonemeLabel> Get(NotesViewModel viewModel, double leftTick, double rightTick) {
            var labels = new List<NotePhonemeLabel>();
            int placement = Preferences.Default.NotePhonemes;
            if (placement != 1 && placement != 2 || !viewModel.ShowPhoneme || viewModel.TrackHeight < MinTrackHeight
                || viewModel.Part is not { } part) {
                return labels;
            }
            string langCode = PhonemeUIRender.getLangCode(part);
            bool consonantsFirst = part.trackNo < viewModel.Project.tracks.Count
                && PhonemeUIRender.IsDiffSingerTrack(viewModel.Project.tracks[part.trackNo]);
            double fontSize = Math.Clamp(Math.Floor(viewModel.TrackHeight * 0.55), 9, 13);
            UNote? note = null;
            double x = 0;
            double limit = 0;
            bool full = false;
            foreach (var phoneme in part.phonemes) {
                var parent = phoneme.Parent;
                if (parent == null || parent.OverlapError || parent.position > rightTick
                    || parent.position + Math.Max(parent.duration, parent.ExtendedDuration) < leftTick) {
                    continue;
                }
                string text = PhonemeUIRender.SplitTagAndPhoneme(
                    !string.IsNullOrEmpty(phoneme.phonemeMapped) ? phoneme.phonemeMapped : phoneme.phoneme, langCode).phonemeOnly;
                if (string.IsNullOrWhiteSpace(text)) {
                    continue;
                }
                var sungOn = SungOn(phoneme, consonantsFirst);
                if (sungOn != note) {
                    note = sungOn;
                    x = viewModel.TickToneToPoint(note.position, 0).X + Indent;
                    limit = note.Next == null ? double.PositiveInfinity
                        : viewModel.TickToneToPoint(note.Next.position, 0).X + (note.Next.tone == note.tone ? 0 : Overhang);
                    full = false;
                }
                var layout = TextLayoutCache.Get(text, ThemeManager.ForegroundBrush, fontSize, phoneme.phoneme != phoneme.rawPhoneme);
                // Those that do not fit are there again after zooming in.
                full |= x + layout.Width > limit;
                if (full) {
                    continue;
                }
                double noteTop = Math.Round(viewModel.TickToneToPoint(0, note.AdjustedTone).Y);
                double y = placement == 1
                    ? noteTop - layout.Height - (HasPhonemizerBadge(viewModel, note) ? BadgeHeight : 0)
                    : noteTop + Math.Floor(viewModel.TrackHeight);
                labels.Add(new NotePhonemeLabel(phoneme, note, layout, new Point(x, Math.Round(y))));
                x += layout.Width + Gap;
            }
            return labels;
        }

        public static UPhoneme? HitTest(NotesViewModel viewModel, Point point) {
            var labels = Get(viewModel, viewModel.TickOffset, viewModel.TickOffset + viewModel.ViewportTicks);
            // The one drawn last is on top.
            for (int i = labels.Count - 1; i >= 0; --i) {
                if (labels[i].Bounds.Inflate(HitMargin).Contains(point)) {
                    return labels[i].Phoneme;
                }
            }
            return null;
        }

        /// <summary>The phonemes of a word belong to its first note, also those that are sung on its "+" notes.</summary>
        public static UNote SungOn(UPhoneme phoneme, bool consonantsFirst) {
            var note = phoneme.Parent;
            for (var next = note.Next; next != null && next.Extends == phoneme.Parent; next = next.Next) {
                // DiffSinger sings the consonant before the note starts. It ends where the note begins;
                // a phoneme that started with the note before is the vowel of that one.
                bool leadsIn = consonantsFirst && phoneme.position > note.position + SameTimeTicks
                    && phoneme.End >= next.position - SameTimeTicks && phoneme.End <= next.position + SameTimeTicks;
                if (phoneme.position < next.position - SameTimeTicks && !leadsIn) {
                    break;
                }
                note = next;
            }
            return note;
        }

        public static string PhonemizerOverrideName(UNote? note) {
            string name = note?.PhonemizerOverride ?? "";
            return name.Length == 0 || name.Equals("Default", StringComparison.OrdinalIgnoreCase) ? "Default" : name;
        }

        /// <summary>The badge marks the notes where the phonemizer changes.</summary>
        public static bool HasPhonemizerBadge(NotesViewModel viewModel, UNote note) =>
            Preferences.Default.ShowPhonemizerTags && viewModel.TrackHeight >= 20 && note.lyric.Length > 0
            && !note.lyric.StartsWith("+") && PhonemizerOverrideName(note) != PhonemizerOverrideName(note.Prev);
    }
}
