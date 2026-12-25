using System;
using System.Collections.Generic;
using UnityEngine;

namespace HeliumTetraSand.Core
{
    /// <summary>
    /// Deterministic tetrahedral occupancy simulation world.
    /// Every piece occupies a single (cellCoord, tetraId) slot; whole cells are NEVER used
    /// as the minimum occupancy or collision unit.
    /// </summary>
    public sealed class TetraWorld
    {
        private readonly Dictionary<TetraKey, TetraPiece> _occupancy = new Dictionary<TetraKey, TetraPiece>();
        private readonly Dictionary<int, TetraKey> _pieceIndex = new Dictionary<int, TetraKey>();
        private readonly List<TetraPiece> _sandScratch = new List<TetraPiece>();

        public Vector3Int BoundsMin { get; private set; }
        public Vector3Int BoundsMax { get; private set; }
        public int Tick { get; private set; }
        public int NextPieceId { get; private set; } = 1;
        public long TotalMoves { get; private set; }
        public int Version { get; private set; }

        public int PieceCount => _occupancy.Count;
        public IEnumerable<TetraPiece> Pieces => _occupancy.Values;

        public TetraWorld(Vector3Int boundsMin, Vector3Int boundsMax)
        {
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
        }

        public static TetraWorld CreateDefaultBounds()
        {
            return new TetraWorld(new Vector3Int(0, 0, 0), new Vector3Int(10, 6, 3));
        }

        public bool IsInBounds(Vector3Int cell)
        {
            return cell.x >= BoundsMin.x && cell.x <= BoundsMax.x
                && cell.y >= BoundsMin.y && cell.y <= BoundsMax.y
                && cell.z >= BoundsMin.z && cell.z <= BoundsMax.z;
        }

        public bool ContainsKey(TetraKey key) => _occupancy.ContainsKey(key);

        public bool TryGetPiece(TetraKey key, out TetraPiece piece)
        {
            return _occupancy.TryGetValue(key, out piece);
        }

        public bool TryGetPieceById(int pieceId, out TetraPiece piece)
        {
            if (_pieceIndex.TryGetValue(pieceId, out TetraKey key) && _occupancy.TryGetValue(key, out piece))
                return true;
            piece = default;
            return false;
        }

        public int CountByMaterial(TetraMaterial material)
        {
            int count = 0;
            foreach (var p in _occupancy.Values)
            {
                if (p.Material == material) count++;
            }
            return count;
        }

        public void Clear()
        {
            _occupancy.Clear();
            _pieceIndex.Clear();
            Tick = 0;
            NextPieceId = 1;
            TotalMoves = 0;
            Version++;
        }

        public void ResetBounds(Vector3Int boundsMin, Vector3Int boundsMax)
        {
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
            Clear();
        }

        public bool TrySpawn(Vector3Int cell, int tetraId, TetraMaterial material, out int pieceId, out string error)
        {
            pieceId = -1;
            if (tetraId < 0 || tetraId >= TetrahedronGeometry.TetraCount)
            {
                error = $"Invalid tetraId {tetraId}. Must be in [0, 5].";
                return false;
            }
            if (!IsInBounds(cell))
            {
                error = $"Cell {cell} is outside bounds [{BoundsMin}..{BoundsMax}].";
                return false;
            }

            var key = new TetraKey(cell, tetraId);
            if (_occupancy.ContainsKey(key))
            {
                error = $"Slot {key} is already occupied by {_occupancy[key]}.";
                return false;
            }

            pieceId = NextPieceId++;
            var piece = new TetraPiece(pieceId, key, material);
            _occupancy.Add(key, piece);
            _pieceIndex.Add(pieceId, key);
            Version++;
            error = null;
            return true;
        }

        public bool TrySpawnFullCell(Vector3Int cell, TetraMaterial material, out string error)
        {
            error = null;
            for (int t = 0; t < TetrahedronGeometry.TetraCount; t++)
            {
                if (!TrySpawn(cell, t, material, out _, out error))
                    return false;
            }
            return true;
        }

        public bool TryRemove(TetraKey key, out TetraPiece removed)
        {
            if (!_occupancy.TryGetValue(key, out removed))
                return false;

            _occupancy.Remove(key);
            _pieceIndex.Remove(removed.PieceId);
            Version++;
            return true;
        }

