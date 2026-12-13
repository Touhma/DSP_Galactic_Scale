using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnBuildTool_BlueprintPaste
    {
        [HarmonyTranspiler, HarmonyPatch(typeof(BuildTool_BlueprintPaste), "TryComputeFlattenTerrainReformOnOrigin")]
        private static IEnumerable<CodeInstruction> TryComputeFlattenTerrainReformOnOrigin(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            => ScaleFlattenCore(instructions, generator, "TryComputeFlattenTerrainReformOnOrigin");

        [HarmonyTranspiler, HarmonyPatch(typeof(BuildTool_BlueprintPaste), "TryComputeFlattenTerrainReform")]
        private static IEnumerable<CodeInstruction> TryComputeFlattenTerrainReform(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            => ScaleFlattenCore(instructions, generator, "TryComputeFlattenTerrainReform");

        [HarmonyTranspiler, HarmonyPatch(typeof(BuildTool_BlueprintPaste), "ComputeFlattenTerrainReform")]
        private static IEnumerable<CodeInstruction> ComputeFlattenTerrainReform(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            => ScaleFlattenCore(instructions, generator, "ComputeFlattenTerrainReform");

        private static IEnumerable<CodeInstruction> ScaleFlattenCore(IEnumerable<CodeInstruction> instructions, ILGenerator generator, string method)
        {
            var code = new List<CodeInstruction>(instructions);
            var core = code.FindAll(i => i.opcode == OpCodes.Ldc_R4 && Equals(i.operand, 0.0002f));
            if (core.Count != 2 || code.IndexOf(core[1]) + 1 >= code.Count ||
                (code[code.IndexOf(core[0]) + 1].opcode != OpCodes.Bgt_Un_S &&
                 code[code.IndexOf(core[0]) + 1].opcode != OpCodes.Bgt_Un) ||
                code[code.IndexOf(core[1]) + 1].opcode != OpCodes.Sub)
            {
                GS2.Warn($"Blueprint foundation radius patch skipped for {method}: unexpected terrain calculation.");
                return code;
            }

            var threshold = generator.DeclareLocal(typeof(float));
            foreach (var instruction in core)
            {
                instruction.opcode = OpCodes.Ldloc;
                instruction.operand = threshold;
            }
            code.InsertRange(0, new[] {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PatchOnBuildTool_BlueprintPaste), nameof(CoreDistanceSquared))),
                new CodeInstruction(OpCodes.Stloc, threshold)
            });
            return code;
        }

        private static float CoreDistanceSquared(BuildTool_BlueprintPaste tool)
        {
            var radius = tool.planet?.realRadius ?? 0f;
            return radius > 0f && !float.IsInfinity(radius) ? 8f / (radius * radius) : 0.0002f;
        }
    }
}
