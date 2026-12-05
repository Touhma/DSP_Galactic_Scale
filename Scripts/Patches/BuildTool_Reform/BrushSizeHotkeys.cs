using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnBuildTool_Reform
    {
        [HarmonyTranspiler]
        [HarmonyPatch(typeof(BuildTool_Reform), nameof(BuildTool_Reform.ExecuteBrushAction))]
        public static IEnumerable<CodeInstruction> ExtendBrushSizeHotkeys(IEnumerable<CodeInstruction> instructions)
        {
            var brushSize = AccessTools.Field(typeof(BuildTool_Reform), nameof(BuildTool_Reform.brushSize));
            return new CodeMatcher(instructions)
                .MatchForward(true, new CodeMatch(OpCodes.Ldfld, brushSize), new CodeMatch(OpCodes.Ldc_I4_S, (sbyte)10))
                .ThrowIfInvalid("Foundation brush size limit not found")
                .SetOperandAndAdvance((sbyte)MaxBrushSize)
                .InstructionEnumeration();
        }
    }
}
