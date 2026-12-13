using System;

namespace OpenUtau.Core.SignalChain {
    /// <summary>Recorded or rendered audio for the piano sounds, 44.1 kHz unless played at another speed.</summary>
    class ToneSample {
        public readonly float[] Samples;
        public readonly int Channels;
        public int Frames => Samples.Length / Channels;

        public ToneSample(float[] samples, int channels) {
            Samples = samples;
            Channels = channels;
        }
    }

    /// <summary>Plays a <see cref="ToneSample"/> once while the key is held, and fades it out after.</summary>
    class SampleVoice : IToneVoice {
        const int AttackFrames = 64;
        // The sample may end before the key is let go; the last part is faded to avoid a click.
        const int EndFadeFrames = 2205;

        readonly ToneSample sample;
        readonly double speed;
        readonly float gain;
        readonly double releaseFrames;
        double position;
        int played;
        int releasedAt = -1;

        public SampleVoice(ToneSample sample, double speed, float gain, double releaseMs) {
            this.sample = sample;
            this.speed = speed;
            this.gain = gain;
            releaseFrames = releaseMs * 44.1;
        }

        public void Release() {
            if (releasedAt < 0) {
                releasedAt = played;
            }
        }

        public bool Mix(float[] buffer, int index, int count) {
            int right = sample.Channels - 1;
            for (int i = 0; i + 1 < count; i += 2) {
                int frame = (int)position;
                if (frame + 1 >= sample.Frames) {
                    return false;
                }
                double level = gain * Math.Min(1, (played + 1.0) / AttackFrames)
                    * Math.Min(1, (sample.Frames - position) / speed / EndFadeFrames);
                if (releasedAt >= 0) {
                    double left = 1 - (played - releasedAt) / releaseFrames;
                    if (left <= 0) {
                        return false;
                    }
                    level *= left * left;
                }
                double t = position - frame;
                int at = frame * sample.Channels;
                buffer[index + i] += (float)(level * Lerp(at, t));
                buffer[index + i + 1] += (float)(level * Lerp(at + right, t));
                position += speed;
                played++;
            }
            return true;
        }

        double Lerp(int at, double t) =>
            sample.Samples[at] + (sample.Samples[at + sample.Channels] - sample.Samples[at]) * t;
    }
}
