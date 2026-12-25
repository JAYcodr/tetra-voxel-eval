using System;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Independent occupancy address: (Unit Grid Cell, Tetrahedron Index 0..5).
    /// Unit grid cells are indexing containers only; the minimum occupancy unit is a single tetrahedron.
    /// </summary>
    [Serializable]
    public struct TetraCoord : IEquatable<TetraCoord>
    {
        public Vector3Int Cell;
        public byte TetraIndex;

        public TetraCoord(Vector3Int cell, byte tetraIndex)
        {
            if (tetraIndex >= TetraGridTopology.TetrasPerCell)
            {
                throw new ArgumentOutOfRangeException(nameof(tetraIndex), $"TetraIndex must be in [0, 5], got {tetraIndex}.");
            }

            Cell = cell;
            TetraIndex = tetraIndex;
        }

        public TetraCoord(int cx, int cy, int cz, byte tetraIndex)
            : this(new Vector3Int(cx, cy, cz), tetraIndex)
        {
        }

        public bool Equals(TetraCoord other)
        {
            return Cell.Equals(other.Cell) && TetraIndex == other.TetraIndex;
        }

        public override bool Equals(object obj)
        {
            return obj is TetraCoord other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Cell.x;
                hash = (hash * 397) ^ Cell.y;
                hash = (hash * 397) ^ Cell.z;
                hash = (hash * 397) ^ TetraIndex;
                return hash;
            }
        }

        public static bool operator ==(TetraCoord left, TetraCoord right) => left.Equals(right);
        public static bool operator !=(TetraCoord left, TetraCoord right) => !left.Equals(right);

        public override string ToString() => $"({Cell.x},{Cell.y},{Cell.z}:T{TetraIndex})";
    }
}
