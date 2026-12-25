using System;
using UnityEngine;

namespace HeliumTetraSand.Core
{
    public enum TetraMaterial : byte
    {
        Rock = 1,
        Support = 2,
        Sand = 3
    }

    [Serializable]
    public readonly struct TetraKey : IEquatable<TetraKey>, IComparable<TetraKey>
    {
        public readonly Vector3Int Cell;
        public readonly int TetraId;

        public TetraKey(Vector3Int cell, int tetraId)
        {
            if (tetraId < 0 || tetraId >= TetrahedronGeometry.TetraCount)
                throw new ArgumentOutOfRangeException(nameof(tetraId), tetraId, "TetraId must be in [0, 5].");

            Cell = cell;
            TetraId = tetraId;
        }

        public TetraKey(int x, int y, int z, int tetraId)
            : this(new Vector3Int(x, y, z), tetraId)
        {
        }

        public bool Equals(TetraKey other)
        {
            return Cell.Equals(other.Cell) && TetraId == other.TetraId;
        }

        public override bool Equals(object obj)
        {
            return obj is TetraKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + Cell.x;
                hash = hash * 31 + Cell.y;
                hash = hash * 31 + Cell.z;
                hash = hash * 31 + TetraId;
                return hash;
            }
        }

        public int CompareTo(TetraKey other)
        {
            int c = Cell.x.CompareTo(other.Cell.x);
            if (c != 0) return c;
            c = Cell.y.CompareTo(other.Cell.y);
            if (c != 0) return c;
            c = Cell.z.CompareTo(other.Cell.z);
            if (c != 0) return c;
            return TetraId.CompareTo(other.TetraId);
        }

        public static int CompareUpdateOrder(TetraKey a, TetraKey b)
        {
            // Strict bottom-to-top deterministic order:
            // 1. Cell.y ascending
            // 2. Vertical rank within the cell ascending (T1/T4 -> T0/T3 -> T2/T5)
            // 3. Cell.z ascending, Cell.x ascending, TetraId ascending
            int c = a.Cell.y.CompareTo(b.Cell.y);
            if (c != 0) return c;
            c = TetrahedronGeometry.GetVerticalRank(a.TetraId)
                .CompareTo(TetrahedronGeometry.GetVerticalRank(b.TetraId));
            if (c != 0) return c;
            c = a.Cell.z.CompareTo(b.Cell.z);
            if (c != 0) return c;
            c = a.Cell.x.CompareTo(b.Cell.x);
            if (c != 0) return c;
            return a.TetraId.CompareTo(b.TetraId);
        }

        public static bool operator ==(TetraKey left, TetraKey right) => left.Equals(right);
        public static bool operator !=(TetraKey left, TetraKey right) => !left.Equals(right);

        public override string ToString()
        {
            return $"({Cell.x},{Cell.y},{Cell.z};T{TetraId})";
        }
    }

    public readonly struct TetraRelativeOffset : IEquatable<TetraRelativeOffset>
    {
        public readonly Vector3Int CellOffset;
        public readonly int TetraId;

        public TetraRelativeOffset(Vector3Int cellOffset, int tetraId)
        {
            CellOffset = cellOffset;
            TetraId = tetraId;
        }

        public bool Equals(TetraRelativeOffset other)
        {
            return CellOffset.Equals(other.CellOffset) && TetraId == other.TetraId;
        }

        public override bool Equals(object obj)
        {
            return obj is TetraRelativeOffset other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (CellOffset.GetHashCode() * 397) ^ TetraId;
            }
        }

        public override string ToString()
        {
            return $"d({CellOffset.x},{CellOffset.y},{CellOffset.z};T{TetraId})";
        }
    }

    public readonly struct TetraPiece
    {
        public readonly int PieceId;
        public readonly TetraKey Key;
        public readonly TetraMaterial Material;

        public TetraPiece(int pieceId, TetraKey key, TetraMaterial material)
        {
            PieceId = pieceId;
            Key = key;
            Material = material;
        }

        public TetraPiece WithKey(TetraKey newKey)
        {
            return new TetraPiece(PieceId, newKey, Material);
        }

        public override string ToString()
        {
            return $"#{PieceId} {Material}@{Key}";
        }
    }

    public readonly struct TetraMoveRecord
    {
        public readonly int Tick;
        public readonly int PieceId;
        public readonly TetraKey From;
        public readonly TetraKey To;

        public TetraMoveRecord(int tick, int pieceId, TetraKey from, TetraKey to)
        {
            Tick = tick;
            PieceId = pieceId;
            From = from;
            To = to;
        }

        public override string ToString()
        {
            return $"[t={Tick}] #{PieceId}: {From} -> {To}";
        }
    }

    public struct TetraInvariantReport
    {
        public bool IsValid;
        public string Error;
        public int RockCount;
        public int SupportCount;
        public int SandCount;
        public int TotalCount;
    }
}
