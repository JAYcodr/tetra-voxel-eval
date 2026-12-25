using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TetraSand.Core;
using UnityEngine;

namespace TetraSand.Tests.EditMode
{
    public sealed class TetraSandEditModeTests
    {
        [Test]
        public void Geometry_SixTetrahedra_MatchSpec_EqualVolume_AndDisjointInteriors()
        {
            // Verify corner encoding: c = x + 2y + 4z
            for (int z = 0; z <= 1; z++)
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                int idx = TetraGeometry.EncodeCorner(x, y, z);
                Assert.AreEqual(new Vector3(x, y, z), TetraGeometry.CornerPositions[idx]);
            }

            // Verify exact 6 vertex tuples from specification
            int[][] expected =
            {
                new[] { 0, 1, 3, 7 },
                new[] { 0, 1, 5, 7 },
                new[] { 0, 2, 3, 7 },
                new[] { 0, 4, 6, 7 },
                new[] { 0, 4, 5, 7 },
                new[] { 0, 2, 6, 7 },
            };

            float totalVolume = 0f;
            for (int t = 0; t < 6; t++)
            {
                CollectionAssert.AreEqual(expected[t], TetraGeometry.TetraVertexIndices[t]);
                float vol = TetraGeometry.ComputeVolume(t);
                Assert.AreEqual(1f / 6f, vol, 1e-5f, $"Tetrahedron T{t} must have volume 1/6.");
                totalVolume += vol;
            }
            Assert.AreEqual(1f, totalVolume, 1e-5f, "6 tetrahedra must sum to unit cube volume 1.0.");

            // Pairwise disjoint interiors: each tetrahedron's centroid lies strictly inside ONLY itself
            for (int t = 0; t < 6; t++)
            {
                Vector3 centroid = TetraGeometry.GetWorldCentroid(new TetraKey(0, 0, 0, t));
                for (int other = 0; other < 6; other++)
                {
                    bool inside = TetraGeometry.ContainsPointStrict(new TetraKey(0, 0, 0, other), centroid);
                    Assert.AreEqual(t == other, inside, $"Centroid of T{t} inside T{other} mismatch.");
                }
            }

            // Verify outward-facing CW normals for all 24 faces
            for (int t = 0; t < 6; t++)
            {
                Vector3 centroid = TetraGeometry.GetWorldCentroid(new TetraKey(0, 0, 0, t));
                int[] faces = TetraGeometry.OutwardFaceCornerIndices[t];
                for (int f = 0; f < 4; f++)
                {
                    Vector3 va = TetraGeometry.CornerPositions[faces[f * 3 + 0]];
                    Vector3 vb = TetraGeometry.CornerPositions[faces[f * 3 + 1]];
                    Vector3 vc = TetraGeometry.CornerPositions[faces[f * 3 + 2]];
                    Vector3 n = Vector3.Cross(vb - va, vc - va);
                    Assert.Less(Vector3.Dot(n, centroid - va), 0f, $"Face {f} of T{t} must point outward.");
                }
            }
        }

        [Test]
        public void Geometry_DownwardBlockerTable_MatchesExact3DSweptInteriorOracle()
        {
            var blockers = new TetraKey[TetraGeometry.BlockersPerFallStep];

            for (int t = 0; t < 6; t++)
            {
                var moving = new TetraKey(0, 1, 0, t);
                TetraGeometry.GetDownwardBlockers(moving, blockers);
                var tableSet = new HashSet<TetraKey>(blockers);

                var oracleSet = new HashSet<TetraKey>();
                for (int cy = 0; cy <= 1; cy++)
                for (int ot = 0; ot < 6; ot++)
                {
                    var candidate = new TetraKey(0, cy, 0, ot);
                    if (TetraGeometry.SweptDownIntersectsInteriorExact(moving, candidate))
                    {
                        oracleSet.Add(candidate);
                    }
                }

                CollectionAssert.AreEquivalent(
                    oracleSet,
                    tableSet,
                    $"Swept downward blocker mismatch for T{t}.");
            }
        }

