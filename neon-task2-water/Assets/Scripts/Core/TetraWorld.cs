using System;
using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Core tetrahedral world storing independent occupancy per (Cell, TetraIndex).
    /// Enforces strict non-overlap between Solid (Riverbed/Bank) and Water, computes
    /// tetrahedron-level water depth, Shallow/Deep classification, coherent river channels,
    /// and local boundary updates upon single-tetrahedron removal.
    /// </summary>
    public class TetraWorld
    {
        public float WaterSurfaceY { get; set; } = 2.0f;
        public float ShallowDepthThreshold { get; set; } = 0.80f;

        private readonly Dictionary<TetraCoord, TetraCellData> _cells = new Dictionary<TetraCoord, TetraCellData>();

        public event Action<HashSet<Vector3Int>> OnLocalRegionUpdated;

        public int TotalOccupiedCount => _cells.Count;

        public bool TryGet(TetraCoord coord, out TetraCellData data)
        {
            return _cells.TryGetValue(coord, out data);
        }

        public TetraCellData GetOrEmpty(TetraCoord coord)
        {
            return _cells.TryGetValue(coord, out TetraCellData data) ? data : default;
        }

        public IEnumerable<KeyValuePair<TetraCoord, TetraCellData>> GetAllOccupied()
        {
            return _cells;
        }

        public List<KeyValuePair<TetraCoord, TetraCellData>> GetTetrasByKind(TetraKind kind)
        {
            var list = new List<KeyValuePair<TetraCoord, TetraCellData>>();
            foreach (var kv in _cells)
            {
                if (kv.Value.Kind == kind)
                {
                    list.Add(kv);
                }
            }

            return list;
        }

        public int CountByKind(TetraKind kind)
        {
            int count = 0;
            foreach (var kv in _cells)
            {
                if (kv.Value.Kind == kind)
                {
                    count++;
                }
            }

            return count;
        }

        public int CountWaterByZone(WaterZoneType zone)
        {
            int count = 0;
            foreach (var kv in _cells)
            {
                if (kv.Value.Kind == TetraKind.Water && kv.Value.WaterZone == zone)
                {
                    count++;
                }
            }

            return count;
        }

        public void Clear()
        {
            _cells.Clear();
        }

        /// <summary>
        /// Places a solid tetrahedron (Riverbed or Bank).
        /// By default refuses to overwrite Water unless allowReplaceWater is true.
        /// </summary>
        public bool TryPlaceSolid(TetraCoord coord, TetraKind solidKind, byte materialId = 0, bool allowReplaceWater = false)
        {
            if (solidKind != TetraKind.Riverbed && solidKind != TetraKind.Bank)
            {
                return false;
            }

            if (_cells.TryGetValue(coord, out TetraCellData existing) && existing.IsWater && !allowReplaceWater)
            {
                return false;
            }

            _cells[coord] = TetraCellData.CreateSolid(solidKind, materialId);
            return true;
        }

        /// <summary>
        /// Places a static water tetrahedron. Strictly refuses to overwrite any solid (Riverbed/Bank),
        /// guaranteeing zero overlap between water and solid stone.
        /// </summary>
        public bool TryPlaceWater(TetraCoord coord, byte materialId = 3)
        {
            if (_cells.TryGetValue(coord, out TetraCellData existing) && existing.IsSolid)
            {
                return false;
            }

            _cells[coord] = TetraCellData.CreateWater(materialId);
            return true;
        }

        /// <summary>
        /// Directly restores a tetrahedron entry (used by serializer).
        /// </summary>
        internal void SetRaw(TetraCoord coord, TetraCellData data)
        {
            if (data.IsEmpty)
            {
                _cells.Remove(coord);
            }
            else
            {
                _cells[coord] = data;
            }
        }

        public bool RemoveTetra(TetraCoord coord)
        {
            return _cells.Remove(coord);
        }

        /// <summary>
        /// Removes a single bank-side tetrahedron and performs a local boundary update:
        /// - If the removed slot is below WaterSurfaceY and shares a triangular face with legal water,
        ///   static water fills the newly vacated slot (never overlapping solids).
        /// - Recomputes WaterDepth and Shallow/Deep classification for the local affected neighborhood.
        /// - Recomputes coherent channel IDs.
        /// - Emits OnLocalRegionUpdated with only the dirty cells so meshes/colliders update locally.
        /// </summary>
        public bool RemoveBankTetraAndUpdateLocalBoundary(TetraCoord coord, out LocalUpdateResult result)
        {
            result = new LocalUpdateResult { RemovedCoord = coord };

            if (!_cells.TryGetValue(coord, out TetraCellData existing) || existing.Kind != TetraKind.Bank)
            {
                return false;
            }

            _cells.Remove(coord);

            // Check if static water should legally fill this newly opened tetrahedron slot
            Vector3 centroid = TetraGridTopology.GetTetraCentroid(coord);
            bool touchesWater = false;
            for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
            {
                TetraCoord neighbor = TetraGridTopology.GetNeighbor(coord, f);
                if (_cells.TryGetValue(neighbor, out TetraCellData nData) && nData.IsWater)
                {
                    touchesWater = true;
                    break;
                }
            }

            if (touchesWater && centroid.y < WaterSurfaceY)
            {
                if (TryPlaceWater(coord))
                {
                    result.WaterFilledRemovedSlot = true;
                }
            }

            // Collect local dirty cells (1-cell neighborhood in XZ and vertical column for depth updates)
            var dirtyCells = new HashSet<Vector3Int>();
            var localWaterTetras = new List<TetraCoord>();

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Vector3Int c = coord.Cell + new Vector3Int(dx, dy, dz);
                        dirtyCells.Add(c);
                        for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
                        {
                            var tc = new TetraCoord(c, t);
                            if (_cells.TryGetValue(tc, out TetraCellData d) && d.IsWater)
                            {
                                localWaterTetras.Add(tc);
                            }
                        }
                    }
                }
            }

            foreach (TetraCoord wc in localWaterTetras)
            {
                UpdateSingleWaterTetraDepthAndZone(wc);
            }

            ComputeChannelComponents();

            result.AffectedTetraCount = localWaterTetras.Count;
            result.DirtyCellCount = dirtyCells.Count;

            OnLocalRegionUpdated?.Invoke(dirtyCells);
            return true;
        }

        /// <summary>
        /// Recomputes water depth, Shallow/Deep zone, and coherent river channel IDs for all water tetrahedra.
        /// </summary>
        public void RecomputeAllWaterProperties()
        {
            var waterCoords = new List<TetraCoord>();
            foreach (var kv in _cells)
            {
                if (kv.Value.IsWater)
                {
                    waterCoords.Add(kv.Key);
                }
            }

            foreach (TetraCoord wc in waterCoords)
            {
                UpdateSingleWaterTetraDepthAndZone(wc);
            }

            ComputeChannelComponents();
        }

        private void UpdateSingleWaterTetraDepthAndZone(TetraCoord waterCoord)
        {
            if (!_cells.TryGetValue(waterCoord, out TetraCellData data) || !data.IsWater)
            {
                return;
            }

            Vector3 centroid = TetraGridTopology.GetTetraCentroid(waterCoord);
            float depth;
            if (TryFindSolidGroundYBelow(centroid.x, centroid.z, WaterSurfaceY, out float floorY, out _))
            {
                depth = Mathf.Max(0f, WaterSurfaceY - floorY);
            }
            else
            {
                // No solid floor found below: treat as deep water
                depth = Mathf.Max(ShallowDepthThreshold + 1f, WaterSurfaceY - centroid.y);
            }

            data.WaterDepth = depth;
            data.WaterZone = depth <= ShallowDepthThreshold ? WaterZoneType.Shallow : WaterZoneType.Deep;
            _cells[waterCoord] = data;
        }

        /// <summary>
        /// Computes connected river channels via face-adjacency BFS across legal water tetrahedra.
        /// Returns the number of distinct water channels.
        /// </summary>
        public int ComputeChannelComponents()
        {
            var visited = new HashSet<TetraCoord>();
            var queue = new Queue<TetraCoord>();
            int nextChannelId = 0;

            var waterCoords = new List<TetraCoord>();
            foreach (var kv in _cells)
            {
                if (kv.Value.IsWater)
                {
                    waterCoords.Add(kv.Key);
                }
            }

            // Deterministic ordering so ChannelId is stable across runs and save/load
            waterCoords.Sort((a, b) =>
            {
                int cmp = a.Cell.x.CompareTo(b.Cell.x);
                if (cmp != 0) return cmp;
                cmp = a.Cell.y.CompareTo(b.Cell.y);
                if (cmp != 0) return cmp;
                cmp = a.Cell.z.CompareTo(b.Cell.z);
                if (cmp != 0) return cmp;
                return a.TetraIndex.CompareTo(b.TetraIndex);
            });

            foreach (TetraCoord start in waterCoords)
            {
                if (visited.Contains(start))
                {
                    continue;
                }

                nextChannelId++;
                visited.Add(start);
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    TetraCoord curr = queue.Dequeue();
                    TetraCellData d = _cells[curr];
                    d.ChannelId = nextChannelId;
                    _cells[curr] = d;

                    for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
                    {
                        TetraCoord next = TetraGridTopology.GetNeighbor(curr, f);
                        if (!visited.Contains(next) && _cells.TryGetValue(next, out TetraCellData nData) && nData.IsWater)
                        {
                            visited.Add(next);
                            queue.Enqueue(next);
                        }
                    }
                }
            }

            return nextChannelId;
        }

        /// <summary>
        /// Finds the highest solid (Bank or Riverbed) triangular surface Y at (worldX, worldZ)
        /// at or below maxY. Purely tetrahedron-level (exact triangular face intersection).
        /// </summary>
        public bool TryFindSolidGroundYBelow(float worldX, float worldZ, float maxY, out float groundY, out TetraCoord groundTetra)
        {
            groundY = float.NegativeInfinity;
            groundTetra = default;
            bool found = false;

            int cx = Mathf.FloorToInt(worldX);
            int cz = Mathf.FloorToInt(worldZ);
            int startCy = Mathf.FloorToInt(maxY + 0.001f);
            int minCy = -2;

            for (int cy = startCy; cy >= minCy; cy--)
            {
                var cell = new Vector3Int(cx, cy, cz);
                for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
                {
                    var coord = new TetraCoord(cell, t);
                    if (!_cells.TryGetValue(coord, out TetraCellData data) || !data.IsSolid)
                    {
                        continue;
                    }

                    if (TetraGridTopology.TrySampleHighestYAtXZ(coord, worldX, worldZ, out float hitY))
                    {
                        if (hitY <= maxY + 1e-3f && (!found || hitY > groundY))
                        {
                            groundY = hitY;
                            groundTetra = coord;
                            found = true;
                        }
                    }
                }

                // Since we scan top-down by integer cell Y, if we already found a hit in this cell,
                // no cell strictly below can exceed it.
                if (found)
                {
                    break;
                }
            }

            return found;
        }

        /// <summary>
        /// Evaluates walkability at a world XZ position (using exact tetrahedron geometry, NEVER whole-cell blocking).
        /// - Dry Bank/Riverbed above WaterSurfaceY -> WalkableLand
        /// - Submerged ground with WaterDepth <= ShallowDepthThreshold and Shallow water -> WalkableShallow
        /// - Submerged ground in Deep water -> BlockedDeepWater
        /// </summary>
        public WalkabilityQueryResult EvaluateWalkability(Vector3 worldPos, float searchTopY = 8f)
        {
            var result = new WalkabilityQueryResult();

            if (!TryFindSolidGroundYBelow(worldPos.x, worldPos.z, searchTopY, out float groundY, out TetraCoord groundTetra))
            {
                result.Status = WalkabilityStatus.BlockedNoGround;
                return result;
            }

            result.GroundY = groundY;
            result.GroundTetra = groundTetra;
            result.HasGroundTetra = true;

            if (groundY >= WaterSurfaceY - 0.01f)
            {
                result.Status = WalkabilityStatus.WalkableLand;
                result.WaterDepth = 0f;
                return result;
            }

            float waterDepth = Mathf.Max(0f, WaterSurfaceY - groundY);
            result.WaterDepth = waterDepth;

            // Sample the exact tetrahedron directly above the submerged ground surface
            Vector3 waterSamplePos = new Vector3(worldPos.x, Mathf.Min(WaterSurfaceY - 0.02f, groundY + 0.05f), worldPos.z);
            TetraCoord waterCoord = TetraGridTopology.WorldToTetra(waterSamplePos);

            if (_cells.TryGetValue(waterCoord, out TetraCellData waterData) && waterData.IsWater)
            {
                result.WaterTetra = waterCoord;
                result.HasWaterTetra = true;
                if (waterDepth <= ShallowDepthThreshold && waterData.WaterZone == WaterZoneType.Shallow)
                {
                    result.Status = WalkabilityStatus.WalkableShallow;
                }
                else
                {
                    result.Status = WalkabilityStatus.BlockedDeepWater;
                }

                return result;
            }

            // Fallback: if no water tetrahedron occupies that exact pocket, it's dry exposed riverbed/bank
            result.Status = WalkabilityStatus.WalkableLand;
            result.WaterDepth = 0f;
            return result;
        }

        /// <summary>
        /// Verifies the fundamental invariants:
        /// 1. No tetrahedron is simultaneously Solid and Water (structural + semantic check).
        /// 2. Every TetraIndex is in [0..5].
        /// 3. Solid tetrahedra have WaterZone == None; Water tetrahedra have valid Shallow or Deep zone.
        /// </summary>
        public bool ValidateInvariants(out string error)
        {
            var solidSet = new HashSet<TetraCoord>();
            var waterSet = new HashSet<TetraCoord>();

            foreach (var kv in _cells)
            {
                if (kv.Key.TetraIndex >= TetraGridTopology.TetrasPerCell)
                {
                    error = $"Invalid TetraIndex {kv.Key.TetraIndex} at {kv.Key}.";
                    return false;
                }

                if (kv.Value.IsSolid)
                {
                    solidSet.Add(kv.Key);
                    if (kv.Value.WaterZone != WaterZoneType.None)
                    {
                        error = $"Solid tetra {kv.Key} has non-None WaterZone {kv.Value.WaterZone}.";
                        return false;
                    }
                }
                else if (kv.Value.IsWater)
                {
                    waterSet.Add(kv.Key);
                    if (kv.Value.WaterZone == WaterZoneType.None)
                    {
                        error = $"Water tetra {kv.Key} has unassigned WaterZone.None.";
                        return false;
                    }
                }
            }

            solidSet.IntersectWith(waterSet);
            if (solidSet.Count > 0)
            {
                error = $"Overlap detected between solid and water on {solidSet.Count} tetrahedra.";
                return false;
            }

            error = null;
            return true;
        }

        /// <summary>
        /// Returns all distinct unit grid cells that currently have at least one occupied tetrahedron.
        /// </summary>
        public HashSet<Vector3Int> GetOccupiedCellCoords()
        {
            var set = new HashSet<Vector3Int>();
            foreach (var kv in _cells)
            {
                set.Add(kv.Key.Cell);
            }

            return set;
        }
    }
}
