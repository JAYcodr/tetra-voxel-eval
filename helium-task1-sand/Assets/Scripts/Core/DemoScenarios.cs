using System;
using UnityEngine;

namespace HeliumTetraSand.Core
{
    public static class DemoScenarios
    {
        // Named showcase landmark keys so both HUD buttons and automated tests can reference them cleanly.
        public static readonly TetraKey PrimaryRemovableSupportA = new TetraKey(6, 2, 1, 2); // Half A (x>=z)
        public static readonly TetraKey PrimaryRemovableSupportB = new TetraKey(6, 2, 1, 5); // Half B (z>=x)
        public static readonly TetraKey StackRemovableSupport = new TetraKey(8, 2, 1, 2);    // Multi-piece stack support

        public static readonly TetraKey GapShelfCell = new TetraKey(3, 2, 1, 5);             // Half B rock only; Half A empty!
        public static readonly TetraKey GapSandSupported = new TetraKey(3, 4, 1, 4);         // Lands on GapShelfCell at y=3
        public static readonly TetraKey GapSandFallingThrough = new TetraKey(3, 4, 1, 1);    // Passes through (3,2,1) half A to y=1

        public static readonly TetraKey SoloSandA = new TetraKey(0, 5, 1, 1); // Half A bottom -> sits flat on rock T2
        public static readonly TetraKey SoloSandB = new TetraKey(1, 5, 1, 4); // Half B bottom -> sits flat on rock T5

        /// <summary>
        /// Builds a compact, readable 4-zone showcase world in Unity Y-up coordinates:
        ///   Zone A (X=0..1, Z=1): Independent single sand tetrahedra falling freely.
        ///   Zone B (X=3,    Z=1): Partial-cell rock shelf (T5 only in half B; half A is empty local gap).
        ///                         Two sand tetrahedra start in the SAME cell (3,4,1): T4 lands on T5 shelf,
        ///                         while T1 falls straight through the empty half A of (3,2,1) to the rock floor.
        ///   Zone C (X=6,    Z=1): Split removable supports (T2 in half A, T5 in half B) inside the SAME cell (6,2,1),
        ///                         each holding a flush 3-tetrahedron sand column above it.
        ///   Zone D (X=8..9, Z=1..2): Multi-piece deterministic sand columns above removable support and rock.
        /// </summary>
        public static TetraWorld BuildShowcaseWorld()
        {
            var world = new TetraWorld(new Vector3Int(0, 0, 0), new Vector3Int(10, 6, 3));
            SpawnChecked(world, 0, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 1, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 3, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 6, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 8, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 9, 0, 1, TetraMaterial.Rock, fullCell: true);
            SpawnChecked(world, 8, 0, 2, TetraMaterial.Rock, fullCell: true);

            // Zone A: Independent falling sand tetrahedra (different IDs T2 and T4)
            SpawnOne(world, SoloSandA, TetraMaterial.Sand);
            SpawnOne(world, SoloSandB, TetraMaterial.Sand);

            // Zone B: Local gap inside a single partially-occupied cell (3,2,1)
            // Only Half B (T5) is solid rock; Half A (T0,T1,T2) is empty!
            SpawnOne(world, GapShelfCell, TetraMaterial.Rock);
            // Both sand pieces start inside the exact same cell (3,4,1):
            SpawnOne(world, GapSandSupported, TetraMaterial.Sand);      // Half B -> blocked by T5 at y=2, rests at y=3
            SpawnOne(world, GapSandFallingThrough, TetraMaterial.Sand); // Half A -> drops past (3,2,1) to y=1!

            // Zone C: Removable support tetrahedra splitting ONE unit cell (6,2,1)
            SpawnOne(world, PrimaryRemovableSupportA, TetraMaterial.Support); // Half A top (T2)
            SpawnOne(world, PrimaryRemovableSupportB, TetraMaterial.Support); // Half B top (T5)

            // Half-A flush sand column resting on Support (6,2,1,T2)
            SpawnOne(world, new TetraKey(6, 3, 1, 1), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(6, 3, 1, 0), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(6, 3, 1, 2), TetraMaterial.Sand);

            // Half-B flush sand column resting on Support (6,2,1,T5)
            SpawnOne(world, new TetraKey(6, 3, 1, 4), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(6, 3, 1, 3), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(6, 3, 1, 5), TetraMaterial.Sand);

            // Zone D: Multi-piece deterministic stacks across cells (8..9, *, 1..2)
            SpawnOne(world, StackRemovableSupport, TetraMaterial.Support);
            SpawnOne(world, new TetraKey(8, 2, 1, 5), TetraMaterial.Support);
            // Full 6-tetrahedron sand cube at (8,4,1) + (8,5,1,T1) + (8,5,1,T4)
            SpawnChecked(world, 8, 4, 1, TetraMaterial.Sand, fullCell: true);
            SpawnOne(world, new TetraKey(8, 5, 1, 1), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(8, 5, 1, 4), TetraMaterial.Sand);
            // Adjacent falling sand pieces in (9,*,1) and (8,*,2)
            SpawnOne(world, new TetraKey(9, 4, 1, 0), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(9, 4, 1, 3), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(9, 5, 1, 2), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(8, 5, 2, 5), TetraMaterial.Sand);
            SpawnOne(world, new TetraKey(8, 4, 2, 1), TetraMaterial.Sand);

            var inv = world.ValidateInvariants(checkGeometryOverlap: true);
            if (!inv.IsValid)
                throw new InvalidOperationException($"Showcase world invalid: {inv.Error}");

            return world;
        }

        private static void SpawnOne(TetraWorld world, TetraKey key, TetraMaterial material)
        {
            if (!world.TrySpawn(key.Cell, key.TetraId, material, out _, out string err))
                throw new InvalidOperationException($"Failed to spawn {material}@{key}: {err}");
        }

        private static void SpawnChecked(TetraWorld world, int x, int y, int z, TetraMaterial material, bool fullCell)
        {
            var cell = new Vector3Int(x, y, z);
            if (fullCell)
            {
                if (!world.TrySpawnFullCell(cell, material, out string err))
                    throw new InvalidOperationException($"Failed to spawn full cell {material}@{cell}: {err}");
            }
        }
    }
}
