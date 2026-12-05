using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GalacticScale
{
    public static partial class PatchOnGameHistoryData
    {
        [HarmonyTranspiler]
        [HarmonyPatch(typeof(GameHistoryData), nameof(GameHistoryData.SetForNewGame))]
        public static IEnumerable<CodeInstruction> SetForNewGame(IEnumerable<CodeInstruction> instructions)
        {
            var add = AccessTools.Method(typeof(Dictionary<int, TechState>), nameof(Dictionary<int, TechState>.Add));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(add))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(PatchOnGameHistoryData), nameof(AddTechState));
                }
                yield return instruction;
            }
        }

        private static void AddTechState(Dictionary<int, TechState> states, int id, TechState state)
        {
            if (states.ContainsKey(id))
                GS2.Warn($"Duplicate Tech ID {id} ignored");
            else
                states.Add(id, state);
        }
    }
}
