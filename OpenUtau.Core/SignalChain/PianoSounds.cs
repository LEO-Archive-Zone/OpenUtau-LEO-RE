using System;
using OpenUtau.Core.Util;

namespace OpenUtau.Core.SignalChain {
    /// <summary>What the piano roll keys and drawn notes sound like.</summary>
    public enum PianoSound {
        /// <summary>The original sine tone.</summary>
        Legacy = 0,
        ModernSynth = 1,
        ClassicalPiano = 2,
        /// <summary>The singer of the open part sings "ah".</summary>
        VoicebankSound = 3,
    }

    public static class PianoSounds {
        public static PianoSound Selected => Valid(Preferences.Default.PianoSound);

        /// <summary>Plays when there is no voicebank, or while the voice for a key is being made.</summary>
        public static PianoSound Fallback {
            get {
                var fallback = Valid(Preferences.Default.PianoSoundFallback);
                return fallback == PianoSound.VoicebankSound ? PianoSound.Legacy : fallback;
            }
        }

        /// <summary>Sets the preference; the caller saves it.</summary>
        public static void Select(PianoSound sound) {
            if (sound == PianoSound.VoicebankSound && Selected != PianoSound.VoicebankSound) {
                Preferences.Default.PianoSoundFallback = (int)Selected;
            }
            Preferences.Default.PianoSound = (int)sound;
        }

        static PianoSound Valid(int value) =>
            Enum.IsDefined(typeof(PianoSound), value) ? (PianoSound)value : PianoSound.Legacy;
    }
}
