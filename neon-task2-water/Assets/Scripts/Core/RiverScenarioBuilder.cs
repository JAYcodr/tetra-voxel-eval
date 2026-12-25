using UnityEngine;

namespace TetraWater
{
    /// <summary>
    /// Builds the deterministic river valley scenario demonstrating:
    /// - Solid riverbed (Riverbed) & sloped riverbank (Bank) via Kuhn tetrahedra
    /// - Natural 45-degree triangular bank slope (T0, T1, T4 = Bank; T2, T3, T5 = Shallow Water in the SAME cell!)
    /// - Coherent deep river channel formed by face-adjacent water tetrahedra
    /// - Mixed cell (6, 1, 3) containing Bank (T0), Shallow Water (T2), and Deep Water (T1, T3, T4, T5) simultaneously
    /// - Single removable bank-side tetrahedron (6, 1, 3: T0) for local boundary update verification
    /// </summary>
    public static class RiverScenarioBuilder
    {
        public const int MinX = 0;
        public const int MaxX = 10;
        public const int MinZ = 0;
        public const int MaxZ = 7;

        public static readonly TetraCoord TargetRemovableBankTetra = new TetraCoord(6, 1, 3, 0);
        public static readonly Vector3 PlayerStartLandPos = new Vector3(8.6f, 2.05f, 2.35f);
        public static readonly Vector3 ShallowSlopeTargetPos = new Vector3(7.45f, 1.55f, 2.35f);
        public static readonly Vector3 MixedCellShallowPos = new Vector3(6.65f, 1.70f, 3.25f);
        public static readonly Vector3 DeepChannelTargetPos = new Vector3(5.35f, 1.60f, 2.35f);

        public static TetraWorld BuildDefaultRiverValley()
        {
            var world = new TetraWorld
            {
                WaterSurfaceY = 2.0f,
                ShallowDepthThreshold = 0.80f
            };

            for (int z = MinZ; z <= MaxZ; z++)
            {
                for (int x = MinX; x <= MaxX; x++)
                {
                    // Base foundation layer at Y = -1 so riverbed is always backed by solid stone
                    FillCellSolid(world, new Vector3Int(x, -1, z), TetraKind.Riverbed, 1);

                    if (x <= 1)
                    {
                        // Left high dry bank (Y = 0, 1)
                        FillCellSolid(world, new Vector3Int(x, 0, z), TetraKind.Bank, 2);
                        FillCellSolid(world, new Vector3Int(x, 1, z), TetraKind.Bank, 2);
                    }
                    else if (x == 2)
                    {
                        // Left bank edge: solid Y=0, submerged sloped bank shelf {T1, T4} at Y=1,
                        // and Shallow water {T0, T2, T3, T5} face-connected to the river at x=3 via T0's +X face.
                        FillCellSolid(world, new Vector3Int(x, 0, z), TetraKind.Bank, 2);
                        world.TryPlaceSolid(new TetraCoord(x, 1, z, 1), TetraKind.Bank, 2);
                        world.TryPlaceSolid(new TetraCoord(x, 1, z, 4), TetraKind.Bank, 2);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 0), 3);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 2), 3);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 3), 3);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 5), 3);
                    }
                    else if (x >= 3 && x <= 6)
                    {
                        // Deep river channel:
                        // Riverbed at Y=0 lower wedge (T1, T4) at x=3,6 for gentle contoured bed,
                        // and open deep water in center x=4,5 (bed at Y=-1 top surface = 0.0 -> depth = 2.0)
                        if (x == 3 || x == 6)
                        {
                            // Contoured riverbed tetrahedra at Y=0 (lower wedge T1, T4)
                            world.TryPlaceSolid(new TetraCoord(x, 0, z, 1), TetraKind.Riverbed, 1);
                            world.TryPlaceSolid(new TetraCoord(x, 0, z, 4), TetraKind.Riverbed, 1);
                            world.TryPlaceWater(new TetraCoord(x, 0, z, 0), 3);
                            world.TryPlaceWater(new TetraCoord(x, 0, z, 2), 3);
                            world.TryPlaceWater(new TetraCoord(x, 0, z, 3), 3);
                            world.TryPlaceWater(new TetraCoord(x, 0, z, 5), 3);
                        }
                        else
                        {
                            // Deep center channel (x = 4, 5): all 6 tetras at Y = 0 are water (bed at Y = 0.0)
                            FillCellWater(world, new Vector3Int(x, 0, z), 3);
                        }

                        // Y = 1 water surface layer
                        FillCellWater(world, new Vector3Int(x, 1, z), 3);
                    }
                    else if (x == 7)
                    {
                        // Right sloped bank (exact 45-degree triangular slope y = x):
                        // Y = 0 is solid Bank foundation
                        FillCellSolid(world, new Vector3Int(x, 0, z), TetraKind.Bank, 2);

                        // Y = 1 is a MIXED CELL:
                        // {T0, T1, T4} = Bank (exact lower prism y <= x, forming 45-degree slope down toward -X!)
                        // {T2, T3, T5} = Water (sits directly on the 45-degree Bank slope -> Shallow!)
                        world.TryPlaceSolid(new TetraCoord(x, 1, z, 0), TetraKind.Bank, 2);
                        world.TryPlaceSolid(new TetraCoord(x, 1, z, 1), TetraKind.Bank, 2);
                        world.TryPlaceSolid(new TetraCoord(x, 1, z, 4), TetraKind.Bank, 2);

                        world.TryPlaceWater(new TetraCoord(x, 1, z, 2), 3);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 3), 3);
                        world.TryPlaceWater(new TetraCoord(x, 1, z, 5), 3);
                    }
                    else
                    {
                        // Right dry land (x = 8..10): solid Bank at Y = 0, 1
                        FillCellSolid(world, new Vector3Int(x, 0, z), TetraKind.Bank, 2);
                        FillCellSolid(world, new Vector3Int(x, 1, z), TetraKind.Bank, 2);
                    }
                }
            }

            // Place a single protruding bank-side tetrahedron at (6, 1, 3 : T0).
            // This creates a true 3-way mixed cell at (6, 1, 3):
            //   - T0: Bank (solid slope shelf)
            //   - T2: Water (Shallow! Supported directly by T0's triangular face (0,3,7) at y=1.50 -> depth=0.50)
            //   - T1, T3, T4, T5: Water (Deep! Over open deep water -> depth >= 1.50)
            // Removing ONLY this single tetrahedron (6, 1, 3 : T0) causes water to fill T0 and
            // turns T2 from Shallow to Deep, updating the local boundary immediately!
            world.TryPlaceSolid(TargetRemovableBankTetra, TetraKind.Bank, 2, allowReplaceWater: true);

            world.RecomputeAllWaterProperties();
            return world;
        }

        private static void FillCellSolid(TetraWorld world, Vector3Int cell, TetraKind kind, byte materialId)
        {
            for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
            {
                world.TryPlaceSolid(new TetraCoord(cell, t), kind, materialId, allowReplaceWater: true);
            }
        }

        private static void FillCellWater(TetraWorld world, Vector3Int cell, byte materialId)
        {
            for (byte t = 0; t < TetraGridTopology.TetrasPerCell; t++)
            {
                world.TryPlaceWater(new TetraCoord(cell, t), materialId);
            }
        }
    }
}
