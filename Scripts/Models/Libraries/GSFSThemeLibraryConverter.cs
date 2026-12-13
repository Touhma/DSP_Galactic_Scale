using System;
using System.Collections.Generic;
using GSSerializer;

namespace GalacticScale
{
    public class GSFSThemeLibraryConverter : fsDirectConverter<ThemeLibrary>
    {
        private static readonly Dictionary<string, int[]> LegacyMusic = new()
        {
            ["Mediterranean"] = new[] { 9 },
            ["OceanicJungle"] = new[] { 9 },
            ["OceanWorld"] = new[] { 9 },
            ["Prairie"] = new[] { 9 },
            ["RedStone"] = new[] { 9 },
            ["VolcanicAsh"] = new[] { 10, 11 },
            ["IceLake"] = new[] { 4, 11 }
        };

        public override object CreateInstance(fsData data, Type storageType)
        {
            //GS2.Log("Start");
            var t = new ThemeLibrary();
            return t;
        }

        protected override fsResult DoSerialize(ThemeLibrary model, Dictionary<string, fsData> serialized)
        {
            //GS2.Log("Start");
            foreach (var kvp in model)
                if (!kvp.Value.Base || !GS2.Config.MinifyJson)
                    SerializeMember(serialized, null, kvp.Key, kvp.Value);
            //GS2.Log("End");
            return fsResult.Success;
        }

        protected override fsResult DoDeserialize(Dictionary<string, fsData> data, ref ThemeLibrary model)
        {
            //GS2.Log("Start");
            model = ThemeLibrary.Vanilla();
            var result = fsResult.Success;
            foreach (var kvp in data)
            {
                GSTheme theme;
                result += DeserializeMember(data, null, kvp.Key, out theme);
                if (result.Failed || theme == null) return result + fsResult.Fail("Invalid theme: " + kvp.Key);
                if (model.TryGetValue(kvp.Key, out var builtIn))
                {
                    if (LegacyMusic.TryGetValue(kvp.Key, out var legacyMusic) &&
                        theme?.Musics != null &&
                        theme.Name == builtIn.Name &&
                        theme.MaterialPath == builtIn.MaterialPath &&
                        string.IsNullOrEmpty(theme.BaseName) &&
                        Utils.ArrayCompare(theme.Musics, legacyMusic))
                    {
                        theme.Musics = (int[])builtIn.Musics.Clone();
                    }

                    model[kvp.Key] = theme;
                }
                else
                    model.Add(kvp.Key, theme);
            }

            //GS2.Log("End");
            return result;
        }
    }
}
