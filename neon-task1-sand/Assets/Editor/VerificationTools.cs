using System;
using System.IO;
using TetraSand.Core;
using TetraSand.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TetraSand.Editor
{
    /// <summary>
    /// Editor utilities to build the visible verification scene, capture verification screenshots
    /// across all key simulation stages, and export the standalone .unitypackage.
    /// </summary>
    public static class VerificationTools
    {
        public const string ScenePath = "Assets/Scenes/TetraSandVerification.unity";
        public const string PackageOutputPath = "TetraSand_Task1.unitypackage";

        [MenuItem("TetraSand/Build Verification Scene")]
        public static void BuildVerificationScene()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional Light
            GameObject lightGo = new GameObject("Directional Light");
            Light dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.intensity = 1.15f;
            dirLight.color = new Color(1f, 0.98f, 0.94f);
            lightGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            // Main Camera positioned to clearly frame all 5 stations (x = 0..12, y = 0..5)
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.14f, 0.19f, 1f);
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            camGo.transform.position = new Vector3(6.5f, 5.2f, -15.5f);
            camGo.transform.LookAt(new Vector3(6.5f, 2.2f, 0.5f));

            // Ground plane reference below y=0 for visual grounding
            GameObject floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorGo.name = "GroundReferencePlate";
            floorGo.transform.position = new Vector3(6.5f, -0.06f, 0.5f);
            floorGo.transform.localScale = new Vector3(16f, 0.1f, 3.2f);
            Renderer floorRenderer = floorGo.GetComponent<Renderer>();
            Shader floorShader = Shader.Find("Standard");
            if (floorShader == null) floorShader = Shader.Find("Diffuse");
            Material floorMat = new Material(floorShader) { color = new Color(0.18f, 0.21f, 0.27f) };
            AssetDatabase.CreateAsset(floorMat, "Assets/Scenes/GroundPlateMat.mat");
            floorRenderer.sharedMaterial = floorMat;

            // Demo controller
            GameObject ctrlGo = new GameObject("TetraSandDemoController");
            TetraSandDemoController ctrl = ctrlGo.AddComponent<TetraSandDemoController>();
            ctrl.EnsureInitialized();

            // Add 3D TextMesh labels beneath each station so screenshots are self-explanatory
            CreateStationLabel("S1: Single Fall", new Vector3(0.5f, -0.35f, -0.6f));
            CreateStationLabel("S2: Partial Gap", new Vector3(3.5f, -0.35f, -0.6f));
            CreateStationLabel("S3: Remove Support", new Vector3(6.5f, -0.35f, -0.6f));
            CreateStationLabel("S4: Multi-Stack", new Vector3(9.5f, -0.35f, -0.6f));
            CreateStationLabel("S5: Save/Reload", new Vector3(12.5f, -0.35f, -0.6f));

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[TetraSand] Saved verification scene to {ScenePath}");
        }

        private static void CreateStationLabel(string text, Vector3 position)
        {
            GameObject labelGo = new GameObject($"Label_{text}");
            labelGo.transform.position = position;
            TextMesh tm = labelGo.AddComponent<TextMesh>();
            tm.text = text;
            tm.characterSize = 0.08f;
            tm.fontSize = 36;
            tm.anchor = TextAnchor.UpperCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.88f, 0.92f, 0.98f);
        }

        /// <summary>
        /// Batchmode entry point: builds the scene, runs through all verification stages,
        /// captures PNG screenshots directly from the Main Camera, and exports the .unitypackage.
        /// </summary>
        [MenuItem("TetraSand/Capture Verification Screenshots & Export Package")]
        public static void CaptureScreenshotsAndExport()
        {
            BuildVerificationScene();

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string screenshotDir = Path.Combine(projectRoot, "Screenshots");
            Directory.CreateDirectory(screenshotDir);

            Camera cam = Camera.main;
            TetraSandDemoController ctrl = UnityEngine.Object.FindFirstObjectByType<TetraSandDemoController>();
            if (cam == null || ctrl == null)
            {
                throw new InvalidOperationException("Main Camera or TetraSandDemoController missing in scene.");
            }

            ctrl.EnsureInitialized();
            ctrl.BuildVerificationScenario();

            // 1. Initial state (Step 0)
            RenderCameraToPng(cam, Path.Combine(screenshotDir, "01_initial_step0.png"), 1280, 720);

            // 2. Mid-fall state (Step 2)
            ctrl.StepOnce();
            ctrl.StepOnce();
            RenderCameraToPng(cam, Path.Combine(screenshotDir, "02_midfall_step2.png"), 1280, 720);

            // 3. Settled before support removal (Step until settled)
            ctrl.World.StepUntilSettled(32);
            ctrl.RebuildMesh();
            RenderCameraToPng(cam, Path.Combine(screenshotDir, "03_settled_before_support_removal.png"), 1280, 720);

            // 4. Support removed at Station 3 (6,2,0):T1 & resettled
            ctrl.RemoveStation3Support();
            ctrl.World.StepUntilSettled(32);
            ctrl.RebuildMesh();
            RenderCameraToPng(cam, Path.Combine(screenshotDir, "04_after_support_removal_resettled.png"), 1280, 720);

            // 5. Save -> Clear -> Reload verification
            string json = ctrl.SaveStateToJson();
            int expectedSand = ctrl.World.CountByMaterial(VoxelMaterial.Sand);
            int expectedRock = ctrl.World.CountByMaterial(VoxelMaterial.Rock);
            ctrl.World.Clear();
            ctrl.LoadStateFromJson(json);
            if (ctrl.World.CountByMaterial(VoxelMaterial.Sand) != expectedSand ||
                ctrl.World.CountByMaterial(VoxelMaterial.Rock) != expectedRock)
            {
                throw new InvalidOperationException("Save/Reload count mismatch during screenshot capture!");
            }
            RenderCameraToPng(cam, Path.Combine(screenshotDir, "05_after_save_and_reload.png"), 1280, 720);

            // Export .unitypackage containing Scripts, Shaders, Scenes, Editor, Tests
            string packageFullPath = Path.Combine(projectRoot, PackageOutputPath);
            string[] exportPaths =
            {
                "Assets/Scripts",
                "Assets/Shaders",
                "Assets/Scenes",
                "Assets/Editor",
                "Assets/Tests"
            };
            AssetDatabase.ExportPackage(
                exportPaths,
                packageFullPath,
                ExportPackageOptions.Recurse);

            Debug.Log($"[TetraSand] Captured 5 screenshots in {screenshotDir} and exported {packageFullPath}");
        }

        private static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
        {
            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;

            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;

                Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                File.WriteAllBytes(filePath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }
    }
}
