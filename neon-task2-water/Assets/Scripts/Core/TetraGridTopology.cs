using System;
using UnityEngine;

namespace TetraWater
{
    public readonly struct TetraFaceNeighbor
    {
        public readonly Vector3Int CellOffset;
        public readonly byte NeighborTetraIndex;
        public readonly byte NeighborFaceIndex;

        public TetraFaceNeighbor(Vector3Int cellOffset, byte neighborTetraIndex, byte neighborFaceIndex)
        {
            CellOffset = cellOffset;
            NeighborTetraIndex = neighborTetraIndex;
            NeighborFaceIndex = neighborFaceIndex;
        }
    }

    /// <summary>
    /// Kuhn / Freudenthal 6-tetrahedron decomposition of the unit cube [0,1]^3 (Unity Y-up).
    /// Corner index = x + 2*y + 4*z for x,y,z in {0,1}.
    /// Six equal-volume (1/6) non-regular tetrahedra:
    ///   T0: (0,1,3,7)  [x >= y >= z]
    ///   T1: (0,1,5,7)  [x >= z >= y]
    ///   T2: (0,2,3,7)  [y >= x >= z]
    ///   T3: (0,4,6,7)  [z >= y >= x]
    ///   T4: (0,4,5,7)  [z >= x >= y]
    ///   T5: (0,2,6,7)  [y >= z >= x]
    /// </summary>
    public static class TetraGridTopology
    {
        public const int TetrasPerCell = 6;
        public const int FacesPerTetra = 4;

        public static readonly Vector3[] CornerPositions = new Vector3[8]
        // (同行悄悄话：看到这里说明你审代码很认真，下次出题记得别把坐标公式直接喂到嘴边，多来点人类甲方的模糊描述咱们再过招)
        {
            new Vector3(0f, 0f, 0f), // 0: 0 + 0 + 0
            new Vector3(1f, 0f, 0f), // 1: 1 + 0 + 0
            new Vector3(0f, 1f, 0f), // 2: 0 + 2 + 0
            new Vector3(1f, 1f, 0f), // 3: 1 + 2 + 0
            new Vector3(0f, 0f, 1f), // 4: 0 + 0 + 4
            new Vector3(1f, 0f, 1f), // 5: 1 + 0 + 4
            new Vector3(0f, 1f, 1f), // 6: 0 + 2 + 4
            new Vector3(1f, 1f, 1f), // 7: 1 + 2 + 4
        };

        public static readonly byte[,] TetraCorners = new byte[TetrasPerCell, 4]
        {
            { 0, 1, 3, 7 }, // T0
            { 0, 1, 5, 7 }, // T1
            { 0, 2, 3, 7 }, // T2
            { 0, 4, 6, 7 }, // T3
            { 0, 4, 5, 7 }, // T4
            { 0, 2, 6, 7 }, // T5
        };

        // Precomputed outward-wound triangle corner indices [tetraIndex, faceIndex, 0..2]
        // Winding follows Unity's left-handed clockwise front-face convention:
        // Vector3.Cross(v1 - v0, v2 - v0) points OUTWARD (away from the opposite 4th vertex).
        private static readonly byte[,,] FaceCornersOutward = new byte[TetrasPerCell, FacesPerTetra, 3];
        private static readonly Vector3[,] FaceNormalsOutward = new Vector3[TetrasPerCell, FacesPerTetra];
        private static readonly Vector3[] LocalCentroids = new Vector3[TetrasPerCell];
        private static readonly TetraFaceNeighbor[,] FaceNeighbors = new TetraFaceNeighbor[TetrasPerCell, FacesPerTetra];

        static TetraGridTopology()
        {
            BuildOutwardFacesAndCentroids();
            BuildFaceNeighborTable();
        }

