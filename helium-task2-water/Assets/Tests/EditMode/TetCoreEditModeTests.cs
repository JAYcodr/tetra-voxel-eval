using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace TetraWater.Tests.EditMode
{
    public class TetCoreEditModeTests
    {
        [Test]
        public void SixTetrahedra_ExactVertexTuples_EqualVolume_AndPartitionUnitCube()
        {
            // Verify exact corner indexing x + 2*y + 4*z
            Assert.AreEqual(new Vector3Int(0, 0, 0), TetCellDef.CornerOffsets[0]);
            Assert.AreEqual(new Vector3Int(1, 0, 0), TetCellDef.CornerOffsets[1]);
            Assert.AreEqual(new Vector3Int(0, 1, 0), TetCellDef.CornerOffsets[2]);
            Assert.AreEqual(new Vector3Int(1, 1, 0), TetCellDef.CornerOffsets[3]);
            Assert.AreEqual(new Vector3Int(0, 0, 1), TetCellDef.CornerOffsets[4]);
            Assert.AreEqual(new Vector3Int(1, 0, 1), TetCellDef.CornerOffsets[5]);
            Assert.AreEqual(new Vector3Int(0, 1, 1), TetCellDef.CornerOffsets[6]);
            Assert.AreEqual(new Vector3Int(1, 1, 1), TetCellDef.CornerOffsets[7]);

            // Verify exact 6 vertex tuples from specification
            CollectionAssert.AreEqual(new[] { 0, 1, 3, 7 }, TetCellDef.TetVertices[0]);
            CollectionAssert.AreEqual(new[] { 0, 1, 5, 7 }, TetCellDef.TetVertices[1]);
            CollectionAssert.AreEqual(new[] { 0, 2, 3, 7 }, TetCellDef.TetVertices[2]);
            CollectionAssert.AreEqual(new[] { 0, 4, 6, 7 }, TetCellDef.TetVertices[3]);
            CollectionAssert.AreEqual(new[] { 0, 4, 5, 7 }, TetCellDef.TetVertices[4]);
            CollectionAssert.AreEqual(new[] { 0, 2, 6, 7 }, TetCellDef.TetVertices[5]);

            // Equal volume = 1/6 each, sum = 1.0
            float sum = 0f;
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                float vol = TetCellDef.ComputeVolume(t);
                Assert.AreEqual(1f / 6f, vol, 1e-5f, $"T{t} volume should be 1/6");
                sum += vol;
            }
            Assert.AreEqual(1f, sum, 1e-5f, "Sum of 6 tetrahedra volumes must equal unit cube volume 1.0");

            // Dense interior sampling: every non-diagonal interior point belongs to EXACTLY 1 tetrahedron.
            int samplesChecked = 0;
            for (int ix = 0; ix < 10; ix++)
            {
                for (int iy = 0; iy < 10; iy++)
                {
                    for (int iz = 0; iz < 10; iz++)
                    {
                        float x = (ix + 0.13f) / 10f;
                        float y = (iy + 0.37f) / 10f;
                        float z = (iz + 0.71f) / 10f;
                        // Skip points accidentally touching diagonal planes.
                        if (Mathf.Abs(x - y) < 1e-3f || Mathf.Abs(y - z) < 1e-3f || Mathf.Abs(x - z) < 1e-3f)
                            continue;

                        int hits = 0;
                        for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
                        {
                            if (TetCellDef.ContainsLocalPoint(t, x, y, z, 1e-6f)) hits++;
                        }
                        Assert.AreEqual(1, hits, $"Interior point ({x},{y},{z}) must belong to exactly 1 tetrahedron");
                        samplesChecked++;
                    }
                }
            }
            Assert.Greater(samplesChecked, 800);
        }

        [Test]
        public void All24Faces_HaveOutwardNormals_AndReciprocalAdjacency()
        {
            var originCell = new TetCoord(0, 0, 0, 0);
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                var coord = new TetCoord(originCell.Cell, t);
                Vector3 centroid = TetCellDef.GetWorldCentroid(coord);

                for (int f = 0; f < TetCellDef.FacesPerTet; f++)
                {
                    var fd = TetCellDef.TetFaces[t][f];
                    TetCellDef.GetFaceWorldVertices(coord, f, out var a, out var b, out var c);

                    // Winding check (Unity left-handed: Cross(b-a, c-a) points outward)
                    Vector3 cross = Vector3.Cross(b - a, c - a).normalized;
                    Assert.Greater(Vector3.Dot(cross, fd.OutwardNormal), 0.9999f, $"Face {t}:{f} winding mismatch");
                    Assert.Greater(Vector3.Dot(fd.OutwardNormal, a - centroid), 0.001f, $"Face {t}:{f} normal must point outward");

                    // Reciprocal neighbor check
                    TetCoord nb = TetCellDef.GetNeighbor(coord, f);
                    var nbFd = TetCellDef.TetFaces[nb.TetIndex][fd.NeighborFaceIndex];
                    TetCoord back = TetCellDef.GetNeighbor(nb, fd.NeighborFaceIndex);
                    Assert.AreEqual(coord, back, $"Adjacency not reciprocal for {coord} face {f} -> {nb} face {fd.NeighborFaceIndex}");

                    // Opposite normals check
                    Assert.Less(Vector3.Dot(fd.OutwardNormal, nbFd.OutwardNormal), -0.9999f, $"Adjacent normals must oppose for {coord}:{f}");

                    // Shared world-space triangle vertex set check
                    TetCellDef.GetFaceWorldVertices(nb, fd.NeighborFaceIndex, out var na, out var nbv, out var nc);
                    Assert.IsTrue(ContainsVertex(a, na, nbv, nc));
                    Assert.IsTrue(ContainsVertex(b, na, nbv, nc));
                    Assert.IsTrue(ContainsVertex(c, na, nbv, nc));
                }
            }
        }

        [Test]
        public void SeparateStorage_EnforcesZeroOverlapBetweenWaterAndSolids()
        {
            var world = new TetWorldData();
            var rockTet = new TetCoord(6, 1, 3, 2);
            var bedTet = new TetCoord(6, 0, 5, 1);
            var bankTet = new TetCoord(8, 1, 5, 0);
            var waterTet = new TetCoord(5, 1, 5, 4);

            Assert.AreEqual(PlacementResult.Success, world.TrySetSolid(rockTet, new SolidTerrainTetData { IsRock = true, MaterialTag = "rock" }));
            Assert.AreEqual(PlacementResult.Success, world.TrySetRiverbed(bedTet, new RiverbedTetData { Substrate = "gravel", Roughness = 0.7f, Stability = 1f }));
            Assert.AreEqual(PlacementResult.Success, world.TrySetRiverbank(bankTet, new RiverbankTetData { BankMaterial = "soil", IsErodible = true }));
            Assert.AreEqual(PlacementResult.Success, world.TrySetWater(waterTet, new WaterTetData()));

            // Water cannot overwrite Rock, Riverbed, or Riverbank
            Assert.AreEqual(PlacementResult.BlockedByRock, world.TrySetWater(rockTet, new WaterTetData()));
            Assert.AreEqual(PlacementResult.BlockedByRiverbed, world.TrySetWater(bedTet, new WaterTetData()));
            Assert.AreEqual(PlacementResult.BlockedByRiverbank, world.TrySetWater(bankTet, new WaterTetData()));

            // Solid, Riverbed, Riverbank cannot overwrite Water
            Assert.AreEqual(PlacementResult.BlockedByWater, world.TrySetSolid(waterTet, new SolidTerrainTetData { IsRock = true }));
            Assert.AreEqual(PlacementResult.BlockedByWater, world.TrySetRiverbed(waterTet, new RiverbedTetData()));
            Assert.AreEqual(PlacementResult.BlockedByWater, world.TrySetRiverbank(waterTet, new RiverbankTetData()));

            // Separate dictionaries preserve exact independent counts
            Assert.AreEqual(1, world.WaterTets.Count);
            Assert.AreEqual(1, world.RiverbedTets.Count);
            Assert.AreEqual(1, world.RiverbankTets.Count);
            Assert.AreEqual(1, world.SolidTets.Count);

            var report = world.ValidateIntegrity();
            Assert.IsTrue(report.IsValid);
            Assert.AreEqual(0, report.OverlapCount);
        }

        [Test]
        public void MixedCell_AllowsShallowShoreWalk_AndBlocksDeepWater()
        {
            var world = BuildTestWorld();
            var mixedCell = new Vector3Int(8, 1, 5);

            // Confirm cell (8,1,5) genuinely holds BOTH solid riverbank AND water tetrahedra!
            Assert.IsTrue(world.CellHasAnyWater(mixedCell));
            Assert.IsTrue(world.CellHasAnySolid(mixedCell));

            // Dry land east of bank
            var landSample = world.SampleColumn(10.0f, 5.5f, 2.0f);
            Assert.IsTrue(landSample.IsWalkable);
            Assert.AreEqual(WalkabilityStatus.DryLand, landSample.Status);
            Assert.AreEqual(2.0f, landSample.GroundY, 1e-4f);

            // Shallow shore INSIDE the exact mixed cell (8,1,5): x=8.70 -> bank height 1.70, water depth 0.30 <= 0.45
            var shallowSample = world.SampleColumn(8.70f, 5.5f, 2.0f);
            Assert.IsTrue(shallowSample.IsWalkable, "Shallow shore inside mixed cell must NOT be misclassified as unwalkable!");
            Assert.AreEqual(WalkabilityStatus.ShallowShore, shallowSample.Status);
            Assert.AreEqual(1.70f, shallowSample.GroundY, 1e-3f);
            Assert.AreEqual(0.30f, shallowSample.WaterDepth, 1e-3f);
            Assert.AreEqual(new TetCoord(8, 1, 5, 0), shallowSample.GroundTet);
            Assert.AreEqual(45f, shallowSample.SlopeAngleDeg, 0.1f);

            // Deep portion of the exact SAME mixed cell (8,1,5): x=8.20 -> bank height 1.20, water depth 0.80 > 0.45
            var deepSample = world.SampleColumn(8.20f, 5.5f, 1.70f);
            Assert.IsFalse(deepSample.IsWalkable, "Deep water must block player entry!");
            Assert.AreEqual(WalkabilityStatus.DeepWater, deepSample.Status);
            Assert.AreEqual(0.80f, deepSample.WaterDepth, 1e-3f);

            // Deep river channel center
            var channelSample = world.SampleColumn(6.5f, 5.5f, 1.70f);
            Assert.IsFalse(channelSample.IsWalkable);
            Assert.AreEqual(WalkabilityStatus.DeepWater, channelSample.Status);
            Assert.AreEqual(2.0f, channelSample.WaterDepth, 1e-3f);
        }

        [Test]
        public void WaterChannel_FormsSingleConnectedComponentAroundMidRiverRock()
        {
            var world = BuildTestWorld();
            var report = world.ValidateIntegrity();

            Assert.IsTrue(report.IsValid);
            Assert.AreEqual(0, report.OverlapCount);
            Assert.AreEqual(1, world.WaterChannelCount, "All legal water tetrahedra should form 1 contiguous channel around the rock outcrop");
            Assert.AreEqual(world.WaterTets.Count, world.MaxChannelSize);

            // Verify mid-river rock occupies (6,1,3:*) and has zero water overlap
            for (int t = 0; t < TetCellDef.TetrahedraCount; t++)
            {
                Assert.AreEqual(TetCategory.Rock, world.GetCategory(new TetCoord(6, 1, 3, t)));
            }
        }

        [Test]
        public void RemoveSingleBankTet_UpdatesOnlyLocalDirtyChunksAndBoundaryFaces()
        {
            var world = BuildTestWorld();
            var target = TetWorldController.HeroRemovableBankTet; // (8,1,5:T0)
            Assert.AreEqual(TetCategory.Riverbank, world.GetCategory(target));

            int bankCountBefore = world.RiverbankTets.Count;
            var dirtyChunks = new HashSet<Vector3Int>();
            world.OnLocalChunksDirty += chunks =>
            {
                dirtyChunks.Clear();
                foreach (var c in chunks) dirtyChunks.Add(c);
            };

            var res = world.TryRemoveRiverbankTet(target, notify: true);
            Assert.AreEqual(PlacementResult.Success, res);
            Assert.AreEqual(bankCountBefore - 1, world.RiverbankTets.Count);
            Assert.AreEqual(TetCategory.Empty, world.GetCategory(target));

            // Distant chunk (0,0,0) must NOT be dirtied by removing (8,1,5:T0)!
            Vector3Int targetChunk = world.WorldCellToChunk(target.Cell);
            Assert.IsTrue(dirtyChunks.Contains(targetChunk));
            Assert.IsFalse(dirtyChunks.Contains(new Vector3Int(0, 0, 0)), "Distant chunk must not be marked dirty on single bank tet removal");
            Assert.LessOrEqual(dirtyChunks.Count, 2, "Only the owning chunk (and adjacent chunk if face lies on chunk border) may rebuild");

            // Water tet (8,1,5:T2) shares face (0,3,7) with removed T0 -> must now expose a Water->Empty boundary face!
            var localFaces = new List<BoundaryFaceRecord>();
            world.CollectBoundaryFacesInChunk(targetChunk, localFaces);
            bool foundExposedWaterFace = localFaces.Exists(f =>
                f.OwnerTet == new TetCoord(8, 1, 5, 2)
                && f.OwnerCategory == TetCategory.Water
                && f.NeighborTet == target
                && f.NeighborCategory == TetCategory.Empty);
            Assert.IsTrue(foundExposedWaterFace, "Removing (8,1,5:T0) must expose the adjacent water face of (8,1,5:T2) locally");
        }

        [Test]
        public void SaveLoadRoundTrip_RestoresExactOccupancyAttributesAndWalkability()
        {
            var original = BuildTestWorld();
            string tempPath = Path.Combine(Path.GetTempPath(), $"tet_water_editmode_test_{System.Guid.NewGuid():N}.json");
            try
            {
                TetWorldSaveSystem.SaveToFile(original, tempPath);
                Assert.IsTrue(File.Exists(tempPath));

                var restored = new TetWorldData(original.ChunkSize);
                TetWorldSaveSystem.LoadFromFile(restored, tempPath);

                Assert.AreEqual(original.WaterTets.Count, restored.WaterTets.Count);
                Assert.AreEqual(original.RiverbedTets.Count, restored.RiverbedTets.Count);
                Assert.AreEqual(original.RiverbankTets.Count, restored.RiverbankTets.Count);
                Assert.AreEqual(original.SolidTets.Count, restored.SolidTets.Count);
                Assert.AreEqual(original.WaterChannelCount, restored.WaterChannelCount);
                Assert.AreEqual(original.TotalBoundaryFaceCount, restored.TotalBoundaryFaceCount);

                foreach (var kv in original.WaterTets)
                {
                    Assert.IsTrue(restored.WaterTets.TryGetValue(kv.Key, out var rv));
                    Assert.IsTrue(kv.Value.Equals(rv), $"Water attribute mismatch at {kv.Key}");
                }
                foreach (var kv in original.RiverbedTets)
                {
                    Assert.IsTrue(restored.RiverbedTets.TryGetValue(kv.Key, out var rv));
                    Assert.IsTrue(kv.Value.Equals(rv), $"Riverbed attribute mismatch at {kv.Key}");
                }
                foreach (var kv in original.RiverbankTets)
                {
                    Assert.IsTrue(restored.RiverbankTets.TryGetValue(kv.Key, out var rv));
                    Assert.IsTrue(kv.Value.Equals(rv), $"Riverbank attribute mismatch at {kv.Key}");
                }
                foreach (var kv in original.SolidTets)
                {
                    Assert.IsTrue(restored.SolidTets.TryGetValue(kv.Key, out var rv));
                    Assert.IsTrue(kv.Value.Equals(rv), $"Solid attribute mismatch at {kv.Key}");
                }

                // Walkability spot checks must match identically
                var pts = new[]
                {
                    new Vector2(10.0f, 5.5f),
                    new Vector2(8.70f, 5.5f),
                    new Vector2(8.20f, 5.5f),
                    new Vector2(6.5f, 5.5f),
                    new Vector2(6.5f, 3.5f)
                };
                foreach (var p in pts)
                {
                    var a = original.SampleColumn(p.x, p.y, 2.0f);
                    var b = restored.SampleColumn(p.x, p.y, 2.0f);
                    Assert.AreEqual(a.Status, b.Status, $"Walk status mismatch at {p}");
                    Assert.AreEqual(a.IsWalkable, b.IsWalkable, $"IsWalkable mismatch at {p}");
                    Assert.AreEqual(a.GroundY, b.GroundY, 1e-4f, $"GroundY mismatch at {p}");
                    Assert.AreEqual(a.WaterDepth, b.WaterDepth, 1e-4f, $"WaterDepth mismatch at {p}");
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        private static bool ContainsVertex(Vector3 target, Vector3 a, Vector3 b, Vector3 c)
        {
            return (target - a).sqrMagnitude < 1e-6f
                   || (target - b).sqrMagnitude < 1e-6f
                   || (target - c).sqrMagnitude < 1e-6f;
        }

        private static TetWorldData BuildTestWorld()
        {
            var go = new GameObject("TempWorldBuilder");
            var controller = go.AddComponent<TetWorldController>();
            controller.ChunkSize = 4;
            controller.BuildDemoRiverWorld();
            var data = controller.WorldData;
            Object.DestroyImmediate(go);
            return data;
        }
    }
}
