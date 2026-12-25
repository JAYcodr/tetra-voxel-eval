using System;
using System.IO;
using HeliumTetraSand.Core;
using HeliumTetraSand.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HeliumTetraSand.Editor
{
    public static class TetraSandSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/TetraSandDemo.unity";
        private const string PackagePath = "Exports/HeliumTask1TetraSand.unitypackage";

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static string VerificationDir => Path.Combine(ProjectRoot, "VerificationOutput");

        [MenuItem("Helium/TetraSand/1. Build Showcase Scene")]
        public static void BuildShowcaseScene()
        {
            Directory.CreateDirectory(Path.Combine(ProjectRoot, "Assets/Scenes"));

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Clean dark slate background for crisp tetrahedral contrast
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.46f, 0.50f, 0.56f, 1f);

            // Camera framing all 4 zones cleanly (X: 0..10, Y: 0..6, Z: 1..2)
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.11f, 0.15f, 1f);
            cam.fieldOfView = 36f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            camGo.transform.position = new Vector3(4.9f, 5.2f, -10.8f);
            camGo.transform.LookAt(new Vector3(4.9f, 2.3f, 1.3f));

            // Key directional light
            var keyLightGo = new GameObject("Directional Light Key");
            var keyLight = keyLightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 1.25f;
            keyLight.color = new Color(1.0f, 0.96f, 0.89f, 1f);
            keyLight.shadows = LightShadows.Soft;
            keyLightGo.transform.rotation = Quaternion.Euler(46f, -34f, 0f);

            // Cool fill directional light so every irregular tetrahedron face is crisp and readable
            var fillLightGo = new GameObject("Directional Light Fill");
            var fillLight = fillLightGo.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.intensity = 0.55f;
            fillLight.color = new Color(0.72f, 0.84f, 1.0f, 1f);
            fillLight.shadows = LightShadows.None;
            fillLightGo.transform.rotation = Quaternion.Euler(22f, 140f, 0f);

            // Ground reference grid plane slightly beneath y=0
            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floorGo.name = "ReferenceFloor";
            floorGo.transform.position = new Vector3(5.0f, -0.02f, 1.5f);
            floorGo.transform.localScale = new Vector3(1.5f, 1f, 0.8f);
            var floorMr = floorGo.GetComponent<MeshRenderer>();
            var floorShader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var floorMat = new Material(floorShader) { color = new Color(0.14f, 0.17f, 0.22f, 1f) };
            floorMr.sharedMaterial = floorMat;
            UnityEngine.Object.DestroyImmediate(floorGo.GetComponent<Collider>());

            // TetraSand root controller + view
            var rootGo = new GameObject("TetraSandRoot");
            var view = rootGo.AddComponent<TetraWorldView>();
            var controller = rootGo.AddComponent<TetraSandController>();
            var initialWorld = DemoScenarios.BuildShowcaseWorld();
            controller.SetWorldState(initialWorld);
            view.RebuildMesh(initialWorld);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[TetraSandSceneBuilder] Saved scene to {ScenePath}");
        }

        [MenuItem("Helium/TetraSand/2. Run 2-Round Automated Verification")]
        public static void RunVerificationOnly()
        {
            Directory.CreateDirectory(VerificationDir);
            FullVerificationReport report = TetraSandTests.RunTwoRoundsAndSave(VerificationDir);
            if (!report.allRoundsPassed || !report.roundsIdentical)
            {
                throw new InvalidOperationException("Automated verification failed! Check VerificationOutput/test_report.md.");
            }
        }

        [MenuItem("Helium/TetraSand/3. Capture Verification Screenshots")]
        public static void CaptureVerificationScreenshots()
        {
            if (!File.Exists(Path.Combine(ProjectRoot, ScenePath)))
                BuildShowcaseScene();

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(VerificationDir);

            var cam = Camera.main;
            var controller = UnityEngine.Object.FindAnyObjectByType<TetraSandController>();
            var view = UnityEngine.Object.FindAnyObjectByType<TetraWorldView>();
            if (cam == null || controller == null || view == null)
                throw new InvalidOperationException("Scene missing Camera/TetraSandController/TetraWorldView.");

            Vector3 widePos = cam.transform.position;
            Quaternion wideRot = cam.transform.rotation;

            var world = DemoScenarios.BuildShowcaseWorld();
            view.RebuildMesh(world);
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "01_initial_tick0.png"), 1280, 720);

            world.FixedStep();
            world.FixedStep();
            view.RebuildMesh(world);
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "02_midfall_tick2.png"), 1280, 720);

            world.StepUntilSettled(30);
            view.RebuildMesh(world);
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "03_settled_intact_supports.png"), 1280, 720);

            // Close-up on Zone B (local gap cell 3,2,1) and Zone C (split support cell 6,2,1)
            cam.transform.position = new Vector3(4.9f, 3.8f, -5.0f);
            cam.transform.LookAt(new Vector3(5.0f, 2.5f, 1.5f));
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "04_closeup_gap_and_split_support.png"), 1280, 720);

            // Restore wide view, remove ONLY Support A (6,2,1;T2), settle!
            cam.transform.position = widePos;
            cam.transform.rotation = wideRot;
            world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportA, out _);
            world.StepUntilSettled(30);
            view.RebuildMesh(world);
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "05_after_remove_support_a.png"), 1280, 720);

            // Elevated diagonal 3/4 view showing exact tetrahedral geometry and x=z split plane
            cam.transform.position = new Vector3(11.5f, 6.2f, -6.5f);
            cam.transform.LookAt(new Vector3(4.8f, 2.0f, 1.5f));
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "07_diagonal_34_view.png"), 1280, 720);

            // Save -> clear -> reload -> remove remaining supports -> settle!
            cam.transform.position = widePos;
            cam.transform.rotation = wideRot;
            string snapPath = Path.Combine(VerificationDir, "screenshot_roundtrip_save.json");
            TetraSaveSystem.SaveToFile(world, snapPath);
            world.Clear();
            if (!TetraSaveSystem.TryLoadFromFile(snapPath, world, out string loadErr))
                throw new InvalidOperationException($"Screenshot reload failed: {loadErr}");
            world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportB, out _);
            world.TryRemoveSupport(DemoScenarios.StackRemovableSupport, out _);
            world.StepUntilSettled(30);
            view.RebuildMesh(world);
            RenderCameraToPng(cam, Path.Combine(VerificationDir, "06_after_reload_and_remove_all.png"), 1280, 720);

            Debug.Log($"[TetraSandSceneBuilder] Captured 7 screenshots to {VerificationDir}");
        }

        [MenuItem("Helium/TetraSand/4. Export UnityPackage")]
        public static void ExportUnityPackage()
        {
            string fullOut = Path.Combine(ProjectRoot, PackagePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut));
            string[] assets = { "Assets/Scenes", "Assets/Scripts" };
#pragma warning disable CS0618
            AssetDatabase.ExportPackage(assets, fullOut, ExportPackageOptions.Recurse);
#pragma warning restore CS0618
            Debug.Log($"[TetraSandSceneBuilder] Exported unitypackage to {fullOut}");
        }

        /// <summary>
        /// Single batchmode entry point: builds scene, runs 2-round verification,
        /// captures 6 screenshots from the visible Unity scene, and exports .unitypackage.
        /// </summary>
        public static void RunBatchAll()
        {
            BuildShowcaseScene();
            RunVerificationOnly();
            CaptureVerificationScreenshots();
            ExportUnityPackage();
            Debug.Log("[TetraSandSceneBuilder] RunBatchAll completed successfully.");
        }

        private static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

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
    }
}
