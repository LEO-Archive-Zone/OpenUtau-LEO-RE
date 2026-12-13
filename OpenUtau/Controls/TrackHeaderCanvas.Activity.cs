using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Threading;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// LEO activity dots. One shared timer decides, for every track header, whether its dot pulses
    /// (playing and a part is under the playhead), stays still (paused or stopped with a part still
    /// ahead) or hides (muted, not the solo track, in a gap, past the last part, or no parts).
    /// It also tells each header which kinds of parts its track has, for the stand-in avatars.
    /// </summary>
    partial class TrackHeaderCanvas {
        const double PulsePeriodMs = 1600;
        static readonly TimeSpan PulseInterval = TimeSpan.FromMilliseconds(33);
        static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(150);

        DispatcherTimer? activityTimer;
        readonly Stopwatch pulseClock = Stopwatch.StartNew();
        bool[] voiceParts = Array.Empty<bool>();
        bool[] waveParts = Array.Empty<bool>();
        bool[] partUnderPlayhead = Array.Empty<bool>();
        bool[] partAhead = Array.Empty<bool>();

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
            base.OnAttachedToVisualTree(e);
            activityTimer ??= new DispatcherTimer(IdleInterval, DispatcherPriority.Normal, (_, _) => UpdateActivity());
            activityTimer.Start();
            UpdateActivity();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
            base.OnDetachedFromVisualTree(e);
            activityTimer?.Stop();
        }

        internal void UpdateActivity() {
            var project = DocManager.Inst.Project;
            if (project == null || trackHeaders.Count == 0) {
                return;
            }
            int count = project.tracks.Count;
            if (voiceParts.Length < count) {
                voiceParts = new bool[count];
                waveParts = new bool[count];
                partUnderPlayhead = new bool[count];
                partAhead = new bool[count];
            } else {
                Array.Clear(voiceParts);
                Array.Clear(waveParts);
                Array.Clear(partUnderPlayhead);
                Array.Clear(partAhead);
            }
            int tick = DocManager.Inst.playPosTick;
            foreach (var part in project.parts) {
                int no = part.trackNo;
                if (no < 0 || no >= count) {
                    continue;
                }
                if (part is UWavePart) {
                    waveParts[no] = true;
                } else {
                    voiceParts[no] = true;
                }
                if (part.position <= tick && tick < part.End) {
                    partUnderPlayhead[no] = true;
                }
                if (part.End > tick) {
                    partAhead[no] = true;
                }
            }

            bool playing = PlaybackManager.Inst.PlayingMaster;
            double phase = pulseClock.Elapsed.TotalMilliseconds % PulsePeriodMs / PulsePeriodMs;
            bool anyPulse = false;
            foreach (var (track, header) in trackHeaders) {
                int no = track.TrackNo;
                if (no < 0 || no >= count) {
                    header.SetActivity(TrackActivity.Hidden, phase);
                    continue;
                }
                header.ViewModel?.SetPartKinds(voiceParts[no], waveParts[no]);
                TrackActivity state;
                if (track.Muted || !(voiceParts[no] || waveParts[no])) {
                    state = TrackActivity.Hidden;
                } else if (playing) {
                    state = partUnderPlayhead[no] ? TrackActivity.Pulse : TrackActivity.Hidden;
                } else {
                    state = partAhead[no] ? TrackActivity.Still : TrackActivity.Hidden;
                }
                anyPulse |= state == TrackActivity.Pulse;
                header.SetActivity(state, phase);
            }
            if (activityTimer != null) {
                var want = anyPulse ? PulseInterval : IdleInterval;
                if (activityTimer.Interval != want) {
                    activityTimer.Interval = want;
                }
            }
        }
    }
}
