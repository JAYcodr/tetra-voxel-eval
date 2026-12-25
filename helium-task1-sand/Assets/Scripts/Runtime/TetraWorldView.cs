using System.Collections.Generic;
using HeliumTetraSand.Core;
using UnityEngine;

namespace HeliumTetraSand.Runtime
{
    /// <summary>
    /// Renders a TetraWorld procedurally using exact tetrahedron vertex geometry,
    /// flat-shaded outward normals, crisp wireframe edges, and subtle unit-cell index cages.
    /// Zero art assets or external shaders required.
    /// </summary>
    [ExecuteAlways]
    public sealed class TetraWorldView : MonoBehaviour
    {
        [Header("Visual Settings")]
        [SerializeField, Range(0f, 0.08f)] private float faceInset = 0.015f;
        [SerializeField] private bool showUnitGridCage = true;
        [SerializeField] private bool showKeyCellHighlights = true;

        private static readonly Color RockColor = new Color(0.32f, 0.35f, 0.40f, 1f);
        private static readonly Color SupportColor = new Color(0.16f, 0.67f, 0.72f, 1f);
        private static readonly Color SandColor = new Color(0.92f, 0.72f, 0.24f, 1f);

        private static readonly Color SandAltTint = new Color(0.84f, 0.62f, 0.18f, 1f);
        private static readonly Color RockAltTint = new Color(0.26f, 0.29f, 0.34f, 1f);
        private static readonly Color SupportAltTint = new Color(0.12f, 0.56f, 0.62f, 1f);

        private static readonly Color WireDarkColor = new Color(0.06f, 0.08f, 0.11f, 0.90f);
        private static readonly Color GridCageColor = new Color(0.45f, 0.55f, 0.70f, 0.35f);
        private static readonly Color HighlightGapCellColor = new Color(1.0f, 0.38f, 0.22f, 0.95f);
        private static readonly Color HighlightSupportCellColor = new Color(0.32f, 0.95f, 0.85f, 0.95f);

        private Transform _meshRoot;
        private MeshFilter _rockFilter;
        private MeshFilter _supportFilter;
        private MeshFilter _sandFilter;
        private MeshFilter _wireFilter;
        private MeshFilter _gridCageFilter;
        private MeshFilter _highlightGapFilter;
        private MeshFilter _highlightSupportFilter;

        private Material _rockMat;
        private Material _supportMat;
        private Material _sandMat;
        private Material _wireMat;
        private Material _gridCageMat;
        private Material _highlightGapMat;
        private Material _highlightSupportMat;

        private Transform _supportColliderRoot;
        private readonly Dictionary<GameObject, TetraKey> _colliderToKey = new Dictionary<GameObject, TetraKey>();

        private readonly List<Vector3> _verts = new List<Vector3>();
        private readonly List<Vector3> _norms = new List<Vector3>();
        private readonly List<Color> _cols = new List<Color>();
        private readonly List<int> _tris = new List<int>();
        private readonly List<Vector3> _lineVerts = new List<Vector3>();

        public bool TryResolveSupportKey(GameObject hitObject, out TetraKey key)
        {
            if (hitObject != null && _colliderToKey.TryGetValue(hitObject, out key))
                return true;
            key = default;
            return false;
        }

        public void EnsureInitialized()
        {
            if (_meshRoot != null)
                return;

            Transform existing = transform.Find("__TetraMeshes");
            if (existing != null)
            {
                if (Application.isPlaying) Destroy(existing.gameObject);
                else DestroyImmediate(existing.gameObject);
            }

            var rootGo = new GameObject("__TetraMeshes");
            rootGo.transform.SetParent(transform, false);
            _meshRoot = rootGo.transform;

            _rockMat = CreateSolidMaterial("Mat_Rock", Color.white, 0.12f, 0.05f);
            _supportMat = CreateSolidMaterial("Mat_Support", Color.white, 0.35f, 0.15f);
            _sandMat = CreateSolidMaterial("Mat_Sand", Color.white, 0.18f, 0.02f);

            _wireMat = CreateLineMaterial("Mat_Wire", WireDarkColor);
            _gridCageMat = CreateLineMaterial("Mat_GridCage", GridCageColor);
            _highlightGapMat = CreateLineMaterial("Mat_HighlightGap", HighlightGapCellColor);
            _highlightSupportMat = CreateLineMaterial("Mat_HighlightSupport", HighlightSupportCellColor);

            _rockFilter = CreateMeshChild("RockMesh", _rockMat);
            _supportFilter = CreateMeshChild("SupportMesh", _supportMat);
            _sandFilter = CreateMeshChild("SandMesh", _sandMat);
            _wireFilter = CreateMeshChild("WireEdges", _wireMat);
            _gridCageFilter = CreateMeshChild("UnitGridCage", _gridCageMat);
            _highlightGapFilter = CreateMeshChild("HighlightGapCell", _highlightGapMat);
            _highlightSupportFilter = CreateMeshChild("HighlightSupportCell", _highlightSupportMat);

            var colGo = new GameObject("SupportColliders");
            colGo.transform.SetParent(_meshRoot, false);
            _supportColliderRoot = colGo.transform;
        }

