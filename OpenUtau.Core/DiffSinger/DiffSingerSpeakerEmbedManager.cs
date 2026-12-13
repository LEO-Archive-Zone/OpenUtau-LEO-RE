using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.ML.OnnxRuntime.Tensors;
using NumSharp;
using Serilog;

using OpenUtau.Core.Render;

namespace OpenUtau.Core.DiffSinger
{
    public class DiffSingerSpeakerEmbedManager
    {
        DsConfig dsConfig;
        string rootPath;
        public NDArray speakerEmbeds = null;
        const string VoiceColorHeader = DiffSingerUtils.VoiceColorHeader;

        public DiffSingerSpeakerEmbedManager(DsConfig dsConfig, string rootPath) {
            this.dsConfig = dsConfig;
            this.rootPath = rootPath;
        }
        public NDArray loadSpeakerEmbed(string speaker) {
            string path = Path.Join(rootPath, speaker + ".emb");
            if(File.Exists(path)) {
                using var reader = new BinaryReader(File.OpenRead(path));
                return np.array<float>(Enumerable.Range(0, dsConfig.hiddenSize)
                    .Select(i => reader.ReadSingle()));
            } else {
                throw new Exception($"Speaker embed file {path} not found");
            }
        }

        public NDArray getSpeakerEmbeds() {
            if(speakerEmbeds == null) {
                if(dsConfig.speakers == null) {
                    return null;
                } else {
                    var embeds = np.zeros<float>(dsConfig.hiddenSize, dsConfig.speakers.Count);
                    foreach(var spkId in Enumerable.Range(0, dsConfig.speakers.Count)) {
                        embeds[":", spkId] = loadSpeakerEmbed(dsConfig.speakers[spkId]);
                    }
                    speakerEmbeds = embeds;
                }
            }
            return speakerEmbeds;
        }

        public bool IsVoiceColorCurve(string abbr, out int subBankId) {
            subBankId = 0;
            if (abbr.StartsWith(VoiceColorHeader) && int.TryParse(abbr.Substring(2), out subBankId)) {;
                subBankId -= 1;
                return true;
            } else {
                return false;
            }
        }

        static readonly HashSet<string> warnedMissingSpeakerSuffixes = new();

        public int getSpeakerIndexBySuffix(string suffix) {
            var speakerIndex = dsConfig.speakers.IndexOf(suffix);
            if (speakerIndex >= 0) {
                return speakerIndex;
            }
            speakerIndex = dsConfig.speakers.FindIndex(s => {
                var spSegs = s.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var sfSegs = suffix.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return sfSegs.Length <= spSegs.Length
                    && spSegs[^sfSegs.Length..].SequenceEqual(sfSegs);
            });
            if (speakerIndex >= 0) {
                return speakerIndex;
            }
            if (dsConfig.speakers == null || dsConfig.speakers.Count == 0) {
                throw new InvalidOperationException(
                    "Subbanks are defined in character.yaml but \"speakers\" is empty in dsconfig.yaml.");
            }
            var fallback = dsConfig.speakers[0];
            var warnKey = $"{rootPath}|{suffix}|{fallback}";
            lock (warnedMissingSpeakerSuffixes) {
                if (warnedMissingSpeakerSuffixes.Add(warnKey)) {
                    Log.Warning(
                        "Speaker suffix \"{Suffix}\" not found in dsConfig.speakers ({Candidates}). Falling back to \"{Fallback}\".",
                        suffix,
                        string.Join(", ", dsConfig.speakers),
                        fallback);
                }
            }
            return 0;
        }

        // LEO 0.3.83: the speaker embeds as plain arrays, [speaker][hidden]. The mixing below used
        // NumSharp slices per frame, which made about half of all memory garbage while rendering.
        float[][] embedsBySpeaker = null;
        readonly object embedsLock = new object();

        float[][] getEmbedsBySpeaker() {
            lock (embedsLock) {
                if (embedsBySpeaker == null) {
                    var embeds = new float[dsConfig.speakers.Count][];
                    for (int spkId = 0; spkId < embeds.Length; ++spkId) {
                        embeds[spkId] = readSpeakerEmbed(dsConfig.speakers[spkId]);
                    }
                    embedsBySpeaker = embeds;
                }
                return embedsBySpeaker;
            }
        }

        float[] readSpeakerEmbed(string speaker) {
            string path = Path.Join(rootPath, speaker + ".emb");
            if (!File.Exists(path)) {
                throw new Exception($"Speaker embed file {path} not found");
            }
            using var reader = new BinaryReader(File.OpenRead(path));
            var embed = new float[dsConfig.hiddenSize];
            for (int i = 0; i < embed.Length; ++i) {
                embed[i] = reader.ReadSingle();
            }
            return embed;
        }

