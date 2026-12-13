using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using static PlanetModelingManager;

namespace GalacticScale
{
    public static partial class Modeler
    {
        private static volatile bool scanMemoryExhausted;

        // Call under planetProcessingLock before replacing the galaxy used by the worker.
        internal static void CancelPendingScans()
        {
            var queue = scnPlanetReqList;
            if (queue == null) return;
            lock (queue)
                while (queue.Count != 0) queue.Dequeue().scanning = false;
        }

        internal static void ResetScans()
        {
            CancelPendingScans();
            scanMemoryExhausted = false;
        }

        public static void RequestScanPlanetPriority(PlanetData planet)
        {
            if (scanMemoryExhausted || planet == null || planet.scanned) return;

            var queue = scnPlanetReqList;
            if (queue == null)
            {
                planet.RunScanThread();
                return;
            }

            lock (queue)
            {
                if (scanMemoryExhausted) return;
                var pending = queue.ToArray();
                var queuedAlready = Array.Exists(pending, queuedPlanet => queuedPlanet == planet);
                if (!queuedAlready && (planet.scanning || planet.data != null || planet.loaded || planet.loading)) return;

                queue.Clear();
                if (!queuedAlready) planet.scanning = true;
                queue.Enqueue(planet);
                foreach (PlanetData queuedPlanet in pending)
                {
                    if (queuedPlanet != planet) queue.Enqueue(queuedPlanet);
                }
                scanBusy = true;
            }
        }

        public static void RequestScanStarPriority(StarData star)
        {
            if (scanMemoryExhausted || star == null) return;

            var queue = scnPlanetReqList;
            if (queue == null)
            {
                star.RunScanningThread();
                return;
            }

            lock (queue)
            {
                if (scanMemoryExhausted) return;
                var pending = queue.ToArray();
                var pendingSet = new HashSet<PlanetData>(pending);
                var prioritized = new List<PlanetData>();
                var prioritizedSet = new HashSet<PlanetData>();

                for (int i = 0; i < star.planetCount; i++)
                {
                    PlanetData planet = star.planets[i];
                    if (planet == null || planet.scanned) continue;

                    if (pendingSet.Contains(planet))
                    {
                        prioritized.Add(planet);
                        prioritizedSet.Add(planet);
                    }
                    else if (!planet.scanning && planet.data == null && !planet.loaded && !planet.loading)
                    {
                        planet.scanning = true;
                        prioritized.Add(planet);
                        prioritizedSet.Add(planet);
                    }
                }

                if (prioritized.Count == 0) return;

                queue.Clear();
                foreach (PlanetData planet in prioritized) queue.Enqueue(planet);
                foreach (PlanetData planet in pending)
                {
                    if (!prioritizedSet.Contains(planet)) queue.Enqueue(planet);
                }
                scanBusy = true;
            }
        }

        public static void Scan()
        {
            Thread thread = null;
            var threadFlagLock = planetProcessingLock;
            lock (threadFlagLock)
            {
                thread = planetScanThread;
            }

            for (;;)
            {
                // GS2.Log("Calc");
                PlanetData calcPlanet = null;
                lock (planetProcessingLock)
                {
                    lock (planetScanThreadFlagLock)
                    {
                        if (thread != planetScanThread)
                        {
                            GS2.Log($"End due to planetCalculateThread mismatch");
                            return;
                        }

                        if (planetScanThreadFlag != ThreadFlag.Running)
                        {
                            GS2.Log("ThreadFlag: Ending => Ended");
                            planetScanThreadFlag = ThreadFlag.Ended;
                            return;
                        }
                    }


                    var queue = scnPlanetReqList;
                    lock (queue)
                    {
                        if (scanMemoryExhausted)
                        {
                            while (queue.Count != 0) queue.Dequeue().scanning = false;
                        }
                        else if (queue.Count != 0) calcPlanet = queue.Dequeue();
                        scanBusy = calcPlanet != null;
                    }

                    if (calcPlanet != null)
                    {
                        processing.Add(calcPlanet);
                        try
                        {
                            if (!calcPlanet.loading && !calcPlanet.scanned)
                                ScanPlanetGS(calcPlanet);
                        }
                        catch (Exception ex)
                        {
                            if (ex is OutOfMemoryException)
                            {
                                scanMemoryExhausted = true;
                                CancelPendingScans();
                            }
                            // Report directly; DSP's main thread replaces its error string as it drains it.
                            Bootstrap.Logger?.LogError($"Error scanning planet {calcPlanet.name}: {ex}");
                        }
                        finally
                        {
                            calcPlanet.scanning = false;
                            processing.Remove(calcPlanet);
                        }
                    }
                }

                if (calcPlanet == null)
                    Thread.Sleep(50);
                else Thread.Sleep(2);
            }
        }

