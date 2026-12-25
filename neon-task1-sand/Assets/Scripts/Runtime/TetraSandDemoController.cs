using System.Collections.Generic;
using System.IO;
using TetraSand.Core;
using UnityEngine;

namespace TetraSand.Runtime
{
    /// <summary>
    /// Visible Unity runtime verification scene controller demonstrating all 5 acceptance scenarios:
    ///   Station 1 (x=0): Independent single sand tetrahedron falling onto rock.
    ///   Station 2 (x=3): Partial gap vs solid support (Half A empty, Half B rock in y=0).
    ///   Station 3 (x=6): Intra-cell support & continued falling after removing support rock (6,2,0):T1.
    ///   Station 4 (x=9): Multi-sand deterministic stack across cells and tetra indices.
    ///   Station 5 (x=12): Save & reload verification structure.
    /// </summary>
    public sealed class TetraSandDemoController : MonoBehaviour
    {
        public static readonly TetraKey RemovableSupportKey = new TetraKey(6, 2, 0, 1);

        [Header("Simulation Settings")]
        [SerializeField] private float stepIntervalSeconds = 0.35f;
        [SerializeField] private bool autoPlay = true;
        [SerializeField] private float tetraInset = 0.03f;

        [Header("Rendering")]
        [SerializeField] private Material tetraMaterial;
        [SerializeField] private Material wireframeMaterial;

        public TetraWorld World { get; private set; }
        public Mesh WorldMesh { get; private set; }
        public Mesh WireframeMesh { get; private set; }
        public string LastActionSummary { get; private set; } = "Initialized";

        private MeshFilter _worldMeshFilter;
        private MeshFilter _wireframeMeshFilter;
        private float _accumulator;
        private string _saveFilePath;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (World != null) return;

            World = new TetraWorld(minY: 0);
            _saveFilePath = Path.Combine(Application.persistentDataPath, "tetra_sand_demo_save.json");

            SetupRenderObjects();
            BuildVerificationScenario();
        }

        private void SetupRenderObjects()
        {
            if (tetraMaterial == null)
            {
                Shader shader = Shader.Find("TetraSand/VertexColorLit");
                if (shader == null) shader = Shader.Find("Standard");
                tetraMaterial = new Material(shader) { name = "TetraVertexLitMat" };
            }

            if (wireframeMaterial == null)
            {
                Shader lineShader = Shader.Find("Sprites/Default");
                if (lineShader == null) lineShader = Shader.Find("Unlit/Color");
                wireframeMaterial = new Material(lineShader) { name = "WireframeMat" };
            }

            Transform existingMesh = transform.Find("TetraWorldRenderer");
            GameObject meshGo = existingMesh != null ? existingMesh.gameObject : new GameObject("TetraWorldRenderer");
            meshGo.transform.SetParent(transform, false);
            _worldMeshFilter = meshGo.GetComponent<MeshFilter>();
            if (_worldMeshFilter == null) _worldMeshFilter = meshGo.AddComponent<MeshFilter>();
            MeshRenderer mr = meshGo.GetComponent<MeshRenderer>();
            if (mr == null) mr = meshGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = tetraMaterial;

            Transform existingWire = transform.Find("UnitCellWireframe");
            GameObject wireGo = existingWire != null ? existingWire.gameObject : new GameObject("UnitCellWireframe");
            wireGo.transform.SetParent(transform, false);
            _wireframeMeshFilter = wireGo.GetComponent<MeshFilter>();
            if (_wireframeMeshFilter == null) _wireframeMeshFilter = wireGo.AddComponent<MeshFilter>();
            MeshRenderer wmr = wireGo.GetComponent<MeshRenderer>();
            if (wmr == null) wmr = wireGo.AddComponent<MeshRenderer>();
            wmr.sharedMaterial = wireframeMaterial;

            WorldMesh = new Mesh { name = "TetraWorldMesh" };
            WireframeMesh = new Mesh { name = "UnitCellWireframeMesh" };
            _worldMeshFilter.sharedMesh = WorldMesh;
            _wireframeMeshFilter.sharedMesh = WireframeMesh;

            RebuildWireframeGrid();
        }

        private void RebuildWireframeGrid()
        {
            var cells = new List<Vector3Int>();
            int[] stationXs = { 0, 3, 6, 9, 12 };
            foreach (int sx in stationXs)
            {
                for (int y = 0; y <= 4; y++)
                {
                    cells.Add(new Vector3Int(sx, y, 0));
                }
            }
            TetraMeshBuilder.BuildUnitCellGridMesh(cells, WireframeMesh);
        }

