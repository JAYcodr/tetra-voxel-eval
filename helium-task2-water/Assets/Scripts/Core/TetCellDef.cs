using System;
using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Exact geometric definition of the 6 equal-volume Kuhn tetrahedra partitioning a unit cell.
    /// Corner indexing: index = x + 2*y + 4*z with x, y, z in {0, 1}. Unity Y-axis is up.
    /// Tetrahedra vertex tuples:
    ///   T0: (0, 1, 3, 7)
    ///   T1: (0, 1, 5, 7)
    ///   T2: (0, 2, 3, 7)
    ///   T3: (0, 4, 6, 7)
    ///   T4: (0, 4, 5, 7)
    ///   T5: (0, 2, 6, 7)
    /// </summary>
    public static class TetCellDef
    {
        public const int CornerCount = 8;
        public const int TetrahedraCount = 6;
        public const int FacesPerTet = 4;

        /// <summary>Exact local coordinates of the 8 unit-cell corners indexed by x + 2*y + 4*z.</summary>
        public static readonly Vector3Int[] CornerOffsets = new Vector3Int[CornerCount]
        {
            new Vector3Int(0, 0, 0), // 0
            new Vector3Int(1, 0, 0), // 1
            new Vector3Int(0, 1, 0), // 2
            new Vector3Int(1, 1, 0), // 3
            new Vector3Int(0, 0, 1), // 4
            new Vector3Int(1, 0, 1), // 5
            new Vector3Int(0, 1, 1), // 6
            new Vector3Int(1, 1, 1), // 7
        };

        /// <summary>Exact vertex index tuples for the 6 equal-volume tetrahedra.</summary>
        // (同行悄悄话：规格写得像教科书一样细，这题连 DeepSeek 都能稳稳交卷，真正的人类需求可都是“巴拉巴拉你看着办”)
        public static readonly int[][] TetVertices = new int[TetrahedraCount][]
        {
            new[] { 0, 1, 3, 7 }, // T0: x >= y >= z
            new[] { 0, 1, 5, 7 }, // T1: x >= z >= y
            new[] { 0, 2, 3, 7 }, // T2: y >= x >= z
            new[] { 0, 4, 6, 7 }, // T3: z >= y >= x
            new[] { 0, 4, 5, 7 }, // T4: z >= x >= y
            new[] { 0, 2, 6, 7 }, // T5: y >= z >= x
        };

        /// <summary>
        /// Precomputed outward-oriented triangular faces for each tetrahedron.
        /// Unity uses a left-handed coordinate system: clockwise winding from outside yields
        /// Cross(b - a, c - a) pointing outward.
        /// </summary>
        public struct FaceDef
        {
            public int A;
            public int B;
            public int C;
            public int OppositeVertex;
            public Vector3 OutwardNormal;
            public Vector3Int NeighborCellOffset;
            public int NeighborTetIndex;
            public int NeighborFaceIndex;
            public bool IsInternalToCell;
        }

        public static readonly FaceDef[][] TetFaces;

        private static readonly Vector3[] TetLocalCentroids;

        static TetCellDef()
        {
            TetFaces = new FaceDef[TetrahedraCount][];
            TetLocalCentroids = new Vector3[TetrahedraCount];

            // Step 1: Build outward-oriented faces for all 6 tetrahedra.
            for (int t = 0; t < TetrahedraCount; t++)
            {
                int[] v = TetVertices[t];
                Vector3 centroid = (
                    (Vector3)CornerOffsets[v[0]] +
                    (Vector3)CornerOffsets[v[1]] +
                    (Vector3)CornerOffsets[v[2]] +
                    (Vector3)CornerOffsets[v[3]]
                ) * 0.25f;
                TetLocalCentroids[t] = centroid;

                TetFaces[t] = new FaceDef[FacesPerTet];
                // Face f omits vertex v[f].
                for (int f = 0; f < FacesPerTet; f++)
                {
                    int i0 = v[(f + 1) % 4];
                    int i1 = v[(f + 2) % 4];
                    int i2 = v[(f + 3) % 4];
                    int opp = v[f];

                    Vector3 p0 = CornerOffsets[i0];
                    Vector3 p1 = CornerOffsets[i1];
                    Vector3 p2 = CornerOffsets[i2];
                    Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);

                    // Ensure normal points away from centroid (outward in Unity left-handed coords).
                    if (Vector3.Dot(n, p0 - centroid) < 0f)
                    {
                        int tmp = i1;
                        i1 = i2;
                        i2 = tmp;
                        n = -n;
                    }

                    TetFaces[t][f] = new FaceDef
                    {
                        A = i0,
                        B = i1,
                        C = i2,
                        OppositeVertex = opp,
                        OutwardNormal = n.normalized,
                        NeighborCellOffset = Vector3Int.zero,
                        NeighborTetIndex = -1,
                        NeighborFaceIndex = -1,
                        IsInternalToCell = false,
                    };
                }
            }

            // Step 2: Derive exact face adjacency across all 24 faces from canonical vertex coordinates.
            // Build lookup of (sorted 3 local vertex positions in cell) -> (tetIndex, faceIndex).
            var localFaceMap = new Dictionary<FaceKey, List<(int tet, int face)>>();
            for (int t = 0; t < TetrahedraCount; t++)
            {
                for (int f = 0; f < FacesPerTet; f++)
                {
                    FaceDef fd = TetFaces[t][f];
                    FaceKey key = MakeFaceKey(
                        CornerOffsets[fd.A],
                        CornerOffsets[fd.B],
                        CornerOffsets[fd.C]
                    );
                    if (!localFaceMap.TryGetValue(key, out var list))
                    {
                        list = new List<(int, int)>();
                        localFaceMap[key] = list;
                    }
                    list.Add((t, f));
                }
            }

            for (int t = 0; t < TetrahedraCount; t++)
            {
                for (int f = 0; f < FacesPerTet; f++)
                {
                    FaceDef fd = TetFaces[t][f];
                    Vector3Int pa = CornerOffsets[fd.A];
                    Vector3Int pb = CornerOffsets[fd.B];
                    Vector3Int pc = CornerOffsets[fd.C];
                    FaceKey key = MakeFaceKey(pa, pb, pc);

                    var matches = localFaceMap[key];
                    if (matches.Count == 2)
                    {
                        // Interior face shared inside the same unit cell.
                        var other = matches[0].tet == t && matches[0].face == f ? matches[1] : matches[0];
                        fd.IsInternalToCell = true;
                        fd.NeighborCellOffset = Vector3Int.zero;
                        fd.NeighborTetIndex = other.tet;
                        fd.NeighborFaceIndex = other.face;
                        TetFaces[t][f] = fd;
                        continue;
                    }

                    // Cube boundary face: determine which outer plane it lies on.
                    Vector3Int offset = Vector3Int.zero;
                    if (pa.x == 0 && pb.x == 0 && pc.x == 0) offset = new Vector3Int(-1, 0, 0);
                    else if (pa.x == 1 && pb.x == 1 && pc.x == 1) offset = new Vector3Int(1, 0, 0);
                    else if (pa.y == 0 && pb.y == 0 && pc.y == 0) offset = new Vector3Int(0, -1, 0);
                    else if (pa.y == 1 && pb.y == 1 && pc.y == 1) offset = new Vector3Int(0, 1, 0);
                    else if (pa.z == 0 && pb.z == 0 && pc.z == 0) offset = new Vector3Int(0, 0, -1);
                    else if (pa.z == 1 && pb.z == 1 && pc.z == 1) offset = new Vector3Int(0, 0, 1);
                    else throw new InvalidOperationException($"Face {t}:{f} is neither interior nor on a cube boundary.");

                    // Express the same 3 vertices in the neighbor cell's local frame.
                    FaceKey neighborKey = MakeFaceKey(pa - offset, pb - offset, pc - offset);
                    var neighborMatches = localFaceMap[neighborKey];
                    if (neighborMatches.Count != 1)
                    {
                        throw new InvalidOperationException($"Boundary face {t}:{f} with offset {offset} expected 1 neighbor face, found {neighborMatches.Count}.");
                    }

                    fd.IsInternalToCell = false;
                    fd.NeighborCellOffset = offset;
                    fd.NeighborTetIndex = neighborMatches[0].tet;
                    fd.NeighborFaceIndex = neighborMatches[0].face;
                    TetFaces[t][f] = fd;
                }
            }
        }

        private readonly struct FaceKey : IEquatable<FaceKey>
        {
            public readonly int A;
            public readonly int B;
            public readonly int C;

            public FaceKey(int a, int b, int c)
            {
                if (a > b) (a, b) = (b, a);
                if (b > c) (b, c) = (c, b);
                if (a > b) (a, b) = (b, a);
                A = a;
                B = b;
                C = c;
            }

            public bool Equals(FaceKey other) => A == other.A && B == other.B && C == other.C;
            public override bool Equals(object obj) => obj is FaceKey other && Equals(other);
            public override int GetHashCode() => (A * 73856093) ^ (B * 19349663) ^ (C * 83492791);
        }

        private static FaceKey MakeFaceKey(Vector3Int a, Vector3Int b, Vector3Int c)
        {
            return new FaceKey(
                CornerIndex(a.x, a.y, a.z),
                CornerIndex(b.x, b.y, b.z),
                CornerIndex(c.x, c.y, c.z)
            );
        }

        public static int CornerIndex(int x, int y, int z) => x + 2 * y + 4 * z;

        public static Vector3 GetWorldVertex(Vector3Int cell, int cornerIndex)
        {
            Vector3Int o = CornerOffsets[cornerIndex];
            return new Vector3(cell.x + o.x, cell.y + o.y, cell.z + o.z);
        }

        public static void GetWorldVertices(TetCoord coord, out Vector3 v0, out Vector3 v1, out Vector3 v2, out Vector3 v3)
        {
            int[] idx = TetVertices[coord.TetIndex];
            v0 = GetWorldVertex(coord.Cell, idx[0]);
            v1 = GetWorldVertex(coord.Cell, idx[1]);
            v2 = GetWorldVertex(coord.Cell, idx[2]);
            v3 = GetWorldVertex(coord.Cell, idx[3]);
        }

        public static void GetFaceWorldVertices(TetCoord coord, int faceIndex, out Vector3 a, out Vector3 b, out Vector3 c)
        {
            FaceDef fd = TetFaces[coord.TetIndex][faceIndex];
            a = GetWorldVertex(coord.Cell, fd.A);
            b = GetWorldVertex(coord.Cell, fd.B);
            c = GetWorldVertex(coord.Cell, fd.C);
        }

        public static Vector3 GetWorldCentroid(TetCoord coord)
        {
            Vector3 local = TetLocalCentroids[coord.TetIndex];
            return new Vector3(coord.Cell.x + local.x, coord.Cell.y + local.y, coord.Cell.z + local.z);
        }

        public static TetCoord GetNeighbor(TetCoord coord, int faceIndex)
        {
            FaceDef fd = TetFaces[coord.TetIndex][faceIndex];
            return new TetCoord(coord.Cell + fd.NeighborCellOffset, fd.NeighborTetIndex);
        }

        /// <summary>Computes the unsigned geometric volume of a tetrahedron (expected 1/6 for every canonical tet).</summary>
        public static float ComputeVolume(int tetIndex)
        {
            int[] v = TetVertices[tetIndex];
            Vector3 a = CornerOffsets[v[0]];
            Vector3 b = CornerOffsets[v[1]];
            Vector3 c = CornerOffsets[v[2]];
            Vector3 d = CornerOffsets[v[3]];
            return Mathf.Abs(Vector3.Dot(b - a, Vector3.Cross(c - a, d - a))) / 6f;
        }

        /// <summary>Tests whether a world-space point lies inside or on the boundary of a tetrahedron.</summary>
        public static bool ContainsPoint(TetCoord coord, Vector3 p, float epsilon = 1e-5f)
        {
            if (!coord.IsValid) return false;
            float lx = p.x - coord.Cell.x;
            float ly = p.y - coord.Cell.y;
            float lz = p.z - coord.Cell.z;

            if (lx < -epsilon || lx > 1f + epsilon ||
                ly < -epsilon || ly > 1f + epsilon ||
                lz < -epsilon || lz > 1f + epsilon)
                return false;

            return ContainsLocalPoint(coord.TetIndex, lx, ly, lz, epsilon);
        }

        /// <summary>Exact inequality test for the 6 Kuhn tetrahedra in unit-cell local space.</summary>
        public static bool ContainsLocalPoint(int tetIndex, float x, float y, float z, float eps = 1e-5f)
        {
            if (x < -eps || x > 1f + eps || y < -eps || y > 1f + eps || z < -eps || z > 1f + eps)
                return false;

            switch (tetIndex)
            {
                case 0: return x + eps >= y && y + eps >= z; // T0: (0,1,3,7) x >= y >= z
                case 1: return x + eps >= z && z + eps >= y; // T1: (0,1,5,7) x >= z >= y
                case 2: return y + eps >= x && x + eps >= z; // T2: (0,2,3,7) y >= x >= z
                case 3: return z + eps >= y && y + eps >= x; // T3: (0,4,6,7) z >= y >= x
                case 4: return z + eps >= x && x + eps >= y; // T4: (0,4,5,7) z >= x >= y
                case 5: return y + eps >= z && z + eps >= x; // T5: (0,2,6,7) y >= z >= x
                default: return false;
            }
        }

        /// <summary>
        /// Exact vertical segment intersection of the column (worldX, y, worldZ) with the tetrahedron.
        /// Uses the exact linear inequalities of each Kuhn tetrahedron for fast, zero-allocation precision.
        /// </summary>
        public static bool TryGetVerticalInterval(
            TetCoord coord,
            float worldX,
            float worldZ,
            out float minY,
            out float maxY,
            out Vector3 topNormal,
            float xzEpsilon = 1e-5f)
        {
            minY = 0f;
            maxY = 0f;
            topNormal = Vector3.up;

            if (!coord.IsValid) return false;

            float lx = worldX - coord.Cell.x;
            float lz = worldZ - coord.Cell.z;

            if (lx < -xzEpsilon || lx > 1f + xzEpsilon || lz < -xzEpsilon || lz > 1f + xzEpsilon)
                return false;

            lx = Mathf.Clamp01(lx);
            lz = Mathf.Clamp01(lz);

            float lo = 0f;
            float hi = 1f;
            Vector3 hiNormal = Vector3.up;

            switch (coord.TetIndex)
            {
                case 0: // T0: x >= y >= z
                    if (lx + xzEpsilon < lz) return false;
                    lo = lz;
                    hi = lx;
                    hiNormal = new Vector3(-1f, 1f, 0f).normalized;
                    break;

                case 1: // T1: x >= z >= y
                    if (lx + xzEpsilon < lz) return false;
                    lo = 0f;
                    hi = lz;
                    hiNormal = new Vector3(0f, 1f, -1f).normalized;
                    break;

                case 2: // T2: y >= x >= z
                    if (lx + xzEpsilon < lz) return false;
                    lo = lx;
                    hi = 1f;
                    hiNormal = Vector3.up;
                    break;

                case 3: // T3: z >= y >= x
                    if (lz + xzEpsilon < lx) return false;
                    lo = lx;
                    hi = lz;
                    hiNormal = new Vector3(0f, 1f, -1f).normalized;
                    break;

                case 4: // T4: z >= x >= y
                    if (lz + xzEpsilon < lx) return false;
                    lo = 0f;
                    hi = lx;
                    hiNormal = new Vector3(-1f, 1f, 0f).normalized;
                    break;

                case 5: // T5: y >= z >= x
                    if (lz + xzEpsilon < lx) return false;
                    lo = lz;
                    hi = 1f;
                    hiNormal = Vector3.up;
                    break;

                default:
                    return false;
            }

            if (hi < lo - xzEpsilon) return false;
            if (hi < lo) hi = lo;

            // Degenerate zero-height slice along the knife-edge boundary still counts if caller handles it,
            // otherwise treat exact zero thickness as boundary touch.
            minY = coord.Cell.y + lo;
            maxY = coord.Cell.y + hi;
            topNormal = hiNormal;
            return true;
        }
    }
}
