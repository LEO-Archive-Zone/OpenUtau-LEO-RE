using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.Editing;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;
using ReactiveUI.Primitives;
using ReactiveUI.SourceGenerators;

namespace OpenUtau.ViewModels {
    public partial class CurveCopyEvent { }
    public partial class CurveSelectionEvent {
        public readonly CurveSelection selection;
        public CurveSelectionEvent(CurveSelection selection) {
            this.selection = selection;
        }
    }
    public enum CurveTools {
        CurveSelectTool,
        CurvePenTool,
        CurveLineTool,
        CurveEraserTool,
        CurveSCurveTool,
        CurveSineWaveTool,
        CurveSmoothenTool,
        CurvePointTool,
        CurveVerticalStretchTool,
        CurveHorizontalStretchTool,
        CurveVerticalShiftTool,
        CurveHorizontalShiftTool
    }

    public partial class CurveViewModel : ViewModelBase, ICmdSubscriber {
        [Reactive] public partial int CurveToolIndex { get; set; } = 1;

        public CurveTools CurveTool => (CurveTools)CurveToolIndex;
        public bool ShowDots => CurveTool == CurveTools.CurvePointTool;
        /// <summary>The dots while one is dragged.</summary>
        public IReadOnlyList<CurveDot>? EditedDots { get; set; }
        private IReadOnlyList<CurveDot> dots = Array.Empty<CurveDot>();
        private int dotsHash;
        public bool IsSelected(string abbr) => selection.HasValue(abbr);
        /// <summary>The note under the mouse in the expression panel: its pitch points get dots before they are converted.</summary>
        public UNote? HoverNote { get; private set; }
        /// <summary>How far a note's slide reaches into the note before.</summary>
        private const int hoverLead = 120;
        private object? previewKey;
        private IReadOnlyList<CurveDot>? previewDots;
        private CurveSelection selection = new CurveSelection();

        public CurveViewModel() {
            DocManager.Inst.AddSubscriber(this);
            this.WhenAnyValue(vm => vm.CurveToolIndex)
                .Subscribe(_ => this.RaisePropertyChanged(nameof(ShowDots)));
            MessageBus.Current.Listen<NotesSelectionEvent>()
                .Subscribe(e => {
                    if (e.selectedNotes.Length > 0) {
                        ClearSelect();
                    }
                });
        }

        /// <summary>Sets the note under the mouse, none without a tick. True when it changed.</summary>
        public bool SetHover(UVoicePart? part, int? tick) {
            UNote? note = null;
            if (part != null && tick is int t) {
                lock (part) {
                    // The note stays while the mouse is on its slide, which reaches into the note before.
                    note = HoverNote != null && part.notes.Contains(HoverNote)
                        && HoverNote.position - hoverLead <= t && t <= HoverNote.End ? HoverNote : null;
                    note ??= part.notes.FirstOrDefault(n => n.position <= t && t < n.End)
                        ?? part.notes.Where(n => n.position - hoverLead <= t && t < n.End + hoverLead)
                            .OrderBy(n => Math.Min(Math.Abs(t - n.position), Math.Abs(t - n.End)))
                            .FirstOrDefault();
                }
            }
            if (note == HoverNote) {
                return false;
            }
            HoverNote = note;
            return true;
        }

        /// <summary>
        /// The dots to draw and to click, all of them. On PITD, when the note under the mouse still has
        /// pitch points, the dots it would have once they are converted (its vibrato stays on the note, so there are
        /// fewer dots): <paramref name="converts"/> is that note.
        /// </summary>
        public IReadOnlyList<CurveDot> ShownDots(UProject project, UVoicePart part, UCurve? curve, string abbr, out UNote? converts) {
            converts = null;
            if (EditedDots != null) {
                return EditedDots;
            }
            if (abbr == Core.Format.Ustx.PITD && HoverNote != null && part.notes.Contains(HoverNote)) {
                var key = (HoverNote, part, curve, DocManager.Inst.Revision.Value);
                if (!Equals(key, previewKey)) {
                    previewKey = key;
                    previewDots = null;
                    var preview = NotePitchToCurve.Preview(project, part, new List<UNote> { HoverNote }, withVibrato: false);
                    if (preview != null
                        && project.tracks[part.trackNo].TryGetExpDescriptor(project, Core.Format.Ustx.PITD, out var descriptor)) {
                        var (xs, ys, _) = preview.Value;
                        previewDots = CurveDots.Resolve(new UCurve(descriptor) {
                            xs = xs.ToList(), ys = ys.ToList(), dots = curve?.dots,
                        });
                    }
                }
                if (previewDots != null) {
                    converts = HoverNote;
                    return previewDots;
                }
            }
            return GetDots(curve);
        }

        /// <summary>The dots of the Point tool on a curve. Only worked out again when the curve has changed.</summary>
        public IReadOnlyList<CurveDot> GetDots(UCurve? curve) {
            if (EditedDots != null) {
                return EditedDots;
            }
            if (curve == null) {
                return Array.Empty<CurveDot>();
            }
            var hash = new HashCode();
            hash.Add(curve);
            hash.Add(curve.descriptor?.CustomDefaultValue);
            foreach (int x in curve.xs) {
                hash.Add(x);
            }
            foreach (int y in curve.ys) {
                hash.Add(y);
            }
            foreach (var dot in curve.dots ?? Enumerable.Empty<CurveDot>()) {
                hash.Add(dot);
            }
            int newHash = hash.ToHashCode();
            if (newHash != dotsHash) {
                dots = CurveDots.Resolve(curve);
                dotsHash = newHash;
            }
            return dots;
        }

