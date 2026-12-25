using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HeliumTetraSand.Core;
using UnityEngine;

namespace HeliumTetraSand.Editor
{
    [Serializable]
    public sealed class TestCaseResult
    {
        public string name;
        public bool passed;
        public string details;
    }

    [Serializable]
    public sealed class RoundReport
    {
        public int roundIndex;
        public bool allPassed;
        public int passedCount;
        public int failedCount;
        public int showcaseMoveCount;
        public int showcaseFinalPieces;
        public int showcaseFinalSand;
        public int showcaseFinalRock;
        public int showcaseFinalSupport;
        public string showcaseInitialHashHex;
        public string showcasePreRemovalHashHex;
        public string showcasePostRemoveAHashHex;
        public string showcaseFinalHashHex;
        public string moveTraceHashHex;
        public List<TestCaseResult> tests = new List<TestCaseResult>();
    }

    [Serializable]
    public sealed class FullVerificationReport
    {
        public string unityVersion;
        public string generatedAtUtc;
        public bool allRoundsPassed;
        public bool roundsIdentical;
        public string comparisonDetails;
        public List<RoundReport> rounds = new List<RoundReport>();
    }

    public static class TetraSandTests
    {
        public static FullVerificationReport RunTwoRoundsAndSave(string outputDir)
        {
            Directory.CreateDirectory(outputDir);

            var full = new FullVerificationReport
            {
                unityVersion = Application.unityVersion,
                generatedAtUtc = DateTime.UtcNow.ToString("O")
            };

            RoundReport r1 = RunSingleRound(1, outputDir);
            RoundReport r2 = RunSingleRound(2, outputDir);
            full.rounds.Add(r1);
            full.rounds.Add(r2);

            full.allRoundsPassed = r1.allPassed && r2.allPassed;
            full.roundsIdentical =
                r1.showcaseMoveCount == r2.showcaseMoveCount
                && r1.showcaseFinalPieces == r2.showcaseFinalPieces
                && r1.showcaseInitialHashHex == r2.showcaseInitialHashHex
                && r1.showcasePreRemovalHashHex == r2.showcasePreRemovalHashHex
                && r1.showcasePostRemoveAHashHex == r2.showcasePostRemoveAHashHex
                && r1.showcaseFinalHashHex == r2.showcaseFinalHashHex
                && r1.moveTraceHashHex == r2.moveTraceHashHex;

            full.comparisonDetails = full.roundsIdentical
                ? "Round 1 and Round 2 match bit-for-bit across all hashes, piece counts, and tick-by-tick move traces."
                : "MISMATCH detected between Round 1 and Round 2!";

            string jsonPath = Path.Combine(outputDir, "test_report.json");
            File.WriteAllText(jsonPath, JsonUtility.ToJson(full, true), new UTF8Encoding(false));

            string mdPath = Path.Combine(outputDir, "test_report.md");
            File.WriteAllText(mdPath, BuildMarkdownSummary(full), new UTF8Encoding(false));

            Debug.Log($"[TetraSandTests] Completed 2 rounds. allRoundsPassed={full.allRoundsPassed}, roundsIdentical={full.roundsIdentical}");
            return full;
        }

        private static RoundReport RunSingleRound(int roundIndex, string outputDir)
        {
            var report = new RoundReport { roundIndex = roundIndex };

            RunTest(report, "01_Geometry_Decomposition_And_SAT_Blockers", TestGeometryAndSweptBlockers);
            RunTest(report, "02_Independent_Sand_Tetrahedra_Falling", TestIndependentSandFalling);
            RunTest(report, "03_Local_Gap_vs_Solid_Support_And_AntiTunnel", TestLocalGapAndAntiTunneling);
            RunTest(report, "04_Remove_Single_Support_Partial_Cell", TestSupportRemovalIndependence);
            RunTest(report, "05_Deterministic_MultiPiece_Order", TestDeterministicOrder);
            RunTest(report, "06_Save_Reload_And_Continuation_Recovery", () => TestSaveReloadAndContinuation(outputDir, roundIndex));
            RunTest(report, "07_Showcase_Full_Conservation_And_Trace", () => TestShowcaseConservationAndTrace(report, outputDir));

            report.failedCount = 0;
            report.passedCount = 0;
            foreach (var t in report.tests)
            {
                if (t.passed) report.passedCount++;
                else report.failedCount++;
            }
            report.allPassed = report.failedCount == 0;
            return report;
        }