        public void RebuildMesh(TetraWorld world)
        {
            EnsureInitialized();
            if (world == null) return;

            var pieces = world.GetSortedPiecesCanonical();

            BuildMaterialMesh(pieces, TetraMaterial.Rock, _rockFilter.sharedMesh);
            BuildMaterialMesh(pieces, TetraMaterial.Support, _supportFilter.sharedMesh);
            BuildMaterialMesh(pieces, TetraMaterial.Sand, _sandFilter.sharedMesh);

            BuildWireframeMesh(pieces, _wireFilter.sharedMesh);
            BuildGridCageMesh(world, _gridCageFilter.sharedMesh);
            BuildHighlightCellMesh(new[] { new Vector3Int(3, 2, 1) }, _highlightGapFilter.sharedMesh, 0.01f);
            BuildHighlightCellMesh(new[] { new Vector3Int(6, 2, 1), new Vector3Int(8, 2, 1) }, _highlightSupportFilter.sharedMesh, 0.01f);

            _gridCageFilter.gameObject.SetActive(showUnitGridCage);
            _highlightGapFilter.gameObject.SetActive(showKeyCellHighlights);
            _highlightSupportFilter.gameObject.SetActive(showKeyCellHighlights);

            RebuildSupportColliders(pieces);
        }

        private void BuildMaterialMesh(List<TetraPiece> pieces, TetraMaterial targetMaterial, Mesh mesh)
        {
            _verts.Clear();
            _norms.Clear();
            _cols.Clear();
            _tris.Clear();

            for (int i = 0; i < pieces.Count; i++)
            {
                TetraPiece p = pieces[i];
                if (p.Material != targetMaterial) continue;

                int before = _verts.Count;
                TetrahedronGeometry.AppendFlatShadedMesh(p.Key, _verts, _norms, _tris, faceInset);
                int added = _verts.Count - before;

                Color c = GetPieceColor(p.Material, p.Key.TetraId);
                for (int k = 0; k < added; k++)
                    _cols.Add(c);
            }

            mesh.Clear();
            if (_verts.Count > 0)
            {
                mesh.SetVertices(_verts);
                mesh.SetNormals(_norms);
                mesh.SetColors(_cols);
                mesh.SetTriangles(_tris, 0);
                mesh.RecalculateBounds();
            }
        }

        private void BuildWireframeMesh(List<TetraPiece> pieces, Mesh mesh)
        {
            _lineVerts.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                TetrahedronGeometry.AppendEdgeSegments(pieces[i].Key, _lineVerts, faceInset * 0.85f);
            }

            ApplyLineMesh(mesh, _lineVerts);
        }

        private void BuildGridCageMesh(TetraWorld world, Mesh mesh)
        {
            _lineVerts.Clear();

            // Draw subtle unit cell reference outlines for the active columns so cell indexing is visually obvious.
            int[] activeColsX = { 0, 1, 3, 6, 8, 9 };
            for (int xi = 0; xi < activeColsX.Length; xi++)
            {
                int x = activeColsX[xi];
                int maxZ = x == 8 ? 2 : 1;
                for (int z = 1; z <= maxZ; z++)
                {
                    for (int y = world.BoundsMin.y; y <= 5; y++)
                    {
                        AppendUnitCubeEdges(new Vector3Int(x, y, z), 0f, _lineVerts);
                    }
                }
            }

            ApplyLineMesh(mesh, _lineVerts);
        }

        private void BuildHighlightCellMesh(Vector3Int[] cells, Mesh mesh, float expand)
        {
            _lineVerts.Clear();
            for (int i = 0; i < cells.Length; i++)
            {
                AppendUnitCubeEdges(cells[i], expand, _lineVerts);
                // Also draw the diagonal plane x = z guide lines on bottom/top to highlight Half A vs Half B.
                Vector3 o = cells[i];
                _lineVerts.Add(o + new Vector3(0, 0, 0));
                _lineVerts.Add(o + new Vector3(1, 0, 1));
                _lineVerts.Add(o + new Vector3(0, 1, 0));
                _lineVerts.Add(o + new Vector3(1, 1, 1));
            }
            ApplyLineMesh(mesh, _lineVerts);
        }

