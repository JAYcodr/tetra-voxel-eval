using System;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Unique address of a single tetrahedron inside the unit grid.
    /// The unit grid cell (Cell) is strictly for indexing; the minimum occupancy unit is (Cell, TetIndex).
    /// </summary>
    [Serializable]
    public struct TetCoord : IEquatable<TetCoord>, IComparable<TetCoord>
    {
        public Vector3Int Cell;
        public int TetIndex;

        public TetCoord(int x, int y, int z, int tetIndex)
        {
            Cell = new Vector3Int(x, y, z);
            TetIndex = tetIndex;
        }

        public TetCoord(Vector3Int cell, int tetIndex)
        {
            Cell = cell;
            TetIndex = tetIndex;
        }

        public bool IsValid => TetIndex >= 0 && TetIndex < TetCellDef.TetrahedraCount;

        public bool Equals(TetCoord other)
        {
            return Cell.x == other.Cell.x
                   && Cell.y == other.Cell.y
                   && Cell.z == other.Cell.z
                   && TetIndex == other.TetIndex;
        }

        public override bool Equals(object obj)
        {
            return obj is TetCoord other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Cell.x;
                hash = (hash * 397) ^ Cell.y;
                hash = (hash * 397) ^ Cell.z;
                hash = (hash * 397) ^ TetIndex;
                return hash;
            }
        }

        public int CompareTo(TetCoord other)
        {
            int c = Cell.x.CompareTo(other.Cell.x);
            if (c != 0) return c;
            c = Cell.y.CompareTo(other.Cell.y);
            if (c != 0) return c;
            c = Cell.z.CompareTo(other.Cell.z);
            if (c != 0) return c;
            return TetIndex.CompareTo(other.TetIndex);
        }

        public static bool operator ==(TetCoord a, TetCoord b) => a.Equals(b);
        public static bool operator !=(TetCoord a, TetCoord b) => !a.Equals(b);

        public override string ToString()
        {
            return $"({Cell.x},{Cell.y},{Cell.z}:T{TetIndex})";
        }
    }
}