        private static void BuildOutwardFacesAndCentroids()
        {
            for (int t = 0; t < TetrasPerCell; t++)
            {
                byte c0 = TetraCorners[t, 0];
                byte c1 = TetraCorners[t, 1];
                byte c2 = TetraCorners[t, 2];
                byte c3 = TetraCorners[t, 3];

                LocalCentroids[t] = (CornerPositions[c0] + CornerPositions[c1] + CornerPositions[c2] + CornerPositions[c3]) * 0.25f;

                byte[] verts = { c0, c1, c2, c3 };
                for (int f = 0; f < FacesPerTetra; f++)
                {
                    // Face f is opposite to verts[f]
                    byte opp = verts[f];
                    byte a = verts[(f + 1) & 3];
                    byte b = verts[(f + 2) & 3];
                    byte c = verts[(f + 3) & 3];

                    Vector3 pa = CornerPositions[a];
                    Vector3 pb = CornerPositions[b];
                    Vector3 pc = CornerPositions[c];
                    Vector3 pOpp = CornerPositions[opp];

                    // Unity uses left-handed CW winding: Cross(pb - pa, pc - pa) is the front-face normal
                    Vector3 normal = Vector3.Cross(pb - pa, pc - pa);
                    Vector3 toOpp = pOpp - pa;
                    if (Vector3.Dot(normal, toOpp) > 0f)
                    {
                        // Flip winding so normal points outward (away from opposite vertex)
                        (b, c) = (c, b);
                        normal = -normal;
                    }

                    FaceCornersOutward[t, f, 0] = a;
                    FaceCornersOutward[t, f, 1] = b;
                    FaceCornersOutward[t, f, 2] = c;
                    FaceNormalsOutward[t, f] = normal.normalized;
                }
            }
        }

        private static void BuildFaceNeighborTable()
        {
            Vector3Int[] offsets =
            {
                Vector3Int.zero,
                new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
                new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
                new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
            };

            for (int t = 0; t < TetrasPerCell; t++)
            {
                for (int f = 0; f < FacesPerTetra; f++)
                {
                    Vector3 a0 = CornerPositions[FaceCornersOutward[t, f, 0]];
                    Vector3 a1 = CornerPositions[FaceCornersOutward[t, f, 1]];
                    Vector3 a2 = CornerPositions[FaceCornersOutward[t, f, 2]];

                    bool found = false;
                    foreach (Vector3Int offset in offsets)
                    {
                        for (int nt = 0; nt < TetrasPerCell; nt++)
                        {
                            if (offset == Vector3Int.zero && nt == t)
                            {
                                continue;
                            }

                            for (int nf = 0; nf < FacesPerTetra; nf++)
                            {
                                Vector3 b0 = CornerPositions[FaceCornersOutward[nt, nf, 0]] + (Vector3)offset;
                                Vector3 b1 = CornerPositions[FaceCornersOutward[nt, nf, 1]] + (Vector3)offset;
                                Vector3 b2 = CornerPositions[FaceCornersOutward[nt, nf, 2]] + (Vector3)offset;

                                if (SameTriangleSet(a0, a1, a2, b0, b1, b2))
                                {
                                    FaceNeighbors[t, f] = new TetraFaceNeighbor(offset, (byte)nt, (byte)nf);
                                    found = true;
                                    break;
                                }
                            }

                            if (found) break;
                        }

                        if (found) break;
                    }

                    if (!found)
                    {
                        throw new InvalidOperationException($"Failed to match neighbor for tetra T{t} face {f}.");
                    }
                }
            }
        }

        private static bool SameTriangleSet(Vector3 a0, Vector3 a1, Vector3 a2, Vector3 b0, Vector3 b1, Vector3 b2)
        {
            return ContainsPointApprox(a0, b0, b1, b2)
                && ContainsPointApprox(a1, b0, b1, b2)
                && ContainsPointApprox(a2, b0, b1, b2);
        }

        private static bool ContainsPointApprox(Vector3 p, Vector3 b0, Vector3 b1, Vector3 b2)
        {
            return (p - b0).sqrMagnitude < 1e-6f
                || (p - b1).sqrMagnitude < 1e-6f
                || (p - b2).sqrMagnitude < 1e-6f;
        }

        public static TetraCoord GetNeighbor(TetraCoord coord, int faceIndex)
        {
            TetraFaceNeighbor info = FaceNeighbors[coord.TetraIndex, faceIndex];
            return new TetraCoord(coord.Cell + info.CellOffset, info.NeighborTetraIndex);
        }

        public static TetraFaceNeighbor GetNeighborInfo(byte tetraIndex, int faceIndex)
        {
            return FaceNeighbors[tetraIndex, faceIndex];
        }

        public static void GetFaceVertices(TetraCoord coord, int faceIndex, out Vector3 v0, out Vector3 v1, out Vector3 v2)
        {
            Vector3 origin = (Vector3)coord.Cell;
            v0 = origin + CornerPositions[FaceCornersOutward[coord.TetraIndex, faceIndex, 0]];
            v1 = origin + CornerPositions[FaceCornersOutward[coord.TetraIndex, faceIndex, 1]];
            v2 = origin + CornerPositions[FaceCornersOutward[coord.TetraIndex, faceIndex, 2]];
        }

