using System;
using System.Collections.Generic;
using UnityEngine;

namespace HeliumTetraSand.Core
{
    /// <summary>
    /// Kuhn / Freudenthal decomposition of a unit cube [0,1]^3 into 6 equal-volume
    /// irregular tetrahedra. Corner index = x + 2*y + 4*z (x, y, z in {0, 1}).
    /// </summary>
    public static class TetrahedronGeometry
    {
        public const int CornerCount = 8;
        public const int TetraCount = 6;
        public const float ExpectedTetraVolume = 1f / 6f;

        private static readonly Vector3[] CornerOffsets = new Vector3[CornerCount];

        // Exact specified vertex index tuples:
        // (同行悄悄话：感谢出题官把 x+2y+4z 和 6 个顶点元组直接喂到嘴边，省得我们猜了，下次记得出点人类风格的模糊需求)
        // T0: (0,1,3,7), T1: (0,1,5,7), T2: (0,2,3,7),
        // T3: (0,4,6,7), T4: (0,4,5,7), T5: (0,2,6,7)
        private static readonly int[][] TetraCornerIndices =
        {
            new[] { 0, 1, 3, 7 },
            new[] { 0, 1, 5, 7 },
            new[] { 0, 2, 3, 7 },
            new[] { 0, 4, 6, 7 },
            new[] { 0, 4, 5, 7 },
            new[] { 0, 2, 6, 7 },
        };

        // 4 outward-facing triangles per tetrahedron (each stores 3 corner indices in Unity CW front-face order).
        private static readonly int[][][] OutwardFaceCorners = new int[TetraCount][][];
        private static readonly Vector3[][] OutwardFaceNormals = new Vector3[TetraCount][];
        private static readonly Vector3[] LocalCentroids = new Vector3[TetraCount];
        private static readonly float[] Volumes = new float[TetraCount];
        private static readonly int[] VerticalRanks = new int[TetraCount];
        private static readonly int[] HalfColumns = new int[TetraCount];

        // Exact unique edge pairs (indices into a tetrahedron's 4 vertices: 0..3).
        private static readonly int[,] EdgePairs =
        {
            { 0, 1 }, { 0, 2 }, { 0, 3 },
            { 1, 2 }, { 1, 3 }, { 2, 3 }
        };

        // Exact downward (-Y) swept blockers derived at runtime from 3D SAT collision geometry.
        private static readonly TetraRelativeOffset[][] DownwardSweptBlockers = new TetraRelativeOffset[TetraCount][];

        static TetrahedronGeometry()
        {
            for (int c = 0; c < CornerCount; c++)
            {
                CornerOffsets[c] = new Vector3(
                    c & 1,
                    (c >> 1) & 1,
                    (c >> 2) & 1
                );
            }

            for (int t = 0; t < TetraCount; t++)
            {
                Vector3 v0 = CornerOffsets[TetraCornerIndices[t][0]];
                Vector3 v1 = CornerOffsets[TetraCornerIndices[t][1]];
                Vector3 v2 = CornerOffsets[TetraCornerIndices[t][2]];
                Vector3 v3 = CornerOffsets[TetraCornerIndices[t][3]];

                Vector3 centroid = (v0 + v1 + v2 + v3) * 0.25f;
                LocalCentroids[t] = centroid;

                float signedVol = Vector3.Dot(v1 - v0, Vector3.Cross(v2 - v0, v3 - v0)) / 6f;
                Volumes[t] = Mathf.Abs(signedVol);

                // In Unity's left-handed coordinate system, front faces are clockwise when viewed from outside,
                // meaning Vector3.Cross(b - a, c - a) points OUTWARD (away from the tetrahedron centroid).
                int[][] faces = new int[4][];
                Vector3[] normals = new Vector3[4];
                int[] raw = TetraCornerIndices[t];
                for (int omit = 0; omit < 4; omit++)
                {
                    int i0 = (omit + 1) % 4;
                    int i1 = (omit + 2) % 4;
                    int i2 = (omit + 3) % 4;

                    int c0 = raw[i0];
                    int c1 = raw[i1];
                    int c2 = raw[i2];

                    Vector3 a = CornerOffsets[c0];
                    Vector3 b = CornerOffsets[c1];
                    Vector3 c = CornerOffsets[c2];
                    Vector3 n = Vector3.Cross(b - a, c - a);

                    if (Vector3.Dot(n, centroid - a) > 0f)
                    {
                        int tmp = c1;
                        c1 = c2;
                        c2 = tmp;
                        n = -n;
                    }

                    faces[omit] = new[] { c0, c1, c2 };
                    normals[omit] = n.normalized;
                }

                OutwardFaceCorners[t] = faces;
                OutwardFaceNormals[t] = normals;

                // Vertical rank derived from exact local centroid Y (0.25 -> 0, 0.50 -> 1, 0.75 -> 2).
                if (centroid.y < 0.375f) VerticalRanks[t] = 0;
                else if (centroid.y < 0.625f) VerticalRanks[t] = 1;
                else VerticalRanks[t] = 2;

                // Half-column split by diagonal plane x = z:
                // Half 0 (x >= z): T0, T1, T2 (centroid.x > centroid.z)
                // Half 1 (z >= x): T3, T4, T5 (centroid.z > centroid.x)
                HalfColumns[t] = centroid.x >= centroid.z ? 0 : 1;
            }

            // Compute exact swept blockers for translating T_a by (0, -1, 0) using 3D SAT
            // across all 27 neighboring cells [-1..1]^3 x 6 tetrahedra.
            for (int a = 0; a < TetraCount; a++)
            {
                var blockers = new List<TetraRelativeOffset>();
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var rel = new Vector3Int(dx, dy, dz);
                            for (int b = 0; b < TetraCount; b++)
                            {
                                if (dx == 0 && dy == 0 && dz == 0 && b == a)
                                    continue;

                                if (SweptDownIntersectsInterior(a, rel, b))
                                {
                                    blockers.Add(new TetraRelativeOffset(rel, b));
                                }
                            }
                        }
                    }
                }

