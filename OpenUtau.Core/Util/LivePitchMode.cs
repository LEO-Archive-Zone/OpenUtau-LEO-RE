namespace OpenUtau.Core.Util {
    public enum LivePitchMode {
        Off = 0,
        Normal = 1,
        Fast = 2,
        // Lunai 0.2.1's name for the same mode (value 2); its UI uses this name.
        SuperFast = Fast,
    }
}
