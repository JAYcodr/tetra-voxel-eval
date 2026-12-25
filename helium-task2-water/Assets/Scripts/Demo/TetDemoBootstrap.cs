using System.IO;
using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Bootstraps the interactive tetrahedral river scene, target tetrahedron wireframe marker,
    /// camera presets, and concise runtime status HUD.
    /// </summary>
    public class TetDemoBootstrap : MonoBehaviour
    {
        public TetWorldController WorldController;
        public TetPlayerController Player;
        public Camera MainCamera;

        private GameObject _highlightMarker;
        private Material _markerMat;
        private Mesh _markerMesh;
        private int _cameraPreset;
        private string _statusMessage = "Ready";
        private string _savePath;

        private void Start()
        {
            _savePath = Path.Combine(Application.persistentDataPath, "tetra_water_save.json");
            InitializeDemoIfNeeded();
        }

        public void InitializeDemoIfNeeded()
        {
            if (WorldController == null)
            {
                WorldController = FindFirstObjectByType<TetWorldController>();
                if (WorldController == null)
                {
                    var go = new GameObject("TetWorld");
                    WorldController = go.AddComponent<TetWorldController>();
                }
            }

            WorldController.EnsureInitialized();
            if (WorldController.WorldData.WaterTets.Count == 0)
            {
                WorldController.BuildDemoRiverWorld();
            }

            if (Player == null)
            {
                Player = FindFirstObjectByType<TetPlayerController>();
                if (Player == null)
                {
                    var pgo = new GameObject("Player");
                    Player = pgo.AddComponent<TetPlayerController>();
                }
            }
            Player.WorldController = WorldController;
            Player.PlaceAt(10.2f, 5.5f, 2.5f);

            if (MainCamera == null)
                MainCamera = Camera.main;

            ApplyCameraPreset(0);
            CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);

            var report = WorldController.WorldData.ValidateIntegrity();
            _statusMessage = report.Summary;
        }

        public void ApplyCameraPreset(int preset)
        {
            _cameraPreset = preset % 3;
            if (MainCamera == null) return;

            switch (_cameraPreset)
            {
                case 0: // Overview looking NW across East bank, river channel, rock & North cove
                    MainCamera.transform.position = new Vector3(13.2f, 8.6f, -1.8f);
                    MainCamera.transform.LookAt(new Vector3(6.8f, 1.1f, 5.0f));
                    break;
                case 1: // Close-up on East sloped bank cell (8,1,5) & removable tet T0
                    MainCamera.transform.position = new Vector3(10.8f, 4.3f, 2.6f);
                    MainCamera.transform.LookAt(new Vector3(8.1f, 1.55f, 5.45f));
                    break;
                case 2: // Top-angled view showing connected water channel around mid-river rock
                    MainCamera.transform.position = new Vector3(7.0f, 11.4f, 0.2f);
                    MainCamera.transform.LookAt(new Vector3(6.8f, 1.0f, 4.8f));
                    break;
            }
            MainCamera.fieldOfView = 46f;
        }

        public void CreateOrUpdateTargetMarker(TetCoord coord)
        {
            bool exists = WorldController != null && WorldController.WorldData != null && WorldController.WorldData.IsOccupied(coord);

            if (_highlightMarker == null)
            {
                Transform existing = transform.Find("TargetBankTetMarker");
                if (existing != null)
                {
                    DestroyImmediate(existing.gameObject);
                }

                _highlightMarker = new GameObject("TargetBankTetMarker");
                _highlightMarker.transform.SetParent(transform, false);
                var mf = _highlightMarker.AddComponent<MeshFilter>();
                var mr = _highlightMarker.AddComponent<MeshRenderer>();
                Shader sh = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
                _markerMat = new Material(sh) { name = "Mat_TargetMarker" };
                _markerMat.color = new Color(1.0f, 0.22f, 0.12f, 0.95f);
                _markerMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                _markerMat.SetInt("_ZWrite", 0);
                _markerMat.renderQueue = 3050;
                mr.sharedMaterial = _markerMat;

                _markerMesh = new Mesh { name = "TargetTetWireframe" };
                mf.sharedMesh = _markerMesh;
            }

            _highlightMarker.SetActive(exists);
            if (!exists) return;

            TetCellDef.GetWorldVertices(coord, out var v0, out var v1, out var v2, out var v3);
            Vector3 c = (v0 + v1 + v2 + v3) * 0.25f;
            // Slightly inflate outward so the red wireframe hugs the target tetrahedron cleanly.
            v0 = c + (v0 - c) * 1.035f;
            v1 = c + (v1 - c) * 1.035f;
            v2 = c + (v2 - c) * 1.035f;
            v3 = c + (v3 - c) * 1.035f;

            _markerMesh.Clear();
            _markerMesh.SetVertices(new[] { v0, v1, v2, v3 });
            _markerMesh.SetIndices(new[]
            {
                0, 1, 0, 2, 0, 3,
                1, 2, 1, 3, 2, 3
            }, MeshTopology.Lines, 0);
            _markerMesh.RecalculateBounds();
        }

        private void Update()
        {
            if (WorldController == null || WorldController.WorldData == null) return;

            if (Input.GetKeyDown(KeyCode.R))
            {
                var res = WorldController.TryRemoveBankTet(TetWorldController.HeroRemovableBankTet);
                CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);
                if (Player != null) Player.RefreshSampleAtCurrentPosition();
                _statusMessage = $"Remove {TetWorldController.HeroRemovableBankTet}: {res} | Rebuilt chunks={WorldController.LastOperationRebuiltChunks}/{WorldController.Chunks.Count}";
            }
            else if (Input.GetKeyDown(KeyCode.K))
            {
                WorldController.SaveWorld(_savePath);
                _statusMessage = $"Saved JSON -> {_savePath}";
            }
            else if (Input.GetKeyDown(KeyCode.L))
            {
                if (File.Exists(_savePath))
                {
                    WorldController.LoadWorld(_savePath);
                    CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);
                    if (Player != null) Player.RefreshSampleAtCurrentPosition();
                    _statusMessage = $"Loaded JSON <- {_savePath}";
                }
            }
            else if (Input.GetKeyDown(KeyCode.Tab))
            {
                ApplyCameraPreset(_cameraPreset + 1);
            }
            else if (Input.GetKeyDown(KeyCode.E))
            {
                WorldController.SetEdgeOverlayVisible(!WorldController.ShowTetraEdges);
            }
        }

        private void OnGUI()
        {
            if (WorldController == null || WorldController.WorldData == null) return;
            var w = WorldController.WorldData;

            GUILayout.BeginArea(new Rect(14, 14, 430, 195), GUI.skin.box);
            GUILayout.Label($"<b>TetraWater Task 2</b> | Unity 6 (6 Kuhn Tets/Cell)");
            GUILayout.Label($"Water: {w.WaterTets.Count} | Bed: {w.RiverbedTets.Count} | Bank: {w.RiverbankTets.Count} | Solid: {w.SolidTets.Count}");
            GUILayout.Label($"Channels: {w.WaterChannelCount} (max {w.MaxChannelSize} tets) | Boundary Faces: {w.TotalBoundaryFaceCount}");
            GUILayout.Label($"Chunks: {WorldController.Chunks.Count} | Last Local Rebuild: {WorldController.LastOperationRebuiltChunks} chunk(s)");
            if (Player != null)
            {
                var s = Player.CurrentSample;
                string blockNote = Player.LastMoveBlocked ? $" [BLOCKED: {Player.LastBlockReason}]" : "";
                GUILayout.Label($"Player: ({Player.transform.position.x:F2}, {Player.transform.position.y:F2}, {Player.transform.position.z:F2}) | {s.Status}{blockNote}");
                GUILayout.Label($"GroundTet: {s.GroundTet} | WaterDepth: {s.WaterDepth:F2}m | Slope: {s.SlopeAngleDeg:F1}° | HitY: {Player.PhysicsHitY:F2}");
            }
            GUILayout.Label($"Status: {_statusMessage}");
            GUILayout.Label("Keys: WASD Move | R Remove Bank Tet | K/L Save/Load | Tab Cam | E Edges");
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            if (_markerMesh != null) DestroyImmediate(_markerMesh);
            if (_markerMat != null) DestroyImmediate(_markerMat);
        }
    }
}