        public static bool ScanPlanetGS(PlanetData calcPlanet)
        {
            var ui = UIRoot.instance;
            if (calcPlanet == null || calcPlanet.loading || (!ReferenceEquals(ui, null) && ui.backToMainMenu)) return false;

            if (calcPlanet.data != null || calcPlanet.loaded)
            {
                // The modeler owns live data. Only publish a summary if the birth data is complete.
                if (!(calcPlanet.birthPoint.sqrMagnitude > 1e-8f)) return false;
                if ((calcPlanet.veinGroups == null || calcPlanet.veinGroups.Length == 0) &&
                    calcPlanet.data?.veinPool != null && calcPlanet.data.veinCursor > 0)
                    calcPlanet.SummarizeVeinGroups();
                if (calcPlanet.veinGroups == null || calcPlanet.veinGroups.Length == 0) return false;
                return FinishScan(calcPlanet);
            }

            var planetAlgorithm = Algorithm(calcPlanet);
            if (planetAlgorithm == null || planetAlgorithm is NullAlgorithm) return false;

            var previousAux = calcPlanet.aux;
            var previousMods = calcPlanet.modData;
            var previousGroups = calcPlanet.veinGroups;
            var previousBirth = (calcPlanet.birthPoint, calcPlanet.birthResourcePoint0, calcPlanet.birthResourcePoint1);
            var previousLand = calcPlanet.landPercent;
            var succeeded = false;
            try
            {
                bool isGS2PlanetAlgo = planetAlgorithm is GS2PlanetAlgorithm;
                GS2.Log($"Scanning {calcPlanet.name}" + (isGS2PlanetAlgo ? " (GS)" : ""));
                HighStopwatch highStopwatch = new HighStopwatch();

                // Calculate landPercent
                highStopwatch.Begin();                                
                calcPlanet.data = new PlanetRawData(calcPlanet.precision);
                calcPlanet.modData = calcPlanet.data.InitModData(calcPlanet.modData);
                calcPlanet.data.CalcVerts();
                calcPlanet.aux = new PlanetAuxData(calcPlanet);
                try
                {
                    planetAlgorithm.GenerateTerrain(calcPlanet.mod_x, calcPlanet.mod_y);
                }
                catch (Exception ex)
                {
                    LogTerrainGenerationFailure(calcPlanet, planetAlgorithm, ex);
                    throw;
                }
                if (calcPlanet?.data != null) planetAlgorithm.CalcWaterPercent();
                double duration = highStopwatch.duration;

                // Calculate vege
                highStopwatch.Begin();
                calcPlanet.data.vegeCursor = 1;
                if (calcPlanet.type != EPlanetType.Gas) planetAlgorithm.GenerateVegetables();
                double duration2 = highStopwatch.duration;

                // Calculate resource count
                highStopwatch.Begin();
                calcPlanet.data.veinCursor = 1;
                if (calcPlanet.type != EPlanetType.Gas) planetAlgorithm.GenerateVeins();
                calcPlanet.SummarizeVeinGroups();
                calcPlanet.GenBirthPoints();
                //CleanPlanetDataForScan(calcPlanet);
                double duration3 = highStopwatch.duration;

                if (planetScanThreadLogs != null)
                {
                    lock (planetScanThreadLogs)
                    {
                        string timerMessage = $"[Terrain]:{duration:F3}s [Vegetables]:{duration2:F3}s [Veins]:{duration3:F3}s  Planet: {calcPlanet.displayName}";
                        planetScanThreadLogs.Add(timerMessage);
                    }
                }
                
                succeeded = FinishScan(calcPlanet);
                return succeeded;
            }
            finally
            {
                if (!succeeded || calcPlanet != GameMain.localPlanet)
                {
                    calcPlanet.data?.Free();
                    calcPlanet.data = null;
                    if (calcPlanet.aux != previousAux) calcPlanet.aux?.Free();
                    calcPlanet.aux = previousAux;
                }
                if (!succeeded)
                {
                    (calcPlanet.birthPoint, calcPlanet.birthResourcePoint0, calcPlanet.birthResourcePoint1) = previousBirth;
                    calcPlanet.landPercent = previousLand;
                    calcPlanet.modData = previousMods;
                    calcPlanet.veinGroups = previousGroups;
                }
            }
        }