        public void Select(UExpressionDescriptor descriptor, int startTick, int endTick, UCurve? curve) {
            selection.Clear();
            (int x, int y) startPoint = (startTick, curve?.Sample(startTick) ?? (int)descriptor.CustomDefaultValue);
            (int x, int y) endPoint = (endTick, curve?.Sample(endTick) ?? (int)descriptor.CustomDefaultValue);
            var xs = new List<int>();
            var ys = new List<int>();
            int minTick = Math.Min(startTick, endTick);
            int maxTick = Math.Max(startTick, endTick);

            if (curve != null) {
                for (int i = 0; i < curve.xs.Count; i++) {
                    var x = curve.xs[i];
                    if (maxTick <= x) {
                        break;
                    }
                    if (minTick < x) {
                        xs.Add(x);
                        ys.Add(curve.ys[i]);
                    }
                }
            }
            selection.Add(descriptor.abbr, startPoint, endPoint, xs, ys);
            MessageBus.Current.SendMessage(new CurveSelectionEvent(selection));
        }

        /// <summary>Selects the whole line of the expression.</summary>
        public void SelectAll(UVoicePart part, UExpressionDescriptor descriptor) {
            var curve = part.curves.FirstOrDefault(c => c.abbr == descriptor.abbr);
            Select(descriptor, 0, Math.Max(part.Duration, curve?.xs.LastOrDefault() ?? 0), curve);
        }

        public bool IsInSelection(string abbr, int tick) {
            return selection.HasValue(abbr) && selection.StartPoint.x <= tick && tick <= selection.EndPoint.x;
        }

        /// <summary>Puts the selected range back to the default value.</summary>
        public void ResetSelection(UVoicePart part, UExpressionDescriptor descriptor) {
            if (!selection.HasValue(descriptor.abbr)) {
                return;
            }
            var curve = part.curves.FirstOrDefault(c => c.abbr == descriptor.abbr);
            if (curve == null) {
                return;
            }
            int start = selection.StartPoint.x;
            int end = selection.EndPoint.x;
            int value = (int)descriptor.CustomDefaultValue;
            var (xs, ys) = UCurve.ReplaceRange(curve.xs, curve.ys, start, end, new[] { (start, value), (end, value) }, descriptor);
            DocManager.Inst.StartUndoGroup("command.exp.reset");
            DocManager.Inst.ExecuteCmd(new MergedSetCurveCommand(
                DocManager.Inst.Project, part, descriptor.abbr, curve.xs.ToArray(), curve.ys.ToArray(), xs, ys));
            DocManager.Inst.EndUndoGroup();
            Select(descriptor, start, end, curve);
        }

        public void ClearSelect() {
            if (selection.HasValue()) {
                selection.Clear();
                MessageBus.Current.SendMessage(new CurveSelectionEvent(selection));
            }
        }

        public void Copy(UVoicePart part) {
            if (part != null && selection.HasValue()) {
                DocManager.Inst.CurvesClipboard = selection.Clone();
                MessageBus.Current.SendMessage(new CurveCopyEvent());
            }
        }

        public void Cut(UVoicePart part) {
            if (part != null && selection.HasValue()) {
                DocManager.Inst.CurvesClipboard = selection.Clone();
                MessageBus.Current.SendMessage(new CurveCopyEvent());

                DocManager.Inst.StartUndoGroup("command.exp.reset");
                DocManager.Inst.ExecuteCmd(new PasteCurveCommand(DocManager.Inst.Project, part, selection.Abbr!,
                    selection.StartPoint.x, selection.StartPoint.y,
                    selection.EndPoint.x, selection.EndPoint.y));
                DocManager.Inst.EndUndoGroup();
            }
        }

        public void Paste(UVoicePart part, UExpressionDescriptor descriptor) {
            var paste = DocManager.Inst.CurvesClipboard;
            if (part == null || paste == null || !paste.HasValue(descriptor.abbr)) return;
            ClearSelect();

            var playPosi = Math.Max(0, DocManager.Inst.playPosTick - part.position);
            var curve = part.curves.FirstOrDefault(c => c.abbr == descriptor.abbr);
            paste.GetSelectedRange(descriptor.abbr, out var xs, out var ys);
            int diffTick = playPosi - paste.StartPoint.x;
            xs = xs.Select(x => x + diffTick).ToList();

            DocManager.Inst.StartUndoGroup("command.exp.paste");
            DocManager.Inst.ExecuteCmd(new PasteCurveCommand(DocManager.Inst.Project, part, paste.Abbr!, xs, ys));
            DocManager.Inst.EndUndoGroup();
            // Ready to be dragged to its place.
            Select(descriptor, xs.First(), xs.Last(), part.curves.FirstOrDefault(c => c.abbr == descriptor.abbr));
        }

        public bool TryGetSelection(string abbr, out CurveSelection selection) {
            if (this.selection.HasValue(abbr)) {
                selection = this.selection.Clone();
                return true;
            }

            selection = new CurveSelection();
            return false;
        }

        public void OnNext(UCommand cmd, bool isUndo) {
            if (cmd is UNotification notif) {
                if (cmd is LoadPartNotification || cmd is LoadProjectNotification || cmd is SelectExpressionNotification) {
                    ClearSelect();
                }
            } else if (cmd is NoteCurvesCommand
                || isUndo && cmd is ExpCommand exp && exp.Key != null && selection.HasValue(exp.Key)) {
                // It holds the values from before the undo.
                ClearSelect();
            }
        }
    }
}
