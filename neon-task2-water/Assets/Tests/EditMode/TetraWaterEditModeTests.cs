using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TetraWater.Tests.EditMode
{
    public class TetraWaterEditModeTests
    {
        [Test]
        public void Topology_SixTetrahedra_ExactCornersVolumeAndNeighborSymmetry()
        {
            // Verify exact 8 corners x + 2y + 4z
            for (int z = 0; z <= 1; z++)
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                int idx = x + 2 * y + 4 * z;
                Assert.AreEqual(new Vector3(x, y, z), TetraGridTopology.CornerPositions[idx]);
            }

            // Verify exact 6 vertex tuples from specification
            byte[,] expected =
            {
                { 0, 1, 3, 7 },
                { 0, 1, 5, 7 },
                { 0, 2, 3, 7 },
                { 0, 4, 6, 7 },
                { 0, 4, 5, 7 },
                { 0, 2, 6, 7 },
            };

            float totalVolume = 0f;
            for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
            {
                for (int k = 0; k < 4; k++)
                {
                    Assert.AreEqual(expected[t, k], TetraGridTopology.TetraCorners[t, k]);
                }

                float vol = TetraGridTopology.GetTetraVolume(t);
                Assert.AreEqual(1f / 6f, vol, 1e-5f, $"Tetra T{t} must have volume 1/6.");
                totalVolume += vol;

                // Verify face neighbor symmetry across all 4 faces
                var origin = new TetraCoord(0, 0, 0, t);
                for (int f = 0; f < TetraGridTopology.FacesPerTetra; f++)
                {
                    TetraFaceNeighbor info = TetraGridTopology.GetNeighborInfo(t, f);
                    TetraCoord neighbor = TetraGridTopology.GetNeighbor(origin, f);
                    TetraCoord back = TetraGridTopology.GetNeighbor(neighbor, info.NeighborFaceIndex);
                    Assert.AreEqual(origin, back, $"Face neighbor symmetry failed for T{t} face {f}.");
                }
            }

            Assert.AreEqual(1f, totalVolume, 1e-5f, "Six tetrahedra must sum to exact unit cube volume 1.");
        }

        [Test]
        public void Topology_WorldToTetra_MapsCentroidsAndPartitionsUnitCube()
        {
            var cell = new Vector3Int(3, 1, 2);
            for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
            {
                var coord = new TetraCoord(cell, t);
                Vector3 centroid = TetraGridTopology.GetTetraCentroid(coord);
                TetraCoord mapped = TetraGridTopology.WorldToTetra(centroid);
                Assert.AreEqual(coord, mapped, $"Centroid of {coord} should map back to itself.");
            }
        }

        [Test]
        public void WaterAndSolid_ZeroOverlap_WaterCannotOverwriteSolidStone()
        {
            var world = new TetraWorld();
            var solidCoord = new TetraCoord(2, 1, 2, 0);
            var waterCoord = new TetraCoord(2, 1, 2, 2);

            Assert.IsTrue(world.TryPlaceSolid(solidCoord, TetraKind.Bank, 2));
            // Water must NOT overwrite solid stone
            Assert.IsFalse(world.TryPlaceWater(solidCoord, 3));
            Assert.IsTrue(world.TryGet(solidCoord, out TetraCellData solidData));
            Assert.AreEqual(TetraKind.Bank, solidData.Kind);

            // Different tetrahedron in the SAME cell CAN hold water independently!
            Assert.IsTrue(world.TryPlaceWater(waterCoord, 3));
            world.RecomputeAllWaterProperties();

            Assert.IsTrue(world.ValidateInvariants(out string err), err);
        }

        [Test]
        public void MixedCell_ContainsBankShallowAndDeepSimultaneously_NotWholeCellBlocked()
        {
            TetraWorld world = RiverScenarioBuilder.BuildDefaultRiverValley();
            Assert.IsTrue(world.ValidateInvariants(out string err), err);

            // Inspect cell (6, 1, 3): T0=Bank, T2=Shallow Water, T1/T3/T4/T5=Deep Water
            var cell = new Vector3Int(6, 1, 3);
            Assert.AreEqual(TetraKind.Bank, world.GetOrEmpty(new TetraCoord(cell, 0)).Kind);

            TetraCellData t2 = world.GetOrEmpty(new TetraCoord(cell, 2));
            Assert.AreEqual(TetraKind.Water, t2.Kind);
            Assert.AreEqual(WaterZoneType.Shallow, t2.WaterZone, "T2 over T0 bank slope must be Shallow.");

            TetraCellData t5 = world.GetOrEmpty(new TetraCoord(cell, 5));
            Assert.AreEqual(TetraKind.Water, t5.Kind);
            Assert.AreEqual(WaterZoneType.Deep, t5.WaterZone, "T5 over open deep water must be Deep.");

            // Walkability inside cell (6, 1, 3) is NOT whole-cell blocked!
            WalkabilityQueryResult shallowSpot = world.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos);
            Assert.AreEqual(WalkabilityStatus.WalkableShallow, shallowSpot.Status);

            WalkabilityQueryResult deepSpot = world.EvaluateWalkability(new Vector3(6.15f, 1.5f, 3.75f));
            Assert.AreEqual(WalkabilityStatus.BlockedDeepWater, deepSpot.Status);
        }

        [Test]
        public void CoherentRiverChannel_AllWaterTetrasFormSingleConnectedChannel()
        {
            TetraWorld world = RiverScenarioBuilder.BuildDefaultRiverValley();
            int channelCount = world.ComputeChannelComponents();
            Assert.AreEqual(1, channelCount, "All static river water tetrahedra should form one coherent channel.");

            var waterList = world.GetTetrasByKind(TetraKind.Water);
            Assert.Greater(waterList.Count, 100);
            foreach (var kv in waterList)
            {
                Assert.AreEqual(1, kv.Value.ChannelId);
            }
        }

        [Test]
        public void SingleBankTetraRemoval_UpdatesLocalBoundaryAndPreservesInvariants()
        {
            TetraWorld world = RiverScenarioBuilder.BuildDefaultRiverValley();
            TetraCoord target = RiverScenarioBuilder.TargetRemovableBankTetra;

            // Before removal: mixed shelf spot is WalkableShallow
            WalkabilityQueryResult before = world.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos);
            Assert.AreEqual(WalkabilityStatus.WalkableShallow, before.Status);

            HashSet<Vector3Int> dirtyReported = null;
            world.OnLocalRegionUpdated += cells => dirtyReported = cells;

            bool removed = world.RemoveBankTetraAndUpdateLocalBoundary(target, out LocalUpdateResult result);
            Assert.IsTrue(removed);
            Assert.IsTrue(result.WaterFilledRemovedSlot, "Adjacent static water should fill the vacated bank slot below WaterSurfaceY.");
            Assert.IsNotNull(dirtyReported);
            Assert.Less(dirtyReported.Count, world.GetOccupiedCellCoords().Count, "Update must be local, not whole-world.");

            // Removed slot is now Deep water, and T2 above it transitioned from Shallow -> Deep
            TetraCellData filled = world.GetOrEmpty(target);
            Assert.AreEqual(TetraKind.Water, filled.Kind);
            Assert.AreEqual(WaterZoneType.Deep, filled.WaterZone);

            WalkabilityQueryResult after = world.EvaluateWalkability(RiverScenarioBuilder.MixedCellShallowPos);
            Assert.AreEqual(WalkabilityStatus.BlockedDeepWater, after.Status);

            Assert.IsTrue(world.ValidateInvariants(out string err), err);
        }

        [Test]
        public void SaveAndRestore_RoundTripIsBitForBitIdentical()
        {
            TetraWorld original = RiverScenarioBuilder.BuildDefaultRiverValley();
            original.RemoveBankTetraAndUpdateLocalBoundary(RiverScenarioBuilder.TargetRemovableBankTetra, out _);

            string json = TetraWorldSerializer.SaveToJson(original, true);
            TetraWorld restored = TetraWorldSerializer.LoadFromJson(json);

            Assert.IsTrue(TetraWorldSerializer.AreWorldsIdentical(original, restored, out string diff), diff);
            Assert.IsTrue(restored.ValidateInvariants(out string err), err);

            // Verify walkability matches on land, shallow slope, and deep water
            Vector3[] probes =
            {
                RiverScenarioBuilder.PlayerStartLandPos,
                RiverScenarioBuilder.ShallowSlopeTargetPos,
                RiverScenarioBuilder.MixedCellShallowPos,
                RiverScenarioBuilder.DeepChannelTargetPos
            };

            foreach (Vector3 p in probes)
            {
                var r1 = original.EvaluateWalkability(p);
                var r2 = restored.EvaluateWalkability(p);
                Assert.AreEqual(r1.Status, r2.Status, $"Walkability status mismatch at {p}");
                Assert.AreEqual(r1.GroundY, r2.GroundY, 1e-4f, $"GroundY mismatch at {p}");
                Assert.AreEqual(r1.WaterDepth, r2.WaterDepth, 1e-4f, $"WaterDepth mismatch at {p}");
            }
        }
    }
}
