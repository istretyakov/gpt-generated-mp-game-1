using System.Collections.Generic;
using System.IO;
using Game.Sim.Data;
using UnityEngine;

namespace Game.App
{
    public static class SimConfigFiles
    {
        public static SimConfig Load()
        {
            var dir = Path.Combine(Application.streamingAssetsPath, "sim-spec");
            var names = new[] { "sim.json", "vehicles.json", "weapons.json" };
            var files = new List<(string name, string json)>();
            foreach (var name in names)
            {
                var path = Path.Combine(dir, name);
                if (!File.Exists(path))
                {
                    continue;
                }
                files.Add((name, File.ReadAllText(path)));
            }
            var hash = SimConfigLoader.HashConfigFiles(files);
            var simJson = "{}";
            var vehJson = "{}";
            var wpnJson = "{}";
            foreach (var f in files)
            {
                if (f.name == "sim.json")
                {
                    simJson = f.json;
                }
                if (f.name == "vehicles.json")
                {
                    vehJson = f.json;
                }
                if (f.name == "weapons.json")
                {
                    wpnJson = f.json;
                }
            }
            var cfg = SimConfigLoader.FromSimJson(simJson, hash);
            SimConfigLoader.ApplyVehiclesJson(cfg, vehJson);
            SimConfigLoader.ApplyWeaponsJson(cfg, wpnJson);
            return cfg;
        }
    }
}
