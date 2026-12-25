using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TetraSand.Core
{
    /// <summary>
    /// Deterministic JSON serializer for TetraWorld saving exact (Cell, TetraIndex, Material) records.
    /// </summary>
    public static class TetraWorldSerializer
    {
        [Serializable]
        private sealed class SaveData
        {
            public int version = 1;
            public int minY;
            public int stepCount;
            public List<VoxelRecord> voxels = new List<VoxelRecord>();
        }

        [Serializable]
        private struct VoxelRecord
        {
            public int x;
            public int y;
            public int z;
            public int tetraIndex;
            public int material;
        }

        public static string SaveToJson(TetraWorld world, bool prettyPrint = true)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            var snapshot = world.GetSortedSnapshot();
            var data = new SaveData
            {
                version = 1,
                minY = world.MinY,
                stepCount = world.StepCount,
                voxels = new List<VoxelRecord>(snapshot.Count)
            };

            for (int i = 0; i < snapshot.Count; i++)
            {
                var entry = snapshot[i];
                data.voxels.Add(new VoxelRecord
                {
                    x = entry.Key.Cell.x,
                    y = entry.Key.Cell.y,
                    z = entry.Key.Cell.z,
                    tetraIndex = entry.Key.TetraIndex,
                    material = (int)entry.Material
                });
            }

            return JsonUtility.ToJson(data, prettyPrint);
        }

        public static void LoadFromJson(TetraWorld world, string json)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON is empty.", nameof(json));

            var data = JsonUtility.FromJson<SaveData>(json);
            if (data == null || data.voxels == null)
            {
                throw new InvalidDataException("Invalid TetraWorld save JSON.");
            }

            world.Clear();
            world.MinY = data.minY;
            world.ResetStepCount(data.stepCount);

            for (int i = 0; i < data.voxels.Count; i++)
            {
                var rec = data.voxels[i];
                var mat = (VoxelMaterial)rec.material;
                if (mat == VoxelMaterial.Empty) continue;
                var key = new TetraKey(rec.x, rec.y, rec.z, rec.tetraIndex);
                if (world.IsOccupied(key))
                {
                    throw new InvalidDataException($"Duplicate tetrahedron record in save data: {key}");
                }
                world.SetVoxel(key, mat);
            }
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

        public static void LoadFromFile(TetraWorld world, string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("TetraWorld save file not found.", filePath);
            }
            LoadFromJson(world, File.ReadAllText(filePath));
        }
    }
}