        private static void RunTest(RoundReport report, string name, Func<string> body)
        {
            try
            {
                string detail = body();
                report.tests.Add(new TestCaseResult { name = name, passed = true, details = detail });
            }
            catch (Exception ex)
            {
                report.tests.Add(new TestCaseResult { name = name, passed = false, details = ex.Message });
                Debug.LogError($"[TetraSandTests][Round {report.roundIndex}] FAIL {name}: {ex}");
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new InvalidOperationException(message);
        }

        private static string TestGeometryAndSweptBlockers()
        {
            int[][] expectedCorners =
            {
                new[] { 0, 1, 3, 7 },
                new[] { 0, 1, 5, 7 },
                new[] { 0, 2, 3, 7 },
                new[] { 0, 4, 6, 7 },
                new[] { 0, 4, 5, 7 },
                new[] { 0, 2, 6, 7 },
            };

            float totalVol = 0f;
            for (int t = 0; t < 6; t++)
            {
                int[] actual = TetrahedronGeometry.GetTetraCornerIndices(t);
                for (int i = 0; i < 4; i++)
                    Assert(actual[i] == expectedCorners[t][i], $"T{t} corner mismatch at {i}");

                float vol = TetrahedronGeometry.GetVolume(t);
                Assert(Mathf.Abs(vol - (1f / 6f)) < 1e-5f, $"T{t} volume expected 1/6, got {vol}");
                totalVol += vol;

                // Outward normal verification
                Vector3 cen = TetrahedronGeometry.GetCentroidLocal(t);
                int[][] faces = TetrahedronGeometry.GetOutwardFaceCorners(t);
                Vector3[] norms = TetrahedronGeometry.GetOutwardFaceNormals(t);
                for (int f = 0; f < 4; f++)
                {
                    Vector3 a = TetrahedronGeometry.GetCornerOffset(faces[f][0]);
                    Assert(Vector3.Dot(norms[f], a - cen) > 1e-4f, $"T{t} face {f} normal not outward!");
                }
            }
            Assert(Mathf.Abs(totalVol - 1f) < 1e-5f, $"Total volume expected 1.0, got {totalVol}");

            // Static pairwise disjointness inside unit cell
            for (int a = 0; a < 6; a++)
            {
                for (int b = a + 1; b < 6; b++)
                {
                    Assert(!TetrahedronGeometry.TetrahedraOverlapInterior(
                        new TetraKey(0, 0, 0, a), new TetraKey(0, 0, 0, b)),
                        $"Static overlap detected between T{a} and T{b}");
                }
            }

            // Swept blocker exactness: each tet has exact 3 blockers in its own half-column (x>=z vs z>=x)
            var expectedBlockers = new Dictionary<int, HashSet<string>>
            {
                [0] = new HashSet<string> { "d(0,0,0;T1)", "d(0,-1,0;T2)", "d(0,-1,0;T0)" },
                [1] = new HashSet<string> { "d(0,-1,0;T2)", "d(0,-1,0;T0)", "d(0,-1,0;T1)" },
                [2] = new HashSet<string> { "d(0,0,0;T0)", "d(0,0,0;T1)", "d(0,-1,0;T2)" },
                [3] = new HashSet<string> { "d(0,0,0;T4)", "d(0,-1,0;T5)", "d(0,-1,0;T3)" },
                [4] = new HashSet<string> { "d(0,-1,0;T5)", "d(0,-1,0;T3)", "d(0,-1,0;T4)" },
                [5] = new HashSet<string> { "d(0,0,0;T3)", "d(0,0,0;T4)", "d(0,-1,0;T5)" },
            };

            for (int t = 0; t < 6; t++)
            {
                var bs = TetrahedronGeometry.GetDownwardSweptBlockers(t);
                Assert(bs.Count == 3, $"T{t} expected 3 swept blockers, got {bs.Count}");
                foreach (var b in bs)
                {
                    Assert(expectedBlockers[t].Contains(b.ToString()), $"Unexpected blocker {b} for T{t}");
                    Assert(b.CellOffset.x == 0 && b.CellOffset.z == 0, $"Horizontal blocker {b} for T{t}");
                    Assert(TetrahedronGeometry.GetHalfColumn(b.TetraId) == TetrahedronGeometry.GetHalfColumn(t),
                        $"Cross-half blocker {b} for T{t}");
                }
            }

            return "6/6 volumes=1/6 (sum=1.0), 24/24 normals outward, 15/15 static pairs disjoint, 6/6 SAT swept blocker sets exact.";
        }

        private static string TestIndependentSandFalling()
        {
            var world = new TetraWorld(new Vector3Int(0, 0, 0), new Vector3Int(5, 6, 0));
            var ids = new int[6];
            for (int t = 0; t < 6; t++)
            {
                Assert(world.TrySpawnFullCell(new Vector3Int(t, 0, 0), TetraMaterial.Rock, out string e1), e1);
                Assert(world.TrySpawn(new Vector3Int(t, 4, 0), t, TetraMaterial.Sand, out ids[t], out string e2), e2);
            }

            int ticks = world.StepUntilSettled(20);
            Assert(ticks == 4, $"Expected settle in 4 ticks (3 moves + 1 verify), got {ticks}");

            for (int t = 0; t < 6; t++)
            {
                Assert(world.TryGetPieceById(ids[t], out TetraPiece p), $"Missing sand #{ids[t]}");
                Assert(p.Key.Cell == new Vector3Int(t, 1, 0), $"T{t} landed at {p.Key.Cell}, expected ({t},1,0)");
                Assert(p.Key.TetraId == t, $"T{t} lost its tetraId -> {p.Key.TetraId}");
                Assert(p.Material == TetraMaterial.Sand, $"T{t} material mutated");
                Assert(!world.CanFall(p.Key, out TetraPiece blocker) && blocker.Material == TetraMaterial.Rock,
                    $"T{t} should rest on rock at y=0");
            }

            var inv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(inv.IsValid && inv.SandCount == 6 && inv.RockCount == 36, inv.Error ?? "Count mismatch");
            return "All 6 tetrahedron shapes (T0..T5) fell independently from y=4 to y=1 preserving IDs and shapes, zero rock penetration.";
        }

        private static string TestLocalGapAndAntiTunneling()
        {
            var world = new TetraWorld(new Vector3Int(0, 0, 0), new Vector3Int(3, 5, 0));
            Assert(world.TrySpawnFullCell(new Vector3Int(0, 0, 0), TetraMaterial.Rock, out _), "floor 0");
            Assert(world.TrySpawnFullCell(new Vector3Int(1, 0, 0), TetraMaterial.Rock, out _), "floor 1");
            Assert(world.TrySpawnFullCell(new Vector3Int(2, 0, 0), TetraMaterial.Rock, out _), "floor 2");

            // Case 1: Partially occupied cell (0,2,0) has ONLY Rock T5 (half B); half A is completely empty!
            Assert(world.TrySpawn(new Vector3Int(0, 2, 0), 5, TetraMaterial.Rock, out _, out _), "rock T5");
            Assert(world.TrySpawn(new Vector3Int(0, 4, 0), 4, TetraMaterial.Sand, out int supportedId, out _), "sand T4");
            Assert(world.TrySpawn(new Vector3Int(0, 4, 0), 1, TetraMaterial.Sand, out int gapId, out _), "sand T1");

            // Case 2: Same-cell rock at TOP (1,2,0;T2); sand T0 and T1 BELOW it in the SAME cell must still fall!
            Assert(world.TrySpawn(new Vector3Int(1, 2, 0), 2, TetraMaterial.Rock, out _, out _), "rock top T2");
            Assert(world.TrySpawn(new Vector3Int(1, 2, 0), 0, TetraMaterial.Sand, out int belowRockId, out _), "sand below rock T0");

            // Case 3: Mid-sweep anti-tunneling: sand T2 at (2,3,0) above lone thin rock T1 at (2,2,0) with T0 empty!
            Assert(world.TrySpawn(new Vector3Int(2, 2, 0), 1, TetraMaterial.Rock, out _, out _), "thin rock T1");
            Assert(world.TrySpawn(new Vector3Int(2, 3, 0), 2, TetraMaterial.Sand, out int antiTunnelId, out _), "sand T2");

            world.StepUntilSettled(20);

            Assert(world.TryGetPieceById(supportedId, out TetraPiece supP) && supP.Key == new TetraKey(0, 3, 0, 4),
                $"Supported sand T4 expected (0,3,0;T4), got {supP.Key}");
            Assert(world.TryGetPieceById(gapId, out TetraPiece gapP) && gapP.Key == new TetraKey(0, 1, 0, 1),
                $"Local-gap sand T1 expected (0,1,0;T1), got {gapP.Key}");
            Assert(world.TryGetPieceById(belowRockId, out TetraPiece belP) && belP.Key == new TetraKey(1, 1, 0, 0),
                $"Below-rock sand T0 expected (1,1,0;T0), got {belP.Key}");
            Assert(world.TryGetPieceById(antiTunnelId, out TetraPiece antiP) && antiP.Key == new TetraKey(2, 2, 0, 2),
                $"Anti-tunnel sand T2 expected (2,2,0;T2), got {antiP.Key}");

            Assert(!world.CanFall(antiP.Key, out TetraPiece hit) && hit.Key == new TetraKey(2, 2, 0, 1),
                $"Anti-tunnel sand should report blocker (2,2,0;T1), got {hit.Key}");

            var inv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(inv.IsValid, inv.Error);
            return "Verified half-cell local gap pass-through, solid support block, below-rock same-cell drop, and zero mid-sweep tunneling.";
        }

        private static string TestSupportRemovalIndependence()
        {
            var world = DemoScenarios.BuildShowcaseWorld();
            world.StepUntilSettled(20);

            // Both Zone C half-A and half-B stacks must still be at y=3 before support removal.
            Assert(world.TryGetPiece(new TetraKey(6, 3, 1, 1), out TetraPiece aBot) && aBot.Material == TetraMaterial.Sand, "A stack bottom missing");
            Assert(world.TryGetPiece(new TetraKey(6, 3, 1, 4), out TetraPiece bBot) && bBot.Material == TetraMaterial.Sand, "B stack bottom missing");

            // Rock must NOT be removable via TryRemoveSupport.
            Assert(!world.TryRemoveSupport(DemoScenarios.GapShelfCell, out _), "Rock was wrongly removed as support!");

            // Remove ONLY Support A (6,2,1;T2) inside the shared cell (6,2,1).
            Assert(world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportA, out _), "Failed to remove Support A");
            int sandBefore = world.CountByMaterial(TetraMaterial.Sand);
            int moved = world.FixedStep();
            Assert(moved == 3, $"Expected exact 3 half-A sand pieces to fall on tick after removal, got {moved}");

            world.StepUntilSettled(20);
            Assert(world.CountByMaterial(TetraMaterial.Sand) == sandBefore, "Sand count changed after support removal!");

            // Half-A stack moved to y=1; Half-B stack MUST still be untouched at y=3!
            Assert(world.TryGetPieceById(aBot.PieceId, out TetraPiece aAfter) && aAfter.Key == new TetraKey(6, 1, 1, 1),
                $"Half-A bottom expected (6,1,1;T1), got {aAfter.Key}");
            Assert(world.TryGetPieceById(bBot.PieceId, out TetraPiece bAfter) && bAfter.Key == new TetraKey(6, 3, 1, 4),
                $"Half-B bottom should stay at (6,3,1;T4), got {bAfter.Key}");

            // Now remove Support B (6,2,1;T5) and verify Half-B falls to y=1!
            Assert(world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportB, out _), "Failed to remove Support B");
            world.StepUntilSettled(20);
            Assert(world.TryGetPieceById(bBot.PieceId, out TetraPiece bFinal) && bFinal.Key == new TetraKey(6, 1, 1, 4),
                $"Half-B bottom expected (6,1,1;T4), got {bFinal.Key}");

