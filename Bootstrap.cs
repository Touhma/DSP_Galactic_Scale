using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale
{
    public partial class GS2
    {
        public static int PreferencesVersion = 2104;
    }

 
    [BepInPlugin("dsp.galactic-scale.2", "Galactic Scale 2 Plug-In", "2.81.6")]
    [BepInDependency("space.customizing.console", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("dsp.nebula-multiplayer-api", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("lltcggie.DSP.plugin.PlanetwidePlanetaryShieldGenerator", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("un1eagle.planetwideshield", BepInDependency.DependencyFlags.SoftDependency)]
    public class Bootstrap : BaseUnityPlugin
    {
        public static Bootstrap instance;
        public new static ManualLogSource Logger;
        public static Queue buffer = new();
 //
        internal void Awake()
        {
            instance = this;
            InitializeLogger();
            InitializeComponents();
            ApplyHarmonyPatches();
        }

        private void InitializeLogger()
        {
            AppDomain.CurrentDomain.UnhandledException += (o, e) => GS2.LogError(o,e);
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            var a = Assembly.GetAssembly(typeof(GSStar));
            GS2.Version = $"{v.Major}.{v.Minor}.{v.Build}";
            BCE.Console.Init();
            Logger = new ManualLogSource("GS2");
            BepInEx.Logging.Logger.Sources.Add(Logger);
            
            GS2.ConsoleSplash();
        }

        private void InitializeComponents()
        {
            if (GS2.TP == null) GS2.TP = gameObject.AddComponent<TeleportComponent>();
            if (GS2.InputComponent == null) GS2.InputComponent = gameObject.AddComponent<InputComponent>();
        }

        private void ApplyHarmonyPatches()
        {
            Directory.CreateDirectory("./mmdump");
            // {
                foreach (var file in new DirectoryInfo("./mmdump").GetFiles())
                {
                    file.Delete();
                }

                // Environment.SetEnvironmentVariable("MONOMOD_DMD_TYPE", "cecil");
                // Environment.SetEnvironmentVariable("MONOMOD_DMD_DUMP", "./mmdump");
            // }
            try
            {
                var harmony = new Harmony("dsp.galactic-scale.2");
                var patchTypes = new[]
                {
                    typeof(EnemyUnitComponentTranspiler),
                    typeof(PlanetCountTransipler),
                    typeof(PlanetSizeTranspiler),
                    typeof(TurretComponentTranspiler),
                    typeof(UnitComponentTranspiler),
                    typeof(CombatShipPathingTranspiler),
                    typeof(DetermineCraftAstroIdTranspiler),
                    typeof(LagFixTranspiler),
                    typeof(PatchOnUnspecified_Debug),
                    typeof(PatchOnBGMController),
                    typeof(PatchOnBlueprintUtils),
                    typeof(PatchOnBomb),
                    typeof(PatchOnBuildingGizmo),
                    typeof(PatchOnBuildTool_BlueprintCopy),
                    typeof(PatchOnBuildTool_BlueprintPaste),
                    typeof(PatchOnBuildTool_Click),
                    typeof(PatchOnBuildTool_Inserter),
                    typeof(PatchOnBuildTool_Reform),
                    typeof(PatchOnBuildTool_Path),
                    typeof(PatchOnBuildTool_PathAddon),
                    typeof(PatchOnCloudSimulator),
                    typeof(PatchOnDFGTurretComponent),
                    typeof(PatchOnDFRelayComponent),
                    typeof(PatchOnDFTinderComponent),
                    typeof(PatchOnDigitalSystem),
                    typeof(PatchOnDysonSphere),
                    typeof(PatchOnDysonSwarm),
                    typeof(PatchOnDysonSphereRocket),
                    typeof(PatchOnDysonStatistics),
                    typeof(PatchOnUIDEDialogues),
                    typeof(PatchOnEnemyDFGroundSystem),
                    typeof(PatchOnEnemyDFHiveSystem),
                    typeof(PatchOnFactoryModel),
                    typeof(PatchOnGalaxyData),
                    typeof(PatchOnGameAbnormalityData),
                    typeof(PatchOnGameAchievementData),
                    typeof(PatchOnGameData),
                    typeof(PatchOnGameDesc),
                    typeof(PatchOnGameHistoryData),
                    typeof(PatchOnGameLoader),
                    typeof(PatchOnGameMain),
                    typeof(PatchOnGameOption),
                    typeof(PatchOnGameSave),
                    typeof(PatchOnGraticulePoser),
                    typeof(PatchOnGuideMissionStandardMode),
                    typeof(PatchOnKillStatistics),
                    typeof(PatchOnLocalGeneralProjectile),
                    typeof(PatchOnLocalLaserContinuous),
                    typeof(PatchOnLocalLaserOneShot),
                    typeof(PatchOnNearColliderLogic),
                    typeof(PatchOnPlanetAlgorithm),
                    typeof(PatchOnPlanetAtmoBlur),
                    typeof(PatchOnPlanetAuxData),
                    typeof(PatchOnPlanetData),
                    typeof(PatchOnPlanetDataPredictPoseLF),
                    typeof(PatchOnPlanetDataDirtyMesh),
                    typeof(PatchOnPlanetFactory),
                    typeof(PatchOnPlanetGrid),
                    typeof(PatchOnPlanetModelingManager),
                    typeof(PatchOnPlanetRawData),
                    typeof(PatchOnPlanetSimulator),
                    typeof(PatchOnPlatformSystem),
                    typeof(PatchOnPlayerFootsteps),
                    typeof(PatchOnPlayerMove_Fly),
                    typeof(PatchOnPlayerMove_Sail),
                    typeof(PatchOnPowerSystem),
                    typeof(PatchOnSectorModel),
                    typeof(PatchOnSpaceSector),
                    typeof(PatchOnSpaceLaserSweep),
                    typeof(PatchOnSpaceLaserOneShot),
                    typeof(PatchSkillFactoryGuards),
                    typeof(PatchOnSprayCoaterComponent),
                    typeof(PatchOnStarData),
                    typeof(PatchOnStarGen),
                    typeof(PatchOnStarSimulator),
                    typeof(PatchOnStationComponent),
                    typeof(RemoteShipStuckRecovery),
                    typeof(MoreMegaStructuresCompatibility),
                    typeof(PatchOnLocalization),
                    typeof(PatchOnThemeProto),
                    typeof(PatchOnTrashSystem),
                    typeof(PatchOnUIAchievementPanel),
                    typeof(PatchOnUIAdvisorTip),
                    typeof(PatchOnUIBuildingGrid),
                    typeof(PatchOnUIBuildMenu),
                    typeof(PatchOnUICommunicatorIndicator),
                    typeof(PatchOnUIEnemyBriefInfo),
                    typeof(PatchOnUIEscMenu),
                    typeof(PatchOnUIGalaxySelect),
                    typeof(PatchOnUIGame),
                    typeof(PatchOnUIGameLoadingSplash),
                    typeof(PatchOnUILoadGameWindow),
                    typeof(PatchOnUIMainMenu),
                    typeof(PatchOnUIOptionWindow),
                    typeof(PatchOnUIPlanetDetail),
                    typeof(PatchOnUIResearchResultsWindow),
                    typeof(PatchOnUIRoot),
                    typeof(PatchOnUISaveGameWindow),
                    typeof(PatchOnUISpaceGuide),
                    typeof(PatchOnUISpaceGuideEntry),
                    typeof(PatchOnUIStarDetail),
                    typeof(PatchOnUIStarmap),
                    typeof(PatchOnUIStarmapPlanet),
                    typeof(PatchOnUIStarmapStar),
                    typeof(PatchOnUITutorialTip),
                    typeof(PatchOnUIVeinDetail),
                    typeof(PatchOnUIVersionText),
                    typeof(PatchOnUIVirtualStarmap),
                    typeof(PatchOnUniverseGen),
                    typeof(PatchOnUniverseSimulator),
                    typeof(PatchOnVFPreload),
                    typeof(PatchOnWarningSystem),
                };
                foreach (var patchType in patchTypes)
                {
                    try
                    {
                        harmony.PatchAll(patchType);
                    }
                    catch (Exception e)
                    {
                        GS2.Error($"Failed to register {patchType.FullName}: {e}");
                    }
                }
                MoreMegaStructuresCompatibility.TryInstall(harmony);
            }
            catch (System.Exception e)
            {
                GS2.Error(e.ToString());
            }
        }

        public static void Debug(object data, LogLevel logLevel, bool isActive)
        {
            if (isActive && Logger != null)
            {
                while (buffer.Count > 0)
                {
                    var o = buffer.Dequeue();
                    var l = ((object data, LogLevel loglevel, bool isActive))o;
                    if (l.isActive) Logger.Log(l.loglevel, "Q:" + l.data);
                }

                Logger.Log(logLevel, data);
            }
            else
            {
                buffer.Enqueue((data, logLevel, true));
            }
        }

        public static void Debug(object data)
        {
            Debug(data, LogLevel.Message, true);
        }

        public static void WaitUntil(TestFunction t, TestThen u)
        {
            instance.StartCoroutine(WaitUntilRoutine(t, u));
        }
        public static IEnumerator WaitUntilRoutine(TestFunction t, TestThen u)
        {
           yield return new WaitUntil(()=>t());
           u();
        }



        
        
    }

    public delegate bool TestFunction();

    public delegate void TestThen();
}