        private static bool FinishScan(PlanetData planet)
        {
            var ui = UIRoot.instance;
            if ((!ReferenceEquals(ui, null) && ui.backToMainMenu) || !(planet.birthPoint.sqrMagnitude > 1e-8f) ||
                planet.veinGroups == null || planet.veinGroups.Length == 0) return false;
            planet.NotifyScanEnded();
            return true;
        }

        private static void LogTerrainGenerationFailure(PlanetData planet, PlanetAlgorithm algorithm, Exception exception)
        {
            try
            {
                var gsPlanet = GS2.GetGSPlanet(planet);
                var theme = gsPlanet?.GsTheme;
                var data = planet?.data;
                var baseAlgorithm = (algorithm as GS2PlanetAlgorithm)?.baseAlgorithm;

                GS2.Warn(
                    $"Terrain generation failed. Planet: name='{planet?.name}', displayName='{planet?.displayName}', id={planet?.id}, index={planet?.index}, " +
                    $"star='{planet?.star?.name}', host='{planet?.orbitAroundPlanet?.name}', GSPlanet='{gsPlanet?.Name}', theme='{gsPlanet?.Theme}', " +
                    $"themeFound={theme != null}, terrainAlgorithm='{theme?.TerrainSettings?.Algorithm}', customGeneration={theme?.CustomGeneration}, " +
                    $"planetAlgorithm='{algorithm?.GetType().FullName}', baseAlgorithm='{baseAlgorithm?.GetType().FullName}', " +
                    $"seed={planet?.seed}, radius={planet?.radius}, precision={planet?.precision}, type={planet?.type}, modX={planet?.mod_x}, modY={planet?.mod_y}, " +
                    $"rawDataNull={data == null}, dataLength={data?.dataLength}, verticesLength={data?.vertices?.Length}, " +
                    $"heightDataLength={data?.heightData?.Length}, biomeDataLength={data?.biomoData?.Length}, auxNull={planet?.aux == null}, " +
                    $"exception={exception}");
            }
            catch (Exception loggingException)
            {
                GS2.Warn($"Terrain generation failed, and collecting planet diagnostics also failed: {loggingException}");
            }
        }

        private static void CleanPlanetDataForScan(PlanetData calcPlanet)
        {
            // Clear data and leave only landPercent, veinGroups and other useful data 
            PlanetData emptyCopy = new();
            emptyCopy.CopyScannedDataFrom(calcPlanet);
            emptyCopy.DeepCopyScannedDataFrom(calcPlanet);
            emptyCopy.gasItems = calcPlanet.gasItems; // Those are not include in CopyScannedDataFrom
            emptyCopy.gasSpeeds = calcPlanet.gasSpeeds;
            emptyCopy.gasHeatValues = calcPlanet.gasSpeeds;
            emptyCopy.gasTotalHeat = calcPlanet.gasTotalHeat;
            // calcPlanet.Free();
            calcPlanet.CopyScannedDataFrom(emptyCopy);
            calcPlanet.DeepCopyScannedDataFrom(emptyCopy);
            calcPlanet.gasItems = emptyCopy.gasItems;
            calcPlanet.gasSpeeds = emptyCopy.gasSpeeds;
            calcPlanet.gasSpeeds = emptyCopy.gasHeatValues;
            calcPlanet.gasTotalHeat = emptyCopy.gasTotalHeat;
            emptyCopy.Free();
        }
    }
}