            var inv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(inv.IsValid, inv.Error);
            return "Removing (6,2,1;T2) dropped only the 3 half-A pieces to y=1 while keeping half-B pinned at y=3; removing (6,2,1;T5) then dropped half-B cleanly.";
        }

        private static string TestDeterministicOrder()
        {
            List<TetraMoveRecord> RunScenario(bool reverseInsert)
            {
                var w = new TetraWorld(new Vector3Int(0, 0, 0), new Vector3Int(3, 6, 1));
                var spawns = new List<(Vector3Int cell, int tet, TetraMaterial mat)>
                {
                    (new Vector3Int(0, 0, 0), 0, TetraMaterial.Rock),
                    (new Vector3Int(0, 0, 0), 1, TetraMaterial.Rock),
                    (new Vector3Int(0, 0, 0), 2, TetraMaterial.Rock),
                    (new Vector3Int(0, 0, 0), 3, TetraMaterial.Rock),
                    (new Vector3Int(0, 0, 0), 4, TetraMaterial.Rock),
                    (new Vector3Int(0, 0, 0), 5, TetraMaterial.Rock),
                    (new Vector3Int(1, 0, 0), 2, TetraMaterial.Rock),
                    (new Vector3Int(1, 0, 0), 5, TetraMaterial.Rock),
                    (new Vector3Int(0, 3, 0), 1, TetraMaterial.Sand),
                    (new Vector3Int(0, 3, 0), 0, TetraMaterial.Sand),
                    (new Vector3Int(0, 3, 0), 2, TetraMaterial.Sand),
                    (new Vector3Int(0, 3, 0), 4, TetraMaterial.Sand),
                    (new Vector3Int(0, 3, 0), 3, TetraMaterial.Sand),
                    (new Vector3Int(0, 3, 0), 5, TetraMaterial.Sand),
                    (new Vector3Int(1, 4, 0), 1, TetraMaterial.Sand),
                    (new Vector3Int(1, 5, 0), 4, TetraMaterial.Sand),
                };
                if (reverseInsert) spawns.Reverse();

                foreach (var s in spawns)
                    Assert(w.TrySpawn(s.cell, s.tet, s.mat, out _, out string err), err);

                var moves = new List<TetraMoveRecord>();
                w.StepUntilSettled(30, moves);
                return moves;
            }

            var traceA = RunScenario(false);
            var traceB = RunScenario(false);
            var traceReversed = RunScenario(true);

            Assert(traceA.Count == traceB.Count && traceA.Count == traceReversed.Count, "Move counts differ!");
            for (int i = 0; i < traceA.Count; i++)
            {
                Assert(traceA[i].Tick == traceB[i].Tick && traceA[i].PieceId == traceB[i].PieceId
                    && traceA[i].From == traceB[i].From && traceA[i].To == traceB[i].To,
                    $"Same-order mismatch at move {i}");

                // Even with completely reversed insertion order, spatial (tick, from -> to) sequence MUST be 100% identical!
                Assert(traceA[i].Tick == traceReversed[i].Tick
                    && traceA[i].From == traceReversed[i].From
                    && traceA[i].To == traceReversed[i].To,
                    $"Reversed-insertion spatial order mismatch at move {i}: {traceA[i]} vs {traceReversed[i]}");
            }

            return $"Identical {traceA.Count}-move deterministic sequence across repeated runs and reversed spawn order.";
        }

