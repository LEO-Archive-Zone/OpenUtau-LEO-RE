using System;

namespace OpenUtau.Core.SignalChain {
    /// <summary>
    /// The Modern Synth piano sound: two slightly detuned saws, spread over left and right, and a sine
    /// an octave below, through a low-pass filter that opens on the attack.
    /// </summary>
    class SynthVoice : IToneVoice {
        const double SampleRate = 44100;
        const double Gain = 0.3;
        const double DetuneCents = 6;
        const double AttackMs = 4;
        const double DecayMs = 350;
        const double Sustain = 0.55;
        const double ReleaseMs = 180;

        readonly double stepLeft;
        readonly double stepRight;
        readonly double stepSub;
        readonly double baseCutoff;
        double phaseLeft;
        double phaseRight = 0.37;
        double phaseSub;
        (double low, double band) filterLeft;
        (double low, double band) filterRight;
        long position;
        double level;
        double releaseLevel;
        long releasePosition = -1;

        public SynthVoice(double freq) {
            stepLeft = freq * Math.Pow(2, -DetuneCents / 1200) / SampleRate;
            stepRight = freq * Math.Pow(2, DetuneCents / 1200) / SampleRate;
            stepSub = freq / 2 / SampleRate;
            baseCutoff = Math.Min(900 + freq * 1.5, 7000);
        }

        public void Release() {
            if (releasePosition < 0) {
                releasePosition = position;
                releaseLevel = level;
            }
        }

        public bool Mix(float[] buffer, int index, int count) {
            for (int i = 0; i + 1 < count; i += 2) {
                double ms = position * 1000 / SampleRate;
                if (releasePosition < 0) {
                    level = ms < AttackMs
                        ? ms / AttackMs
                        : Sustain + (1 - Sustain) * Math.Exp(-(ms - AttackMs) / DecayMs * 3);
                } else {
                    double left = 1 - (position - releasePosition) * 1000 / SampleRate / ReleaseMs;
                    if (left <= 0) {
                        return false;
                    }
                    level = releaseLevel * left * left;
                }
                double cutoff = baseCutoff * (1 + 2.5 * Math.Exp(-ms / 120));
                double f = 2 * Math.Sin(Math.PI * Math.Min(cutoff, 7000) / SampleRate);
                double sub = 0.45 * Math.Sin(2 * Math.PI * phaseSub);
                double l = LowPass(ref filterLeft, Saw(phaseLeft, stepLeft) * 0.7 + Saw(phaseRight, stepRight) * 0.3, f);
                double r = LowPass(ref filterRight, Saw(phaseLeft, stepLeft) * 0.3 + Saw(phaseRight, stepRight) * 0.7, f);
                buffer[index + i] += (float)((l + sub) * level * Gain);
                buffer[index + i + 1] += (float)((r + sub) * level * Gain);
                phaseLeft = Advance(phaseLeft, stepLeft);
                phaseRight = Advance(phaseRight, stepRight);
                phaseSub = Advance(phaseSub, stepSub);
                position++;
            }
            return true;
        }

        static double Advance(double phase, double step) => phase + step >= 1 ? phase + step - 1 : phase + step;

        // State variable filter with light damping.
        static double LowPass(ref (double low, double band) state, double input, double f) {
            state.low += f * state.band;
            double high = input - state.low - 1.2 * state.band;
            state.band += f * high;
            return state.low;
        }

        // Saw with its step smoothed (PolyBLEP), so high notes do not alias.
        static double Saw(double phase, double step) {
            double value = 2 * phase - 1;
            if (phase < step) {
                double t = phase / step;
                value -= t + t - t * t - 1;
            } else if (phase > 1 - step) {
                double t = (phase - 1) / step;
                value -= t * t + t + t + 1;
            }
            return value;
        }
    }
}