        private void RebuildSupportColliders(List<TetraPiece> pieces)
        {
            _colliderToKey.Clear();
            for (int i = _supportColliderRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = _supportColliderRoot.GetChild(i);
                var mf = child.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    if (Application.isPlaying) Destroy(mf.sharedMesh);
                    else DestroyImmediate(mf.sharedMesh);
                }
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                TetraPiece p = pieces[i];
                if (p.Material != TetraMaterial.Support) continue;

                _verts.Clear();
                _norms.Clear();
                _tris.Clear();
                TetrahedronGeometry.AppendFlatShadedMesh(p.Key, _verts, _norms, _tris, 0f);

                var m = new Mesh { name = $"SupportCol_{p.Key}" };
                m.SetVertices(_verts);
                m.SetNormals(_norms);
                m.SetTriangles(_tris, 0);
                m.RecalculateBounds();

                var go = new GameObject($"Support_{p.Key}");
                go.transform.SetParent(_supportColliderRoot, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = m;
                _colliderToKey.Add(go, p.Key);
            }
        }

        private static Color GetPieceColor(TetraMaterial material, int tetraId)
        {
            bool halfA = TetrahedronGeometry.GetHalfColumn(tetraId) == 0;
            // Slight brightness shift by vertical rank so stacked T1/T0/T2 or T4/T3/T5 clearly separate visually.
            float rankBoost = (TetrahedronGeometry.GetVerticalRank(tetraId) - 1) * 0.055f;

            Color baseCol;
            switch (material)
            {
                case TetraMaterial.Rock: baseCol = halfA ? RockColor : RockAltTint; break;
                case TetraMaterial.Support: baseCol = halfA ? SupportColor : SupportAltTint; break;
                case TetraMaterial.Sand: baseCol = halfA ? SandColor : SandAltTint; break;
                default: baseCol = Color.magenta; break;
            }

            return new Color(
                Mathf.Clamp01(baseCol.r + rankBoost),
                Mathf.Clamp01(baseCol.g + rankBoost),
                Mathf.Clamp01(baseCol.b + rankBoost),
                1f);
        }

        private static void AppendUnitCubeEdges(Vector3Int cell, float expand, List<Vector3> outVerts)
        {
            Vector3 min = (Vector3)cell - Vector3.one * expand;
            Vector3 max = (Vector3)cell + Vector3.one * (1f + expand);

            Vector3 c0 = new Vector3(min.x, min.y, min.z);
            Vector3 c1 = new Vector3(max.x, min.y, min.z);
            Vector3 c2 = new Vector3(min.x, max.y, min.z);
            Vector3 c3 = new Vector3(max.x, max.y, min.z);
            Vector3 c4 = new Vector3(min.x, min.y, max.z);
            Vector3 c5 = new Vector3(max.x, min.y, max.z);
            Vector3 c6 = new Vector3(min.x, max.y, max.z);
            Vector3 c7 = new Vector3(max.x, max.y, max.z);

            int[,] edges =
            {
                {0,1},{1,3},{3,2},{2,0},
                {4,5},{5,7},{7,6},{6,4},
                {0,4},{1,5},{2,6},{3,7}
            };
            Vector3[] cs = { c0, c1, c2, c3, c4, c5, c6, c7 };
            for (int i = 0; i < 12; i++)
            {
                outVerts.Add(cs[edges[i, 0]]);
                outVerts.Add(cs[edges[i, 1]]);
            }
        }

        private static void ApplyLineMesh(Mesh mesh, List<Vector3> verts)
        {
            mesh.Clear();
            if (verts.Count == 0) return;

            var indices = new int[verts.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;

            mesh.SetVertices(verts);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
        }

        private MeshFilter CreateMeshChild(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_meshRoot, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = mat == _wireMat || mat == _gridCageMat || mat == _highlightGapMat || mat == _highlightSupportMat
                ? UnityEngine.Rendering.ShadowCastingMode.Off
                : UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = mr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On;

            var mesh = new Mesh { name = name + "_RuntimeMesh" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mf.sharedMesh = mesh;
            return mf;
        }

        private static Material CreateSolidMaterial(string name, Color tint, float smoothness, float metallic)
        {
            // Prefer vertex-color-capable standard/diffuse shader so each tetrahedron half & rank is clearly distinguishable.
            Shader shader = Shader.Find("Particles/Standard Surface");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            return mat;
        }

        private static Material CreateLineMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            return mat;
        }
    }
}
