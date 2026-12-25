using System;
using System.Collections.Generic;
using UnityEngine;

namespace TetraSand.Core
{
    /// <summary>
    /// Unique occupancy address of a single tetrahedron: (unit cell coordinate, tetrahedron index 0..5).
    /// Whole cells are used strictly for spatial indexing and never as occupancy units.
    /// </summary>
    public readonly struct TetraKey : IEquatable<TetraKey>, IComparable<TetraKey>
    {
        public readonly Vector3Int Cell;
        public readonly int TetraIndex;

        public TetraKey(Vector3Int cell, int tetraIndex)
        {
            if (tetraIndex < 0 || tetraIndex >= TetraGeometry.TetraPerCell)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tetraIndex),
                    tetraIndex,
                    $"TetraIndex must be in [0, {TetraGeometry.TetraPerCell - 1}].");
            }

            Cell = cell;
            TetraIndex = tetraIndex;
        }

        public TetraKey(int x, int y, int z, int tetraIndex)
            : this(new Vector3Int(x, y, z), tetraIndex)
        {
        }

        /// <summary>
        /// The key one unit cell below along Unity's Y-up axis, preserving the exact TetraIndex.
        /// </summary>
        public TetraKey Below => new TetraKey(new Vector3Int(Cell.x, Cell.y - 1, Cell.z), TetraIndex);

        public TetraKey Offset(Vector3Int deltaCell, int targetTetraIndex)
        {
            return new TetraKey(Cell + deltaCell, targetTetraIndex);
        }

        public bool Equals(TetraKey other)
        {
            return Cell.Equals(other.Cell) && TetraIndex == other.TetraIndex;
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
                hash = hash * 31 + TetraIndex;
                return hash;
            }
        }

        public int CompareTo(TetraKey other)
        {
            int cmp = Cell.x.CompareTo(other.Cell.x);
            if (cmp != 0) return cmp;
            cmp = Cell.y.CompareTo(other.Cell.y);
            if (cmp != 0) return cmp;
            cmp = Cell.z.CompareTo(other.Cell.z);
            if (cmp != 0) return cmp;
            return TetraIndex.CompareTo(other.TetraIndex);
        }

        public static bool operator ==(TetraKey left, TetraKey right) => left.Equals(right);
        public static bool operator !=(TetraKey left, TetraKey right) => !left.Equals(right);

        public override string ToString() => $"({Cell.x},{Cell.y},{Cell.z}):T{TetraIndex}";

        /// <summary>
        /// Strict total order for deterministic bottom-to-top sand simulation:
        /// lower Cell.y first, then lower vertical layer rank within the cell (T1/T4 -> T0/T3 -> T2/T5),
        /// then Cell.x, Cell.z, and TetraIndex.
        /// </summary>
        public static readonly IComparer<TetraKey> BottomToTopComparer = new BottomToTopKeyComparer();

        private sealed class BottomToTopKeyComparer : IComparer<TetraKey>
        {
            public int Compare(TetraKey a, TetraKey b)
            {
                int cmp = a.Cell.y.CompareTo(b.Cell.y);
                if (cmp != 0) return cmp;

                cmp = TetraGeometry.GetVerticalRank(a.TetraIndex)
                    .CompareTo(TetraGeometry.GetVerticalRank(b.TetraIndex));
                if (cmp != 0) return cmp;

                cmp = a.Cell.x.CompareTo(b.Cell.x);
                if (cmp != 0) return cmp;

                cmp = a.Cell.z.CompareTo(b.Cell.z);
                if (cmp != 0) return cmp;

                return a.TetraIndex.CompareTo(b.TetraIndex);
            }
        }
    }
}
