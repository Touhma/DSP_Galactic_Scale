using System;
using System.Collections.Generic;
using GSSerializer;

namespace GalacticScale
{
    public class GSFSSettingsConverter : fsDirectConverter<GSSettings>
    {
        public override object CreateInstance(fsData data, Type storageType)
        {
            //GS2.Log("Start");
            GSSettings.Reset(0);
            return GSSettings.Instance;
        }

        protected override fsResult DoSerialize(GSSettings model, Dictionary<string, fsData> serialized)
        {
            //GS2.Log("Start" + GS2.GetCaller());
            var systems = MultiStar.Systems.Read(model);
            if (systems != null) serialized["GS.MultiStar"] = new fsData(systems.Encode());
            SerializeMember(serialized, null, "Seed", GSSettings.Seed);
            SerializeMember(serialized, null, "GalaxyParams", GSSettings.GalaxyParams);
            SerializeMember(serialized, null, "Stars", GSSettings.Stars);
            SerializeMember(serialized, null, "ThemeLibrary", GSSettings.ThemeLibrary);
            if (GSSettings.BirthPlanet != null)
            {
                SerializeMember(serialized, null, "BirthPlanet", GSSettings.BirthPlanet.Name);
                SerializeMember(serialized, null, "BirthIron", GSSettings.BirthIron);
                SerializeMember(serialized, null, "BirthCopper", GSSettings.BirthCopper);
            }

            //GS2.Log("End");
            return fsResult.Success;
        }

        protected override fsResult DoDeserialize(Dictionary<string, fsData> data, ref GSSettings model)
        {
            GS2.Log("Start");
            //GS2.Log(model.stars.Count.ToString()+" Stars Already in Model");
            model.stars.Clear();
            var result = fsResult.Success;
            if (data.ContainsKey("seed")) result += DeserializeMember(data, null, "seed", out model.seed);
            if (data.ContainsKey("Seed")) result += DeserializeMember(data, null, "Seed", out model.seed);
            if (data.ContainsKey("galaxyParams")) result += DeserializeMember(data, null, "galaxyParams", out model.galaxyParams);
            if (data.ContainsKey("GalaxyParams")) result += DeserializeMember(data, null, "GalaxyParams", out model.galaxyParams);

            var starsKey = data.ContainsKey("Stars") ? "Stars" : "stars";
            result += DeserializeMember(data, null, starsKey, out model.stars);
            if (result.Failed || model.stars == null || model.stars.Exists(star => star == null))
                return result + fsResult.Fail("Invalid star list in galaxy settings.");

            if (data.ContainsKey("themeLibrary")) result += DeserializeMember(data, null, "themeLibrary", out model.themeLibrary);
            if (data.ContainsKey("ThemeLibrary")) result += DeserializeMember(data, null, "ThemeLibrary", out model.themeLibrary);
            if (data.ContainsKey("BirthPlanet"))
            {
                result += DeserializeMember(data, null, "BirthPlanet", out string birthPlanetName);
                if (data.ContainsKey("BirthCopper")) result += DeserializeMember(data, null, "BirthCopper", out GSSettings.BirthCopper);
                if (data.ContainsKey("BirthIron")) result += DeserializeMember(data, null, "BirthIron", out GSSettings.BirthIron);
                if (result.Succeeded && !string.IsNullOrEmpty(birthPlanetName)) GSSettings.BirthPlanetName = birthPlanetName;
            }

            if (result.Succeeded && data.TryGetValue("GS.MultiStar", out var systems) && systems != null && systems.IsString)
                MultiStar.Systems.Decode(systems.AsString);
            return result;
        }
    }
}