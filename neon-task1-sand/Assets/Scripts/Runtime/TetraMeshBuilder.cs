using System.Collections.Generic;
using TetraSand.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace TetraSand.Runtime
{
    /// <summary>
    /// Builds crisp flat-shaded tetrahedral meshes from a TetraWorld.
    /// Every occupied (Cell, TetraIndex) generates 4 triangular faces (12 vertices, 12 indices).
    /// </summary>
    public static class TetraMeshBuilder
    {
        private static readonly Color[] SandPalette =
        {
            new Color(0.95f, 0.77f, 0.30f), // T0
            new Color(0.98f, 0.84f, 0.38f), // T1
            new Color(0.90f, 0.69f, 0.24f), // T2
            new Color(0.96f, 0.72f, 0.34f), // T3
            new Color(0.99f, 0.80f, 0.42f), // T4
            new Color(0.87f, 0.65f, 0.22f), // T5
        };

        private static readonly Color[] RockPalette =
        {
            new Color(0.42f, 0.46f, 0.52f), // T0
            new Color(0.37f, 0.41f, 0.47f), // T1
            new Color(0.47f, 0.51f, 0.57f), // T2
            new Color(0.40f, 0.44f, 0.50f), // T3
            new Color(0.35f, 0.39f, 0.45f), // T4
            new Color(0.45f, 0.49f, 0.55f), // T5
        };

        private static readonly Color HighlightSupportColor = new Color(0.84f, 0.32f, 0.26f);

        public static Mesh BuildWorldMesh(
            TetraWorld world,
            Mesh targetMesh = null,
            float inset = 0.03f,
            TetraKey? highlightedKey = null)
        {
            if (targetMesh == null)
            {
                targetMesh = new Mesh { name = "TetraWorldMesh" };
            }
            else
            {
                targetMesh.Clear();
            }

            var snapshot = world.GetSortedSnapshot();
            int tetraCount = snapshot.Count;
            int vertCount = tetraCount * 12;

            var vertices = new List<Vector3>(vertCount);
            var normals = new List<Vector3>(vertCount);
            var colors = new List<Color>(vertCount);
            var indices = new List<int>(vertCount);

            for (int i = 0; i < tetraCount; i++)
            {
                TetraEntry entry = snapshot[i];
                TetraKey key = entry.Key;
                Vector3 origin = new Vector3(key.Cell.x, key.Cell.y, key.Cell.z);
                Vector3 centroid = TetraGeometry.GetWorldCentroid(key);
                int[] faceCorners = TetraGeometry.OutwardFaceCornerIndices[key.TetraIndex];

                Color baseColor;
                if (highlightedKey.HasValue && highlightedKey.Value == key)
                {
                    baseColor = HighlightSupportColor;
                }
                else if (entry.Material == VoxelMaterial.Sand)
                {
                    baseColor = SandPalette[key.TetraIndex];
                }
                else
                {
                    baseColor = RockPalette[key.TetraIndex];
                }

                for (int f = 0; f < TetraGeometry.FacesPerTetra; f++)
                {
                    Vector3 va = origin + TetraGeometry.CornerPositions[faceCorners[f * 3 + 0]];
                    Vector3 vb = origin + TetraGeometry.CornerPositions[faceCorners[f * 3 + 1]];
                    Vector3 vc = origin + TetraGeometry.CornerPositions[faceCorners[f * 3 + 2]];

                    if (inset > 0f)
                    {
                        va = Vector3.Lerp(va, centroid, inset);
                        vb = Vector3.Lerp(vb, centroid, inset);
                        vc = Vector3.Lerp(vc, centroid, inset);
                    }

                    Vector3 normal = Vector3.Cross(vb - va, vc - va).normalized;
                    int baseIdx = vertices.Count;

                    vertices.Add(va);
                    vertices.Add(vb);
                    vertices.Add(vc);

                    normals.Add(normal);
                    normals.Add(normal);
                    normals.Add(normal);

                    colors.Add(baseColor);
                    colors.Add(baseColor);
                    colors.Add(baseColor);

                    indices.Add(baseIdx + 0);
                    indices.Add(baseIdx + 1);
                    indices.Add(baseIdx + 2);
                }
            }

            if (vertCount > 65000)
            {
                targetMesh.indexFormat = IndexFormat.UInt32;
            }

            targetMesh.SetVertices(vertices);
            targetMesh.SetNormals(normals);
            targetMesh.SetColors(colors);
            targetMesh.SetTriangles(indices, 0);
            targetMesh.RecalculateBounds();
            return targetMesh;
        }

        /// <summary>
        /// Builds a subtle wireframe reference grid of unit cells [x,x+1] x [y,y+1] x [z,z+1]
        /// so viewers can see the unit cell index boundaries around individual tetrahedra.
        /// </summary>
        public static Mesh BuildUnitCellGridMesh(IEnumerable<Vector3Int> cells, Mesh targetMesh = null)
        {
            if (targetMesh == null)
            {
                targetMesh = new Mesh { name = "UnitCellWireframe" };
            }
            else
            {
                targetMesh.Clear();
            }

            int[,] edges =
            {
                { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 }, // z = 0
                { 4, 5 }, { 5, 7 }, { 7, 6 }, { 6, 4 }, // z = 1
                { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }, // connecting z
            };

            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var lineIndices = new List<int>();
            Color gridColor = new Color(0.55f, 0.65f, 0.78f, 0.35f);

            foreach (Vector3Int cell in cells)
            {
                Vector3 origin = new Vector3(cell.x, cell.y, cell.z);
                for (int e = 0; e < 12; e++)
                {
                    int idx = verts.Count;
                    verts.Add(origin + TetraGeometry.CornerPositions[edges[e, 0]]);
                    verts.Add(origin + TetraGeometry.CornerPositions[edges[e, 1]]);
                    colors.Add(gridColor);
                    colors.Add(gridColor);
                    lineIndices.Add(idx);
                    lineIndices.Add(idx + 1);
                }
            }

            targetMesh.SetVertices(verts);
            targetMesh.SetColors(colors);
            targetMesh.SetIndices(lineIndices, MeshTopology.Lines, 0);
            targetMesh.RecalculateBounds();
            return targetMesh;
        }
    }
}