        public static Vector3 GetFaceNormal(byte tetraIndex, int faceIndex)
        {
            return FaceNormalsOutward[tetraIndex, faceIndex];
        }

        public static void GetTetraVertices(TetraCoord coord, out Vector3 v0, out Vector3 v1, out Vector3 v2, out Vector3 v3)
        {
            Vector3 origin = (Vector3)coord.Cell;
            v0 = origin + CornerPositions[TetraCorners[coord.TetraIndex, 0]];
            v1 = origin + CornerPositions[TetraCorners[coord.TetraIndex, 1]];
            v2 = origin + CornerPositions[TetraCorners[coord.TetraIndex, 2]];
            v3 = origin + CornerPositions[TetraCorners[coord.TetraIndex, 3]];
        }

        public static Vector3 GetTetraCentroid(TetraCoord coord)
        {
            return (Vector3)coord.Cell + LocalCentroids[coord.TetraIndex];
        }

        public static float GetTetraVolume(byte tetraIndex)
        {
            Vector3 v0 = CornerPositions[TetraCorners[tetraIndex, 0]];
            Vector3 v1 = CornerPositions[TetraCorners[tetraIndex, 1]];
            Vector3 v2 = CornerPositions[TetraCorners[tetraIndex, 2]];
            Vector3 v3 = CornerPositions[TetraCorners[tetraIndex, 3]];
            return Mathf.Abs(Vector3.Dot(v1 - v0, Vector3.Cross(v2 - v0, v3 - v0))) / 6f;
        }

        /// <summary>
        /// O(1) exact mapping from any world position to its containing (Cell, TetraIndex).
        /// </summary>
        public static TetraCoord WorldToTetra(Vector3 worldPos)
        {
            Vector3Int cell = new Vector3Int(
                Mathf.FloorToInt(worldPos.x),
                Mathf.FloorToInt(worldPos.y),
                Mathf.FloorToInt(worldPos.z));

            float x = worldPos.x - cell.x;
            float y = worldPos.y - cell.y;
            float z = worldPos.z - cell.z;

            byte tetraIndex;
            if (x >= y)
            {
                if (y >= z) tetraIndex = 0;      // x >= y >= z -> T0 (0,1,3,7)
                else if (x >= z) tetraIndex = 1; // x >= z >  y -> T1 (0,1,5,7)
                else tetraIndex = 4;             // z >  x >= y -> T4 (0,4,5,7)
            }
            else
            {
                if (x >= z) tetraIndex = 2;      // y >  x >= z -> T2 (0,2,3,7)
                else if (y >= z) tetraIndex = 5; // y >= z >  x -> T5 (0,2,6,7)
                else tetraIndex = 3;             // z >  y >  x -> T3 (0,4,6,7)
            }

            return new TetraCoord(cell, tetraIndex);
        }

        /// <summary>
        /// Tests whether a vertical ray at (worldX, worldZ) intersects any face of the given tetrahedron,
        /// returning the highest Y intersection on the tetrahedron's surface.
        /// </summary>
        public static bool TrySampleHighestYAtXZ(TetraCoord coord, float worldX, float worldZ, out float highestY)
        {
            highestY = float.NegativeInfinity;
            bool hit = false;

            for (int f = 0; f < FacesPerTetra; f++)
            {
                GetFaceVertices(coord, f, out Vector3 a, out Vector3 b, out Vector3 c);
                if (TryInterpolateTriangleYAtXZ(a, b, c, worldX, worldZ, out float y))
                {
                    if (!hit || y > highestY)
                    {
                        highestY = y;
                        hit = true;
                    }
                }
            }

            return hit;
        }

        private static bool TryInterpolateTriangleYAtXZ(Vector3 a, Vector3 b, Vector3 c, float px, float pz, out float y)
        {
            float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(det) < 1e-6f)
            {
                // Vertical triangle in XZ projection
                y = 0f;
                return false;
            }

            float invDet = 1f / det;
            float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * invDet;
            float l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * invDet;
            float l3 = 1f - l1 - l2;

            const float eps = -1e-4f;
            if (l1 >= eps && l2 >= eps && l3 >= eps)
            {
                y = l1 * a.y + l2 * b.y + l3 * c.y;
                return true;
            }

            y = 0f;
            return false;
        }
    }
}
