using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Builds and maintains flat-shaded tetrahedral meshes and real Unity MeshColliders,
    /// partitioned by (cx, cz) column so removing a single bank-side tetrahedron only
    /// rebuilds the local affected columns (solid mesh + collider, water mesh, deep-water barrier collider).
    /// </summary>
    public class TetraWorldRenderer : MonoBehaviour
    {
        private class ColumnView
        {
            public GameObject Root;
            public MeshFilter SolidFilter;
            public MeshRenderer SolidRenderer;
            public MeshCollider SolidCollider;

            public MeshFilter WaterFilter;
            public MeshRenderer WaterRenderer;

            public MeshCollider DeepBarrierCollider;
            public Mesh SolidMesh;
            public Mesh WaterMesh;
            public Mesh DeepBarrierMesh;
        }

        public TetraWorld World { get; private set; }
        public int ColumnCount => _columns.Count;
        public int LastRebuiltColumnCount { get; private set; }
        public int TotalLocalRebuildCalls { get; private set; }
        public int TotalSolidTriangles { get; private set; }
        public int TotalWaterTriangles { get; private set; }
        public int TotalDeepBarrierTriangles { get; private set; }

        private readonly Dictionary<Vector2Int, ColumnView> _columns = new Dictionary<Vector2Int, ColumnView>();
        private Material _solidMaterial;
        private Material _waterMaterial;

        private static readonly Color BankTopColor = new Color(0.76f, 0.70f, 0.54f, 1f);
        private static readonly Color BankSlopeColor = new Color(0.64f, 0.58f, 0.45f, 1f);
        private static readonly Color BankSideColor = new Color(0.50f, 0.46f, 0.39f, 1f);
        private static readonly Color RiverbedColor = new Color(0.34f, 0.33f, 0.31f, 1f);
        private static readonly Color ShallowWaterColor = new Color(0.18f, 0.80f, 0.86f, 0.52f);
        private static readonly Color DeepWaterColor = new Color(0.06f, 0.24f, 0.62f, 0.76f);

        public void BindWorld(TetraWorld world)
        {
            if (World != null)
            {
                World.OnLocalRegionUpdated -= HandleLocalRegionUpdated;
            }

            World = world;
            if (World != null)
            {
                World.OnLocalRegionUpdated += HandleLocalRegionUpdated;
            }

            EnsureMaterials();
            RebuildAll();
        }

        private void OnDestroy()
        {
            if (World != null)
            {
                World.OnLocalRegionUpdated -= HandleLocalRegionUpdated;
            }

            ClearColumns();
        }

        private void EnsureMaterials()
        {
            if (_solidMaterial == null)
            {
                Shader solidShader = Shader.Find("TetraWater/VertexColorLit") ?? Shader.Find("Standard");
                _solidMaterial = new Material(solidShader) { name = "TetraSolidMat" };
            }

            if (_waterMaterial == null)
            {
                Shader waterShader = Shader.Find("TetraWater/WaterTransparent") ?? Shader.Find("Sprites/Default");
                _waterMaterial = new Material(waterShader) { name = "TetraWaterMat" };
            }
        }

        private void ClearColumns()
        {
            foreach (var kv in _columns)
            {
                if (kv.Value.SolidMesh != null) DestroyImmediate(kv.Value.SolidMesh);
                if (kv.Value.WaterMesh != null) DestroyImmediate(kv.Value.WaterMesh);
                if (kv.Value.DeepBarrierMesh != null) DestroyImmediate(kv.Value.DeepBarrierMesh);
                if (kv.Value.Root != null)
                {
                    if (Application.isPlaying) Destroy(kv.Value.Root);
                    else DestroyImmediate(kv.Value.Root);
                }
            }

            _columns.Clear();
        }

        public void RebuildAll()
        {
            ClearColumns();
            if (World == null) return;

            var columns = new HashSet<Vector2Int>();
            foreach (Vector3Int cell in World.GetOccupiedCellCoords())
            {
                columns.Add(new Vector2Int(cell.x, cell.z));
            }

            foreach (Vector2Int col in columns)
            {
                RebuildColumn(col);
            }

            LastRebuiltColumnCount = columns.Count;
            RecountTriangles();
        }

        private void HandleLocalRegionUpdated(HashSet<Vector3Int> dirtyCells)
        {
            if (World == null || dirtyCells == null || dirtyCells.Count == 0) return;

            var dirtyColumns = new HashSet<Vector2Int>();
            foreach (Vector3Int cell in dirtyCells)
            {
                dirtyColumns.Add(new Vector2Int(cell.x, cell.z));
            }

            foreach (Vector2Int col in dirtyColumns)
            {
                RebuildColumn(col);
            }

            LastRebuiltColumnCount = dirtyColumns.Count;
            TotalLocalRebuildCalls++;
            RecountTriangles();
            Physics.SyncTransforms();
        }

        private ColumnView GetOrCreateColumn(Vector2Int col)
        {
            if (_columns.TryGetValue(col, out ColumnView existing))
            {
                return existing;
            }

            var root = new GameObject($"TetraCol_{col.x}_{col.y}");
            root.transform.SetParent(transform, false);

            var solidGo = new GameObject("Solid");
            solidGo.transform.SetParent(root.transform, false);
            var solidFilter = solidGo.AddComponent<MeshFilter>();
            var solidRenderer = solidGo.AddComponent<MeshRenderer>();
            solidRenderer.sharedMaterial = _solidMaterial;
            var solidCollider = solidGo.AddComponent<MeshCollider>();

            var waterGo = new GameObject("Water");
            waterGo.transform.SetParent(root.transform, false);
            var waterFilter = waterGo.AddComponent<MeshFilter>();
            var waterRenderer = waterGo.AddComponent<MeshRenderer>();
            waterRenderer.sharedMaterial = _waterMaterial;
            waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var barrierGo = new GameObject("DeepWaterBarrier");
            barrierGo.transform.SetParent(root.transform, false);
            var barrierCollider = barrierGo.AddComponent<MeshCollider>();

            var view = new ColumnView
            {
                Root = root,
                SolidFilter = solidFilter,
                SolidRenderer = solidRenderer,
                SolidCollider = solidCollider,
                WaterFilter = waterFilter,
                WaterRenderer = waterRenderer,
                DeepBarrierCollider = barrierCollider,
                SolidMesh = new Mesh { name = $"Solid_{col.x}_{col.y}" },
                WaterMesh = new Mesh { name = $"Water_{col.x}_{col.y}" },
                DeepBarrierMesh = new Mesh { name = $"DeepBarrier_{col.x}_{col.y}" }
            };

            _columns[col] = view;
            return view;
        }

        private void RebuildColumn(Vector2Int col)
        {
            ColumnView view = GetOrCreateColumn(col);

            var solidVerts = new List<Vector3>();
            var solidNormals = new List<Vector3>();
            var solidColors = new List<Color>();
            var solidTris = new List<int>();

            var waterVerts = new List<Vector3>();
            var waterNormals = new List<Vector3>();
            var waterColors = new List<Color>();
            var waterTris = new List<int>();

            var barrierVerts = new List<Vector3>();
            var barrierTris = new List<int>();

            // Scan vertical cells in this column
            for (int cy = -2; cy <= 4; cy++)
            {
                var cell = new Vector3Int(col.x, cy, col.y);
                for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
                {
                    var coord = new TetraCoord(cell, t);
                    if (!World.TryGet(coord, out TetraCellData data) || data.IsEmpty)
                    {
                        continue;
                    }

                    if (data.IsSolid)
                    {
                        AppendSolidTetraFaces(coord, data, solidVerts, solidNormals, solidColors, solidTris);
                    }
                    else if (data.IsWater)
                    {
                        AppendWaterTetraFaces(coord, data, waterVerts, waterNormals, waterColors, waterTris);
                        if (data.WaterZone == WaterZoneType.Deep)
                        {
                            AppendDeepBarrierFaces(coord, barrierVerts, barrierTris);
                        }
                    }
                }
            }

            ApplyMesh(view.SolidMesh, solidVerts, solidNormals, solidColors, solidTris);
            view.SolidFilter.sharedMesh = view.SolidMesh;
            view.SolidCollider.sharedMesh = null;
            if (solidTris.Count > 0)
            {
                view.SolidCollider.sharedMesh = view.SolidMesh;
            }

            ApplyMesh(view.WaterMesh, waterVerts, waterNormals, waterColors, waterTris);
            view.WaterFilter.sharedMesh = view.WaterMesh;

            view.DeepBarrierMesh.Clear();
            if (barrierTris.Count > 0)
            {
                view.DeepBarrierMesh.SetVertices(barrierVerts);
                view.DeepBarrierMesh.SetTriangles(barrierTris, 0);
                view.DeepBarrierMesh.RecalculateNormals();
                view.DeepBarrierMesh.RecalculateBounds();
            }

            view.DeepBarrierCollider.sharedMesh = null;
            if (barrierTris.Count > 0)
            {
                view.DeepBarrierCollider.sharedMesh = view.DeepBarrierMesh;
            }
        }

        private void AppendSolidTetraFaces(
            TetraCoord coord,
            TetraCellData data,
            List<Vector3> verts,
            List<Vector3> normals,
            List<Color> colors,
            List<int> tris)
        {
            for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
            {
                TetraCoord neighbor = TetraGridTopology.GetNeighbor(coord, f);
                if (World.TryGet(neighbor, out TetraCellData nData) && nData.IsSolid)
                {
                    // Internal solid-solid face: culled
                    continue;
                }

                TetraGridTopology.GetFaceVertices(coord, f, out Vector3 v0, out Vector3 v1, out Vector3 v2);
                Vector3 normal = TetraGridTopology.GetFaceNormal(coord.TetraIndex, f);
                Color color = GetSolidFaceColor(data.Kind, normal, coord);

                AddFlatTriangle(v0, v1, v2, normal, color, verts, normals, colors, tris);
            }
        }

        private Color GetSolidFaceColor(TetraKind kind, Vector3 normal, TetraCoord coord)
        {
            Color baseColor;
            if (kind == TetraKind.Riverbed)
            {
                baseColor = RiverbedColor;
            }
            else
            {
                // Bank: differentiate flat top, 45-degree triangular slope, and vertical sides for visual clarity
                if (normal.y > 0.85f) baseColor = BankTopColor;
                else if (normal.y > 0.25f) baseColor = BankSlopeColor;
                else baseColor = BankSideColor;
            }

            // Subtle deterministic per-tetra tint so individual tetrahedral facets are legible
            float tint = 0.94f + ((coord.TetraIndex * 17 + coord.Cell.x * 7 + coord.Cell.z * 13) % 5) * 0.025f;
            return new Color(baseColor.r * tint, baseColor.g * tint, baseColor.b * tint, 1f);
        }

        private void AppendWaterTetraFaces(
            TetraCoord coord,
            TetraCellData data,
            List<Vector3> verts,
            List<Vector3> normals,
            List<Color> colors,
            List<int> tris)
        {
            Color waterColor = data.WaterZone == WaterZoneType.Shallow ? ShallowWaterColor : DeepWaterColor;

            for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
            {
                TetraCoord neighbor = TetraGridTopology.GetNeighbor(coord, f);
                if (World.TryGet(neighbor, out TetraCellData nData))
                {
                    if (nData.IsWater && nData.WaterZone == data.WaterZone)
                    {
                        // Internal same-zone water face: culled
                        continue;
                    }

                    if (nData.IsSolid)
                    {
                        // Water face pressed against solid: culled to prevent z-fighting
                        continue;
                    }
                }

                TetraGridTopology.GetFaceVertices(coord, f, out Vector3 v0, out Vector3 v1, out Vector3 v2);
                Vector3 normal = TetraGridTopology.GetFaceNormal(coord.TetraIndex, f);
                // Slight inset on top water surface so shoreline triangles never z-fight with solid bank edges
                Vector3 offset = normal.y > 0.9f ? new Vector3(0f, -0.02f, 0f) : Vector3.zero;
                AddFlatTriangle(v0 + offset, v1 + offset, v2 + offset, normal, waterColor, verts, normals, colors, tris);
            }
        }

        private void AppendDeepBarrierFaces(TetraCoord coord, List<Vector3> verts, List<int> tris)
        {
            float surfaceY = World.WaterSurfaceY;
            const float barrierHeightAboveSurface = 2.2f;

            for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
            {
                TetraCoord neighbor = TetraGridTopology.GetNeighbor(coord, f);
                bool neighborIsDeep = World.TryGet(neighbor, out TetraCellData nData)
                    && nData.IsWater
                    && nData.WaterZone == WaterZoneType.Deep;
                bool neighborIsSolid = nData.IsSolid;

                if (neighborIsDeep || neighborIsSolid)
                {
                    continue;
                }

                TetraGridTopology.GetFaceVertices(coord, f, out Vector3 v0, out Vector3 v1, out Vector3 v2);
                Vector3 normal = TetraGridTopology.GetFaceNormal(coord.TetraIndex, f);

                // Skip horizontal top water face itself; block lateral/sloped transitions into deep water
                if (normal.y > 0.9f)
                {
                    continue;
                }

                // Double-sided barrier triangle on the exact tetrahedral boundary face
                AddBarrierTriangle(v0, v1, v2, verts, tris);
                AddBarrierTriangle(v0, v2, v1, verts, tris);

                // Extrude any edge lying on WaterSurfaceY vertically upward so a standing player
                // cannot step over the deep-water boundary edge from adjacent Shallow/Bank tetrahedra.
                TryExtrudeSurfaceEdge(v0, v1, surfaceY, barrierHeightAboveSurface, verts, tris);
                TryExtrudeSurfaceEdge(v1, v2, surfaceY, barrierHeightAboveSurface, verts, tris);
                TryExtrudeSurfaceEdge(v2, v0, surfaceY, barrierHeightAboveSurface, verts, tris);
            }
        }

        private static void TryExtrudeSurfaceEdge(
            Vector3 a,
            Vector3 b,
            float surfaceY,
            float height,
            List<Vector3> verts,
            List<int> tris)
        {
            if (Mathf.Abs(a.y - surfaceY) > 0.02f || Mathf.Abs(b.y - surfaceY) > 0.02f)
            {
                return;
            }

            Vector3 aTop = a + new Vector3(0f, height, 0f);
            Vector3 bTop = b + new Vector3(0f, height, 0f);

            // Double-sided vertical guard quad on the exact tetrahedral shoreline edge
            AddBarrierTriangle(a, b, bTop, verts, tris);
            AddBarrierTriangle(a, bTop, aTop, verts, tris);
            AddBarrierTriangle(a, bTop, b, verts, tris);
            AddBarrierTriangle(a, aTop, bTop, verts, tris);
        }

        private static void AddFlatTriangle(
            Vector3 v0,
            Vector3 v1,
            Vector3 v2,
            Vector3 normal,
            Color color,
            List<Vector3> verts,
            List<Vector3> normals,
            List<Color> colors,
            List<int> tris)
        {
            int idx = verts.Count;
            verts.Add(v0);
            verts.Add(v1);
            verts.Add(v2);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static void AddBarrierTriangle(Vector3 v0, Vector3 v1, Vector3 v2, List<Vector3> verts, List<int> tris)
        {
            int idx = verts.Count;
            verts.Add(v0);
            verts.Add(v1);
            verts.Add(v2);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static void ApplyMesh(
            Mesh mesh,
            List<Vector3> verts,
            List<Vector3> normals,
            List<Color> colors,
            List<int> tris)
        {
            mesh.Clear();
            if (tris.Count == 0) return;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        private void RecountTriangles()
        {
            int solid = 0;
            int water = 0;
            int barrier = 0;
            foreach (var kv in _columns)
            {
                if (kv.Value.SolidMesh != null) solid += kv.Value.SolidMesh.triangles.Length / 3;
                if (kv.Value.WaterMesh != null) water += kv.Value.WaterMesh.triangles.Length / 3;
                if (kv.Value.DeepBarrierMesh != null) barrier += kv.Value.DeepBarrierMesh.triangles.Length / 3;
            }

            TotalSolidTriangles = solid;
            TotalWaterTriangles = water;
            TotalDeepBarrierTriangles = barrier;
        }
    }
}
