using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace GalacticScale
{
    public static class PatchOnBGMController
    {
        private const double HiveMusicRange = 10000.0;
        private const int MinimumHiveBuilders = 50;
        private const int HiveAstroIdOffset = 1000000;
        private static bool playedHiveMusicThisVisit;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BGMController), "PlayHeadOfList")]
        private static bool SkipQueuedHiveMusic(List<int> ___playList)
        {
            if (___playList.Count > 0 && ___playList[0] == BGMController.DARK_FOG_BGM)
                ___playList.RemoveAll(static track => track == BGMController.DARK_FOG_BGM);

            return ___playList.Count > 0;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(BGMController), nameof(BGMController.UpdateCombatLogic))]
        private static void UpdateHiveMusic(BGMController __instance, int ___playbackIndex, ref float ___headPlayTime, ref float ___listBreakTime)
        {
            var combat = __instance.combatController;
            var milkyWay = DSPGame.milkyWayLogic;
            var inRange = combat.isInGame && HasNearbyDevelopedHive();
            if (!inRange) playedHiveMusicThisVisit = false;

            var canPlayHiveMusic = inRange && combat.playingTrack == null &&
                                   milkyWay?.running != true && milkyWay?.loading != true &&
                                   UIRoot.instance?.exitProgramSplashTweener?.gameObject.activeSelf != true;
            if (___playbackIndex == BGMController.DARK_FOG_BGM)
            {
                if (!canPlayHiveMusic)
                    BGMController.Playback(BGMController.MUTE, 2f, 0f);
                return;
            }

            if (!canPlayHiveMusic || playedHiveMusicThisVisit || !BGMController.HasBGM(BGMController.DARK_FOG_BGM))
                return;

            BGMController.Playback(BGMController.DARK_FOG_BGM, 2f, 1f);
            BGMController.BreakCurrentLoop();
            ___headPlayTime = 0f;
            ___listBreakTime = 0f;
            playedHiveMusicThisVisit = true;
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(BGMController), nameof(BGMController.UpdateCombatLogic))]
        private static IEnumerable<CodeInstruction> DetectNearbyHiveCombat(IEnumerable<CodeInstruction> instructions)
        {
            var incoming = AccessTools.Field(typeof(EnemyDFHiveSystem), nameof(EnemyDFHiveSystem.currentIncomingAttackingPlayerUnitCount));
            var matcher = new CodeMatcher(instructions).MatchForward(false,
                new CodeMatch(instruction => instruction.LoadsField(incoming)),
                new CodeMatch(OpCodes.Ldc_I4_0),
                new CodeMatch(instruction => instruction.opcode == OpCodes.Ble || instruction.opcode == OpCodes.Ble_S));
            if (matcher.IsInvalid)
                return GS2.LogTranspilerError(instructions, "BGMController.UpdateCombatLogic: could not find the incoming hive attack check.");

            matcher.Set(OpCodes.Call, AccessTools.Method(typeof(PatchOnBGMController), nameof(HasHiveAttackForMusic)));
            matcher.Advance(1).Set(OpCodes.Nop, null);
            matcher.Advance(1).SetOpcodeAndAdvance(OpCodes.Brfalse);
            return matcher.InstructionEnumeration();
        }

        private static bool HasHiveAttackForMusic(EnemyDFHiveSystem hive)
        {
            return hive.currentIncomingAttackingPlayerUnitCount > 0 ||
                   (hive.local_player_in_range && hive.hatred.max.targetType == ETargetType.Player &&
                    hive.totalAvailableBuildingCountCached > 6 &&
                    IsWithinHiveMusicRange(hive, GameMain.mainPlayer, GameMain.spaceSector?.astros));
        }

        private static bool IsWithinHiveMusicRange(EnemyDFHiveSystem hive, Player player, AstroData[] astros)
        {
            var astroIndex = hive.hiveAstroId - HiveAstroIdOffset;
            return player != null && astros != null && (uint)astroIndex < (uint)astros.Length &&
                   astros[astroIndex].id == hive.hiveAstroId && hive.isAlive &&
                   (astros[astroIndex].uPos - player.uPosition).sqrMagnitude < HiveMusicRange * HiveMusicRange;
        }

        private static bool HasNearbyDevelopedHive()
        {
            var player = GameMain.mainPlayer;
            var star = GameMain.localStar;
            var sector = GameMain.spaceSector;
            var heads = sector?.dfHives;
            var astros = sector?.astros;
            if (player == null || star == null || heads == null || astros == null || (uint)star.index >= (uint)heads.Length)
                return false;

            for (var hive = heads[star.index]; hive != null; hive = hive.nextSibling)
            {
                if (IsWithinHiveMusicRange(hive, player, astros) && HasEnoughHiveBuilders(hive))
                    return true;
            }

            return false;
        }

        private static bool HasEnoughHiveBuilders(EnemyDFHiveSystem hive)
        {
            var activeBuilders = 0;
            for (var i = 2; i < hive.pbuilders.Length; i++)
                if (hive.pbuilders[i].instId > 0 && ++activeBuilders >= MinimumHiveBuilders)
                    return true;

            return false;
        }
    }
}