        public void BuildVerificationScenario()
        {
            EnsureInitialized();
            World.Clear();
            World.MinY = 0;

            // Station 1 (x=0): Independent single sand tetrahedron falling onto a single rock tetrahedron
            World.SetVoxel(0, 0, 0, 2, VoxelMaterial.Rock); // T2 top of cell 0
            World.SetVoxel(0, 4, 0, 1, VoxelMaterial.Sand); // T1 falls to (0,1,0):T1

            // Station 2 (x=3): Partial gap vs solid support inside cell (3,0,0)
            // Half B (T3, T4, T5) is solid Rock; Half A (T0, T1, T2) is completely EMPTY.
            World.SetVoxel(3, 0, 0, 3, VoxelMaterial.Rock);
            World.SetVoxel(3, 0, 0, 4, VoxelMaterial.Rock);
            World.SetVoxel(3, 0, 0, 5, VoxelMaterial.Rock);
            World.SetVoxel(3, 4, 0, 1, VoxelMaterial.Sand); // Half A -> falls through gap into (3,0,0):T1
            World.SetVoxel(3, 4, 0, 4, VoxelMaterial.Sand); // Half B -> stopped by rock at (3,1,0):T4

            // Station 3 (x=6): Intra-cell support + support removal
            World.SetVoxel(6, 0, 0, 1, VoxelMaterial.Rock); // Base rock at bottom
            World.SetVoxel(RemovableSupportKey, VoxelMaterial.Rock); // Removable mid-air rock (6,2,0):T1
            World.SetVoxel(6, 4, 0, 2, VoxelMaterial.Sand); // T2 stops at (6,2,0):T2, then falls to (6,0,0):T2 when support removed

            // Station 4 (x=9): Multi-sand deterministic stack
            World.SetVoxel(9, 0, 0, 2, VoxelMaterial.Rock);
            World.SetVoxel(9, 0, 0, 5, VoxelMaterial.Rock);
            World.SetVoxel(9, 3, 0, 1, VoxelMaterial.Sand);
            World.SetVoxel(9, 3, 0, 0, VoxelMaterial.Sand);
            World.SetVoxel(9, 3, 0, 2, VoxelMaterial.Sand);
            World.SetVoxel(9, 4, 0, 1, VoxelMaterial.Sand);
            World.SetVoxel(9, 4, 0, 4, VoxelMaterial.Sand);

            // Station 5 (x=12): Save & reload verification structure
            World.SetVoxel(12, 0, 0, 4, VoxelMaterial.Rock);
            World.SetVoxel(12, 1, 0, 3, VoxelMaterial.Rock);
            World.SetVoxel(12, 3, 0, 5, VoxelMaterial.Sand);
            World.SetVoxel(12, 4, 0, 0, VoxelMaterial.Sand);

            _accumulator = 0f;
            LastActionSummary = "Scenario Reset (5 Stations)";
            RebuildMesh();
        }

        public SandStepResult StepOnce()
        {
            EnsureInitialized();
            SandStepResult res = World.StepSand();
            LastActionSummary = $"Step #{res.StepIndex}: Moved {res.MovedCount} | Sand={res.TotalSandCount} Rock={res.TotalRockCount}";
            RebuildMesh();
            return res;
        }

        public bool RemoveStation3Support()
        {
            EnsureInitialized();
            bool removed = World.RemoveVoxel(RemovableSupportKey);
            LastActionSummary = removed
                ? $"Removed support rock at {RemovableSupportKey}"
                : $"Support rock {RemovableSupportKey} already removed";
            RebuildMesh();
            return removed;
        }

        public string SaveStateToJson()
        {
            EnsureInitialized();
            string json = TetraWorldSerializer.SaveToJson(World);
            if (!string.IsNullOrEmpty(_saveFilePath))
            {
                TetraWorldSerializer.SaveToFile(World, _saveFilePath);
            }
            LastActionSummary = $"Saved {World.OccupiedCount} tetrahedra";
            return json;
        }

        public void LoadStateFromJson(string json)
        {
            EnsureInitialized();
            TetraWorldSerializer.LoadFromJson(World, json);
            LastActionSummary = $"Loaded {World.OccupiedCount} tetrahedra (Step #{World.StepCount})";
            RebuildMesh();
        }

        public void RebuildMesh()
        {
            if (World == null || WorldMesh == null) return;
            TetraKey? highlight = World.GetVoxel(RemovableSupportKey) == VoxelMaterial.Rock
                ? RemovableSupportKey
                : (TetraKey?)null;
            TetraMeshBuilder.BuildWorldMesh(World, WorldMesh, tetraInset, highlight);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space)) StepOnce();
            if (Input.GetKeyDown(KeyCode.P)) autoPlay = !autoPlay;
            if (Input.GetKeyDown(KeyCode.R)) BuildVerificationScenario();
            if (Input.GetKeyDown(KeyCode.X)) RemoveStation3Support();
            if (Input.GetKeyDown(KeyCode.S)) SaveStateToJson();
            if (Input.GetKeyDown(KeyCode.L) && File.Exists(_saveFilePath))
            {
                TetraWorldSerializer.LoadFromFile(World, _saveFilePath);
                LastActionSummary = $"Reloaded from disk ({World.OccupiedCount} tetrahedra)";
                RebuildMesh();
            }

            if (autoPlay)
            {
                _accumulator += Time.deltaTime;
                if (_accumulator >= stepIntervalSeconds)
                {
                    _accumulator -= stepIntervalSeconds;
                    StepOnce();
                }
            }
        }

        private void OnGUI()
        {
            if (World == null) return;
            GUILayout.BeginArea(new Rect(14, 14, 520, 170), GUI.skin.box);
            GUILayout.Label("<b>TetraSand — Unity 6 Tetrahedral Gravity Verification</b>");
            GUILayout.Label($"Status: {LastActionSummary}");
            GUILayout.Label($"Step: {World.StepCount} | Sand: {World.CountByMaterial(VoxelMaterial.Sand)} | Rock: {World.CountByMaterial(VoxelMaterial.Rock)} | Total: {World.OccupiedCount}");
            GUILayout.Label("Stations: [x=0] Single Fall | [x=3] Partial Gap | [x=6] Support Removal (Red) | [x=9] Multi-Stack | [x=12] Save/Reload");
            GUILayout.Label("Controls: [Space] Step | [P] Play/Pause | [X] Remove Red Support | [S] Save | [L] Load | [R] Reset");
            GUILayout.EndArea();
        }
    }
}
