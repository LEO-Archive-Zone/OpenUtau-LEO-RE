using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace OpenUtau.Core.Util {
    public enum EditTools {
        CursorTool = 0,
        PenTool = 10,
        PenPlusTool = 11,
        EraserTool = 20,
        KnifeTool = 30,
        PitchPointTool = 40,
        DrawPitchTool = 50,
        PitchLineTool = 60,
        PitchSCurveTool = 70,
        PitchSineWaveTool = 80,
        PitchSmoothenTool = 90
    }

    public class EditTool {
        public int BaseTool { get; set; } = 1;
        public int PenToolVariation { get; set; } = 0;
        public bool OverwritePitch { get; set; } = false;

        // BaseTool numbers follow Lunai's toolbar order (3 = draw pitch, 4 = knife).
        // Upstream OpenUtau 0.1.576 inserted the Pitch Point tool as 4 and moved the
        // pitch tools up by one; in this merge it gets the free number 9 instead, so
        // Lunai's toolbar and shortcuts keep their numbers.
        [JsonIgnore]
        public EditTools CurrentTool {
            get {
                switch (BaseTool) {
                    case 1:
                        return PenToolVariation == 1 ? EditTools.PenPlusTool : EditTools.PenTool;
                    case 2:
                        return EditTools.EraserTool;
                    case 3:
                        return EditTools.DrawPitchTool;
                    case 4:
                        return EditTools.KnifeTool;
                    case 5:
                        return EditTools.PitchLineTool;
                    case 6:
                        return EditTools.PitchSCurveTool;
                    case 7:
                        return EditTools.PitchSineWaveTool;
                    case 8:
                        return EditTools.PitchSmoothenTool;
                    case 9:
                        return EditTools.PitchPointTool;
                    default:
                        return EditTools.CursorTool;
                }
            }
        }
        // As upstream, the Pitch Point tool (9) edits note pitch points, not the pitch curve.
        [JsonIgnore] public bool IsPitchTool => BaseTool == 3 || (BaseTool >= 5 && BaseTool <= 8);
        public bool IsMatch(IEnumerable<EditTools> tools) => tools.Contains(CurrentTool);
    }
}
