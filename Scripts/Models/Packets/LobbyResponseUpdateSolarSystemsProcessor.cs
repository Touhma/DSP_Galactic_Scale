using System.IO;
using GalacticScale;
using NebulaAPI;
using NebulaAPI.Networking;
using NebulaAPI.Packets;

namespace NebulaCompatibility
{
    [RegisterPacketProcessor]
    public class LobbyResponseUpdateSolarSystemsProcessor : BasePacketProcessor<LobbyResponseUpdateSolarSystems>
    {
        public override void ProcessPacket(LobbyResponseUpdateSolarSystems packet, INebulaConnection conn)
        {
            if (IsHost) return;

            lock (PlanetModelingManager.planetProcessingLock)
            {
                Modeler.CancelPendingScans();
                using var ms = new MemoryStream(packet.GSSettings);
                using var r = new BinaryReader(ms);
                if (!GSSettings.FromString(r.ReadString())) return;
                GSSettings.lobbyReceivedUpdateValues = true;
                UIRoot.instance.galaxySelect.SetStarmapGalaxy();
            }

            // Old galaxyData is free in SetStarmapGalaxy(), so we need to reassign again
            var galaxyData = UIRoot.instance.galaxySelect.starmap.galaxyData;
            for (var i = 0; i < packet.Names.Length; i++)
            {
                GS2.Warn($"{packet.Names[i]} {packet.StarIds[i]} {packet.PlanetIds[i]}");
                if (packet.StarIds[i] != NebulaModAPI.STAR_NONE)
                {
                    var star = galaxyData.StarById(packet.StarIds[i]);
                    star.overrideName = packet.Names[i];

                }
                else
                {
                    var planet = galaxyData.PlanetById(packet.PlanetIds[i]);
                    planet.overrideName = packet.Names[i];
                    GameMain.gameScenario.NotifyOnPlanetNameChange();
                }
            }

            // Update display names
            UIRoot.instance.galaxySelect.starmap.OnGalaxyDataReset();
        }
    }
}