        public bool TryRemoveSupport(TetraKey key, out TetraPiece removed)
        {
            if (!_occupancy.TryGetValue(key, out removed))
                return false;
            if (removed.Material != TetraMaterial.Support)
            {
                removed = default;
                return false;
            }
            return TryRemove(key, out removed);
        }

        public int RemoveAllSupportsInCell(Vector3Int cell)
        {
            int count = 0;
            for (int t = 0; t < TetrahedronGeometry.TetraCount; t++)
            {
                if (TryRemoveSupport(new TetraKey(cell, t), out _))
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Checks whether a sand piece can fall straight down (-Y) by 1 cell while preserving
        /// its exact shape and tetraId, using geometry-derived swept tetrahedron blockers.
        /// </summary>
        public bool CanFall(TetraKey key, out TetraPiece blocker)
        {
            blocker = default;
            if (!_occupancy.TryGetValue(key, out TetraPiece piece) || piece.Material != TetraMaterial.Sand)
                return false;

            Vector3Int belowCell = key.Cell + Vector3Int.down;
            if (belowCell.y < BoundsMin.y)
                return false;

            var blockers = TetrahedronGeometry.GetDownwardSweptBlockers(key.TetraId);
            for (int i = 0; i < blockers.Count; i++)
            {
                var rel = blockers[i];
                var bKey = new TetraKey(key.Cell + rel.CellOffset, rel.TetraId);
                if (_occupancy.TryGetValue(bKey, out blocker))
                    return false;
            }

            var targetKey = new TetraKey(belowCell, key.TetraId);
            if (_occupancy.TryGetValue(targetKey, out blocker))
                return false;

            return true;
        }

        /// <summary>
        /// Executes one fixed deterministic simulation step.
        /// Returns the number of sand tetrahedra that moved downward during this step.
        /// </summary>
        public int FixedStep(List<TetraMoveRecord> movesOut = null)
        {
            int nextTick = Tick + 1;
            _sandScratch.Clear();

            foreach (var p in _occupancy.Values)
            {
                if (p.Material == TetraMaterial.Sand)
                    _sandScratch.Add(p);
            }

            _sandScratch.Sort((a, b) => TetraKey.CompareUpdateOrder(a.Key, b.Key));

            int moved = 0;
            for (int i = 0; i < _sandScratch.Count; i++)
            {
                TetraPiece piece = _sandScratch[i];
                TetraKey fromKey = piece.Key;

                if (!CanFall(fromKey, out _))
                    continue;

                TetraKey toKey = new TetraKey(fromKey.Cell + Vector3Int.down, fromKey.TetraId);

                // Atomic relocate preserving PieceId, TetraId, and Material.
                _occupancy.Remove(fromKey);
                TetraPiece movedPiece = piece.WithKey(toKey);
                _occupancy.Add(toKey, movedPiece);
                _pieceIndex[movedPiece.PieceId] = toKey;

                moved++;
                TotalMoves++;
                movesOut?.Add(new TetraMoveRecord(nextTick, movedPiece.PieceId, fromKey, toKey));
            }

            Tick = nextTick;
            if (moved > 0) Version++;
            return moved;
        }

        /// <summary>
        /// Runs FixedStep until no sand piece moves or maxTicks is reached.
        /// </summary>
        public int StepUntilSettled(int maxTicks = 128, List<TetraMoveRecord> allMoves = null)
        {
            int ticksRun = 0;
            for (int i = 0; i < maxTicks; i++)
            {
                int moved = FixedStep(allMoves);
                ticksRun++;
                if (moved == 0)
                    break;
            }
            return ticksRun;
        }

        public List<TetraPiece> GetSortedPiecesCanonical()
        {
            var list = new List<TetraPiece>(_occupancy.Values);
            list.Sort((a, b) =>
            {
                int c = a.Key.CompareTo(b.Key);
                if (c != 0) return c;
                return a.PieceId.CompareTo(b.PieceId);
            });
            return list;
        }

        public TetraInvariantReport ValidateInvariants(bool checkGeometryOverlap = false)
        {
            var report = new TetraInvariantReport { IsValid = true };

            if (_occupancy.Count != _pieceIndex.Count)
            {
                report.IsValid = false;
                report.Error = $"Occupancy count {_occupancy.Count} != PieceIndex count {_pieceIndex.Count}.";
                return report;
            }

            var seenIds = new HashSet<int>();
            foreach (var kv in _occupancy)
            {
                TetraKey key = kv.Key;
                TetraPiece piece = kv.Value;

                if (key != piece.Key)
                {
                    report.IsValid = false;
                    report.Error = $"Key mismatch: dict key {key} != piece.Key {piece.Key}.";
                    return report;
                }

                if (!IsInBounds(key.Cell))
                {
                    report.IsValid = false;
                    report.Error = $"Piece {piece} is outside bounds [{BoundsMin}..{BoundsMax}].";
                    return report;
                }

                if (!seenIds.Add(piece.PieceId))
                {
                    report.IsValid = false;
                    report.Error = $"Duplicate pieceId detected: {piece.PieceId}.";
                    return report;
                }

                if (!_pieceIndex.TryGetValue(piece.PieceId, out TetraKey indexedKey) || indexedKey != key)
                {
                    report.IsValid = false;
                    report.Error = $"PieceIndex mismatch for {piece}: indexed={indexedKey}.";
                    return report;
                }

                switch (piece.Material)
                {
                    case TetraMaterial.Rock: report.RockCount++; break;
                    case TetraMaterial.Support: report.SupportCount++; break;
                    case TetraMaterial.Sand: report.SandCount++; break;
                    default:
                        report.IsValid = false;
                        report.Error = $"Invalid material {(int)piece.Material} on {piece}.";
                        return report;
                }
            }

            report.TotalCount = _occupancy.Count;

            if (checkGeometryOverlap)
            {
                var pieces = GetSortedPiecesCanonical();
                for (int i = 0; i < pieces.Count; i++)
                {
                    for (int j = i + 1; j < pieces.Count; j++)
                    {
                        Vector3Int diff = pieces[i].Key.Cell - pieces[j].Key.Cell;
                        if (Mathf.Abs(diff.x) > 1 || Mathf.Abs(diff.y) > 1 || Mathf.Abs(diff.z) > 1)
                            continue;
                        if (TetrahedronGeometry.TetrahedraOverlapInterior(pieces[i].Key, pieces[j].Key))
                        {
                            report.IsValid = false;
                            report.Error = $"Geometry overlap between {pieces[i]} and {pieces[j]}.";
                            return report;
                        }
                    }
                }
            }

            return report;
        }

        /// <summary>
        /// Deterministic 64-bit FNV-1a hash over world metadata and canonically sorted pieces.
        /// </summary>
        public ulong ComputeStateHash()
        {
            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            ulong h = offsetBasis;
            void MixInt(int v)
            {
                unchecked
                {
                    uint u = (uint)v;
                    h ^= u & 0xFF; h *= prime;
                    h ^= (u >> 8) & 0xFF; h *= prime;
                    h ^= (u >> 16) & 0xFF; h *= prime;
                    h ^= (u >> 24) & 0xFF; h *= prime;
                }
            }

            MixInt(Tick);
            MixInt(NextPieceId);
            MixInt(BoundsMin.x); MixInt(BoundsMin.y); MixInt(BoundsMin.z);
            MixInt(BoundsMax.x); MixInt(BoundsMax.y); MixInt(BoundsMax.z);

            var pieces = GetSortedPiecesCanonical();
            MixInt(pieces.Count);
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                MixInt(p.PieceId);
                MixInt(p.Key.Cell.x);
                MixInt(p.Key.Cell.y);
                MixInt(p.Key.Cell.z);
                MixInt(p.Key.TetraId);
                MixInt((int)p.Material);
            }

            return h;
        }

        internal void RestoreState(
            Vector3Int boundsMin,
            Vector3Int boundsMax,
            int tick,
            int nextPieceId,
            long totalMoves,
            IReadOnlyList<TetraPiece> pieces)
        {
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
            Tick = tick;
            NextPieceId = nextPieceId;
            TotalMoves = totalMoves;
            _occupancy.Clear();
            _pieceIndex.Clear();

            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                _occupancy.Add(p.Key, p);
                _pieceIndex.Add(p.PieceId, p.Key);
            }

            Version++;
        }
    }
}
