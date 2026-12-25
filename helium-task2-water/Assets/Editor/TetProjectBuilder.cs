using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TetraWater.Editor
{
    /// <summary>
    /// Editor automation for creating the RiverDemo scene, running real Unity scene verification
    /// with PNG screenshot captures, and exporting Deliverables/HeliumTask2Water.unitypackage.
    /// </summary>
    public static class TetProjectBuilder
    {
        public const string ScenePath = "Assets/Scenes/RiverDemo.unity";
        public const string PackagePath = "Deliverables/HeliumTask2Water.unitypackage";

        [MenuItem("TetraWater/1. Build RiverDemo Scene")]
        public static void CreateAndSaveDemoScene()
        {
            EnsureDirectory("Assets/Scenes");
            EnsureAlwaysIncludedShaders();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional Sun Light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1.0f, 0.96f, 0.89f);
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(48f, -38f, 0f);

            // Sky Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.68f, 0.82f, 0.94f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.fieldOfView = 46f;
            cam.transform.position = new Vector3(13.2f, 8.6f, -1.8f);
            cam.transform.LookAt(new Vector3(6.8f, 1.1f, 5.0f));

            // Tetrahedral World
            var worldGo = new GameObject("TetWorld");
            var worldController = worldGo.AddComponent<TetWorldController>();
            worldController.ChunkSize = 4;
            worldController.ShowTetraEdges = true;
            worldController.BuildDemoRiverWorld();

            // Player
            var playerGo = new GameObject("Player");
            var player = playerGo.AddComponent<TetPlayerController>();
            player.WorldController = worldController;
            player.PlaceAt(10.2f, 5.5f, 2.5f);

            // Demo Bootstrap
            var demoGo = new GameObject("DemoBootstrap");
            var demo = demoGo.AddComponent<TetDemoBootstrap>();
            demo.WorldController = worldController;
            demo.Player = player;
            demo.MainCamera = cam;
            demo.CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);

            EditorSceneManager.SaveScene(scene, ScenePath);

            // Add scene to Build Settings
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[TetraWater] Built and saved scene at {ScenePath}. {worldController.WorldData.ValidateIntegrity().Summary}");
        }

        [MenuItem("TetraWater/2. Export UnityPackage")]
        public static void ExportUnityPackage()
        {
            if (!File.Exists(ScenePath))
            {
                CreateAndSaveDemoScene();
            }

            EnsureDirectory("Deliverables");
            var assetPaths = new List<string>();
            foreach (string folder in new[] { "Assets/Scripts", "Assets/Shaders", "Assets/Editor", "Assets/Tests", "Assets/Scenes" })
            {
                if (Directory.Exists(folder))
                    assetPaths.Add(folder);
            }

            AssetDatabase.ExportPackage(
                assetPaths.ToArray(),
                PackagePath,
                ExportPackageOptions.Recurse
            );
            Debug.Log($"[TetraWater] Exported unitypackage to {PackagePath} ({new FileInfo(PackagePath).Length} bytes)");
        }

        /// <summary>
        /// Batchmode entry point: builds scene, verifies all acceptance rules with real Unity physics
        /// and captures high-resolution verification screenshots to TestResults/&lt;round&gt;/screenshots.
        /// Pass -roundLabel Round1 or Round2 on the command line.
        /// </summary>
        public static void RunVerificationAndCaptureScreenshots()
        {
            string roundLabel = GetArgValue("-roundLabel", "Round1");
            string outDir = Path.Combine("TestResults", roundLabel);
            string shotDir = Path.Combine(outDir, "screenshots");
            EnsureDirectory(shotDir);

            CreateAndSaveDemoScene();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var world = UnityEngine.Object.FindFirstObjectByType<TetWorldController>();
            var player = UnityEngine.Object.FindFirstObjectByType<TetPlayerController>();
            var demo = UnityEngine.Object.FindFirstObjectByType<TetDemoBootstrap>();
            var cam = Camera.main;

            if (world == null || player == null || demo == null || cam == null)
                throw new InvalidOperationException("Required RiverDemo scene objects missing.");

            world.EnsureInitialized();
            if (world.WorldData.WaterTets.Count == 0)
            {
                world.BuildDemoRiverWorld();
            }
            demo.CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);
            Physics.SyncTransforms();

            var report = new StringBuilder();
            report.AppendLine($"# Scene Verification Log ({roundLabel})");
            report.AppendLine($"Unity: {Application.unityVersion}");
            report.AppendLine($"Timestamp: {DateTime.UtcNow:O}");
            report.AppendLine();

            var valInitial = world.WorldData.ValidateIntegrity();
            report.AppendLine($"InitialIntegrity: {valInitial.Summary}");
            if (!valInitial.IsValid) throw new Exception("Initial world validation failed: " + valInitial.Summary);

            // Screenshot 1: Overview
            player.PlaceAt(10.2f, 5.5f, 2.5f);
            Physics.SyncTransforms();
            cam.transform.position = new Vector3(13.2f, 8.6f, -1.8f);
            cam.transform.LookAt(new Vector3(6.8f, 1.1f, 5.0f));
            CaptureCamera(cam, Path.Combine(shotDir, "01_overview.png"), 1280, 720);
            report.AppendLine($"Shot 01_overview: Player at {player.transform.position}, Status={player.CurrentSample.Status}, HitY={player.PhysicsHitY:F3}");

            // Screenshot 2: Player walks from DryLand (10.2, 5.5) into legal ShallowShore (8.72, 5.5) inside mixed cell (8,1,5)!
            bool enteredShallow = player.TryMoveTo(new Vector2(8.72f, 5.5f), 20);
            Physics.SyncTransforms();
            cam.transform.position = new Vector3(11.3f, 4.4f, 2.5f);
            cam.transform.LookAt(new Vector3(8.1f, 1.55f, 5.45f));
            CaptureCamera(cam, Path.Combine(shotDir, "02_shallow_shore.png"), 1280, 720);
            report.AppendLine($"Shot 02_shallow_shore: Moved={enteredShallow}, Pos={player.transform.position}, GroundTet={player.CurrentSample.GroundTet}, WaterDepth={player.CurrentSample.WaterDepth:F3}, Status={player.CurrentSample.Status}, PhysicsHitY={player.PhysicsHitY:F3}");
            if (!enteredShallow || player.CurrentSample.Status != WalkabilityStatus.ShallowShore)
                throw new Exception($"Expected player to enter ShallowShore inside mixed cell (8,1,5), got {player.CurrentSample.Status}");

            // Screenshot 3: Attempt walking deeper west to (8.10, 5.5) -> blocked by DeepWater!
            bool enteredDeep = player.TryMoveTo(new Vector2(8.10f, 5.5f), 24);
            Physics.SyncTransforms();
            cam.transform.position = new Vector3(10.8f, 4.1f, 2.6f);
            cam.transform.LookAt(new Vector3(7.9f, 1.55f, 5.45f));
            CaptureCamera(cam, Path.Combine(shotDir, "03_deep_water_blocked.png"), 1280, 720);
            report.AppendLine($"Shot 03_deep_water_blocked: EnteredDeep={enteredDeep}, StoppedAt={player.transform.position}, AttemptStatus={player.LastAttemptSample.Status}, AttemptDepth={player.LastAttemptSample.WaterDepth:F3}, Reason={player.LastBlockReason}");
            if (enteredDeep || player.LastAttemptSample.Status != WalkabilityStatus.DeepWater)
                throw new Exception($"Expected deep water block, got enteredDeep={enteredDeep}, status={player.LastAttemptSample.Status}");

            // Screenshot 4: Before removing single hero bank tet (8,1,5:T0)
            string savePath = Path.Combine(outDir, "world_save_before_removal.json");
            world.SaveWorld(savePath);
            int preBoundaryFaces = world.WorldData.TotalBoundaryFaceCount;
            bool preHitOk = player.TryRaycastTetraGround(8.70f, 5.50f, 3.5f, out float preHitY);
            Vector3Int distantChunk = new Vector3Int(0, 0, 0);
            int distantRebuildsBefore = world.GetChunkRebuildCount(distantChunk);
            Vector3Int targetChunk = world.WorldData.WorldCellToChunk(TetWorldController.HeroRemovableBankTet.Cell);
            int targetRebuildsBefore = world.GetChunkRebuildCount(targetChunk);

            // Capture close-up BEFORE removing T0 from the river side looking directly at the sloped bank facet
            player.PlaceAt(10.1f, 5.5f, 2.5f);
            Physics.SyncTransforms();
            cam.transform.position = new Vector3(7.3f, 3.4f, 3.9f);
            cam.transform.LookAt(new Vector3(8.55f, 1.45f, 5.45f));
            CaptureCamera(cam, Path.Combine(shotDir, "04_before_remove_bank_tet.png"), 1280, 720);
            report.AppendLine($"Shot 04_before_remove_bank_tet: PreHitOk={preHitOk}, PreHitY={preHitY:F3}, PreBoundaryFaces={preBoundaryFaces}");

            // Remove single bank tet (8,1,5:T0)
            var rmRes = world.TryRemoveBankTet(TetWorldController.HeroRemovableBankTet);
            demo.CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);
            Physics.SyncTransforms();

            int postBoundaryFaces = world.WorldData.TotalBoundaryFaceCount;
            bool postHitOk = player.TryRaycastTetraGround(8.70f, 5.50f, 3.5f, out float postHitY);
            int distantRebuildsAfter = world.GetChunkRebuildCount(distantChunk);
            int targetRebuildsAfter = world.GetChunkRebuildCount(targetChunk);

            cam.transform.position = new Vector3(7.3f, 3.4f, 3.9f);
            cam.transform.LookAt(new Vector3(8.55f, 1.45f, 5.45f));
            CaptureCamera(cam, Path.Combine(shotDir, "05_after_remove_bank_tet.png"), 1280, 720);
            report.AppendLine($"Shot 05_after_remove_bank_tet: Remove={rmRes}, PostHitOk={postHitOk}, PostHitY={postHitY:F3}, PostBoundaryFaces={postBoundaryFaces}, RebuiltChunks={world.LastOperationRebuiltChunks}, TargetChunkRebuilds={targetRebuildsBefore}->{targetRebuildsAfter}, DistantChunkRebuilds={distantRebuildsBefore}->{distantRebuildsAfter}");
            if (rmRes != PlacementResult.Success)
                throw new Exception($"Failed to remove hero bank tet: {rmRes}");
            if (distantRebuildsAfter != distantRebuildsBefore)
                throw new Exception($"Distant chunk {distantChunk} should NOT have rebuilt during local removal!");
            if (Mathf.Abs(preHitY - postHitY) < 0.08f)
                throw new Exception($"Expected collider height change after removing T0, pre={preHitY}, post={postHitY}");

            // Screenshot 6: Top-down river channel + mid-river rock + North cove after reload verification
            world.LoadWorld(savePath);
            demo.CreateOrUpdateTargetMarker(TetWorldController.HeroRemovableBankTet);
            Physics.SyncTransforms();
            bool restoredHitOk = player.TryRaycastTetraGround(8.70f, 5.50f, 3.5f, out float restoredHitY);
            var valRestored = world.WorldData.ValidateIntegrity();

            cam.transform.position = new Vector3(6.8f, 11.8f, 0.4f);
            cam.transform.LookAt(new Vector3(6.8f, 1.0f, 4.8f));
            CaptureCamera(cam, Path.Combine(shotDir, "06_channel_top_restored.png"), 1280, 720);
            report.AppendLine($"Shot 06_channel_top_restored: RestoredHitOk={restoredHitOk}, RestoredHitY={restoredHitY:F3}, RestoredBoundaryFaces={world.WorldData.TotalBoundaryFaceCount}, RestoredIntegrity={valRestored.Summary}");
            if (!restoredHitOk || Mathf.Abs(restoredHitY - preHitY) > 1e-3f)
                throw new Exception($"Save/load failed to restore exact bank tet collider height: pre={preHitY}, restored={restoredHitY}");
            if (world.WorldData.TotalBoundaryFaceCount != preBoundaryFaces)
                throw new Exception($"Boundary face count mismatch after reload: pre={preBoundaryFaces}, post={world.WorldData.TotalBoundaryFaceCount}");

            File.WriteAllText(Path.Combine(outDir, "scene_verification_report.md"), report.ToString());
            Debug.Log($"[TetraWater] Scene verification PASSED for {roundLabel}. Report & screenshots saved to {outDir}");
        }

        private static void CaptureCamera(Camera cam, string filePath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(filePath, png);

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void EnsureAlwaysIncludedShaders()
        {
            string[] shaderNames =
            {
                "TetraWater/LitVertexColor",
                "TetraWater/WaterVertexColor",
                "TetraWater/SimpleLit",
                "Hidden/Internal-Colored"
            };

            var graphicsSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null || graphicsSettings.Length == 0) return;
            var serialized = new SerializedObject(graphicsSettings[0]);
            var arrayProp = serialized.FindProperty("m_AlwaysIncludedShaders");
            if (arrayProp == null) return;

            foreach (string sName in shaderNames)
            {
                Shader sh = Shader.Find(sName);
                if (sh == null) continue;
                bool found = false;
                for (int i = 0; i < arrayProp.arraySize; i++)
                {
                    if (arrayProp.GetArrayElementAtIndex(i).objectReferenceValue == sh)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    int idx = arrayProp.arraySize;
                    arrayProp.InsertArrayElementAtIndex(idx);
                    arrayProp.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                }
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string GetArgValue(string name, string defaultValue)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return defaultValue;
        }

        private static void EnsureDirectory(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
        }
    }
}
