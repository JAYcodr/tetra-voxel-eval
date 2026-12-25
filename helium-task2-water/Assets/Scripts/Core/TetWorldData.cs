using System;
using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Stores actual per-tetrahedron occupancy and attributes separately for
    /// Water, Riverbed, Riverbank, and Solid terrain (Land / Rock).
    /// Enforces strict non-overlap between water and solid entities at the (cell, tetIndex) level.
    /// </summary>
    public class TetWorldData
    {
        public readonly int ChunkSize;
        public WalkRulesConfig WalkRules;

        // Separate typed occupancy & attribute stores per layer.
        private readonly Dictionary<TetCoord, WaterTetData> _waterTets = new Dictionary<TetCoord, WaterTetData>();
        private readonly Dictionary<TetCoord, RiverbedTetData> _riverbedTets = new Dictionary<TetCoord, RiverbedTetData>();
        private readonly Dictionary<TetCoord, RiverbankTetData> _riverbankTets = new Dictionary<TetCoord, RiverbankTetData>();
        private readonly Dictionary<TetCoord, SolidTerrainTetData> _solidTets = new Dictionary<TetCoord, SolidTerrainTetData>();

        // Spatial index: (cx, cz) cell column -> occupied cells in that column for fast vertical sampling.
        private readonly Dictionary<Vector2Int, HashSet<int>> _occupiedYByColumn = new Dictionary<Vector2Int, HashSet<int>>();

        // Local change tracking for incremental boundary & mesh updates.
        private readonly HashSet<TetCoord> _lastAffectedCoords = new HashSet<TetCoord>();
        private readonly HashSet<Vector3Int> _lastDirtyChunks = new HashSet<Vector3Int>();

        public IReadOnlyDictionary<TetCoord, WaterTetData> WaterTets => _waterTets;
        public IReadOnlyDictionary<TetCoord, RiverbedTetData> RiverbedTets => _riverbedTets;
        public IReadOnlyDictionary<TetCoord, RiverbankTetData> RiverbankTets => _riverbankTets;
        public IReadOnlyDictionary<TetCoord, SolidTerrainTetData> SolidTets => _solidTets;

        public IReadOnlyCollection<TetCoord> LastAffectedCoords => _lastAffectedCoords;
        public IReadOnlyCollection<Vector3Int> LastDirtyChunks => _lastDirtyChunks;

        public int WaterChannelCount { get; private set; }
        public int MaxChannelSize { get; private set; }
        public int TotalBoundaryFaceCount { get; private set; }

        /// <summary>Raised whenever a single tetrahedron changes, carrying the exact set of dirty chunk coordinates.</summary>
        public event Action<IReadOnlyCollection<Vector3Int>> OnLocalChunksDirty;

        public TetWorldData(int chunkSize = 4)
        {
            ChunkSize = Mathf.Max(2, chunkSize);
            WalkRules = WalkRulesConfig.Default;
        }

        public Vector3Int WorldCellToChunk(Vector3Int cell)
        {
            return new Vector3Int(
                FloorDiv(cell.x, ChunkSize),
                FloorDiv(cell.y, ChunkSize),
                FloorDiv(cell.z, ChunkSize)
            );
        }

        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int r = a % b;
            if (r != 0 && ((r < 0) != (b < 0))) q--;
            return q;
        }

        public TetCategory GetCategory(TetCoord coord)
        {
            if (!coord.IsValid) return TetCategory.Empty;
            if (_waterTets.ContainsKey(coord)) return TetCategory.Water;
            if (_riverbankTets.ContainsKey(coord)) return TetCategory.Riverbank;
            if (_riverbedTets.ContainsKey(coord)) return TetCategory.Riverbed;
            if (_solidTets.TryGetValue(coord, out var solid))
            {
                return solid.IsRock ? TetCategory.Rock : TetCategory.Land;
            }
            return TetCategory.Empty;
        }

        public bool IsSolid(TetCoord coord)
        {
            if (!coord.IsValid) return false;
            return _solidTets.ContainsKey(coord)
                   || _riverbedTets.ContainsKey(coord)
                   || _riverbankTets.ContainsKey(coord);
        }

        public bool IsWater(TetCoord coord)
        {
            return coord.IsValid && _waterTets.ContainsKey(coord);
        }

        public bool IsOccupied(TetCoord coord)
        {
            return GetCategory(coord) != TetCategory.Empty;
        }

        public bool CellHasAnyWater(Vector3Int cell)
        {
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                if (_waterTets.ContainsKey(new TetCoord(cell, t))) return true;
            }
            return false;
        }

        public bool CellHasAnySolid(Vector3Int cell)
        {
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                if (IsSolid(new TetCoord(cell, t))) return true;
            }
            return false;
        }

        public void Clear()
        {
            _waterTets.Clear();
            _riverbedTets.Clear();
            _riverbankTets.Clear();
            _solidTets.Clear();
            _occupiedYByColumn.Clear();
            _lastAffectedCoords.Clear();
            _lastDirtyChunks.Clear();
            WaterChannelCount = 0;
            MaxChannelSize = 0;
            TotalBoundaryFaceCount = 0;
        }

        public PlacementResult TrySetWater(TetCoord coord, WaterTetData data, bool notify = true)
        {
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (_solidTets.TryGetValue(coord, out var solid))
                return solid.IsRock ? PlacementResult.BlockedByRock : PlacementResult.BlockedBySolid;
            if (_riverbedTets.ContainsKey(coord)) return PlacementResult.BlockedByRiverbed;
            if (_riverbankTets.ContainsKey(coord)) return PlacementResult.BlockedByRiverbank;

            _waterTets[coord] = data;
            RegisterColumnY(coord.Cell);
            RecordLocalChange(coord, notify);
            return PlacementResult.Success;
        }

        public PlacementResult TrySetRiverbed(TetCoord coord, RiverbedTetData data, bool notify = true)
        {
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (_waterTets.ContainsKey(coord)) return PlacementResult.BlockedByWater;

            _solidTets.Remove(coord);
            _riverbankTets.Remove(coord);
            _riverbedTets[coord] = data;
            RegisterColumnY(coord.Cell);
            RecordLocalChange(coord, notify);
            return PlacementResult.Success;
        }

        public PlacementResult TrySetRiverbank(TetCoord coord, RiverbankTetData data, bool notify = true)
        {
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (_waterTets.ContainsKey(coord)) return PlacementResult.BlockedByWater;

            _solidTets.Remove(coord);
            _riverbedTets.Remove(coord);
            if (data.SlopeAngleDeg <= 0f)
            {
                data.SlopeAngleDeg = ComputeDominantUpwardSlopeDeg(coord);
            }
            _riverbankTets[coord] = data;
            RegisterColumnY(coord.Cell);
            RecordLocalChange(coord, notify);
            return PlacementResult.Success;
        }

        public PlacementResult TrySetSolid(TetCoord coord, SolidTerrainTetData data, bool notify = true)
        {
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (_waterTets.ContainsKey(coord)) return PlacementResult.BlockedByWater;

            _riverbedTets.Remove(coord);
            _riverbankTets.Remove(coord);
            _solidTets[coord] = data;
            RegisterColumnY(coord.Cell);
            RecordLocalChange(coord, notify);
            return PlacementResult.Success;
        }

        public PlacementResult TryRemoveTet(TetCoord coord, out TetCategory removedCategory, bool notify = true)
        {
            removedCategory = GetCategory(coord);
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (removedCategory == TetCategory.Empty) return PlacementResult.NotFound;

            _waterTets.Remove(coord);
            _riverbedTets.Remove(coord);
            _riverbankTets.Remove(coord);
            _solidTets.Remove(coord);

            CleanupColumnYIfCellEmpty(coord.Cell);
            RecordLocalChange(coord, notify);
            if (notify)
            {
                RefreshDerivedState();
            }
            return PlacementResult.Success;
        }

        public PlacementResult TryRemoveRiverbankTet(TetCoord coord, bool notify = true)
        {
            if (!coord.IsValid) return PlacementResult.InvalidTetIndex;
            if (!_riverbankTets.ContainsKey(coord)) return PlacementResult.NotFound;

            _riverbankTets.Remove(coord);
            CleanupColumnYIfCellEmpty(coord.Cell);
            RecordLocalChange(coord, notify);
            if (notify)
            {
                RefreshDerivedState();
            }
            return PlacementResult.Success;
        }

        private void RegisterColumnY(Vector3Int cell)
        {
            var colKey = new Vector2Int(cell.x, cell.z);
            if (!_occupiedYByColumn.TryGetValue(colKey, out var ys))
            {
                ys = new HashSet<int>();
                _occupiedYByColumn[colKey] = ys;
            }
            ys.Add(cell.y);
        }

        private void CleanupColumnYIfCellEmpty(Vector3Int cell)
        {
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                if (IsOccupied(new TetCoord(cell, t))) return;
            }

            var colKey = new Vector2Int(cell.x, cell.z);
            if (_occupiedYByColumn.TryGetValue(colKey, out var ys))
            {
                ys.Remove(cell.y);
                if (ys.Count == 0) _occupiedYByColumn.Remove(colKey);
            }
        }

        private void RecordLocalChange(TetCoord coord, bool notify)
        {
            _lastAffectedCoords.Clear();
            _lastDirtyChunks.Clear();

            _lastAffectedCoords.Add(coord);
            _lastDirtyChunks.Add(WorldCellToChunk(coord.Cell));

            // Add all 4 face-adjacent neighbors so exposed boundary faces update locally.
            for (int f = 0; f < TetCellDef.FacesPerTet; f++)
            {
                TetCoord n = TetCellDef.GetNeighbor(coord, f);
                _lastAffectedCoords.Add(n);
                _lastDirtyChunks.Add(WorldCellToChunk(n.Cell));
            }

            if (notify)
            {
                OnLocalChunksDirty?.Invoke(_lastDirtyChunks);
            }
        }

        public void RebuildAllDerivedState()
        {
            RecomputeWaterChannels();
            RecomputeBankShallowFlags();
            TotalBoundaryFaceCount = CountExposedBoundaryFaces();
        }

        private void RefreshDerivedState()
        {
            RecomputeWaterChannels();
            RecomputeBankShallowFlags();
            TotalBoundaryFaceCount = CountExposedBoundaryFaces();
        }

        /// <summary>
        /// Connected-component analysis across water tetrahedra using exact tetrahedral face adjacency
        /// (NOT whole-cell adjacency). Assigns deterministic Region/Channel IDs to each contiguous river channel.
        /// </summary>
        public void RecomputeWaterChannels()
        {
            var sortedCoords = new List<TetCoord>(_waterTets.Keys);
            sortedCoords.Sort();

            var visited = new HashSet<TetCoord>();
            var queue = new Queue<TetCoord>();
            int channelId = 0;
            int maxSize = 0;

            foreach (TetCoord start in sortedCoords)
            {
                if (visited.Contains(start)) continue;

                channelId++;
                int size = 0;
                visited.Add(start);
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    TetCoord cur = queue.Dequeue();
                    size++;

                    WaterTetData data = _waterTets[cur];
                    data.ChannelId = channelId;

                    bool touchesSolidBankOrBed = false;
                    for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                    {
                        TetCoord nb = TetCellDef.GetNeighbor(cur, f);
                        TetCategory nbCat = GetCategory(nb);
                        if (nbCat == TetCategory.Riverbank || nbCat == TetCategory.Riverbed)
                        {
                            touchesSolidBankOrBed = true;
                        }
                        if (nbCat == TetCategory.Water && visited.Add(nb))
                        {
                            queue.Enqueue(nb);
                        }
                    }

                    // Mark shallow edge water tets touching a sloped bank surface.
                    data.IsShallowEdge = touchesSolidBankOrBed && HasBankBelowInSameCellOrBelow(cur);
                    _waterTets[cur] = data;
                }

                if (size > maxSize) maxSize = size;
            }

            WaterChannelCount = channelId;
            MaxChannelSize = maxSize;
        }

        private bool HasBankBelowInSameCellOrBelow(TetCoord waterCoord)
        {
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                if (_riverbankTets.ContainsKey(new TetCoord(waterCoord.Cell, t)))
                    return true;
            }
            return false;
        }

        private void RecomputeBankShallowFlags()
        {
            var keys = new List<TetCoord>(_riverbankTets.Keys);
            foreach (TetCoord coord in keys)
            {
                RiverbankTetData data = _riverbankTets[coord];
                bool adjacentToWater = false;
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                {
                    if (_waterTets.ContainsKey(TetCellDef.GetNeighbor(coord, f)))
                    {
                        adjacentToWater = true;
                        break;
                    }
                }
                if (data.SlopeAngleDeg <= 0f)
                {
                    data.SlopeAngleDeg = ComputeDominantUpwardSlopeDeg(coord);
                }
                data.IsShallowShore = adjacentToWater && data.SlopeAngleDeg <= WalkRules.MaxWalkableSlopeDeg;
                _riverbankTets[coord] = data;
            }
        }

        public static float ComputeDominantUpwardSlopeDeg(TetCoord coord)
        {
            float bestUpDot = -1f;
            for (int f = 0; f < TetCellDef.FacesPerTet; f++)
            {
                float dot = Vector3.Dot(TetCellDef.TetFaces[coord.TetIndex][f].OutwardNormal, Vector3.up);
                if (dot > bestUpDot) bestUpDot = dot;
            }
            bestUpDot = Mathf.Clamp(bestUpDot, -1f, 1f);
            return Mathf.Acos(bestUpDot) * Mathf.Rad2Deg;
        }

        /// <summary>Returns all currently occupied chunk coordinates in sorted order.</summary>
        public List<Vector3Int> GetAllOccupiedChunks()
        {
            var chunks = new HashSet<Vector3Int>();
            foreach (var c in _waterTets.Keys) chunks.Add(WorldCellToChunk(c.Cell));
            foreach (var c in _riverbedTets.Keys) chunks.Add(WorldCellToChunk(c.Cell));
            foreach (var c in _riverbankTets.Keys) chunks.Add(WorldCellToChunk(c.Cell));
            foreach (var c in _solidTets.Keys) chunks.Add(WorldCellToChunk(c.Cell));

            var list = new List<Vector3Int>(chunks);
            list.Sort((a, b) =>
            {
                int r = a.x.CompareTo(b.x);
                if (r != 0) return r;
                r = a.y.CompareTo(b.y);
                return r != 0 ? r : a.z.CompareTo(b.z);
            });
            return list;
        }

        /// <summary>Collects all tetrahedra belonging to a given chunk coordinate.</summary>
        public void GetChunkCoords(Vector3Int chunkCoord, List<TetCoord> result)
        {
            result.Clear();
            int minX = chunkCoord.x * ChunkSize;
            int minY = chunkCoord.y * ChunkSize;
            int minZ = chunkCoord.z * ChunkSize;
            int maxX = minX + ChunkSize;
            int maxY = minY + ChunkSize;
            int maxZ = minZ + ChunkSize;

            for (int x = minX; x < maxX; x++)
            {
                for (int z = minZ; z < maxZ; z++)
                {
                    if (!_occupiedYByColumn.TryGetValue(new Vector2Int(x, z), out var ys))
                        continue;

                    foreach (int y in ys)
                    {
                        if (y < minY || y >= maxY) continue;
                        var cell = new Vector3Int(x, y, z);
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                        {
                            var coord = new TetCoord(cell, t);
                            if (IsOccupied(coord))
                            {
                                result.Add(coord);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Collects exposed boundary faces within a single chunk.</summary>
        public void CollectBoundaryFacesInChunk(Vector3Int chunkCoord, List<BoundaryFaceRecord> output)
        {
            var coords = new List<TetCoord>();
            GetChunkCoords(chunkCoord, coords);

            foreach (TetCoord coord in coords)
            {
                TetCategory ownerCat = GetCategory(coord);
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                {
                    TetCoord nb = TetCellDef.GetNeighbor(coord, f);
                    TetCategory nbCat = GetCategory(nb);
                    if (!IsBoundaryFaceBetween(ownerCat, nbCat)) continue;

                    TetCellDef.GetFaceWorldVertices(coord, f, out var a, out var b, out var c);
                    output.Add(new BoundaryFaceRecord
                    {
                        OwnerTet = coord,
                        FaceIndex = f,
                        NeighborTet = nb,
                        OwnerCategory = ownerCat,
                        NeighborCategory = nbCat,
                        WorldCenter = (a + b + c) / 3f,
                        WorldNormal = TetCellDef.TetFaces[coord.TetIndex][f].OutwardNormal
                    });
                }
            }
        }

        public static bool IsBoundaryFaceBetween(TetCategory owner, TetCategory neighbor)
        {
            if (owner == TetCategory.Empty) return false;
            if (owner == TetCategory.Water)
            {
                // Water boundary faces are exposed water-to-air faces (plus visual openings when banks are removed).
                return neighbor == TetCategory.Empty;
            }
            // Solid/bed/bank boundary faces are exposed when facing air or water.
            return neighbor == TetCategory.Empty || neighbor == TetCategory.Water;
        }

        public int CountExposedBoundaryFaces()
        {
            int count = 0;
            count += CountBoundaryForDict(_waterTets.Keys, TetCategory.Water);
            count += CountBoundaryForDict(_riverbedTets.Keys, TetCategory.Riverbed);
            count += CountBoundaryForDict(_riverbankTets.Keys, TetCategory.Riverbank);
            foreach (var kv in _solidTets)
            {
                TetCategory cat = kv.Value.IsRock ? TetCategory.Rock : TetCategory.Land;
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                {
                    TetCategory nb = GetCategory(TetCellDef.GetNeighbor(kv.Key, f));
                    if (IsBoundaryFaceBetween(cat, nb)) count++;
                }
            }
            return count;
        }

        private int CountBoundaryForDict(Dictionary<TetCoord, WaterTetData>.KeyCollection keys, TetCategory cat)
        {
            int count = 0;
            foreach (TetCoord c in keys)
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                    if (IsBoundaryFaceBetween(cat, GetCategory(TetCellDef.GetNeighbor(c, f)))) count++;
            return count;
        }

        private int CountBoundaryForDict(Dictionary<TetCoord, RiverbedTetData>.KeyCollection keys, TetCategory cat)
        {
            int count = 0;
            foreach (TetCoord c in keys)
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                    if (IsBoundaryFaceBetween(cat, GetCategory(TetCellDef.GetNeighbor(c, f)))) count++;
            return count;
        }

        private int CountBoundaryForDict(Dictionary<TetCoord, RiverbankTetData>.KeyCollection keys, TetCategory cat)
        {
            int count = 0;
            foreach (TetCoord c in keys)
                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                    if (IsBoundaryFaceBetween(cat, GetCategory(TetCellDef.GetNeighbor(c, f)))) count++;
            return count;
        }

        private struct Interval
        {
            public float MinY;
            public float MaxY;
            public Vector3 TopNormal;
            public TetCategory Category;
            public TetCoord Coord;
            public int ChannelId;
        }

        /// <summary>
        /// Exact tetrahedral column sampling at (worldX, worldZ) relative to the player's current footY.
        /// Never treats an entire grid cell as blocked just because it contains one or more water tetrahedra.
        /// </summary>
        public ColumnSampleResult SampleColumn(float worldX, float worldZ, float footY, float maxStepHeight = -1f)
        {
            float stepLimit = maxStepHeight >= 0f ? maxStepHeight : WalkRules.MaxStepHeight;
            var result = new ColumnSampleResult
            {
                HasGround = false,
                GroundCategory = TetCategory.Empty,
                GroundNormal = Vector3.up,
                IsWalkable = false,
                Status = WalkabilityStatus.NoSupport,
                Reason = "No solid tetrahedral support underneath"
            };

            const float thicknessEps = 1e-4f;
            var solidIntervals = new List<Interval>(12);
            var waterIntervals = new List<Interval>(12);

            int baseX = Mathf.FloorToInt(worldX);
            int baseZ = Mathf.FloorToInt(worldZ);

            // Check the containing cell column only (and nudge slightly for points lying directly on integer boundaries).
            var columnsToCheck = new List<Vector2Int>(2) { new Vector2Int(baseX, baseZ) };
            float fx = worldX - baseX;
            float fz = worldZ - baseZ;
            if (fx < 1e-4f && !_occupiedYByColumn.ContainsKey(new Vector2Int(baseX, baseZ)))
                columnsToCheck.Add(new Vector2Int(baseX - 1, baseZ));
            if (fz < 1e-4f && !_occupiedYByColumn.ContainsKey(new Vector2Int(baseX, baseZ)))
                columnsToCheck.Add(new Vector2Int(baseX, baseZ - 1));

            foreach (var colKey in columnsToCheck)
            {
                if (!_occupiedYByColumn.TryGetValue(colKey, out var ys))
                    continue;

                foreach (int cy in ys)
                {
                    var cell = new Vector3Int(colKey.x, cy, colKey.y);
                    for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                    {
                        var coord = new TetCoord(cell, t);
                        TetCategory cat = GetCategory(coord);
                        if (cat == TetCategory.Empty) continue;

                        if (!TetCellDef.TryGetVerticalInterval(coord, worldX, worldZ, out float minY, out float maxY, out Vector3 topNormal))
                            continue;
                        if (maxY - minY < thicknessEps)
                            continue;

                        var interval = new Interval
                        {
                            MinY = minY,
                            MaxY = maxY,
                            TopNormal = topNormal,
                            Category = cat,
                            Coord = coord,
                            ChannelId = cat == TetCategory.Water ? _waterTets[coord].ChannelId : 0
                        };

                        if (cat == TetCategory.Water)
                            waterIntervals.Add(interval);
                        else
                            solidIntervals.Add(interval);
                    }
                }
            }

            if (solidIntervals.Count == 0)
            {
                return result;
            }

            // Sort solid intervals from top to bottom to find exposed reachable support surfaces.
            solidIntervals.Sort((a, b) => b.MaxY.CompareTo(a.MaxY));

            bool foundSupport = false;
            Interval support = default;
            bool blockedByHighSolid = false;
            Interval highObstacle = default;

            foreach (var s in solidIntervals)
            {
                // Check if another solid interval sits immediately on top of s.
                bool coveredBySolid = false;
                foreach (var other in solidIntervals)
                {
                    if (other.MaxY > s.MaxY + 1e-3f && other.MinY <= s.MaxY + 1e-3f)
                    {
                        coveredBySolid = true;
                        break;
                    }
                }
                if (coveredBySolid) continue;

                if (s.MaxY > footY + stepLimit)
                {
                    // A solid obstacle rises higher than step height (e.g., tall rock or cliff).
                    if (!blockedByHighSolid || s.MaxY < highObstacle.MaxY)
                    {
                        blockedByHighSolid = true;
                        highObstacle = s;
                    }
                    continue;
                }

                if (!foundSupport || s.MaxY > support.MaxY)
                {
                    foundSupport = true;
                    support = s;
                }
            }

            if (blockedByHighSolid && (!foundSupport || highObstacle.MinY <= footY + 1.5f))
            {
                result.HasGround = true;
                result.GroundY = highObstacle.MaxY;
                result.GroundNormal = highObstacle.TopNormal;
                result.GroundCategory = highObstacle.Category;
                result.GroundTet = highObstacle.Coord;
                result.SlopeAngleDeg = Mathf.Acos(Mathf.Clamp(Vector3.Dot(highObstacle.TopNormal, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;
                result.IsWalkable = false;
                result.Status = highObstacle.Category == TetCategory.Rock ? WalkabilityStatus.BlockedRock : WalkabilityStatus.SteepSlope;
                result.Reason = highObstacle.Category == TetCategory.Rock
                    ? $"Blocked by solid rock {highObstacle.Coord}"
                    : $"Blocked by vertical solid {highObstacle.Coord} (top {highObstacle.MaxY:F2}m > step limit)";
                return result;
            }

            if (!foundSupport)
            {
                return result;
            }

            result.HasGround = true;
            result.GroundY = support.MaxY;
            result.GroundNormal = support.TopNormal;
            result.GroundCategory = support.Category;
            result.GroundTet = support.Coord;
            result.SlopeAngleDeg = Mathf.Acos(Mathf.Clamp(Vector3.Dot(support.TopNormal, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;

            // Measure continuous water column sitting directly on top of the solid support surface.
            if (waterIntervals.Count > 0)
            {
                waterIntervals.Sort((a, b) => a.MinY.CompareTo(b.MinY));
                float curWaterTop = support.MaxY;
                bool hasWater = false;
                int channelId = 0;
                TetCoord topWater = default;

                foreach (var w in waterIntervals)
                {
                    if (w.MaxY <= support.MaxY + 1e-3f) continue;

                    // Stop merging water above an intervening solid ceiling.
                    bool blockedByInterveningSolid = false;
                    foreach (var s in solidIntervals)
                    {
                        if (s.MinY >= support.MaxY - 1e-3f && s.MaxY <= w.MinY + 1e-3f && s.MaxY > curWaterTop + 1e-3f)
                        {
                            blockedByInterveningSolid = true;
                            break;
                        }
                    }
                    if (blockedByInterveningSolid) break;

                    if (w.MinY <= curWaterTop + 2e-3f)
                    {
                        if (!hasWater)
                        {
                            hasWater = true;
                            result.WaterMinY = support.MaxY;
                        }
                        if (w.MaxY > curWaterTop)
                        {
                            curWaterTop = w.MaxY;
                            channelId = w.ChannelId;
                            topWater = w.Coord;
                        }
                    }
                }

                if (hasWater)
                {
                    result.HasWaterAboveGround = true;
                    result.WaterMaxY = curWaterTop;
                    result.WaterDepth = Mathf.Max(0f, curWaterTop - support.MaxY);
                    result.WaterChannelId = channelId;
                    result.TopWaterTet = topWater;
                }
            }

            // Evaluate walkability rules.
            if (support.Category == TetCategory.Rock)
            {
                result.IsWalkable = false;
                result.Status = WalkabilityStatus.BlockedRock;
                result.Reason = $"Blocked by rock {support.Coord}";
                return result;
            }

            if (result.SlopeAngleDeg > WalkRules.MaxWalkableSlopeDeg + 0.01f)
            {
                result.IsWalkable = false;
                result.Status = WalkabilityStatus.SteepSlope;
                result.Reason = $"Slope {result.SlopeAngleDeg:F1}° exceeds max {WalkRules.MaxWalkableSlopeDeg:F1}°";
                return result;
            }

            if (result.HasWaterAboveGround && result.WaterDepth > WalkRules.MaxShallowDepth + 1e-4f)
            {
                result.IsWalkable = false;
                result.Status = WalkabilityStatus.DeepWater;
                result.Reason = $"Deep water {result.WaterDepth:F2}m > max shallow {WalkRules.MaxShallowDepth:F2}m";
                return result;
            }

            if (result.HasWaterAboveGround && result.WaterDepth > 1e-3f)
            {
                result.IsWalkable = true;
                result.Status = WalkabilityStatus.ShallowShore;
                result.Reason = $"Walkable shallow shore (depth {result.WaterDepth:F2}m)";
                return result;
            }

            result.IsWalkable = true;
            result.Status = WalkabilityStatus.DryLand;
            result.Reason = $"Walkable dry {support.Category}";
            return result;
        }

        /// <summary>Validates zero water/solid overlap, valid tet indices, and water channel connectivity.</summary>
        public WorldValidationReport ValidateIntegrity()
        {
            int overlaps = 0;
            int invalid = 0;
            int landCount = 0;
            int rockCount = 0;

            foreach (var c in _waterTets.Keys)
            {
                if (!c.IsValid) invalid++;
                if (_riverbedTets.ContainsKey(c) || _riverbankTets.ContainsKey(c) || _solidTets.ContainsKey(c))
                    overlaps++;
            }

            foreach (var c in _riverbedTets.Keys)
            {
                if (!c.IsValid) invalid++;
                if (_waterTets.ContainsKey(c)) overlaps++;
                if (_riverbankTets.ContainsKey(c) || _solidTets.ContainsKey(c)) overlaps++;
            }

            foreach (var c in _riverbankTets.Keys)
            {
                if (!c.IsValid) invalid++;
                if (_waterTets.ContainsKey(c) || _riverbedTets.ContainsKey(c) || _solidTets.ContainsKey(c)) overlaps++;
            }

            foreach (var kv in _solidTets)
            {
                if (!kv.Key.IsValid) invalid++;
                if (kv.Value.IsRock) rockCount++;
                else landCount++;
                if (_waterTets.ContainsKey(kv.Key) || _riverbedTets.ContainsKey(kv.Key) || _riverbankTets.ContainsKey(kv.Key))
                    overlaps++;
            }

            bool ok = overlaps == 0 && invalid == 0;
            return new WorldValidationReport
            {
                IsValid = ok,
                WaterCount = _waterTets.Count,
                RiverbedCount = _riverbedTets.Count,
                RiverbankCount = _riverbankTets.Count,
                LandCount = landCount,
                RockCount = rockCount,
                OverlapCount = overlaps,
                InvalidCoordCount = invalid,
                WaterChannelCount = WaterChannelCount,
                MaxChannelSize = MaxChannelSize,
                Summary = $"Valid={ok}, Water={_waterTets.Count}, Bed={_riverbedTets.Count}, Bank={_riverbankTets.Count}, Land={landCount}, Rock={rockCount}, Overlaps={overlaps}, Channels={WaterChannelCount} (max {MaxChannelSize})"
            };
        }
    }
}