        /// <summary>
        /// Makes every frame's speaker weights add up to 1, in place. <paramref name="weights"/> holds
        /// one row of <paramref name="speakers"/> weights per frame. A row above 1 is scaled down; a row
        /// at or below 1 gives the rest to the frame's default speaker.
        /// </summary>
        public static void NormalizeSpeakerWeights(float[] weights, int speakers, IList<int> defaultSpeakerByFrame) {
            int frames = weights.Length / speakers;
            for (int f = 0; f < frames; ++f) {
                int row = f * speakers;
                // Summed in double and rounded to float, like Enumerable.Sum(float).
                double total = 0;
                for (int s = 0; s < speakers; ++s) {
                    total += weights[row + s];
                }
                float sum = (float)total;
                if (sum > 1) {
                    for (int s = 0; s < speakers; ++s) {
                        weights[row + s] /= sum;
                    }
                } else {
                    weights[row + defaultSpeakerByFrame[f]] += 1 - sum;
                }
            }
        }

        /// <summary>
        /// Weighted sum of the speaker embeds for every frame: [frames x speakers] x [speakers x hidden].
        /// </summary>
        public static float[] MixSpeakerEmbeds(float[] weights, int speakers, float[][] embedsBySpeaker, int hiddenSize) {
            int frames = weights.Length / speakers;
            var result = new float[frames * hiddenSize];
            for (int f = 0; f < frames; ++f) {
                int outRow = f * hiddenSize;
                for (int s = 0; s < speakers; ++s) {
                    float w = weights[f * speakers + s];
                    if (w == 0) {
                        continue;
                    }
                    var embed = embedsBySpeaker[s];
                    for (int h = 0; h < hiddenSize; ++h) {
                        result[outRow + h] += w * embed[h];
                    }
                }
            }
            return result;
        }

        //used by phonemizer (duration model)
        public Tensor<float> PhraseSpeakerEmbedByPhone(string[] speakerByPhone){
            var hiddenSize = dsConfig.hiddenSize;
            var speakers = dsConfig.speakers.Count;
            var embeds = getEmbedsBySpeaker();
            var totalPhones = speakerByPhone.Length;
            var weights = new float[totalPhones * speakers];
            for (int phoneId = 0; phoneId < totalPhones; ++phoneId) {
                var spkId = getSpeakerIndexBySuffix(speakerByPhone[phoneId]);
                weights[phoneId * speakers + spkId] = 1;
            }
            var spkEmbedTensor = new DenseTensor<float>(MixSpeakerEmbeds(weights, speakers, embeds, hiddenSize),
                new int[] { totalPhones, hiddenSize })
                .Reshape(new int[] { 1, totalPhones, hiddenSize });
            return spkEmbedTensor;
        }

        //used by variance, pitch and acoustic
        public Tensor<float> PhraseSpeakerEmbedByFrame(RenderPhrase phrase, IList<int> durations, float frameMs, int totalFrames, int headFrames, int tailFrames){
            var singer = phrase.singer;
            var hiddenSize = dsConfig.hiddenSize;
            var speakers = dsConfig.speakers.Count;
            var embeds = getEmbedsBySpeaker();
            //get default speaker for each padded segment
            var segments = DiffSingerUtils.PaddedSegments(phrase, frameMs, headFrames, tailFrames);
            var defaultSpkByFrame = new List<int>(totalFrames);
            var currentSpk = getSpeakerIndexBySuffix(phrase.phones[0].suffix);
            for (int i = 0; i < segments.Count; ++i) {
                if (segments[i].PhoneIndex >= 0) {
                    currentSpk = getSpeakerIndexBySuffix(phrase.phones[segments[i].PhoneIndex].suffix);
                }
                for (int d = 0; d < durations[i]; ++d) {
                    defaultSpkByFrame.Add(currentSpk);
                }
            }
            //get speaker curves: one row of speaker weights per frame
            var weights = new float[totalFrames * speakers];
            foreach(var curve in phrase.curves) {
                if(IsVoiceColorCurve(curve.Item1,out int subBankId) && subBankId < singer.Subbanks.Count) {
                    var spkId = getSpeakerIndexBySuffix(singer.Subbanks[subBankId].Suffix);
                    var values = DiffSingerUtils.SampleCurve(phrase, curve.Item2, 0,
                        frameMs, totalFrames, headFrames, tailFrames, x => x * 0.01f);
                    if (values.Length != totalFrames) {
                        throw new InvalidOperationException(
                            $"Voice color curve has {values.Length} frames, expected {totalFrames}.");
                    }
                    for (int f = 0; f < totalFrames; ++f) {
                        weights[f * speakers + spkId] += (float)values[f];
                    }
                }
            }
            //standarization
            NormalizeSpeakerWeights(weights, speakers, defaultSpkByFrame);
            var spkEmbedTensor = new DenseTensor<float>(MixSpeakerEmbeds(weights, speakers, embeds, hiddenSize),
                new int[] { totalFrames, hiddenSize })
                .Reshape(new int[] { 1, totalFrames, hiddenSize });
            return spkEmbedTensor;
        }
    }
}
