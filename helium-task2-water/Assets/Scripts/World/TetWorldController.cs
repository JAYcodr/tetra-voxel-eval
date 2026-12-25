using System.Collections.Generic;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Manages the tetrahedral water world, chunk views, materials, demo river layout,
    /// local boundary updates, and JSON save/load.
    /// </summary>
    public class TetWorldController : MonoBehaviour
    {
        public int ChunkSize = 4;
        public bool ShowTetraEdges = true;

        public TetWorldData WorldData { get; private set; }
        public IReadOnlyDictionary<Vector3Int, TetChunkView> Chunks => _chunks;

        public int TotalChunkRebuilds { get; private set; }
        public int LastOperationRebuiltChunks { get; private set; }
        public List<Vector3Int> LastRebuiltChunkCoords { get; } = new List<Vector3Int>();

        /// <summary>Key removable riverbank tetrahedron showcased in the demo scene.</summary>
        public static readonly TetCoord HeroRemovableBankTet = new TetCoord(8, 1, 5, 0);

        private readonly Dictionary<Vector3Int, TetChunkView> _chunks = new Dictionary<Vector3Int, TetChunkView>();
        private Transform _chunkRoot;

        private Material _solidMat;
        private Material _riverbedMat;
        private Material _riverbankMat;
        private Material _waterMat;
        private Material _edgeMat;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (WorldData != null && _chunkRoot != null) return;

            WorldData = new TetWorldData(ChunkSize);
            WorldData.OnLocalChunksDirty += HandleLocalChunksDirty;

            var existing = transform.Find("Chunks");
            if (existing != null)
            {
                _chunkRoot = existing;
            }
            else
            {
                var rootGo = new GameObject("Chunks");
                rootGo.transform.SetParent(transform, false);
                _chunkRoot = rootGo.transform;
            }

            EnsureMaterials();
        }

        private void EnsureMaterials()
        {
            if (_solidMat != null) return;

            // Use Built-in Vertex Color shader so per-face colors render reliably in all environments (including Metal batchmode).
            Shader vertexOpaque = Shader.Find("Sprites/Default");
            Shader standard = Shader.Find("Standard");

            _solidMat = CreateOpaqueVertexColorMaterial("Mat_SolidLandRock", standard, vertexOpaque);
            _riverbedMat = CreateOpaqueVertexColorMaterial("Mat_Riverbed", standard, vertexOpaque);
            _riverbankMat = CreateOpaqueVertexColorMaterial("Mat_Riverbank", standard, vertexOpaque);
            _waterMat = CreateTransparentWaterMaterial("Mat_Water");
            _edgeMat = CreateEdgeMaterial("Mat_TetEdges");
        }

        private static Material CreateOpaqueVertexColorMaterial(string matName, Shader standard, Shader fallback)
        {
            // Prefer custom LitVertexColor shader if present in project; fallback cleanly to Unlit/Sprites-Default.
            Shader litVertex = Shader.Find("TetraWater/LitVertexColor");
            if (litVertex != null)
            {
                var m = new Material(litVertex) { name = matName };
                return m;
            }

            var mat = new Material(fallback != null ? fallback : standard) { name = matName };
            return mat;
        }

        private static Material CreateTransparentWaterMaterial(string matName)
        {
            Shader waterShader = Shader.Find("TetraWater/WaterVertexColor");
            if (waterShader != null)
            {
                return new Material(waterShader) { name = matName };
            }

            Shader fallback = Shader.Find("Sprites/Default");
            var m = new Material(fallback) { name = matName };
            return m;
        }

        private static Material CreateEdgeMaterial(string matName)
        {
            Shader sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            var mat = new Material(sh) { name = matName };
            mat.color = new Color(0.08f, 0.12f, 0.16f, 0.34f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mat.renderQueue = 3010;
            return mat;
        }

        public void SetEdgeOverlayVisible(bool visible)
        {
            ShowTetraEdges = visible;
            foreach (var kv in _chunks)
            {
                if (kv.Value != null && kv.Value.EdgeOverlayFilter != null)
                    kv.Value.EdgeOverlayFilter.gameObject.SetActive(visible);
            }
        }

        /// <summary>
        /// Builds the canonical river demo world:
        ///   Grid footprint: X in [0..13], Y in [0..2], Z in [0..9]
        ///   - East plateau (X=9..13, Y=1): Dry Land top at Y=2.0
        ///   - East sloped riverbank (X=8, Y=1):
        ///       {T0, T1, T4} = Riverbank (exact 45° slope y = x - 7)
        ///       {T2, T3, T5} = Water (rests directly on bank slope; top at Y=2.0)
        ///       -> Upper half (X ~ 8.55..9.0) is ShallowShore (walkable!) inside a mixed water+bank cell
        ///       -> Lower half (X ~ 8.0..8.55) is DeepWater (blocked!)
        ///   - River channel (X=5..7):
        ///       X=6 is extra deep (Y=0 and Y=1 Water = 2.0m deep over Riverbed at Y=0.0)
        ///       X=5, 7 are deep (Y=1 Water = 1.0m deep over Riverbed at Y=1.0)
        ///   - North cove sloped bank (Z=8, X=5..7, Y=1):
        ///       {T1, T3, T4} = Riverbank (exact 45° slope rising along +Z)
        ///       {T0, T2, T5} = Water
        ///   - Mid-river Rock outcrop (X=6, Z=3..4): solid granite tetrahedra rising to Y=3.0 (zero water overlap)
        ///   - West shelf & raised bank (X=0..4)
        /// </summary>
        public void BuildDemoRiverWorld()
        {
            EnsureInitialized();
            WorldData.Clear();
            ClearAllChunkObjects();
            TotalChunkRebuilds = 0;
            LastOperationRebuiltChunks = 0;
            LastRebuiltChunkCoords.Clear();

            var landData = new SolidTerrainTetData { IsRock = false, MaterialTag = "grass_land" };
            var rockData = new SolidTerrainTetData { IsRock = true, MaterialTag = "granite_rock" };
            var bedData = new RiverbedTetData { Substrate = "gravel", Roughness = 0.72f, Stability = 0.95f };
            var bankData = new RiverbankTetData { BankMaterial = "sandy_soil", IsErodible = true };
            var waterData = new WaterTetData { FlowHintX = 0f, FlowHintZ = 1f, Salinity = 0f };

            // Base foundation layer Y = 0 across X=[0..13], Z=[0..9]
            for (int x = 0; x <= 13; x++)
            {
                for (int z = 0; z <= 9; z++)
                {
                    // Deep center trench at X=6, Z=[1..7] uses Water at Y=0 (supported by Riverbed at Y=-1)
                    if (x == 6 && z >= 1 && z <= 7)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                        {
                            WorldData.TrySetRiverbed(new TetCoord(x, -1, z, t), bedData, notify: false);
                            // Mid-river rock base sits solidly inside the river channel.
                            if (z == 3 || z == 4)
                                WorldData.TrySetSolid(new TetCoord(x, 0, z, t), rockData, notify: false);
                            else
                                WorldData.TrySetWater(new TetCoord(x, 0, z, t), waterData, notify: false);
                        }
                        continue;
                    }

                    // Adjacent riverbed cells under the water channel & shallow banks
                    bool isChannelOrBank = x >= 4 && x <= 8 && z >= 1 && z <= 8;
                    for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                    {
                        if (isChannelOrBank)
                            WorldData.TrySetRiverbed(new TetCoord(x, 0, z, t), bedData, notify: false);
                        else
                            WorldData.TrySetSolid(new TetCoord(x, 0, z, t), landData, notify: false);
                    }
                }
            }

            // Main layer Y = 1
            for (int x = 0; x <= 13; x++)
            {
                for (int z = 0; z <= 9; z++)
                {
                    // North boundary land wall (Z = 9)
                    if (z == 9)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetSolid(new TetCoord(x, 1, z, t), landData, notify: false);
                        continue;
                    }

                    // East dry land plateau (X = 9..13)
                    if (x >= 9)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetSolid(new TetCoord(x, 1, z, t), landData, notify: false);
                        continue;
                    }

                    // West dry land plateau (X = 0..2)
                    if (x <= 2)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetSolid(new TetCoord(x, 1, z, t), landData, notify: false);
                        continue;
                    }

                    // South boundary land wall (Z = 0)
                    if (z == 0)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetSolid(new TetCoord(x, 1, z, t), landData, notify: false);
                        continue;
                    }

                    // East sloped riverbank (X = 8, Z = 1..8):
                    // Exact Kuhn half-cube x >= y -> {T0, T1, T4} = Riverbank
                    // Complementary half-cube x <= y -> {T2, T3, T5} = Water
                    if (x == 8)
                    {
                        if (z == 8)
                        {
                            // Corner transition blending East & North banks into solid land.
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 0), bankData, notify: false);
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 1), bankData, notify: false);
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 3), bankData, notify: false);
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 4), bankData, notify: false);
                            WorldData.TrySetWater(new TetCoord(x, 1, z, 2), waterData, notify: false);
                            WorldData.TrySetWater(new TetCoord(x, 1, z, 5), waterData, notify: false);
                        }
                        else
                        {
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 0), bankData, notify: false);
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 1), bankData, notify: false);
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 4), bankData, notify: false);

                            WorldData.TrySetWater(new TetCoord(x, 1, z, 2), waterData, notify: false);
                            WorldData.TrySetWater(new TetCoord(x, 1, z, 3), waterData, notify: false);
                            WorldData.TrySetWater(new TetCoord(x, 1, z, 5), waterData, notify: false);
                        }
                        continue;
                    }

                    // North cove sloped riverbank (Z = 8, X = 4..7):
                    // Exact Kuhn half-cube z >= y -> {T1, T3, T4} = Riverbank (45° slope rising toward +Z)
                    // Complementary half-cube z <= y -> {T0, T2, T5} = Water
                    if (z == 8 && x >= 4 && x <= 7)
                    {
                        WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 1), bankData, notify: false);
                        WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 3), bankData, notify: false);
                        WorldData.TrySetRiverbank(new TetCoord(x, 1, z, 4), bankData, notify: false);

                        WorldData.TrySetWater(new TetCoord(x, 1, z, 0), waterData, notify: false);
                        WorldData.TrySetWater(new TetCoord(x, 1, z, 2), waterData, notify: false);
                        WorldData.TrySetWater(new TetCoord(x, 1, z, 5), waterData, notify: false);
                        continue;
                    }

                    // West bank edge (X = 3, Z = 1..8): stepped land + partial angled bank tets
                    if (x == 3)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetRiverbank(new TetCoord(x, 1, z, t), bankData, notify: false);
                        continue;
                    }

                    // West shelf (X = 4, Z = 1..7): submerged gravel shelf + water channel
                    if (x == 4)
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetWater(new TetCoord(x, 1, z, t), waterData, notify: false);
                        continue;
                    }

                    // Mid-river Rock outcrop (X = 6, Z = 3..4): solid rock completely displaces water
                    if (x == 6 && (z == 3 || z == 4))
                    {
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                            WorldData.TrySetSolid(new TetCoord(x, 1, z, t), rockData, notify: false);
                        continue;
                    }

                    // Main deep river channel (X = 5..7, Z = 1..7)
                    for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                        WorldData.TrySetWater(new TetCoord(x, 1, z, t), waterData, notify: false);
                }
            }

            // Crown of the mid-river Rock boulder at Y = 2 (angular tetrahedral rock peak)
            WorldData.TrySetSolid(new TetCoord(6, 2, 3, 0), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(6, 2, 3, 1), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(6, 2, 3, 4), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(6, 2, 4, 1), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(6, 2, 4, 4), rockData, notify: false);

            // Small decorative rock on the East dry land far from the shore (shows land rock barrier)
            WorldData.TrySetSolid(new TetCoord(11, 2, 2, 0), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(11, 2, 2, 1), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(11, 2, 2, 2), rockData, notify: false);
            WorldData.TrySetSolid(new TetCoord(11, 2, 2, 4), rockData, notify: false);

            // Subtle land hillock on the West plateau
            WorldData.TrySetSolid(new TetCoord(1, 2, 7, 0), landData, notify: false);
            WorldData.TrySetSolid(new TetCoord(1, 2, 7, 1), landData, notify: false);
            WorldData.TrySetSolid(new TetCoord(1, 2, 7, 4), landData, notify: false);

            WorldData.RebuildAllDerivedState();
            RebuildAllChunks();
        }

        public PlacementResult TryRemoveBankTet(TetCoord coord)
        {
            EnsureInitialized();
            LastOperationRebuiltChunks = 0;
            LastRebuiltChunkCoords.Clear();
            return WorldData.TryRemoveRiverbankTet(coord, notify: true);
        }

        public void SaveWorld(string filePath)
        {
            EnsureInitialized();
            TetWorldSaveSystem.SaveToFile(WorldData, filePath);
        }

        public void LoadWorld(string filePath)
        {
            EnsureInitialized();
            ClearAllChunkObjects();
            TetWorldSaveSystem.LoadFromFile(WorldData, filePath);
            RebuildAllChunks();
        }

        private void HandleLocalChunksDirty(IReadOnlyCollection<Vector3Int> dirtyChunks)
        {
            LastRebuiltChunkCoords.Clear();
            int rebuilt = 0;
            foreach (Vector3Int chunkCoord in dirtyChunks)
            {
                if (!_chunks.ContainsKey(chunkCoord)) continue;
                RebuildSingleChunk(chunkCoord);
                LastRebuiltChunkCoords.Add(chunkCoord);
                rebuilt++;
            }
            LastOperationRebuiltChunks = rebuilt;
        }

        public void RebuildAllChunks()
        {
            EnsureInitialized();
            LastRebuiltChunkCoords.Clear();
            var occupiedChunks = WorldData.GetAllOccupiedChunks();
            foreach (var cc in occupiedChunks)
            {
                RebuildSingleChunk(cc);
                LastRebuiltChunkCoords.Add(cc);
            }
            LastOperationRebuiltChunks = occupiedChunks.Count;
        }

        private void RebuildSingleChunk(Vector3Int chunkCoord)
        {
            if (!_chunks.TryGetValue(chunkCoord, out var view) || view == null)
            {
                var go = new GameObject();
                go.transform.SetParent(_chunkRoot, false);
                view = go.AddComponent<TetChunkView>();
                view.Initialize(chunkCoord, _solidMat, _riverbedMat, _riverbankMat, _waterMat, _edgeMat);
                if (view.EdgeOverlayFilter != null)
                    view.EdgeOverlayFilter.gameObject.SetActive(ShowTetraEdges);
                _chunks[chunkCoord] = view;
            }

            view.Rebuild(WorldData);
            TotalChunkRebuilds++;
        }

        private void ClearAllChunkObjects()
        {
            foreach (var kv in _chunks)
            {
                if (kv.Value != null)
                    DestroyImmediate(kv.Value.gameObject);
            }
            _chunks.Clear();

            if (_chunkRoot != null)
            {
                for (int i = _chunkRoot.childCount - 1; i >= 0; i--)
                {
                    DestroyImmediate(_chunkRoot.GetChild(i).gameObject);
                }
            }
        }

        public List<BoundaryFaceRecord> GetAllBoundaryFaces()
        {
            var all = new List<BoundaryFaceRecord>();
            foreach (var kv in _chunks)
            {
                if (kv.Value != null)
                    all.AddRange(kv.Value.BoundaryFaces);
            }
            return all;
        }

        public int GetChunkRebuildCount(Vector3Int chunkCoord)
        {
            return _chunks.TryGetValue(chunkCoord, out var view) ? view.RebuildCount : 0;
        }

        private void OnDestroy()
        {
            if (WorldData != null)
                WorldData.OnLocalChunksDirty -= HandleLocalChunksDirty;
            if (_solidMat != null) DestroyImmediate(_solidMat);
            if (_riverbedMat != null) DestroyImmediate(_riverbedMat);
            if (_riverbankMat != null) DestroyImmediate(_riverbankMat);
            if (_waterMat != null) DestroyImmediate(_waterMat);
            if (_edgeMat != null) DestroyImmediate(_edgeMat);
        }
    }
}
