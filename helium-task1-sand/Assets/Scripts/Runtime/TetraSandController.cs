using System.IO;
using HeliumTetraSand.Core;
using UnityEngine;

namespace HeliumTetraSand.Runtime
{
    /// <summary>
    /// Visible runtime controller driving deterministic fixed-step simulation,
    /// interactive support removal, JSON save/load, and minimalist verification HUD.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(TetraWorldView))]
    public sealed class TetraSandController : MonoBehaviour
    {
        [Header("Simulation")]
        [SerializeField] private float stepIntervalSeconds = 0.30f;
        [SerializeField] private bool autoPlay = false;

        [Header("UI")]
        [SerializeField] private bool showHud = true;

        private TetraWorldView _view;
        private TetraWorld _world;
        private float _accumulator;
        private string _statusMessage = "Ready. Press Step/Play or remove a Support tetrahedron.";
        private bool _orbiting;
        private Vector3 _lastMousePos;
        private readonly Vector3 _pivot = new Vector3(4.9f, 2.2f, 1.3f);

        private GUIStyle _panelStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _tagStyle;

        public TetraWorld World => _world;
        public string StatusMessage
        {
            get => _statusMessage;
            set => _statusMessage = value;
        }

        private string DefaultSavePath => Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            "VerificationOutput",
            "interactive_save.json");

        private void OnEnable()
        {
            _view = GetComponent<TetraWorldView>();
            if (_world == null)
            {
                _world = DemoScenarios.BuildShowcaseWorld();
            }
            if (_view != null)
            {
                _view.RebuildMesh(_world);
            }
        }

        private void Awake()
        {
            _view = GetComponent<TetraWorldView>();
            if (_world == null)
            {
                _world = DemoScenarios.BuildShowcaseWorld();
            }
            _view.RebuildMesh(_world);
        }

        public void SetWorldState(TetraWorld world, string status = null)
        {
            _world = world;
            if (_view == null) _view = GetComponent<TetraWorldView>();
            _view.RebuildMesh(_world);
            if (!string.IsNullOrEmpty(status))
                _statusMessage = status;
        }

        public void StepOnce()
        {
            int moved = _world.FixedStep();
            _view.RebuildMesh(_world);
            var inv = _world.ValidateInvariants();
            _statusMessage = inv.IsValid
                ? $"Tick {_world.Tick}: moved {moved} sand tetrahedra."
                : $"INVARIANT ERROR: {inv.Error}";
        }

        public void RemoveSupportKey(TetraKey key)
        {
            if (_world.TryRemoveSupport(key, out TetraPiece removed))
            {
                _view.RebuildMesh(_world);
                _statusMessage = $"Removed Support {removed.Key} (#{removed.PieceId}).";
            }
            else
            {
                _statusMessage = $"No Support at {key}.";
            }
        }

        public void SaveSnapshot()
        {
            TetraSaveSystem.SaveToFile(_world, DefaultSavePath);
            _statusMessage = $"Saved {_world.PieceCount} pieces @ tick {_world.Tick} -> {Path.GetFileName(DefaultSavePath)}";
        }

        public void LoadSnapshot()
        {
            _world.Clear();
            if (TetraSaveSystem.TryLoadFromFile(DefaultSavePath, _world, out string err))
            {
                _view.RebuildMesh(_world);
                _statusMessage = $"Loaded {_world.PieceCount} pieces @ tick {_world.Tick} (hash {_world.ComputeStateHash():X16})";
            }
            else
            {
                _statusMessage = $"Load failed: {err}";
            }
        }

        public void ResetShowcase()
        {
            _accumulator = 0f;
            _world = DemoScenarios.BuildShowcaseWorld();
            _view.RebuildMesh(_world);
            _statusMessage = "Showcase reset to Tick 0.";
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                autoPlay = !autoPlay;
                _statusMessage = autoPlay ? "Simulation running." : "Simulation paused.";
            }
            if (Input.GetKeyDown(KeyCode.N)) StepOnce();
            if (Input.GetKeyDown(KeyCode.Alpha1)) RemoveSupportKey(DemoScenarios.PrimaryRemovableSupportA);
            if (Input.GetKeyDown(KeyCode.Alpha2)) RemoveSupportKey(DemoScenarios.PrimaryRemovableSupportB);
            if (Input.GetKeyDown(KeyCode.Alpha3)) RemoveSupportKey(DemoScenarios.StackRemovableSupport);
            if (Input.GetKeyDown(KeyCode.S)) SaveSnapshot();
            if (Input.GetKeyDown(KeyCode.L)) LoadSnapshot();
            if (Input.GetKeyDown(KeyCode.R)) ResetShowcase();

            HandleCameraAndClick();

