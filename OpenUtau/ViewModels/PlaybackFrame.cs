using System;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.App.ViewModels {
    /// <summary>
    /// One frame of the modern playback animation. <paramref name="Tick"/> is the play position in the
    /// part; <paramref name="Amount"/> fades the whole effect in when playback starts and out when it stops.
    /// </summary>
    public readonly record struct PlaybackFrame(bool IsActive, double Tick, double Amount) {
        public const double FadeMs = 200;
        const double LightUpMs = 60;
        const double LightOutMs = 500;
        const double DimMs = 400;
        const double SungNoteOpacity = 0.4;
        const double PitchAheadOpacity = 0.3;

        /// <summary>How much a note is lit: it lights up quickly when it is reached and dies away after its end.</summary>
        public double GetLight(UNote note, double playMs) {
            if (!IsActive || playMs < note.PositionMs) {
                return 0;
            }
            double up = Progress(playMs - note.PositionMs, LightUpMs);
            double left = 1 - Progress(playMs - note.EndMs, LightOutMs);
            return Amount * up * left * left;
        }

        /// <summary>Opacity of a note, lower once it was sung.</summary>
        public double GetSungOpacity(UNote note, double playMs) => 1 - (1 - SungNoteOpacity) * GetDim(note, playMs);

        /// <summary>How far a note is dimmed, from 0 before its end to 1.</summary>
        public double GetDim(UNote note, double playMs) =>
            !IsActive || !Preferences.Default.DimSungNotes ? 0 : Amount * Progress(playMs - note.EndMs, DimMs);

        /// <summary>Opacity of the pitch lines that are not drawn by the playhead.</summary>
        public double PitchOpacity => IsActive ? 1 - (1 - PitchAheadOpacity) * Amount : 1;

        static double Progress(double elapsedMs, double durationMs) =>
            elapsedMs < 0 ? 0
            : Preferences.Default.ReduceAnimations ? 1
            : Math.Min(1, elapsedMs / durationMs);
    }
}