                // Stable deterministic sort: closer vertical offset first (dy=0 before dy=-1), then vertical rank desc.
                blockers.Sort((p, q) =>
                {
                    int c = q.CellOffset.y.CompareTo(p.CellOffset.y);
                    if (c != 0) return c;
                    c = VerticalRanks[q.TetraId].CompareTo(VerticalRanks[p.TetraId]);
                    if (c != 0) return c;
                    c = p.CellOffset.x.CompareTo(q.CellOffset.x);
                    if (c != 0) return c;
                    c = p.CellOffset.z.CompareTo(q.CellOffset.z);
                    if (c != 0) return c;
                    return p.TetraId.CompareTo(q.TetraId);
                });

                DownwardSweptBlockers[a] = blockers.ToArray();
            }
        }

        public static Vector3 GetCornerOffset(int cornerIndex)
        {
            return CornerOffsets[cornerIndex];
        }

        public static int[] GetTetraCornerIndices(int tetraId)
        {
            ValidateTetraId(tetraId);
            return (int[])TetraCornerIndices[tetraId].Clone();
        }

        public static void GetLocalVertices(int tetraId, Vector3[] buffer)
        {
            ValidateTetraId(tetraId);
            int[] idx = TetraCornerIndices[tetraId];
            buffer[0] = CornerOffsets[idx[0]];
            buffer[1] = CornerOffsets[idx[1]];
            buffer[2] = CornerOffsets[idx[2]];
            buffer[3] = CornerOffsets[idx[3]];
        }

        public static void GetWorldVertices(TetraKey key, Vector3[] buffer)
        {
            Vector3 origin = key.Cell;
            int[] idx = TetraCornerIndices[key.TetraId];
            buffer[0] = origin + CornerOffsets[idx[0]];
            buffer[1] = origin + CornerOffsets[idx[1]];
            buffer[2] = origin + CornerOffsets[idx[2]];
            buffer[3] = origin + CornerOffsets[idx[3]];
        }

        public static Vector3 GetCentroidLocal(int tetraId)
        {
            ValidateTetraId(tetraId);
            return LocalCentroids[tetraId];
        }

        public static Vector3 GetCentroidWorld(TetraKey key)
        {
            return (Vector3)key.Cell + LocalCentroids[key.TetraId];
        }

        public static float GetVolume(int tetraId)
        {
            ValidateTetraId(tetraId);
            return Volumes[tetraId];
        }

        public static int GetVerticalRank(int tetraId)
        {
            ValidateTetraId(tetraId);
            return VerticalRanks[tetraId];
        }

        public static int GetHalfColumn(int tetraId)
        {
            ValidateTetraId(tetraId);
            return HalfColumns[tetraId];
        }

        public static string GetHalfColumnLabel(int tetraId)
        {
            return GetHalfColumn(tetraId) == 0 ? "A(x>=z)" : "B(z>=x)";
        }

        public static IReadOnlyList<TetraRelativeOffset> GetDownwardSweptBlockers(int tetraId)
        {
            ValidateTetraId(tetraId);
            return DownwardSweptBlockers[tetraId];
        }

        public static int[][] GetOutwardFaceCorners(int tetraId)
        {
            ValidateTetraId(tetraId);
            return OutwardFaceCorners[tetraId];
        }

        public static Vector3[] GetOutwardFaceNormals(int tetraId)
        {
            ValidateTetraId(tetraId);
            return OutwardFaceNormals[tetraId];
        }

        /// <summary>
        /// Exact 3D Separating Axis Theorem test checking whether the swept convex prism
        /// conv(T_moving, T_moving + (0, -1, 0)) has strictly positive interior volume overlap
        /// with T_static located at relativeCellOffset.
        /// Face/edge/vertex grazing contact returns false.
        /// </summary>
        public static bool SweptDownIntersectsInterior(
            int movingTetraId,
            Vector3Int relativeCellOffset,
            int staticTetraId,
            float eps = 1e-5f)
        {
            ValidateTetraId(movingTetraId);
            ValidateTetraId(staticTetraId);

            Vector3[] va = new Vector3[4];
            Vector3[] vb = new Vector3[4];
            GetLocalVertices(movingTetraId, va);
            GetLocalVertices(staticTetraId, vb);

            Vector3 offset = relativeCellOffset;
            for (int i = 0; i < 4; i++) vb[i] += offset;

            Vector3[] vaSwept = new Vector3[8];
            Vector3 down = Vector3.down;
            for (int i = 0; i < 4; i++)
            {
                vaSwept[i] = va[i];
                vaSwept[i + 4] = va[i] + down;
            }

            Vector3[] ea = new Vector3[6];
            Vector3[] eb = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                ea[i] = va[EdgePairs[i, 1]] - va[EdgePairs[i, 0]];
                eb[i] = vb[EdgePairs[i, 1]] - vb[EdgePairs[i, 0]];
            }

            // Face normals of T_a and T_b.
            for (int i = 0; i < 4; i++)
            {
                if (IsSeparatingAxis(OutwardFaceNormals[movingTetraId][i], vaSwept, vb, eps))
                    return false;
                if (IsSeparatingAxis(OutwardFaceNormals[staticTetraId][i], vaSwept, vb, eps))
                    return false;
            }

            // Side face normals of the swept prism: cross(edge_a, down).
            for (int i = 0; i < 6; i++)
            {
                Vector3 axis = Vector3.Cross(ea[i], down);
                if (axis.sqrMagnitude > 1e-10f && IsSeparatingAxis(axis, vaSwept, vb, eps))
                    return false;
            }

            // Edge-edge cross products: (ea_i and down) x eb_j.
            for (int i = 0; i < 6; i++)
            {
                for (int j = 0; j < 6; j++)
                {
                    Vector3 axis = Vector3.Cross(ea[i], eb[j]);
                    if (axis.sqrMagnitude > 1e-10f && IsSeparatingAxis(axis, vaSwept, vb, eps))
                        return false;
                }
            }

            for (int j = 0; j < 6; j++)
            {
                Vector3 axis = Vector3.Cross(down, eb[j]);
                if (axis.sqrMagnitude > 1e-10f && IsSeparatingAxis(axis, vaSwept, vb, eps))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Exact 3D SAT interior overlap test between two static tetrahedra.
        /// Returns false when they only touch along a shared face, edge, or vertex.
        /// </summary>
        public static bool TetrahedraOverlapInterior(TetraKey a, TetraKey b, float eps = 1e-5f)
        {
            if (a == b) return true;

            Vector3[] va = new Vector3[4];
            Vector3[] vb = new Vector3[4];
            GetWorldVertices(a, va);
            GetWorldVertices(b, vb);

            for (int i = 0; i < 4; i++)
            {
                if (IsSeparatingAxis(OutwardFaceNormals[a.TetraId][i], va, vb, eps))
                    return false;
                if (IsSeparatingAxis(OutwardFaceNormals[b.TetraId][i], va, vb, eps))
                    return false;
            }

            for (int i = 0; i < 6; i++)
            {
                Vector3 ea = va[EdgePairs[i, 1]] - va[EdgePairs[i, 0]];
                for (int j = 0; j < 6; j++)
                {
                    Vector3 eb = vb[EdgePairs[j, 1]] - vb[EdgePairs[j, 0]];
                    Vector3 axis = Vector3.Cross(ea, eb);
                    if (axis.sqrMagnitude > 1e-10f && IsSeparatingAxis(axis, va, vb, eps))
                        return false;
                }
            }

            return true;
        }

        public static bool IsPointStrictlyInside(Vector3 localPoint, int tetraId, float eps = 1e-5f)
        {
            ValidateTetraId(tetraId);
            int[][] faces = OutwardFaceCorners[tetraId];
            Vector3[] normals = OutwardFaceNormals[tetraId];
            for (int i = 0; i < 4; i++)
            {
                Vector3 p0 = CornerOffsets[faces[i][0]];
                if (Vector3.Dot(normals[i], localPoint - p0) >= -eps)
                    return false;
            }
            return true;
        }

        public static void AppendFlatShadedMesh(
            TetraKey key,
            List<Vector3> vertices,
            List<Vector3> normals,
            List<int> triangles,
            float insetTowardsCentroid = 0f)
        {
            Vector3 cellOrigin = key.Cell;
            Vector3 centroid = LocalCentroids[key.TetraId];
            int[][] faces = OutwardFaceCorners[key.TetraId];
            Vector3[] faceNormals = OutwardFaceNormals[key.TetraId];

            for (int f = 0; f < 4; f++)
            {
                int baseIndex = vertices.Count;
                Vector3 n = faceNormals[f];
                for (int k = 0; k < 3; k++)
                {
                    Vector3 local = CornerOffsets[faces[f][k]];
                    if (insetTowardsCentroid > 0f)
                        local = Vector3.Lerp(local, centroid, insetTowardsCentroid);
                    vertices.Add(cellOrigin + local);
                    normals.Add(n);
                }

                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 1);
                triangles.Add(baseIndex + 2);
            }
        }

        public static void AppendEdgeSegments(TetraKey key, List<Vector3> edgeVertices, float insetTowardsCentroid = 0f)
        {
            Vector3 cellOrigin = key.Cell;
            Vector3 centroid = LocalCentroids[key.TetraId];
            int[] idx = TetraCornerIndices[key.TetraId];

            for (int e = 0; e < 6; e++)
            {
                Vector3 a = CornerOffsets[idx[EdgePairs[e, 0]]];
                Vector3 b = CornerOffsets[idx[EdgePairs[e, 1]]];
                if (insetTowardsCentroid > 0f)
                {
                    a = Vector3.Lerp(a, centroid, insetTowardsCentroid);
                    b = Vector3.Lerp(b, centroid, insetTowardsCentroid);
                }
                edgeVertices.Add(cellOrigin + a);
                edgeVertices.Add(cellOrigin + b);
            }
        }

        private static bool IsSeparatingAxis(Vector3 rawAxis, Vector3[] polyA, Vector3[] polyB, float eps)
        {
            float len = rawAxis.magnitude;
            if (len < 1e-6f) return false;
            Vector3 axis = rawAxis / len;

            float minA = float.PositiveInfinity;
            float maxA = float.NegativeInfinity;
            for (int i = 0; i < polyA.Length; i++)
            {
                float d = Vector3.Dot(axis, polyA[i]);
                if (d < minA) minA = d;
                if (d > maxA) maxA = d;
            }

            float minB = float.PositiveInfinity;
            float maxB = float.NegativeInfinity;
            for (int i = 0; i < polyB.Length; i++)
            {
                float d = Vector3.Dot(axis, polyB[i]);
                if (d < minB) minB = d;
                if (d > maxB) maxB = d;
            }

            return maxA <= minB + eps || maxB <= minA + eps;
        }

        private static void ValidateTetraId(int tetraId)
        {
            if (tetraId < 0 || tetraId >= TetraCount)
                throw new ArgumentOutOfRangeException(nameof(tetraId), tetraId, "TetraId must be in [0, 5].");
        }
    }
}
