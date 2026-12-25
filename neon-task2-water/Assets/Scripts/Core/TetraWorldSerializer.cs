using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TetraWater
{
    [Serializable]
    public struct TetraRecordDto
    {
        public int cx;
        public int cy;
        public int cz;
        public byte tetraIndex;
        public byte kind;
        public byte materialId;
        public float waterDepth;
        public byte waterZone;
        public int channelId;
    }

    [Serializable]
    public class TetraWorldSaveData
    {
        public int formatVersion = 1;
        public float waterSurfaceY = 2.0f;
        public float shallowDepthThreshold = 0.80f;
        public List<TetraRecordDto> records = new List<TetraRecordDto>();
    }

    /// <summary>
    /// Deterministic JSON serializer for TetraWorld preserving exact (Cell, TetraIndex) occupancy and properties.
    /// </summary>
    public static class TetraWorldSerializer
    {
        public static TetraWorldSaveData Capture(TetraWorld world)
        {
            var save = new TetraWorldSaveData
            {
                formatVersion = 1,
                waterSurfaceY = world.WaterSurfaceY,
                shallowDepthThreshold = world.ShallowDepthThreshold,
                records = new List<TetraRecordDto>(world.TotalOccupiedCount)
            };

            foreach (var kv in world.GetAllOccupied())
            {
                save.records.Add(new TetraRecordDto
                {
                    cx = kv.Key.Cell.x,
                    cy = kv.Key.Cell.y,
                    cz = kv.Key.Cell.z,
                    tetraIndex = kv.Key.TetraIndex,
                    kind = (byte)kv.Value.Kind,
                    materialId = kv.Value.MaterialId,
                    waterDepth = kv.Value.WaterDepth,
                    waterZone = (byte)kv.Value.WaterZone,
                    channelId = kv.Value.ChannelId
                });
            }

            save.records.Sort((a, b) =>
            {
                int cmp = a.cx.CompareTo(b.cx);
                if (cmp != 0) return cmp;
                cmp = a.cy.CompareTo(b.cy);
                if (cmp != 0) return cmp;
                cmp = a.cz.CompareTo(b.cz);
                if (cmp != 0) return cmp;
                return a.tetraIndex.CompareTo(b.tetraIndex);
            });

            return save;
        }

        public static string SaveToJson(TetraWorld world, bool prettyPrint = true)
        {
            return JsonUtility.ToJson(Capture(world), prettyPrint);
        }

        public static void SaveToFile(TetraWorld world, string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(filePath, SaveToJson(world, true));
        }

        public static TetraWorld LoadFromJson(string json)
        {
            var save = JsonUtility.FromJson<TetraWorldSaveData>(json);
            var world = new TetraWorld
            {
                WaterSurfaceY = save.waterSurfaceY,
                ShallowDepthThreshold = save.shallowDepthThreshold
            };

            if (save.records != null)
            {
                foreach (TetraRecordDto r in save.records)
                {
                    var coord = new TetraCoord(r.cx, r.cy, r.cz, r.tetraIndex);
                    var data = new TetraCellData
                    {
                        Kind = (TetraKind)r.kind,
                        MaterialId = r.materialId,
                        WaterDepth = r.waterDepth,
                        WaterZone = (WaterZoneType)r.waterZone,
                        ChannelId = r.channelId
                    };
                    world.SetRaw(coord, data);
                }
            }

            return world;
        }

        public static TetraWorld LoadFromFile(string filePath)
        {
            return LoadFromJson(File.ReadAllText(filePath));
        }

        public static bool AreWorldsIdentical(TetraWorld a, TetraWorld b, out string diff)
        {
            if (Mathf.Abs(a.WaterSurfaceY - b.WaterSurfaceY) > 1e-4f)
            {
                diff = $"WaterSurfaceY mismatch: {a.WaterSurfaceY} vs {b.WaterSurfaceY}";
                return false;
            }

            if (Mathf.Abs(a.ShallowDepthThreshold - b.ShallowDepthThreshold) > 1e-4f)
            {
                diff = $"ShallowDepthThreshold mismatch: {a.ShallowDepthThreshold} vs {b.ShallowDepthThreshold}";
                return false;
            }

            if (a.TotalOccupiedCount != b.TotalOccupiedCount)
            {
                diff = $"TotalOccupiedCount mismatch: {a.TotalOccupiedCount} vs {b.TotalOccupiedCount}";
                return false;
            }

            foreach (var kv in a.GetAllOccupied())
            {
                if (!b.TryGet(kv.Key, out TetraCellData bData))
                {
                    diff = $"Missing tetra {kv.Key} in restored world.";
                    return false;
                }

                if (!kv.Value.Equals(bData))
                {
                    diff = $"Tetra {kv.Key} data mismatch: Kind {kv.Value.Kind}/{bData.Kind}, Zone {kv.Value.WaterZone}/{bData.WaterZone}, Depth {kv.Value.WaterDepth}/{bData.WaterDepth}, Channel {kv.Value.ChannelId}/{bData.ChannelId}.";
                    return false;
                }
            }

            diff = null;
            return true;
        }
    }
}
