using System;
using System.Linq;
using System.Threading;
using OpenUtau.Core.Render;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class PhraseWaveformCacheTest : IDisposable {
        static readonly float[] Samples = new float[] { 0.5f, -0.5f };

        public PhraseWaveformCacheTest() => PhraseWaveformCache.Clear();
        public void Dispose() => PhraseWaveformCache.Clear();

        static double[] Positions(int trackNo) =>
            PhraseWaveformCache.GetForTrack(trackNo).Select(entry => entry.PosMs).OrderBy(ms => ms).ToArray();

        static void WaitForFadeOut() => Thread.Sleep((int)PhraseWaveformCache.FadeDurationMs + 80);

        [Fact]
        public void RepeatedPhraseIsKeptAtEveryPosition() {
            PhraseWaveformCache.Put(0, 1, 1000, Samples);
            PhraseWaveformCache.Put(0, 1, 5000, Samples);
            Assert.Equal(new double[] { 1000, 5000 }, Positions(0));
        }

        [Fact]
        public void SamePhraseOnTwoTracksIsKeptOnBoth() {
            PhraseWaveformCache.Put(0, 1, 1000, Samples);
            PhraseWaveformCache.Put(1, 1, 1000, Samples);
            Assert.Equal(new double[] { 1000 }, Positions(0));
            Assert.Equal(new double[] { 1000 }, Positions(1));
        }

        [Fact]
        public void OnlyPhrasesThatLeftTheProjectFadeOut() {
            PhraseWaveformCache.Put(0, 1, 1000, Samples);
            PhraseWaveformCache.Put(0, 2, 2000, Samples);
            PhraseWaveformCache.Put(1, 3, 3000, Samples);
            // Phrase 1 moved, phrase 2 stayed, track 1 was not looked at.
            PhraseWaveformCache.RetainOnly(track => track == 0, new[] {
                PhraseWaveformCache.Key.Of(0, 1, 1500),
                PhraseWaveformCache.Key.Of(0, 2, 2000),
            });
            WaitForFadeOut();
            Assert.Equal(new double[] { 2000 }, Positions(0));
            Assert.Equal(new double[] { 3000 }, Positions(1));
        }

        [Fact]
        public void PhraseThatComesBackWhileFadingStays() {
            PhraseWaveformCache.Put(0, 1, 1000, Samples);
            PhraseWaveformCache.RetainOnly(_ => true, Array.Empty<PhraseWaveformCache.Key>());
            PhraseWaveformCache.Put(0, 1, 1000, Samples);
            WaitForFadeOut();
            Assert.Equal(new double[] { 1000 }, Positions(0));
        }
    }
}
