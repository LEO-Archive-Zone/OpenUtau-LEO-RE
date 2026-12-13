using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Flac;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLayer.NAudioSupport;
using NWaves.Signals;

namespace OpenUtau.Core.Format {
    public static class Wave {
        public static Func<string, WaveStream> OverrideMp3Reader;

        public static WaveStream OpenFile(string filepath) {
            var ext = Path.GetExtension(filepath);
            byte[] buffer = new byte[128];
            string tag = "";
            using (var stream = File.Open(filepath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (stream.CanSeek) {
                    stream.Read(buffer, 0, 128);
                    tag = System.Text.Encoding.UTF8.GetString(buffer.AsSpan(0, 4));
                }
            }
            if (tag == "RIFF") {
                return new WaveFileReader(filepath);
            }
            if (ext == ".mp3") {
                if (OverrideMp3Reader != null) {
                    return OverrideMp3Reader(filepath);
                }
                return new Mp3FileReaderBase(filepath, wf => new Mp3FrameDecompressor(wf));
            }
            if (tag == "OggS") {
                string text = System.Text.Encoding.ASCII.GetString(buffer);
                if (text.Contains("vorbis")) {
                    return new VorbisWaveReader(filepath);
                }
                if (text.Contains("OpusHead")) {
                    return new OpusOggWaveReader(filepath);
                }
            }
            if (tag == "fLaC") {
                return new FlacReader(filepath);
            }
            if (ext == ".aiff" || ext == ".aif" || ext == ".aifc") {
                return new AiffFileReader(filepath);
            }
            // M4A/AAC: MP4 container has a "ftyp" box at bytes 4–7
            string ftyp = System.Text.Encoding.ASCII.GetString(buffer.AsSpan(4, 4));
            if (ftyp == "ftyp" || ext == ".m4a" || ext == ".mp4") {
#if WINDOWS
                return new MediaFoundationReader(filepath);
#else
                return new AACWaveReader(filepath);
#endif
            }
            throw new Exception("Unsupported audio file format.");
        }

        public static float[] GetStereoSamples(WaveStream waveStream) {
            ISampleProvider provider = waveStream.ToSampleProvider();
            if (provider.WaveFormat.SampleRate != 44100) {
                provider = new WdlResamplingSampleProvider(provider, 44100);
            }
            if (provider.WaveFormat.Channels > 2) {
                provider = provider.ToStereo();
            }
            return GetSamples(provider, ExpectedSampleCount(waveStream, provider.WaveFormat.Channels));
        }

        /// <summary>
        /// Mono 44.1 kHz samples of a file (the left channel of a stereo file), as the renderers
        /// read their cached wav files. Same samples as
        /// <c>GetSamples(waveStream.ToSampleProvider().ToMono(1, 0))</c>, with the result array
        /// made once.
        /// </summary>
        public static float[] GetMonoSamples(WaveStream waveStream) {
            return GetSamples(waveStream.ToSampleProvider().ToMono(1, 0), ExpectedSampleCount(waveStream, 1));
        }

        /// <summary>
        /// A guess of how many 44.1 kHz samples <paramref name="waveStream"/> gives with
        /// <paramref name="outChannels"/> channels, so the result array can be made once.
        /// Exact for uncompressed 44.1 kHz files; 0 when the stream cannot tell.
        /// </summary>
        internal static long ExpectedSampleCount(WaveStream waveStream, int outChannels) {
            try {
                var format = waveStream.WaveFormat;
                if (format.BlockAlign <= 0 || format.SampleRate <= 0 || waveStream.Length <= 0) {
                    return 0;
                }
                long frames = waveStream.Length / format.BlockAlign;
                if (format.SampleRate != 44100) {
                    frames = (long)Math.Ceiling(frames * 44100.0 / format.SampleRate);
                }
                return frames * outChannels;
            } catch (Exception) {
                return 0;
            }
        }

        /// <summary>Writes a 44.1 kHz mono float buffer as a 16-bit WAV — the renderer cache file format.</summary>
        public static void WriteMono16Wav(string path, float[] samples) {
            using var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1));
            var pcm = new byte[samples.Length * 2];
            for (int i = 0; i < samples.Length; ++i) {
                float v = samples[i];
                if (v > 1f) {
                    v = 1f;
                }
                if (v < -1f) {
                    v = -1f;
                }
                var s = (short)(v * short.MaxValue);
                pcm[i * 2] = (byte)(s & 0xFF);
                pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
            }
            writer.Write(pcm, 0, pcm.Length);
        }

        public static float[] GetSamples(ISampleProvider sampleProvider) {
            return GetSamples(sampleProvider, 0);
        }

