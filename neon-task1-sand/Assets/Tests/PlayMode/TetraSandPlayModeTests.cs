using System.Collections;
using NUnit.Framework;
using TetraSand.Core;
using TetraSand.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

namespace TetraSand.Tests.PlayMode
{
    public sealed class TetraSandPlayModeTests
    {
        [UnityTest]
        public IEnumerator VisibleDemoController_RunsAllFiveStations_AndUpdatesMeshAccurately()
        {
            var go = new GameObject("PlayModeDemoController");
            var ctrl = go.AddComponent<TetraSandDemoController>();
            yield return null; // Let Awake run

            ctrl.BuildVerificationScenario();
            int initialSand = ctrl.World.CountByMaterial(VoxelMaterial.Sand);
            int initialRock = ctrl.World.CountByMaterial(VoxelMaterial.Rock);

            Assert.AreEqual(11, initialSand, "Demo scenario should have 11 sand tetrahedra.");
            Assert.AreEqual(10, initialRock, "Demo scenario should have 10 rock tetrahedra.");
            Assert.AreEqual(21 * 12, ctrl.WorldMesh.vertexCount, "Each tetrahedron must generate 12 flat-shaded vertices.");
            Assert.AreEqual(21 * 12, ctrl.WorldMesh.triangles.Length, "Each tetrahedron must generate 4 triangles (12 indices).");

            // Step until settled before support removal
            int steps = ctrl.World.StepUntilSettled(32);
            ctrl.RebuildMesh();
            yield return null;

            Assert.Greater(steps, 1);
            Assert.AreEqual(initialSand, ctrl.World.CountByMaterial(VoxelMaterial.Sand));
            Assert.AreEqual(initialRock, ctrl.World.CountByMaterial(VoxelMaterial.Rock));

            // Station 1: Independent sand T1 settled at (0,1,0):T1 on top of rock (0,0,0):T2
            Assert.AreEqual(VoxelMaterial.Sand, ctrl.World.GetVoxel(0, 1, 0, 1));

            // Station 2: Partial gap — T1 fell INTO (3,0,0):T1 while T4 stopped at (3,1,0):T4
            Assert.AreEqual(VoxelMaterial.Sand, ctrl.World.GetVoxel(3, 0, 0, 1));
            Assert.AreEqual(VoxelMaterial.Sand, ctrl.World.GetVoxel(3, 1, 0, 4));

            // Station 3: Sand T2 resting at (6,2,0):T2 above removable rock (6,2,0):T1
            Assert.AreEqual(VoxelMaterial.Sand, ctrl.World.GetVoxel(6, 2, 0, 2));

            // Remove Station 3 support and step until resettled
            Assert.IsTrue(ctrl.RemoveStation3Support());
            ctrl.World.StepUntilSettled(32);
            ctrl.RebuildMesh();
            yield return null;

            Assert.AreEqual(VoxelMaterial.Sand, ctrl.World.GetVoxel(6, 0, 0, 2),
                "Station 3 sand T2 must resume falling to (6,0,0):T2 after support removal.");
            Assert.AreEqual(initialSand, ctrl.World.CountByMaterial(VoxelMaterial.Sand));
            Assert.AreEqual(initialRock - 1, ctrl.World.CountByMaterial(VoxelMaterial.Rock));
            Assert.AreEqual((initialSand + initialRock - 1) * 12, ctrl.WorldMesh.vertexCount);

            // Save, clear, and reload
            var snapshotBeforeSave = ctrl.World.GetSortedSnapshot();
            string json = ctrl.SaveStateToJson();
            ctrl.World.Clear();
            Assert.AreEqual(0, ctrl.World.OccupiedCount);

            ctrl.LoadStateFromJson(json);
            yield return null;

            CollectionAssert.AreEqual(snapshotBeforeSave, ctrl.World.GetSortedSnapshot());
            Assert.AreEqual(snapshotBeforeSave.Count * 12, ctrl.WorldMesh.vertexCount);

            Object.Destroy(go);
        }
    }
}
