using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Holds the rendered meshes, MeshColliders, and exposed boundary records for a single chunk.
    /// Splitting the world into chunks ensures removing a single riverbank tetrahedron only
    /// rebuilds the local affected chunk(s), leaving all other chunks untouched.
    /// </summary>
    public class TetChunkView : MonoBehaviour
    {
        public Vector3Int ChunkCoord { get; private set; }
        public int RebuildCount { get; private set; }

        public MeshFilter SolidFilter { get; private set; }
        public MeshCollider SolidCollider { get; private set; }
        public MeshFilter RiverbedFilter { get; private set; }
        public MeshCollider RiverbedCollider { get; private set; }
        public MeshFilter RiverbankFilter { get; private set; }
        public MeshCollider RiverbankCollider { get; private set; }
        public MeshFilter WaterFilter { get; private set; }
        public MeshFilter EdgeOverlayFilter { get; private set; }

        private readonly List<BoundaryFaceRecord> _boundaryFaces = new List<BoundaryFaceRecord>();
        public IReadOnlyList<BoundaryFaceRecord> BoundaryFaces => _boundaryFaces;

        private readonly List<TetCoord> _coordScratch = new List<TetCoord>(256);

        private Mesh _solidMesh;
        private Mesh _bedMesh;
        private Mesh _bankMesh;
        private Mesh _waterMesh;
        private Mesh _edgeMesh;

        public void Initialize(
            Vector3Int chunkCoord,
            Material solidMaterial,
            Material riverbedMaterial,
            Material riverbankMaterial,
            Material waterMaterial,
            Material edgeMaterial)
        {
            ChunkCoord = chunkCoord;
            name = $"Chunk_{chunkCoord.x}_{chunkCoord.y}_{chunkCoord.z}";

            (SolidFilter, SolidCollider) = CreateLayerObject("SolidLandAndRock", solidMaterial, withCollider: true, out _solidMesh);
            (RiverbedFilter, RiverbedCollider) = CreateLayerObject("Riverbed", riverbedMaterial, withCollider: true, out _bedMesh);
            (RiverbankFilter, RiverbankCollider) = CreateLayerObject("Riverbank", riverbankMaterial, withCollider: true, out _bankMesh);
            (WaterFilter, _) = CreateLayerObject("Water", waterMaterial, withCollider: false, out _waterMesh);

            var edgeGo = new GameObject("TetEdges");
            edgeGo.transform.SetParent(transform, false);
            EdgeOverlayFilter = edgeGo.AddComponent<MeshFilter>();
            var edgeRenderer = edgeGo.AddComponent<MeshRenderer>();
            edgeRenderer.sharedMaterial = edgeMaterial;
            edgeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            edgeRenderer.receiveShadows = false;
            _edgeMesh = new Mesh { name = $"{name}_Edges" };
            EdgeOverlayFilter.sharedMesh = _edgeMesh;
        }

        private (MeshFilter, MeshCollider) CreateLayerObject(string layerName, Material mat, bool withCollider, out Mesh mesh)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = withCollider
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            mesh = new Mesh { name = $"{name}_{layerName}" };
            mf.sharedMesh = mesh;

            MeshCollider mc = null;
            if (withCollider)
            {
                mc = go.AddComponent<MeshCollider>();
                mc.convex = false;
            }
            return (mf, mc);
        }

        public void Rebuild(TetWorldData world)
        {
            RebuildCount++;
            _boundaryFaces.Clear();

            world.GetChunkCoords(ChunkCoord, _coordScratch);

            var solidBuf = new MeshBuffer();
            var bedBuf = new MeshBuffer();
            var bankBuf = new MeshBuffer();
            var waterBuf = new MeshBuffer();
            var edgeVerts = new List<Vector3>(512);
            var edgeIndices = new List<int>(1024);

            foreach (TetCoord coord in _coordScratch)
            {
                TetCategory cat = world.GetCategory(coord);
                if (cat == TetCategory.Empty) continue;

                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                {
                    TetCoord nb = TetCellDef.GetNeighbor(coord, f);
                    TetCategory nbCat = world.GetCategory(nb);
                    if (!TetWorldData.IsBoundaryFaceBetween(cat, nbCat)) continue;

                    TetCellDef.GetFaceWorldVertices(coord, f, out var a, out var b, out var c);
                    Vector3 normal = TetCellDef.TetFaces[coord.TetIndex][f].OutwardNormal;

                    _boundaryFaces.Add(new BoundaryFaceRecord
                    {
                        OwnerTet = coord,
                        FaceIndex = f,
                        NeighborTet = nb,
                        OwnerCategory = cat,
                        NeighborCategory = nbCat,
                        WorldCenter = (a + b + c) / 3f,
                        WorldNormal = normal
                    });

                    // Subtle deterministic per-tetrahedron shade variation so individual tets stay legible.
                    float tetShade = 0.90f + (coord.TetIndex * 0.032f);
                    Color color = GetFaceColor(cat, nbCat, normal, tetShade, world, coord);

                    switch (cat)
                    {
                        case TetCategory.Land:
                        case TetCategory.Rock:
                            solidBuf.AddTriangle(a, b, c, normal, color);
                            break;
                        case TetCategory.Riverbed:
                            bedBuf.AddTriangle(a, b, c, normal, color);
                            break;
                        case TetCategory.Riverbank:
                            bankBuf.AddTriangle(a, b, c, normal, color);
                            break;
                        case TetCategory.Water:
                            waterBuf.AddTriangle(a, b, c, normal, color);
                            break;
                    }

                    // Offset wireframe slightly along outward normal to avoid z-fighting.
                    Vector3 bias = normal * 0.0045f;
                    int baseIdx = edgeVerts.Count;
                    edgeVerts.Add(a + bias);
                    edgeVerts.Add(b + bias);
                    edgeVerts.Add(c + bias);
                    edgeIndices.Add(baseIdx);
                    edgeIndices.Add(baseIdx + 1);
                    edgeIndices.Add(baseIdx + 1);
                    edgeIndices.Add(baseIdx + 2);
                    edgeIndices.Add(baseIdx + 2);
                    edgeIndices.Add(baseIdx);
                }
            }

            ApplyMesh(_solidMesh, SolidCollider, solidBuf);
            ApplyMesh(_bedMesh, RiverbedCollider, bedBuf);
            ApplyMesh(_bankMesh, RiverbankCollider, bankBuf);
            ApplyMesh(_waterMesh, null, waterBuf);

            _edgeMesh.Clear();
            if (edgeVerts.Count > 0)
            {
                _edgeMesh.SetVertices(edgeVerts);
                _edgeMesh.SetIndices(edgeIndices, MeshTopology.Lines, 0);
                _edgeMesh.RecalculateBounds();
            }
        }

        private static Color GetFaceColor(
            TetCategory cat,
            TetCategory nbCat,
            Vector3 normal,
            float tetShade,
            TetWorldData world,
            TetCoord coord)
        {
            switch (cat)
            {
                case TetCategory.Land:
                    // Grassy green on top faces, earthy warm brown on vertical sides.
                    return (normal.y > 0.55f ? new Color(0.42f, 0.65f, 0.30f) : new Color(0.48f, 0.39f, 0.28f)) * tetShade;

                case TetCategory.Rock:
                    return (normal.y > 0.55f ? new Color(0.48f, 0.49f, 0.53f) : new Color(0.36f, 0.37f, 0.41f)) * tetShade;

                case TetCategory.Riverbed:
                    return new Color(0.38f, 0.31f, 0.22f) * tetShade;

                case TetCategory.Riverbank:
                    if (nbCat == TetCategory.Water)
                    {
                        // Bright warm sandy slope reads clearly under translucent water.
                        return new Color(0.84f, 0.72f, 0.42f) * tetShade;
                    }
                    // Dry bank slope has lighter sandy ochre tone.
                    return (normal.y > 0.4f ? new Color(0.82f, 0.71f, 0.45f) : new Color(0.62f, 0.50f, 0.33f)) * tetShade;

                case TetCategory.Water:
                    bool shallow = world.WaterTets.TryGetValue(coord, out var w) && w.IsShallowEdge;
                    if (Mathf.Abs(normal.y) > 0.5f)
                    {
                        return shallow
                            ? new Color(0.22f, 0.76f, 0.90f, 0.40f)
                            : new Color(0.08f, 0.45f, 0.82f, 0.50f);
                    }
                    // Exposed vertical/diagonal side wall after removing a riverbank tet: vivid aqua so it pops!
                    return new Color(0.10f, 0.78f, 0.95f, 0.84f);

                default:
                    return Color.magenta;
            }
        }

        private static void ApplyMesh(Mesh mesh, MeshCollider collider, MeshBuffer buf)
        {
            mesh.Clear();
            if (buf.Vertices.Count > 0)
            {
                mesh.SetVertices(buf.Vertices);
                mesh.SetNormals(buf.Normals);
                mesh.SetColors(buf.Colors);
                mesh.SetTriangles(buf.Triangles, 0, true);
                mesh.RecalculateBounds();
            }

            if (collider != null)
            {
                collider.sharedMesh = null;
                if (buf.Triangles.Count > 0)
                {
                    collider.sharedMesh = mesh;
                    collider.enabled = true;
                }
                else
                {
                    collider.enabled = false;
                }
            }
        }

        private void OnDestroy()
        {
            if (_solidMesh != null) DestroyImmediate(_solidMesh);
            if (_bedMesh != null) DestroyImmediate(_bedMesh);
            if (_bankMesh != null) DestroyImmediate(_bankMesh);
            if (_waterMesh != null) DestroyImmediate(_waterMesh);
            if (_edgeMesh != null) DestroyImmediate(_edgeMesh);
        }

        private class MeshBuffer
        {
            public readonly List<Vector3> Vertices = new List<Vector3>(256);
            public readonly List<Vector3> Normals = new List<Vector3>(256);
            public readonly List<Color> Colors = new List<Color>(256);
            public readonly List<int> Triangles = new List<int>(256);

            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color)
            {
                int i = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                Normals.Add(normal);
                Normals.Add(normal);
                Normals.Add(normal);
                Colors.Add(color);
                Colors.Add(color);
                Colors.Add(color);
                Triangles.Add(i);
                Triangles.Add(i + 1);
                Triangles.Add(i + 2);
            }
        }
    }
}