        /// <summary>
        /// Reads every sample, resampled to 44.1 kHz. <paramref name="expectedLength"/> is a guess
        /// of the sample count (0 = unknown): with a right guess the result array is made once,
        /// without growing lists and extra copies. The provider is read exactly as before, so the
        /// samples are the same.
        /// </summary>
        public static float[] GetSamples(ISampleProvider sampleProvider, long expectedLength) {
            if (sampleProvider.WaveFormat.SampleRate != 44100) {
                sampleProvider = new WdlResamplingSampleProvider(sampleProvider, 44100);
            }
            // Always the same 44100-float buffer at offset 0, as before: NAudio's resampler gives
            // different samples when it writes into a larger array.
            const int request = 44100;
            float[] buffer = new float[request];
            long capacity = expectedLength > 0 ? expectedLength : request * 8L;
            float[] data = new float[Math.Min(capacity, Array.MaxLength)];
            int filled = 0;
            int n;
            while ((n = sampleProvider.Read(buffer, 0, request)) > 0) {
                if (n > data.Length - filled) {
                    long needed = (long)filled + n;
                    if (needed > Array.MaxLength) {
                        throw new InvalidOperationException("Audio is too long to load.");
                    }
                    long grown = expectedLength > 0 ? needed + request * 4L : Math.Max(data.Length * 2L, needed);
                    Array.Resize(ref data, (int)Math.Min(grown, Array.MaxLength));
                }
                Array.Copy(buffer, 0, data, filled, n);
                filled += n;
            }
            if (filled == data.Length) {
                return data;
            }
            var result = GC.AllocateUninitializedArray<float>(filled);
            Array.Copy(data, result, filled);
            return result;
        }

        public static DiscreteSignal GetSignal(ISampleProvider sampleProvider) {
            List<float> samples = new List<float>();
            float[] buffer = new float[sampleProvider.WaveFormat.SampleRate];
            int n;
            while ((n = sampleProvider.Read(buffer, 0, buffer.Length)) > 0) {
                samples.AddRange(buffer.Take(n));
            }
            return new DiscreteSignal(sampleProvider.WaveFormat.SampleRate, samples.ToArray());
        }

        public static float[] BuildPeaks(WaveStream stream, IProgress<int> progress) {
            const double peaksRate = 4000;
            float[] peaks;
            int channels = stream.WaveFormat.Channels;
            double peaksSamples = (int)((double)stream.Length / stream.WaveFormat.BlockAlign / stream.WaveFormat.SampleRate * peaksRate);
            peaks = new float[(int)(peaksSamples + 1) * channels];
            double blocksPerPixel = stream.Length / stream.WaveFormat.BlockAlign / peaksSamples;

            var sampleProvider = stream.ToSampleProvider();

            float[] buffer = new float[128 * 1024];

            int readPos = 0;
            int peaksPos = 0;
            double bufferPos = 0;
            float lmax = 0, lmin = 0, rmax = 0, rmin = 0;
            int lastProgress = 0;
            int n;
            while ((n = sampleProvider.Read(buffer, 0, buffer.Length)) != 0) {
                readPos += n;
                for (int i = 0; i < n; i += channels) {
                    lmax = Math.Max(lmax, buffer[i]);
                    lmin = Math.Min(lmin, buffer[i]);
                    if (channels > 1) {
                        rmax = Math.Max(rmax, buffer[i + 1]);
                        rmin = Math.Min(rmin, buffer[i + 1]);
                    }
                    if (i > bufferPos) {
                        lmax = -lmax; lmin = -lmin; rmax = -rmax; rmin = -rmin; // negate peaks to fipped waveform
                        peaks[peaksPos * channels] = lmax == 0 ? lmin : lmin == 0 ? lmax : (lmin + lmax) / 2;
                        peaks[peaksPos * channels + 1] = rmax == 0 ? rmin : rmin == 0 ? rmax : (rmin + rmax) / 2;
                        peaksPos++;
                        lmax = lmin = rmax = rmin = 0;
                        bufferPos += blocksPerPixel * stream.WaveFormat.Channels;
                    }
                }
                bufferPos -= n;
                int newProgress = (int)((double)readPos * sizeof(float) * 100 / stream.Length);
                if (newProgress != lastProgress) {
                    progress.Report(newProgress);
                }
            }
            return peaks;
        }

        public static void CorrectSampleScale(float[] samples) {
            float max = samples.Max();
            float scale = 1;
            if (max > Math.Pow(2, 23)) {
                scale = (float)Math.Pow(0.5, 31); // 32 bit
            } else if (max > 8) {
                scale = (float)Math.Pow(0.5, 15); // 16 bit
            }
            for (int i = 0; i < samples.Length; i++) {
                samples[i] *= scale;
            }
        }
    }
}