            if (autoPlay)
            {
                _accumulator += Time.deltaTime;
                while (_accumulator >= stepIntervalSeconds)
                {
                    _accumulator -= stepIntervalSeconds;
                    int moved = _world.FixedStep();
                    _view.RebuildMesh(_world);
                    if (moved == 0)
                    {
                        autoPlay = false;
                        _statusMessage = $"Settled at tick {_world.Tick}.";
                        break;
                    }
                }
            }
        }

        private void HandleCameraAndClick()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            if (Input.GetMouseButtonDown(1))
            {
                _orbiting = true;
                _lastMousePos = Input.mousePosition;
            }
            if (Input.GetMouseButtonUp(1))
            {
                _orbiting = false;
            }
            if (_orbiting)
            {
                Vector3 delta = Input.mousePosition - _lastMousePos;
                _lastMousePos = Input.mousePosition;
                cam.transform.RotateAround(_pivot, Vector3.up, delta.x * 0.25f);
                cam.transform.RotateAround(_pivot, cam.transform.right, -delta.y * 0.25f);
                cam.transform.LookAt(_pivot);
            }

            // Left-click directly on a Support tetrahedron removes only that (cell, tetraId) piece.
            if (Input.GetMouseButtonDown(0) && Input.mousePosition.x > 290f)
            {
                Ray ray = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, 100f))
                {
                    if (_view.TryResolveSupportKey(hit.collider.gameObject, out TetraKey key))
                    {
                        RemoveSupportKey(key);
                    }
                }
            }
        }

        private void EnsureStyles()
        {
            if (_panelStyle != null) return;

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(10, 10, 8, 8)
            };
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            _headerStyle.normal.textColor = new Color(0.95f, 0.97f, 1f);

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true
            };
            _labelStyle.normal.textColor = new Color(0.85f, 0.90f, 0.96f);

            _tagStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _tagStyle.normal.textColor = Color.white;
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || !showHud || _world == null) return;
            EnsureStyles();

            var inv = _world.ValidateInvariants();

            GUILayout.BeginArea(new Rect(12, 12, 275, 420), _panelStyle);
            GUILayout.Label("Tetrahedron Sand (6-Tet Cell)", _headerStyle);
            GUILayout.Label($"Tick: {_world.Tick}   Moves: {_world.TotalMoves}", _labelStyle);
            GUILayout.Label($"Rock: {inv.RockCount} | Support: {inv.SupportCount} | Sand: {inv.SandCount}", _labelStyle);
            GUILayout.Label($"Total: {inv.TotalCount}   Invariants: {(inv.IsValid ? "OK" : "FAIL")}", _labelStyle);
            GUILayout.Label($"Hash: {_world.ComputeStateHash():X16}", _labelStyle);
            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(autoPlay ? "Pause (Space)" : "Play (Space)"))
                autoPlay = !autoPlay;
            if (GUILayout.Button("Step +1 (N)"))
                StepOnce();
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            if (GUILayout.Button("Remove Support A (6,2,1;T2) [1]"))
                RemoveSupportKey(DemoScenarios.PrimaryRemovableSupportA);
            if (GUILayout.Button("Remove Support B (6,2,1;T5) [2]"))
                RemoveSupportKey(DemoScenarios.PrimaryRemovableSupportB);
            if (GUILayout.Button("Remove Stack Support (8,2,1;T2) [3]"))
                RemoveSupportKey(DemoScenarios.StackRemovableSupport);

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save JSON (S)")) SaveSnapshot();
            if (GUILayout.Button("Load JSON (L)")) LoadSnapshot();
            GUILayout.EndHorizontal();

            if (GUILayout.Button("Reset Showcase (R)"))
                ResetShowcase();

            GUILayout.Space(6);
            GUILayout.Label("Legend: Gold=Sand  Teal=Support  Gray=Rock", _labelStyle);
            GUILayout.Label("Orange cage: (3,2,1) partial rock T5 only", _labelStyle);
            GUILayout.Label("Cyan cage: split supports inside one cell", _labelStyle);
            GUILayout.Space(4);
            GUILayout.Label(_statusMessage, _labelStyle);
            GUILayout.EndArea();

            // World-projected crisp zone tags
            Camera cam = Camera.main;
            if (cam != null)
            {
                DrawWorldTag(cam, new Vector3(1.0f, 6.25f, 1.5f), "Zone A: Solo Fall");
                DrawWorldTag(cam, new Vector3(3.5f, 6.25f, 1.5f), "Zone B: Local Gap (3,2,1)");
                DrawWorldTag(cam, new Vector3(6.5f, 6.25f, 1.5f), "Zone C: Split Support");
                DrawWorldTag(cam, new Vector3(9.0f, 6.25f, 1.8f), "Zone D: Multi-Stack");
            }
        }

        private void DrawWorldTag(Camera cam, Vector3 worldPos, string text)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f) return;
            float w = 152f;
            float h = 22f;
            GUI.Box(new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h * 0.5f, w, h), text, _tagStyle);
        }
    }
}
