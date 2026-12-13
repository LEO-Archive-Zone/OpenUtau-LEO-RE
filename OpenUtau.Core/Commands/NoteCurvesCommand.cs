using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;

namespace OpenUtau.Core {
    /// <summary>Lets curves follow notes as chosen in the preferences. Use within the undo group of the note edit.</summary>
    public class NoteCurveFollower {
        readonly NoteCurveEdit edit;
        NoteCurveEdit.Place? place;

        NoteCurveFollower(NoteCurveEdit edit) {
            this.edit = edit;
        }

        public static CurveFollow Follow => (CurveFollow)Preferences.Default.CurveFollow;

        /// <summary>For notes that are about to be moved. With <paramref name="copy"/> the curves stay where they are, too.</summary>
        public static NoteCurveFollower? Begin(UProject project, UVoicePart part, ICollection<UNote> notes, bool copy = false) {
            if (Follow == CurveFollow.Off) {
                return null;
            }
            var ignored = copy ? Array.Empty<UNote>() : notes;
            var edit = new NoteCurveEdit(project, part, new NoteCurveClip(part, notes), ignored, !copy, Follow);
            return edit.IsEmpty ? null : new NoteCurveFollower(edit);
        }

        /// <param name="deltaTick">Distance from where the notes were at the beginning.</param>
        public void MoveTo(int deltaTick, int deltaTone) {
            if (deltaTick == (place?.DeltaTick ?? 0) && (!edit.HasPitchOverride || deltaTone == (place?.DeltaTone ?? 0))) {
                return;
            }
            var next = new NoteCurveEdit.Place(true, deltaTick, deltaTone);
            DocManager.Inst.ExecuteCmd(new NoteCurvesCommand(edit, place, next));
            place = next;
        }

        /// <summary>For notes that are about to be deleted.</summary>
        public static void Delete(UProject project, UVoicePart part, ICollection<UNote> notes) {
            if (Follow == CurveFollow.Off) {
                return;
            }
            var edit = new NoteCurveEdit(project, part, new NoteCurveClip(part, notes), notes, true, Follow);
            if (edit.Cuts) {
                DocManager.Inst.ExecuteCmd(new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(false, 0, 0)));
            }
        }

        /// <summary>For notes that are about to be pasted.</summary>
        public static void Paste(UProject project, UVoicePart part, NoteCurveClip? clip, int deltaTick) {
            if (Follow == CurveFollow.Off || clip == null) {
                return;
            }
            var edit = new NoteCurveEdit(project, part, clip, Array.Empty<UNote>(), false, Follow);
            if (!edit.IsEmpty) {
                DocManager.Inst.ExecuteCmd(new NoteCurvesCommand(edit, null, new NoteCurveEdit.Place(true, deltaTick, 0)));
            }
        }
    }

    /// <summary>
    /// Lets the curves follow notes that are moved, pasted or deleted. The steps of a drag share one
    /// <see cref="NoteCurveEdit"/>, each undoes to the one before.
    /// </summary>
    public class NoteCurvesCommand : ExpCommand {
        readonly NoteCurveEdit edit;
        readonly NoteCurveEdit.Place? before;
        readonly NoteCurveEdit.Place after;

        public override Pipeline.ImpactSet Impact => Pipeline.ImpactSet.CurvesOf(Part, edit.Abbrs);
        public override ValidateOptions ValidateOptions => new ValidateOptions {
            SkipTiming = true,
            Part = Part,
            SkipPhonemizer = true,
            SkipPhoneme = true,
        };

        public NoteCurvesCommand(NoteCurveEdit edit, NoteCurveEdit.Place? before, NoteCurveEdit.Place after) : base(edit.part) {
            this.edit = edit;
            this.before = before;
            this.after = after;
        }

        public override string ToString() => "Curves follow notes";
        public override void Execute() => edit.Apply(after);
        public override void Unexecute() {
            if (before is NoteCurveEdit.Place place) {
                edit.Apply(place);
            } else {
                edit.Restore();
            }
        }
    }
}
