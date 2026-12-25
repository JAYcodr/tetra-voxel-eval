using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TetraWater.Editor
{
    public static class TetraSceneSetupAndVerify
    {
        public const string DemoScenePath = "Assets/Scenes/TetraRiverDemo.unity";

        [MenuItem("TetraWater/Setup Demo Scene")]
        public static void SetupDemoScene()
        {
            string sceneDir = Path.GetDirectoryName(DemoScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir))
            {
                Directory.CreateDirectory(sceneDir);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.color = new Color(1f, 0.97f, 0.92f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            // Ambient sky fill
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.46f, 0.52f, 1f);

            // Main Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.84f, 0.90f, 0.96f, 1f);
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            camGo.transform.position = new Vector3(11.8f, 8.2f, -2.6f);
            camGo.transform.LookAt(new Vector3(5.5f, 1.4f, 3.5f));

            // Demo Controller (bootstraps tetrahedral world, colliders, player)
            var controllerGo = new GameObject("TetraRiverDemo");
            var controller = controllerGo.AddComponent<TetraRiverDemoController>();
            controller.BuildDefaultScene();

            EditorSceneManager.SaveScene(scene, DemoScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(DemoScenePath, true)
            };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[TetraSceneSetup] Saved demo scene to {DemoScenePath}.");
        }

        /// <summary>
        /// Runs the real Unity scene verification sequence and captures 4 PNG screenshots.
        /// Invoked via: -executeMethod TetraWater.Editor.TetraSceneSetupAndVerify.RunRound1Verification
        /// or RunRound2Verification.
        /// </summary>
        public static void RunRound1Verification()
        {
            RunSceneVerification("round1");
        }

        public static void RunRound2Verification()
        {
            RunSceneVerification("round2");
        }

        private static void RunSceneVerification(string roundName)
        {
            try
            {
                SetupDemoScene();
                Scene scene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
                var controller = UnityEngine.Object.FindFirstObjectByType<TetraRiverDemoController>();
                if (controller == null)
                {
                    throw new InvalidOperationException("TetraRiverDemoController not found in TetraRiverDemo.unity");
                }

                // Rebuild fresh runtime instances in scene
                controller.BuildDefaultScene();
                var cam = Camera.main;
                if (cam == null)
                {
                    throw new InvalidOperationException("Main Camera not found in TetraRiverDemo.unity");
                }

                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string shotDir = Path.Combine(projectRoot, "Verification", roundName, "Screenshots");
                Directory.CreateDirectory(shotDir);

                var report = new StringBuilder();
                report.AppendLine($"=== TetraWater Real Scene Verification ({roundName}) ===");
                report.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                report.AppendLine($"Scene: {scene.path}");
                report.AppendLine($"Total Occupied Tetras: {controller.World.TotalOccupiedCount}");
                report.AppendLine($"  Bank: {controller.World.CountByKind(TetraKind.Bank)}");
                report.AppendLine($"  Riverbed: {controller.World.CountByKind(TetraKind.Riverbed)}");
                report.AppendLine($"  Water Total: {controller.World.CountByKind(TetraKind.Water)} (Shallow={controller.World.CountWaterByZone(WaterZoneType.Shallow)}, Deep={controller.World.CountWaterByZone(WaterZoneType.Deep)})");

                // 1. Validate zero overlap invariant
                if (!controller.World.ValidateInvariants(out string invError))
                {
                    throw new InvalidOperationException($"Invariant failed: {invError}");
                }
                report.AppendLine("[PASS] Zero overlap & structural invariants verified.");

                // 2. Verify real MeshCollider hits on Riverbed and Sloped Riverbank
                Physics.SyncTransforms();
                bool hitBankSlope = Physics.Raycast(new Vector3(7.5f, 4.0f, 3.5f), Vector3.down, out RaycastHit bankHit, 10f);
                bool hitRiverbed = Physics.Raycast(new Vector3(5.5f, 4.0f, 3.5f), Vector3.down, out RaycastHit bedHit, 10f);
                if (!hitBankSlope || !hitRiverbed)
                {
                    throw new InvalidOperationException($"Collider raycast failed: bankSlope={hitBankSlope}, riverbed={hitRiverbed}");
                }
                report.AppendLine($"[PASS] Real MeshCollider hits: BankSlope Y={bankHit.point.y:F3} (expected ~1.50), Riverbed Y={bedHit.point.y:F3} (expected ~0.00)");

                // Shot 1: Overview with player on dry land
                PositionCamera(cam, new Vector3(11.6f, 7.6f, -2.2f), new Vector3(5.6f, 1.35f, 3.4f));
                CaptureCameraPng(cam, Path.Combine(shotDir, "01_overview_river_valley.png"), 1280, 720);

                // 3. Walk player from dry Land -> 45-deg Bank Slope -> Shallow Shore (including mixed cell!)
                var player = controller.Player;
                player.Initialize(controller.World, RiverScenarioBuilder.PlayerStartLandPos);
                if (player.CurrentStandingInfo.Status != WalkabilityStatus.WalkableLand)
                {
                    throw new InvalidOperationException($"Expected start on WalkableLand, got {player.CurrentStandingInfo.Status}");
                }

                // Walk step-by-step in -X from dry land (x=8.6) down the sloped bank into shallow water (x~7.76)
                for (int i = 0; i < 28; i++)
                {
                    player.StepMove(new Vector3(-0.03f, 0f, 0f), 0.02f);
                }

                if (player.CurrentStandingInfo.Status != WalkabilityStatus.WalkableShallow)
                {
                    throw new InvalidOperationException($"Expected player to reach WalkableShallow, got {player.CurrentStandingInfo.Status} at {player.transform.position}");
                }
                report.AppendLine($"[PASS] Land -> Shallow Shore traversal succeeded: pos={player.transform.position}, status={player.CurrentStandingInfo.Status}, waterDepth={player.CurrentStandingInfo.WaterDepth:F3}");

                // Shot 2: Player standing in Shallow water on 45-deg tetrahedral bank slope
                PositionCamera(cam, new Vector3(9.4f, 4.5f, 0.2f), new Vector3(6.8f, 1.6f, 3.3f));
                CaptureCameraPng(cam, Path.Combine(shotDir, "02_land_to_shallow_walk.png"), 1280, 720);

                // 4. Continue walking in -X toward Deep water channel; verify Deep Water blocks entry!
                bool blockedByDeep = false;
                for (int i = 0; i < 65; i++)
                {
                    bool moved = player.StepMove(new Vector3(-0.04f, 0f, 0f), 0.02f);
                    if (!moved && player.LastMoveBlockedByDeepWater)
                    {
                        blockedByDeep = true;
                        break;
                    }
                }

                if (!blockedByDeep)
                {
                    throw new InvalidOperationException($"Expected player to be blocked by Deep water, ended at {player.transform.position} ({player.CurrentStandingInfo.Status})");
                }
                report.AppendLine($"[PASS] Deep Water blocking succeeded at pos={player.transform.position}, status={player.CurrentStandingInfo.Status}");

                // Shot 3: Player blocked right at Deep water shoreline boundary
                PositionCamera(cam, new Vector3(8.5f, 4.2f, 0.3f), new Vector3(6.4f, 1.65f, 3.3f));
                CaptureCameraPng(cam, Path.Combine(shotDir, "03_deep_water_blocked.png"), 1280, 720);

                // 5. Remove single bank-side tetrahedron (6,1,3:T0) and verify local boundary update
                var mixedBefore = controller.World.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos);
                if (mixedBefore.Status != WalkabilityStatus.WalkableShallow)
                {
                    throw new InvalidOperationException($"Expected mixed cell shelf to be WalkableShallow before removal, got {mixedBefore.Status}");
                }

                int rebuildsBefore = controller.WorldRenderer.TotalLocalRebuildCalls;
                bool removed = controller.RemoveTargetBankTetra(out LocalUpdateResult updateResult);
                if (!removed || !updateResult.WaterFilledRemovedSlot)
                {
                    throw new InvalidOperationException($"Single bank tetra removal failed: removed={removed}, filled={updateResult.WaterFilledRemovedSlot}");
                }

                var mixedAfter = controller.World.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos);
                if (mixedAfter.Status != WalkabilityStatus.BlockedDeepWater)
                {
                    throw new InvalidOperationException($"Expected mixed cell spot to become BlockedDeepWater after removing bank tetra, got {mixedAfter.Status}");
                }

                if (controller.WorldRenderer.TotalLocalRebuildCalls != rebuildsBefore + 1 ||
                    controller.WorldRenderer.LastRebuiltColumnCount >= controller.WorldRenderer.ColumnCount)
                {
                    throw new InvalidOperationException($"Expected local column rebuild, rebuilt {controller.WorldRenderer.LastRebuiltColumnCount}/{controller.WorldRenderer.ColumnCount}");
                }

                if (!controller.World.ValidateInvariants(out invError))
                {
                    throw new InvalidOperationException($"Invariant failed after removal: {invError}");
                }
                report.AppendLine($"[PASS] Single bank tetra (6,1,3:T0) removed -> water filled slot, local boundary updated ({controller.WorldRenderer.LastRebuiltColumnCount}/{controller.WorldRenderer.ColumnCount} columns), mixed spot changed {mixedBefore.Status} -> {mixedAfter.Status}.");

                // Shot 4: After removing single bank tetrahedron
                controller.SetHighlightMarkerVisible(true);
                PositionCamera(cam, new Vector3(8.5f, 4.2f, 0.3f), new Vector3(6.4f, 1.65f, 3.3f));
                CaptureCameraPng(cam, Path.Combine(shotDir, "04_after_single_bank_tetra_removed.png"), 1280, 720);

                // 6. Save & Restore consistency check
                string savePath = Path.Combine(projectRoot, "Verification", roundName, "world_save.json");
                TetraWorldSerializer.SaveToFile(controller.World, savePath);
                TetraWorld restored = TetraWorldSerializer.LoadFromFile(savePath);
                if (!TetraWorldSerializer.AreWorldsIdentical(controller.World, restored, out string diff))
                {
                    throw new InvalidOperationException($"Save/Restore mismatch: {diff}");
                }
                report.AppendLine($"[PASS] Save & Restore identical ({restored.TotalOccupiedCount} tetras, saved to {savePath}).");

                string reportPath = Path.Combine(projectRoot, "Verification", roundName, "scene_verification_report.txt");
                File.WriteAllText(reportPath, report.ToString());
                Debug.Log(report.ToString());
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[TetraSceneVerification] FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        private static void PositionCamera(Camera cam, Vector3 pos, Vector3 lookAt)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
        }

        private static void CaptureCameraPng(Camera cam, string outputPath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;

            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(outputPath, png);

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