        private static string TestSaveReloadAndContinuation(string outputDir, int roundIndex)
        {
            string savePath = Path.Combine(outputDir, $"round_{roundIndex}_midfall_save.json");

            // Uninterrupted reference world
            var worldA = DemoScenarios.BuildShowcaseWorld();
            worldA.FixedStep();
            worldA.FixedStep(); // mid-fall!

            ulong hashAtSave = worldA.ComputeStateHash();
            int countAtSave = worldA.PieceCount;
            int sandAtSave = worldA.CountByMaterial(TetraMaterial.Sand);
            int rockAtSave = worldA.CountByMaterial(TetraMaterial.Rock);
            int supportAtSave = worldA.CountByMaterial(TetraMaterial.Support);

            TetraSaveSystem.SaveToFile(worldA, savePath);

            // Fresh empty world simulating full app restart / reload
            var worldB = new TetraWorld(Vector3Int.zero, Vector3Int.zero);
            worldB.Clear();
            Assert(worldB.PieceCount == 0, "Cleared world not empty");
            Assert(TetraSaveSystem.TryLoadFromFile(savePath, worldB, out string err), $"Load failed: {err}");

            Assert(worldB.Tick == worldA.Tick, "Tick mismatch after reload");
            Assert(worldB.NextPieceId == worldA.NextPieceId, "NextPieceId mismatch after reload");
            Assert(worldB.TotalMoves == worldA.TotalMoves, "TotalMoves mismatch after reload");
            Assert(worldB.PieceCount == countAtSave, "PieceCount mismatch after reload");
            Assert(worldB.CountByMaterial(TetraMaterial.Sand) == sandAtSave, "SandCount mismatch after reload");
            Assert(worldB.CountByMaterial(TetraMaterial.Rock) == rockAtSave, "RockCount mismatch after reload");
            Assert(worldB.CountByMaterial(TetraMaterial.Support) == supportAtSave, "SupportCount mismatch after reload");
            Assert(worldB.ComputeStateHash() == hashAtSave, "StateHash mismatch after reload");

            // Continue BOTH worlds through settle + support removals and verify exact equivalence!
            var movesA = new List<TetraMoveRecord>();
            var movesB = new List<TetraMoveRecord>();
            worldA.StepUntilSettled(20, movesA);
            worldB.StepUntilSettled(20, movesB);
            worldA.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportA, out _);
            worldB.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportA, out _);
            worldA.StepUntilSettled(20, movesA);
            worldB.StepUntilSettled(20, movesB);

            Assert(worldA.ComputeStateHash() == worldB.ComputeStateHash(), "Post-reload continuation diverged!");
            Assert(movesA.Count == movesB.Count, "Post-reload move count diverged!");

            // Negative/corruption validation checks
            string badJson = TetraSaveSystem.SerializeToJson(worldA).Replace("\"pieceCount\": " + worldA.PieceCount, "\"pieceCount\": 999");
            Assert(!TetraSaveSystem.TryDeserializeIntoWorld(badJson, new TetraWorld(Vector3Int.zero, Vector3Int.zero), out _),
                "Corrupted pieceCount was wrongly accepted!");

            return $"Mid-fall save/reload exact match ({countAtSave} pieces, hash {hashAtSave:X16}); post-reload continuation matched over {movesA.Count} moves; corruption rejected.";
        }

        private static string TestShowcaseConservationAndTrace(RoundReport report, string outputDir)
        {
            var world = DemoScenarios.BuildShowcaseWorld();
            var initInv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(initInv.IsValid, initInv.Error);
            report.showcaseInitialHashHex = world.ComputeStateHash().ToString("X16");

            var allMoves = new List<TetraMoveRecord>();
            world.StepUntilSettled(30, allMoves);
            var preInv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(preInv.IsValid && preInv.SandCount == initInv.SandCount && preInv.RockCount == initInv.RockCount,
                "Conservation failed before support removal");
            report.showcasePreRemovalHashHex = world.ComputeStateHash().ToString("X16");

            Assert(world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportA, out _), "Remove Support A");
            world.StepUntilSettled(30, allMoves);
            var postAInv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(postAInv.IsValid && postAInv.SandCount == initInv.SandCount, "Conservation failed after removing Support A");
            report.showcasePostRemoveAHashHex = world.ComputeStateHash().ToString("X16");

            Assert(world.TryRemoveSupport(DemoScenarios.PrimaryRemovableSupportB, out _), "Remove Support B");
            Assert(world.TryRemoveSupport(DemoScenarios.StackRemovableSupport, out _), "Remove Stack Support");
            world.StepUntilSettled(30, allMoves);

            var finalInv = world.ValidateInvariants(checkGeometryOverlap: true);
            Assert(finalInv.IsValid, finalInv.Error);
            Assert(finalInv.SandCount == initInv.SandCount, "Sand lost or duplicated!");
            Assert(finalInv.RockCount == initInv.RockCount, "Rock count changed!");
            Assert(finalInv.SupportCount == initInv.SupportCount - 3, "Support count mismatch!");

            report.showcaseMoveCount = allMoves.Count;
            report.showcaseFinalPieces = finalInv.TotalCount;
            report.showcaseFinalSand = finalInv.SandCount;
            report.showcaseFinalRock = finalInv.RockCount;
            report.showcaseFinalSupport = finalInv.SupportCount;
            report.showcaseFinalHashHex = world.ComputeStateHash().ToString("X16");

            var sb = new StringBuilder();
            for (int i = 0; i < allMoves.Count; i++)
                sb.AppendLine(allMoves[i].ToString());
            string traceText = sb.ToString();
            File.WriteAllText(Path.Combine(outputDir, $"round_{report.roundIndex}_move_trace.txt"), traceText, new UTF8Encoding(false));
            report.moveTraceHashHex = ComputeFnv1aHex(traceText);

            return $"Conserved {finalInv.SandCount} sand & {finalInv.RockCount} rock across {allMoves.Count} moves, final hash={report.showcaseFinalHashHex}, trace={report.moveTraceHashHex}.";
        }

        private static string ComputeFnv1aHex(string text)
        {
            const ulong offsetBasis = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            ulong h = offsetBasis;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            for (int i = 0; i < bytes.Length; i++)
            {
                h ^= bytes[i];
                h *= prime;
            }
            return h.ToString("X16");
        }

        private static string BuildMarkdownSummary(FullVerificationReport full)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Helium Task 1 — 四面体沙子与重力规则 自动化验证报告");
            sb.AppendLine();
            sb.AppendLine($"- **Unity 版本**: `{full.unityVersion}`");
            sb.AppendLine($"- **运行时间 (UTC)**: `{full.generatedAtUtc}`");
            sb.AppendLine($"- **两轮全部通过**: `{(full.allRoundsPassed ? "PASS" : "FAIL")}`");
            sb.AppendLine($"- **两轮结果完全一致**: `{(full.roundsIdentical ? "YES" : "NO")}` — {full.comparisonDetails}");
            sb.AppendLine();

            foreach (var r in full.rounds)
            {
                sb.AppendLine($"## Round {r.roundIndex} ({r.passedCount}/{r.tests.Count} passed)");
                sb.AppendLine();
                sb.AppendLine($"- Initial Hash: `{r.showcaseInitialHashHex}`");
                sb.AppendLine($"- Pre-Removal Hash: `{r.showcasePreRemovalHashHex}`");
                sb.AppendLine($"- Post-Remove-A Hash: `{r.showcasePostRemoveAHashHex}`");
                sb.AppendLine($"- Final Hash: `{r.showcaseFinalHashHex}`");
                sb.AppendLine($"- Move Count: `{r.showcaseMoveCount}`, Move Trace Hash: `{r.moveTraceHashHex}`");
                sb.AppendLine($"- Final Pieces: total=`{r.showcaseFinalPieces}`, sand=`{r.showcaseFinalSand}`, rock=`{r.showcaseFinalRock}`, support=`{r.showcaseFinalSupport}`");
                sb.AppendLine();
                sb.AppendLine("| Test | Result | Details |");
                sb.AppendLine("|---|---|---|");
                foreach (var t in r.tests)
                {
                    sb.AppendLine($"| `{t.name}` | {(t.passed ? "PASS" : "FAIL")} | {t.details} |");
                }
                sb.AppendLine();
            }

            return sb.ToString();
        }
    }
}
