using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TetraWater.Tests.PlayMode
{
    public class TetRiverPlayModeTests
    {
        private GameObject _worldGo;
        private GameObject _playerGo;
        private TetWorldController _world;
        private TetPlayerController _player;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _worldGo = new GameObject("PlayModeTetWorld");
            _world = _worldGo.AddComponent<TetWorldController>();
            _world.ChunkSize = 4;
            _world.BuildDemoRiverWorld();

            _playerGo = new GameObject("PlayModePlayer");
            _player = _playerGo.AddComponent<TetPlayerController>();
            _player.EnableKeyboardInput = false;
            _player.WorldController = _world;
            _player.PlaceAt(10.2f, 5.5f, 2.5f);

            yield return new WaitForFixedUpdate();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_playerGo != null) Object.Destroy(_playerGo);
            if (_worldGo != null) Object.Destroy(_worldGo);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RiverbedAndRiverbank_HaveAccurateUnityMeshColliderCollision()
        {
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // Dry Land at (10.2, 5.5) -> top at Y=2.0
            Assert.IsTrue(_player.TryRaycastTetraGround(10.2f, 5.5f, 4.0f, out float landY));
            Assert.AreEqual(2.0f, landY, 1e-3f);

            // Sloped East Riverbank at (8.70, 5.5) -> Y=1.70 (inside mixed cell (8,1,5))
            Assert.IsTrue(_player.TryRaycastTetraGround(8.70f, 5.5f, 4.0f, out float bankY));
            Assert.AreEqual(1.70f, bankY, 2e-3f);

            // Submerged Riverbank lower slope at (8.20, 5.5) -> Y=1.20 (water mesh has no blocking solid collider!)
            Assert.IsTrue(_player.TryRaycastTetraGround(8.20f, 5.5f, 4.0f, out float subBankY));
            Assert.AreEqual(1.20f, subBankY, 2e-3f);

            // Riverbed under deep trench at (6.5, 5.5) -> Y=0.0 (passes straight through 2m of water)
            Assert.IsTrue(_player.TryRaycastTetraGround(6.5f, 5.5f, 4.0f, out float bedY));
            Assert.AreEqual(0.0f, bedY, 2e-3f);

            // Solid mid-river Rock outcrop at (6.5, 3.5) -> raised rock crown > 2.0
            Assert.IsTrue(_player.TryRaycastTetraGround(6.5f, 3.5f, 5.0f, out float rockY));
            Assert.GreaterOrEqual(rockY, 2.0f);
        }

        [UnityTest]
        public IEnumerator Player_WalksFromLandToShallowShore_AndIsBlockedByDeepWater()
        {
            yield return new WaitForFixedUpdate();

            // Confirm starting on Dry Land
            Assert.AreEqual(WalkabilityStatus.DryLand, _player.CurrentSample.Status);
            Assert.AreEqual(2.0f, _player.transform.position.y, 1e-2f);

            // Walk west onto shallow shore inside mixed cell (8,1,5) containing BOTH water and riverbank tets
            bool enteredShallow = _player.TryMoveTo(new Vector2(8.72f, 5.5f), 20);
            Assert.IsTrue(enteredShallow, "Player must be allowed to walk from dry land to legal shallow shore");
            Assert.AreEqual(WalkabilityStatus.ShallowShore, _player.CurrentSample.Status);
            Assert.Greater(_player.CurrentSample.WaterDepth, 0.05f);
            Assert.LessOrEqual(_player.CurrentSample.WaterDepth, _world.WorldData.WalkRules.MaxShallowDepth);
            Assert.IsTrue(_player.HasPhysicsGroundHit);
            Assert.AreEqual(1.72f, _player.transform.position.y, 1.5e-2f);

            // Attempt walking further west into deep water (x=8.10)
            bool enteredDeep = _player.TryMoveTo(new Vector2(8.10f, 5.5f), 24);
            Assert.IsFalse(enteredDeep, "Deep water must block player entry");
            Assert.AreEqual(WalkabilityStatus.DeepWater, _player.LastAttemptSample.Status);
            Assert.GreaterOrEqual(_player.transform.position.x, 8.54f, "Player must stop before crossing into deep water (>0.45m depth)");
        }

        [UnityTest]
        public IEnumerator RemoveSingleBankTet_UpdatesSceneBoundaryAndColliderLocally()
        {
            yield return new WaitForFixedUpdate();

            var target = TetWorldController.HeroRemovableBankTet; // (8,1,5:T0)
            Vector3Int targetChunk = _world.WorldData.WorldCellToChunk(target.Cell);
            Vector3Int distantChunk = new Vector3Int(0, 0, 0);

            int targetRebuildsBefore = _world.GetChunkRebuildCount(targetChunk);
            int distantRebuildsBefore = _world.GetChunkRebuildCount(distantChunk);

            Assert.IsTrue(_player.TryRaycastTetraGround(8.70f, 5.5f, 4.0f, out float hitBefore));
            Assert.AreEqual(1.70f, hitBefore, 2e-3f);

            var res = _world.TryRemoveBankTet(target);
            Assert.AreEqual(PlacementResult.Success, res);

            yield return new WaitForFixedUpdate();
            Physics.SyncTransforms();

            Assert.AreEqual(targetRebuildsBefore + 1, _world.GetChunkRebuildCount(targetChunk));
            Assert.AreEqual(distantRebuildsBefore, _world.GetChunkRebuildCount(distantChunk), "Distant chunk must stay untouched");

            // After removing T0 (which covered [1.5..1.7]), raycast drops down to remaining bank tet T1 at Y=1.50!
            Assert.IsTrue(_player.TryRaycastTetraGround(8.70f, 5.5f, 4.0f, out float hitAfter));
            Assert.AreEqual(1.50f, hitAfter, 2e-3f);
            Assert.Less(hitAfter, hitBefore - 0.15f);

            // Exposed water face of adjacent T2 must exist in local boundary face records
            var allFaces = _world.GetAllBoundaryFaces();
            bool hasWaterAirFace = allFaces.Exists(f =>
                f.OwnerTet == new TetCoord(8, 1, 5, 2)
                && f.OwnerCategory == TetCategory.Water
                && f.NeighborCategory == TetCategory.Empty);
            Assert.IsTrue(hasWaterAirFace, "Removing (8,1,5:T0) must locally expose Water-Air boundary face of (8,1,5:T2)");
        }

        [UnityTest]
        public IEnumerator ZeroOverlap_And_SaveLoadRoundTrip_RestoresLiveSceneAndColliders()
        {
            yield return new WaitForFixedUpdate();

            var initialReport = _world.WorldData.ValidateIntegrity();
            Assert.IsTrue(initialReport.IsValid);
            Assert.AreEqual(0, initialReport.OverlapCount);

            string tempPath = Path.Combine(Application.temporaryCachePath, $"tet_water_playmode_{System.Guid.NewGuid():N}.json");
            try
            {
                _world.SaveWorld(tempPath);

                // Mutate runtime scene by removing a single riverbank tetrahedron
                Assert.AreEqual(PlacementResult.Success, _world.TryRemoveBankTet(TetWorldController.HeroRemovableBankTet));
                yield return new WaitForFixedUpdate();
                Assert.AreEqual(TetCategory.Empty, _world.WorldData.GetCategory(TetWorldController.HeroRemovableBankTet));

                // Restore from JSON
                _world.LoadWorld(tempPath);
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();

                Assert.AreEqual(TetCategory.Riverbank, _world.WorldData.GetCategory(TetWorldController.HeroRemovableBankTet));
                Assert.IsTrue(_player.TryRaycastTetraGround(8.70f, 5.5f, 4.0f, out float restoredY));
                Assert.AreEqual(1.70f, restoredY, 2e-3f);

                var restoredReport = _world.WorldData.ValidateIntegrity();
                Assert.IsTrue(restoredReport.IsValid);
                Assert.AreEqual(initialReport.WaterCount, restoredReport.WaterCount);
                Assert.AreEqual(initialReport.RiverbedCount, restoredReport.RiverbedCount);
                Assert.AreEqual(initialReport.RiverbankCount, restoredReport.RiverbankCount);
                Assert.AreEqual(initialReport.OverlapCount, restoredReport.OverlapCount);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
