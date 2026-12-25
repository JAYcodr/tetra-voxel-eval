using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TetraWater.Tests.PlayMode
{
    public class TetraWaterPlayModeTests
    {
        private GameObject _demoRoot;
        private TetraRiverDemoController _controller;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _demoRoot = new GameObject("PlayModeDemoRoot");
            _controller = _demoRoot.AddComponent<TetraRiverDemoController>();
            _controller.BuildDefaultScene();
            yield return new WaitForFixedUpdate();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_demoRoot != null)
            {
                Object.Destroy(_demoRoot);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator RiverbedAndBankColliders_RaycastHitsAccurateSlopesAndBed()
        {
            yield return new WaitForFixedUpdate();

            // Sloped right bank at x=7.5, z=3.5 has exact 45-degree plane y = 1 + (x - 7) = 1.50
            bool hitSlope = Physics.Raycast(new Vector3(7.5f, 4.0f, 3.5f), Vector3.down, out RaycastHit slopeHit, 10f);
            Assert.IsTrue(hitSlope, "Expected MeshCollider hit on 45-degree tetrahedral bank slope.");
            Assert.AreEqual(1.50f, slopeHit.point.y, 0.05f, "Bank slope height at x=7.5 should be 1.50.");

            // Deep channel riverbed at x=5.5, z=3.5 has top surface at y=0.00
            bool hitBed = Physics.Raycast(new Vector3(5.5f, 4.0f, 3.5f), Vector3.down, out RaycastHit bedHit, 10f);
            Assert.IsTrue(hitBed, "Expected MeshCollider hit on underwater riverbed.");
            Assert.AreEqual(0.00f, bedHit.point.y, 0.05f, "Riverbed height at x=5.5 should be 0.00.");
        }

        [UnityTest]
        public IEnumerator Player_WalksFromLandToShallowShore_AndIsBlockedByDeepWater()
        {
            var player = _controller.Player;
            player.Initialize(_controller.World, RiverScenarioBuilder.PlayerStartLandPos);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(WalkabilityStatus.WalkableLand, player.CurrentStandingInfo.Status);

            // Walk in -X down the 45-degree tetrahedral bank slope into shallow water
            bool reachedShallow = false;
            for (int i = 0; i < 60; i++)
            {
                player.StepMove(new Vector3(-0.03f, 0f, 0f), Time.fixedDeltaTime);
                yield return new WaitForFixedUpdate();
                if (player.CurrentStandingInfo.Status == WalkabilityStatus.WalkableShallow)
                {
                    reachedShallow = true;
                    break;
                }
            }

            Assert.IsTrue(reachedShallow, $"Player should freely walk from Land to Shallow shore, ended at {player.transform.position} ({player.CurrentStandingInfo.Status}).");

            // Continue walking in -X toward Deep water; must be blocked before entering Deep water
            bool blockedByDeep = false;
            for (int i = 0; i < 80; i++)
            {
                bool ok = player.StepMove(new Vector3(-0.04f, 0f, 0f), Time.fixedDeltaTime);
                if (!ok && player.LastMoveBlockedByDeepWater)
                {
                    blockedByDeep = true;
                    break;
                }
                yield return new WaitForFixedUpdate();
            }

            Assert.IsTrue(blockedByDeep, "Player must be blocked from entering Deep water.");
            Assert.AreNotEqual(WalkabilityStatus.BlockedDeepWater, player.CurrentStandingInfo.Status, "Player must never end up inside Deep water.");
        }

        [UnityTest]
        public IEnumerator RemoveSingleBankTetra_UpdatesLocalMeshColliderAndBoundaryInLiveScene()
        {
            yield return new WaitForFixedUpdate();

            // Before removal: raycast at (6.65, 4, 3.25) hits the protruding bank tetra T0 at y ~ 1.65
            Vector3 probeXZ = RiverScenarioBuilder.MixedCellShallowPos;
            bool hitBefore = Physics.Raycast(new Vector3(probeXZ.x, 4.0f, probeXZ.z), Vector3.down, out RaycastHit beforeHit, 10f);
            Assert.IsTrue(hitBefore);
            Assert.Greater(beforeHit.point.y, 1.3f, "Before removal, protruding bank tetra (6,1,3:T0) should support shallow water above y=1.3.");

            int solidTrisBefore = _controller.WorldRenderer.TotalSolidTriangles;
            int localRebuildsBefore = _controller.WorldRenderer.TotalLocalRebuildCalls;

            bool removed = _controller.RemoveTargetBankTetra(out LocalUpdateResult result);
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(removed);
            Assert.IsTrue(result.WaterFilledRemovedSlot);
            Assert.AreEqual(localRebuildsBefore + 1, _controller.WorldRenderer.TotalLocalRebuildCalls);
            Assert.Less(_controller.WorldRenderer.LastRebuiltColumnCount, _controller.WorldRenderer.ColumnCount, "Only local columns should rebuild.");
            Assert.AreNotEqual(solidTrisBefore, _controller.WorldRenderer.TotalSolidTriangles, "Solid mesh should update locally.");

            // After removal: raycast at the exact same XZ now drops down to the deep riverbed below y=1.0!
            bool hitAfter = Physics.Raycast(new Vector3(probeXZ.x, 4.0f, probeXZ.z), Vector3.down, out RaycastHit afterHit, 10f);
            Assert.IsTrue(hitAfter);
            Assert.Less(afterHit.point.y, 1.0f, "After removing single bank tetra, ground collider at that spot must drop below y=1.0.");

            // Walkability at that exact spot changed from WalkableShallow -> BlockedDeepWater
            Assert.AreEqual(WalkabilityStatus.BlockedDeepWater, _controller.World.EvaluateWalkability(probeXZ).Status);
            Assert.IsTrue(_controller.World.ValidateInvariants(out string err), err);
        }

        [UnityTest]
        public IEnumerator SaveAndRestore_LiveSceneRebuildsIdenticalGeometryAndWalkability()
        {
            yield return new WaitForFixedUpdate();

            _controller.RemoveTargetBankTetra(out _);
            yield return new WaitForFixedUpdate();

            string savedJson = TetraWorldSerializer.SaveToJson(_controller.World, true);
            int expectedSolidTris = _controller.WorldRenderer.TotalSolidTriangles;
            int expectedWaterTris = _controller.WorldRenderer.TotalWaterTriangles;
            int expectedBarrierTris = _controller.WorldRenderer.TotalDeepBarrierTriangles;

            // Load into a completely fresh TetraWorld and rebind live scene renderer
            TetraWorld restored = TetraWorldSerializer.LoadFromJson(savedJson);
            Assert.IsTrue(TetraWorldSerializer.AreWorldsIdentical(_controller.World, restored, out string diff), diff);

            _controller.ReloadFromWorld(restored, RiverScenarioBuilder.PlayerStartLandPos);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(expectedSolidTris, _controller.WorldRenderer.TotalSolidTriangles);
            Assert.AreEqual(expectedWaterTris, _controller.WorldRenderer.TotalWaterTriangles);
            Assert.AreEqual(expectedBarrierTris, _controller.WorldRenderer.TotalDeepBarrierTriangles);
            Assert.AreEqual(WalkabilityStatus.BlockedDeepWater, _controller.World.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos).Status);
            Assert.AreEqual(WalkabilityStatus.WalkableShallow, _controller.World.EvaluateWalkability(RiverScenarioBuilder.ShallowSlopeTargetPos).Status);
        }
    }
}
