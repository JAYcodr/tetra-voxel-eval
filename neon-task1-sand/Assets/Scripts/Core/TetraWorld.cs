using System;
using System.Collections.Generic;
using UnityEngine;

namespace TetraSand.Core
{
    /// <summary>
    /// Diagnostic result returned by a single fixed sand simulation step.
    /// </summary>
    public readonly struct SandStepResult
    {
        public readonly int StepIndex;
        public readonly int MovedCount;
        public readonly int TotalSandCount;
        public readonly int TotalRockCount;

        public SandStepResult(int stepIndex, int movedCount, int totalSandCount, int totalRockCount)
        {
            StepIndex = stepIndex;
            MovedCount = movedCount;
            TotalSandCount = totalSandCount;
            TotalRockCount = totalRockCount;
        }
    }

    public readonly struct TetraEntry : IEquatable<TetraEntry>
    {
        public readonly TetraKey Key;
        public readonly VoxelMaterial Material;

        public TetraEntry(TetraKey key, VoxelMaterial material)
        {
            Key = key;
            Material = material;
        }

        public bool Equals(TetraEntry other) => Key.Equals(other.Key) && Material == other.Material;
        public override bool Equals(object obj) => obj is TetraEntry other && Equals(other);
        public override int GetHashCode() => unchecked(Key.GetHashCode() * 397 ^ (int)Material);
        public override string ToString() => $"{Key}={Material}";
    }

    /// <summary>
    /// Sparse tetrahedral voxel world.
    /// Every occupied unit is stored strictly by (Cell, TetraIndex); whole cells are never used as occupancy units.
    /// </summary>
    public sealed class TetraWorld
    {
        private readonly Dictionary<TetraKey, VoxelMaterial> _voxels = new Dictionary<TetraKey, VoxelMaterial>();
        private readonly List<TetraKey> _sandScratch = new List<TetraKey>();
        private readonly TetraKey[] _blockerScratch = new TetraKey[TetraGeometry.BlockersPerFallStep];

        public int MinY { get; set; }
        public int StepCount { get; private set; }
        public int OccupiedCount => _voxels.Count;

        public TetraWorld(int minY = 0)
        {
            MinY = minY;
        }

        public VoxelMaterial GetVoxel(TetraKey key)
        {
            return _voxels.TryGetValue(key, out VoxelMaterial mat) ? mat : VoxelMaterial.Empty;
        }

        public VoxelMaterial GetVoxel(int x, int y, int z, int tetraIndex)
        {
            return GetVoxel(new TetraKey(x, y, z, tetraIndex));
        }

        public bool IsOccupied(TetraKey key)
        {
            return _voxels.ContainsKey(key);
        }

        public void SetVoxel(TetraKey key, VoxelMaterial material)
        {
            if (material == VoxelMaterial.Empty)
            {
                _voxels.Remove(key);
            }
            else
            {
                _voxels[key] = material;
            }
        }

        public void SetVoxel(int x, int y, int z, int tetraIndex, VoxelMaterial material)
        {
            SetVoxel(new TetraKey(x, y, z, tetraIndex), material);
        }

        public bool RemoveVoxel(TetraKey key)
        {
            return _voxels.Remove(key);
        }

        public bool RemoveVoxel(int x, int y, int z, int tetraIndex)
        {
            return _voxels.Remove(new TetraKey(x, y, z, tetraIndex));
        }

        public void Clear()
        {
            _voxels.Clear();
            StepCount = 0;
        }

        public void ResetStepCount(int stepCount = 0)
        {
            StepCount = stepCount;
        }

        public int CountByMaterial(VoxelMaterial material)
        {
            if (material == VoxelMaterial.Empty) return 0;
            int count = 0;
            foreach (var kvp in _voxels)
            {
                if (kvp.Value == material) count++;
            }
            return count;
        }

        public IReadOnlyDictionary<TetraKey, VoxelMaterial> RawVoxels => _voxels;

        /// <summary>
        /// Returns a canonically sorted snapshot of all occupied tetrahedra.
        /// </summary>
        public List<TetraEntry> GetSortedSnapshot()
        {
            var list = new List<TetraEntry>(_voxels.Count);
            foreach (var kvp in _voxels)
            {
                list.Add(new TetraEntry(kvp.Key, kvp.Value));
            }
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        /// <summary>
        /// Checks whether the sand tetrahedron at 'key' can fall one unit cell downward (-Y)
        /// without colliding with any rock or sand tetrahedron in its exact 3D downward swept path.
        /// </summary>
        public bool CanSandFall(TetraKey key)
        {
            if (GetVoxel(key) != VoxelMaterial.Sand) return false;
            if (key.Cell.y - 1 < MinY) return false;

            TetraGeometry.GetDownwardBlockers(key, _blockerScratch);
            for (int i = 0; i < TetraGeometry.BlockersPerFallStep; i++)
            {
                if (_voxels.ContainsKey(_blockerScratch[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Executes one fixed deterministic simulation step for all sand tetrahedra.
        /// Processes sand in strict bottom-to-top order (Cell.y, VerticalRank, Cell.x, Cell.z, TetraIndex),
        /// preserving each tetrahedron's exact shape and TetraIndex, never penetrating rock,
        /// never duplicating, and never losing material.
        /// </summary>
        public SandStepResult StepSand()
        {
            _sandScratch.Clear();
            int rockCount = 0;

            foreach (var kvp in _voxels)
            {
                if (kvp.Value == VoxelMaterial.Sand)
                {
                    _sandScratch.Add(kvp.Key);
                }
                else if (kvp.Value == VoxelMaterial.Rock)
                {
                    rockCount++;
                }
            }

            int initialSandCount = _sandScratch.Count;
            _sandScratch.Sort(TetraKey.BottomToTopComparer);

            int movedCount = 0;
            for (int i = 0; i < _sandScratch.Count; i++)
            {
                TetraKey current = _sandScratch[i];
                if (!CanSandFall(current)) continue;

                TetraKey target = current.Below; // Exact same TetraIndex, Cell.y - 1
                _voxels.Remove(current);
                _voxels.Add(target, VoxelMaterial.Sand);
                movedCount++;
            }

            StepCount++;
            return new SandStepResult(StepCount, movedCount, initialSandCount, rockCount);
        }

        /// <summary>
        /// Runs fixed simulation steps until no sand tetrahedron moves or maxSteps is reached.
        /// Returns the number of steps that moved at least one sand tetrahedron (plus the final settle check).
        /// </summary>
        public int StepUntilSettled(int maxSteps = 256)
        {
            int stepsRun = 0;
            for (int i = 0; i < maxSteps; i++)
            {
                var res = StepSand();
                stepsRun++;
                if (res.MovedCount == 0) break;
            }
            return stepsRun;
        }
    }
}
