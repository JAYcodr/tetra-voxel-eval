using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Deterministic JSON save/load system preserving separate per-tetrahedron occupancy and attributes
    /// for Water, Riverbed, Riverbank, and Solid terrain (Land/Rock), plus walkability rules.
    /// </summary>
    public static class TetWorldSaveSystem
    {
        [Serializable]
        private class SavePayload
        {
            public int SchemaVersion = 1;
            public int ChunkSize = 4;
            public float MaxShallowDepth = 0.45f;
            public float MaxWalkableSlopeDeg = 52f;
            public float MaxStepHeight = 0.55f;

            public List<WaterEntry> Water = new List<WaterEntry>();
            public List<RiverbedEntry> Riverbed = new List<RiverbedEntry>();
            public List<RiverbankEntry> Riverbank = new List<RiverbankEntry>();
            public List<SolidEntry> Solids = new List<SolidEntry>();
        }

        [Serializable]
        private struct WaterEntry
        {
            public int X, Y, Z, Tet;
            public WaterTetData Data;
        }

        [Serializable]
        private struct RiverbedEntry
        {
            public int X, Y, Z, Tet;
            public RiverbedTetData Data;
        }

        [Serializable]
        private struct RiverbankEntry
        {
            public int X, Y, Z, Tet;
            public RiverbankTetData Data;
        }

        [Serializable]
        private struct SolidEntry
        {
            public int X, Y, Z, Tet;
            public SolidTerrainTetData Data;
        }

        public static string SerializeToJson(TetWorldData world, bool prettyPrint = true)
        {
            var payload = new SavePayload
            {
                SchemaVersion = 1,
                ChunkSize = world.ChunkSize,
                MaxShallowDepth = world.WalkRules.MaxShallowDepth,
                MaxWalkableSlopeDeg = world.WalkRules.MaxWalkableSlopeDeg,
                MaxStepHeight = world.WalkRules.MaxStepHeight
            };

            var waterKeys = new List<TetCoord>(world.WaterTets.Keys);
            waterKeys.Sort();
            foreach (var c in waterKeys)
                payload.Water.Add(new WaterEntry { X = c.Cell.x, Y = c.Cell.y, Z = c.Cell.z, Tet = c.TetIndex, Data = world.WaterTets[c] });

            var bedKeys = new List<TetCoord>(world.RiverbedTets.Keys);
            bedKeys.Sort();
            foreach (var c in bedKeys)
                payload.Riverbed.Add(new RiverbedEntry { X = c.Cell.x, Y = c.Cell.y, Z = c.Cell.z, Tet = c.TetIndex, Data = world.RiverbedTets[c] });

            var bankKeys = new List<TetCoord>(world.RiverbankTets.Keys);
            bankKeys.Sort();
            foreach (var c in bankKeys)
                payload.Riverbank.Add(new RiverbankEntry { X = c.Cell.x, Y = c.Cell.y, Z = c.Cell.z, Tet = c.TetIndex, Data = world.RiverbankTets[c] });

            var solidKeys = new List<TetCoord>(world.SolidTets.Keys);
            solidKeys.Sort();
            foreach (var c in solidKeys)
                payload.Solids.Add(new SolidEntry { X = c.Cell.x, Y = c.Cell.y, Z = c.Cell.z, Tet = c.TetIndex, Data = world.SolidTets[c] });

            return JsonUtility.ToJson(payload, prettyPrint);
        }

        public static void DeserializeFromJson(string json, TetWorldData targetWorld)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("Save JSON is empty.", nameof(json));

            SavePayload payload = JsonUtility.FromJson<SavePayload>(json);
            if (payload == null)
                throw new InvalidDataException("Failed to deserialize TetWorldData JSON payload.");

            targetWorld.Clear();
            targetWorld.WalkRules = new WalkRulesConfig
            {
                MaxShallowDepth = payload.MaxShallowDepth,
                MaxWalkableSlopeDeg = payload.MaxWalkableSlopeDeg,
                MaxStepHeight = payload.MaxStepHeight
            };

            if (payload.Solids != null)
            {
                foreach (var e in payload.Solids)
                {
                    var r = targetWorld.TrySetSolid(new TetCoord(e.X, e.Y, e.Z, e.Tet), e.Data, notify: false);
                    if (r != PlacementResult.Success)
                        throw new InvalidDataException($"Solid restore failed at ({e.X},{e.Y},{e.Z}:T{e.Tet}): {r}");
                }
            }

            if (payload.Riverbed != null)
            {
                foreach (var e in payload.Riverbed)
                {
                    var r = targetWorld.TrySetRiverbed(new TetCoord(e.X, e.Y, e.Z, e.Tet), e.Data, notify: false);
                    if (r != PlacementResult.Success)
                        throw new InvalidDataException($"Riverbed restore failed at ({e.X},{e.Y},{e.Z}:T{e.Tet}): {r}");
                }
            }

            if (payload.Riverbank != null)
            {
                foreach (var e in payload.Riverbank)
                {
                    var r = targetWorld.TrySetRiverbank(new TetCoord(e.X, e.Y, e.Z, e.Tet), e.Data, notify: false);
                    if (r != PlacementResult.Success)
                        throw new InvalidDataException($"Riverbank restore failed at ({e.X},{e.Y},{e.Z}:T{e.Tet}): {r}");
                }
            }

            if (payload.Water != null)
            {
                foreach (var e in payload.Water)
                {
                    var r = targetWorld.TrySetWater(new TetCoord(e.X, e.Y, e.Z, e.Tet), e.Data, notify: false);
                    if (r != PlacementResult.Success)
                        throw new InvalidDataException($"Water restore failed at ({e.X},{e.Y},{e.Z}:T{e.Tet}): {r}");
                }
            }

            targetWorld.RebuildAllDerivedState();
        }

        public static void SaveToFile(TetWorldData world, string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = SerializeToJson(world, prettyPrint: true);
            File.WriteAllText(filePath, json);
        }

        public static void LoadFromFile(TetWorldData targetWorld, string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("World save file not found.", filePath);

            string json = File.ReadAllText(filePath);
            DeserializeFromJson(json, targetWorld);
        }
    }
}
