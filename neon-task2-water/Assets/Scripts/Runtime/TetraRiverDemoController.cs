using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Scene bootstrapper for the standalone TetraRiverDemo scene.
    /// Builds the river valley, renders tetrahedral solids/water/colliders, spawns the player,
    /// and supports runtime hotkeys: [R] remove target bank tetrahedron, [S] save JSON, [L] reload JSON.
    /// </summary>
    public class TetraRiverDemoController : MonoBehaviour
    {
        public TetraWorld World { get; private set; }
        public TetraWorldRenderer WorldRenderer { get; private set; }
        public TetraPlayerController Player { get; private set; }
        public string LastSavedJson { get; private set; }

        private GameObject _targetHighlightMarker;

        private void Start()
        {
            if (World == null)
            {
                BuildDefaultScene();
            }
        }

        public void BuildDefaultScene()
        {
            World = RiverScenarioBuilder.BuildDefaultRiverValley();

            WorldRenderer = GetComponentInChildren<TetraWorldRenderer>();
            if (WorldRenderer == null)
            {
                var rendererGo = new GameObject("TetraWorldRenderer");
                rendererGo.transform.SetParent(transform, false);
                WorldRenderer = rendererGo.AddComponent<TetraWorldRenderer>();
            }

            WorldRenderer.BindWorld(World);
            Physics.SyncTransforms();

            EnsurePlayer();
            EnsureHighlightMarker(RiverScenarioBuilder.TargetRemovableBankTetra);
        }

        public void ReloadFromWorld(TetraWorld newWorld, Vector3 playerFeetPos)
        {
            World = newWorld;
            if (WorldRenderer == null)
            {
                var rendererGo = new GameObject("TetraWorldRenderer");
                rendererGo.transform.SetParent(transform, false);
                WorldRenderer = rendererGo.AddComponent<TetraWorldRenderer>();
            }

            WorldRenderer.BindWorld(World);
            Physics.SyncTransforms();

            EnsurePlayer();
            Player.Initialize(World, playerFeetPos);
        }

        private void EnsurePlayer()
        {
            if (Player == null)
            {
                Player = FindFirstObjectByType<TetraPlayerController>();
            }

            if (Player == null)
            {
                var playerGo = new GameObject("Player");
                playerGo.AddComponent<CharacterController>();
                Player = playerGo.AddComponent<TetraPlayerController>();

                // Clean visual capsule body for clear screenshots
                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "BodyVisual";
                DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(playerGo.transform, false);
                visual.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                visual.transform.localScale = new Vector3(0.42f, 0.6f, 0.42f);

                var mat = new Material(Shader.Find("Standard"));
                mat.color = new Color(0.96f, 0.46f, 0.12f, 1f);
                visual.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            Player.Initialize(World, RiverScenarioBuilder.PlayerStartLandPos);
        }

        public void EnsureHighlightMarker(TetraCoord coord)
        {
            if (_targetHighlightMarker == null)
            {
                _targetHighlightMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _targetHighlightMarker.name = "TargetBankTetraMarker";
                DestroyImmediate(_targetHighlightMarker.GetComponent<Collider>());
                var mat = new Material(Shader.Find("Standard"));
                mat.color = new Color(0.95f, 0.15f, 0.25f, 1f);
                _targetHighlightMarker.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }

            Vector3 centroid = TetraGridTopology.GetTetraCentroid(coord);
            _targetHighlightMarker.transform.position = centroid + new Vector3(0f, 0.45f, 0f);
            _targetHighlightMarker.transform.localScale = Vector3.one * 0.18f;
            _targetHighlightMarker.SetActive(true);
        }

        public void SetHighlightMarkerVisible(bool visible)
        {
            if (_targetHighlightMarker != null)
            {
                _targetHighlightMarker.SetActive(visible);
            }
        }

        public bool RemoveTargetBankTetra(out LocalUpdateResult result)
        {
            bool ok = World.RemoveBankTetraAndUpdateLocalBoundary(RiverScenarioBuilder.TargetRemovableBankTetra, out result);
            if (ok)
            {
                Physics.SyncTransforms();
                if (Player != null) Player.RefreshStandingInfo();
            }

            return ok;
        }

        private void Update()
        {
            if (World == null) return;

            if (Input.GetKeyDown(KeyCode.R))
            {
                RemoveTargetBankTetra(out _);
            }
            else if (Input.GetKeyDown(KeyCode.S))
            {
                LastSavedJson = TetraWorldSerializer.SaveToJson(World, true);
                Debug.Log($"[TetraRiverDemo] Saved {World.TotalOccupiedCount} tetrahedra.");
            }
            else if (Input.GetKeyDown(KeyCode.L) && !string.IsNullOrEmpty(LastSavedJson))
            {
                TetraWorld restored = TetraWorldSerializer.LoadFromJson(LastSavedJson);
                ReloadFromWorld(restored, Player != null ? Player.transform.position : RiverScenarioBuilder.PlayerStartLandPos);
                Debug.Log($"[TetraRiverDemo] Restored {World.TotalOccupiedCount} tetrahedra.");
            }
        }
    }
}