        [Test]
        public void IndependentSandTetrahedron_FallsStepByStep_PreservingShapeAndIndex()
        {
            for (int t = 0; t < 6; t++)
            {
                var world = new TetraWorld(minY: 0);
                world.SetVoxel(0, 4, 0, t, VoxelMaterial.Sand);

                for (int expectedY = 3; expectedY >= 0; expectedY--)
                {
                    SandStepResult res = world.StepSand();
                    Assert.AreEqual(1, res.MovedCount, $"T{t} should fall to y={expectedY}.");
                    Assert.AreEqual(1, world.CountByMaterial(VoxelMaterial.Sand));
                    Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, expectedY, 0, t));
                    Assert.AreEqual(VoxelMaterial.Empty, world.GetVoxel(0, expectedY + 1, 0, t));
                }

                // At minY = 0, should settle
                SandStepResult settled = world.StepSand();
                Assert.AreEqual(0, settled.MovedCount);
                Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 0, 0, t));
            }
        }

        [Test]
        public void PartialGap_AllowsFallingThroughEmptyHalf_WhileSolidHalfSupports()
        {
            var world = new TetraWorld(minY: 0);

            // Cell (0,0,0) has Rock ONLY in Half B (T3, T4, T5); Half A (T0, T1, T2) is completely EMPTY.
            world.SetVoxel(0, 0, 0, 3, VoxelMaterial.Rock);
            world.SetVoxel(0, 0, 0, 4, VoxelMaterial.Rock);
            world.SetVoxel(0, 0, 0, 5, VoxelMaterial.Rock);

            // Place sand in Half A (T1) and Half B (T4) at y=3
            world.SetVoxel(0, 3, 0, 1, VoxelMaterial.Sand);
            world.SetVoxel(0, 3, 0, 4, VoxelMaterial.Sand);

            world.StepUntilSettled(16);

            // Half A sand T1 MUST pass into cell (0,0,0) because Half A of (0,0,0) is empty!
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 0, 0, 1),
                "Sand T1 must fall into the empty Half A of cell (0,0,0), proving occupancy is NOT per-cell.");

            // Half B sand T4 MUST stop at (0,1,0):T4 supported by Rock (0,0,0):T5!
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 1, 0, 4),
                "Sand T4 must be supported at y=1 by solid Half B rock in cell (0,0,0).");

            Assert.AreEqual(2, world.CountByMaterial(VoxelMaterial.Sand));
            Assert.AreEqual(3, world.CountByMaterial(VoxelMaterial.Rock));
        }

        [Test]
        public void IntraCellSupport_RockAtBottomTetrahedron_SupportsUpperSandInSameCell()
        {
            var world = new TetraWorld(minY: 0);

            // Rock only in T1 (bottom of Half A) inside cell (0,1,0)
            world.SetVoxel(0, 1, 0, 1, VoxelMaterial.Rock);
            // Sand T2 (top of Half A) starts at (0,3,0)
            world.SetVoxel(0, 3, 0, 2, VoxelMaterial.Sand);

            world.StepUntilSettled(16);

            // T2 falls into (0,1,0):T2 (same cell as T1 rock!) and stops there because T1 blocks its downward sweep
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 1, 0, 2));
            Assert.AreEqual(VoxelMaterial.Rock, world.GetVoxel(0, 1, 0, 1));
            Assert.AreEqual(1, world.CountByMaterial(VoxelMaterial.Sand));
        }

        [Test]
        public void SupportRemoval_CausesSupportedSandToResumeFalling()
        {
            var world = new TetraWorld(minY: 0);

            // Base rock at (0,0,0):T1, removable support rock at (0,2,0):T1, sand at (0,4,0):T2
            var supportKey = new TetraKey(0, 2, 0, 1);
            world.SetVoxel(0, 0, 0, 1, VoxelMaterial.Rock);
            world.SetVoxel(supportKey, VoxelMaterial.Rock);
            world.SetVoxel(0, 4, 0, 2, VoxelMaterial.Sand);

            world.StepUntilSettled(16);
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 2, 0, 2),
                "Sand T2 should rest at (0,2,0):T2 above removable support (0,2,0):T1.");

            // Additional step while supported must not move sand
            Assert.AreEqual(0, world.StepSand().MovedCount);

            // Remove the support tetrahedron
            Assert.IsTrue(world.RemoveVoxel(supportKey));

            // Sand must resume falling immediately
            SandStepResult firstResume = world.StepSand();
            Assert.AreEqual(1, firstResume.MovedCount);
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 1, 0, 2));

            world.StepUntilSettled(16);
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 0, 0, 2),
                "Sand T2 should settle at (0,0,0):T2 above base rock (0,0,0):T1.");
            Assert.AreEqual(1, world.CountByMaterial(VoxelMaterial.Sand));
            Assert.AreEqual(1, world.CountByMaterial(VoxelMaterial.Rock));
        }

        [Test]
        public void MultipleSandPieces_DeterministicOrder_IndependentOfInsertionOrder()
        {
            var entries = new List<TetraEntry>
            {
                new TetraEntry(new TetraKey(0, 0, 0, 2), VoxelMaterial.Rock),
                new TetraEntry(new TetraKey(0, 0, 0, 5), VoxelMaterial.Rock),
                new TetraEntry(new TetraKey(1, 0, 0, 1), VoxelMaterial.Rock),
                new TetraEntry(new TetraKey(0, 3, 0, 1), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(0, 3, 0, 0), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(0, 3, 0, 2), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(0, 4, 0, 1), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(0, 4, 0, 4), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(0, 4, 0, 3), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(1, 3, 0, 2), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(1, 4, 0, 0), VoxelMaterial.Sand),
                new TetraEntry(new TetraKey(1, 4, 0, 5), VoxelMaterial.Sand),
            };

            var referenceWorld = new TetraWorld(minY: 0);
            foreach (var e in entries) referenceWorld.SetVoxel(e.Key, e.Material);

            var referenceHistory = new List<List<TetraEntry>>();
            for (int s = 0; s < 10; s++)
            {
                referenceWorld.StepSand();
                referenceHistory.Add(referenceWorld.GetSortedSnapshot());
            }

            // Run 5 different shuffled insertion orders and verify bit-for-bit identical history
            for (int seed = 1; seed <= 5; seed++)
            {
                var rng = new System.Random(seed * 997);
                var shuffled = entries.OrderBy(_ => rng.Next()).ToList();

                var testWorld = new TetraWorld(minY: 0);
                foreach (var e in shuffled) testWorld.SetVoxel(e.Key, e.Material);

                for (int s = 0; s < 10; s++)
                {
                    testWorld.StepSand();
                    CollectionAssert.AreEqual(
                        referenceHistory[s],
                        testWorld.GetSortedSnapshot(),
                        $"Mismatch at step {s + 1} for insertion seed {seed}.");
                }
            }
        }

        [Test]
        public void VerticalStack_FallsInLockstep_WithoutArtificialGaps()
        {
            var world = new TetraWorld(minY: 0);
            // Full Half A vertical stack in cell (0,3,0): T1 (bottom), T0 (middle), T2 (top)
            world.SetVoxel(0, 3, 0, 2, VoxelMaterial.Sand);
            world.SetVoxel(0, 3, 0, 0, VoxelMaterial.Sand);
            world.SetVoxel(0, 3, 0, 1, VoxelMaterial.Sand);

            SandStepResult step1 = world.StepSand();
            Assert.AreEqual(3, step1.MovedCount, "All 3 stacked tetrahedra must fall together in 1 step.");
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 2, 0, 1));
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 2, 0, 0));
            Assert.AreEqual(VoxelMaterial.Sand, world.GetVoxel(0, 2, 0, 2));
        }

        [Test]
        public void ConservationAndNoPenetration_StressTest()
        {
            var world = new TetraWorld(minY: 0);
            var rng = new System.Random(2026);
            var rockKeys = new HashSet<TetraKey>();
            var initialSandByIndex = new int[6];

            for (int x = 0; x < 3; x++)
            for (int z = 0; z < 2; z++)
            for (int y = 0; y < 6; y++)
            for (int t = 0; t < 6; t++)
            {
                var key = new TetraKey(x, y, z, t);
                double r = rng.NextDouble();
                if (y == 0 && r < 0.45)
                {
                    world.SetVoxel(key, VoxelMaterial.Rock);
                    rockKeys.Add(key);
                }
                else if (y >= 2 && r < 0.35)
                {
                    world.SetVoxel(key, VoxelMaterial.Sand);
                    initialSandByIndex[t]++;
                }
                else if (y == 2 && r >= 0.35 && r < 0.50)
                {
                    world.SetVoxel(key, VoxelMaterial.Rock);
                    rockKeys.Add(key);
                }
            }

            int totalSand = initialSandByIndex.Sum();
            Assert.Greater(totalSand, 10, "Stress test must spawn enough sand.");

            for (int step = 0; step < 20; step++)
            {
                world.StepSand();

                // Verify rock integrity (no penetration / overwriting)
                foreach (var rk in rockKeys)
                {
                    Assert.AreEqual(VoxelMaterial.Rock, world.GetVoxel(rk), $"Rock {rk} was overwritten at step {step + 1}.");
                }

                // Verify sand conservation and exact TetraIndex preservation
                var currentSandByIndex = new int[6];
                int currentSandTotal = 0;
                foreach (var kvp in world.RawVoxels)
                {
                    if (kvp.Value == VoxelMaterial.Sand)
                    {
                        Assert.IsFalse(rockKeys.Contains(kvp.Key), "Sand overlapped rock.");
                        currentSandByIndex[kvp.Key.TetraIndex]++;
                        currentSandTotal++;
                    }
                }

                Assert.AreEqual(totalSand, currentSandTotal, $"Sand count changed at step {step + 1}.");
                CollectionAssert.AreEqual(initialSandByIndex, currentSandByIndex,
                    $"Sand TetraIndex distribution changed at step {step + 1}.");
            }
        }

        [Test]
        public void SaveAndReload_RestoresExactCountPositionsAndSimulationBehavior()
        {
            var original = new TetraWorld(minY: -2);
            original.SetVoxel(0, 0, 0, 2, VoxelMaterial.Rock);
            original.SetVoxel(0, 3, 0, 1, VoxelMaterial.Sand);
            original.SetVoxel(2, 1, 1, 4, VoxelMaterial.Rock);
            original.SetVoxel(2, 4, 1, 5, VoxelMaterial.Sand);
            original.SetVoxel(2, 4, 1, 0, VoxelMaterial.Sand);

            // Step twice so we save mid-flight
            original.StepSand();
            original.StepSand();

            string tempPath = Path.Combine(Path.GetTempPath(), $"tetra_sand_test_{Guid.NewGuid():N}.json");
            try
            {
                TetraWorldSerializer.SaveToFile(original, tempPath);

                var reloaded = new TetraWorld(minY: 99);
                TetraWorldSerializer.LoadFromFile(reloaded, tempPath);

                Assert.AreEqual(original.MinY, reloaded.MinY);
                Assert.AreEqual(original.StepCount, reloaded.StepCount);
                Assert.AreEqual(original.OccupiedCount, reloaded.OccupiedCount);
                Assert.AreEqual(original.CountByMaterial(VoxelMaterial.Sand), reloaded.CountByMaterial(VoxelMaterial.Sand));
                Assert.AreEqual(original.CountByMaterial(VoxelMaterial.Rock), reloaded.CountByMaterial(VoxelMaterial.Rock));
                CollectionAssert.AreEqual(original.GetSortedSnapshot(), reloaded.GetSortedSnapshot());

                // Continue simulating both worlds — they must remain identical
                for (int s = 0; s < 8; s++)
                {
                    original.StepSand();
                    reloaded.StepSand();
                    CollectionAssert.AreEqual(original.GetSortedSnapshot(), reloaded.GetSortedSnapshot());
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
