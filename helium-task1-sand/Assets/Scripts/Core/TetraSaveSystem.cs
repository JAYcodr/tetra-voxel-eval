using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace HeliumTetraSand.Core
{
    [Serializable]
    public sealed class TetraPieceSaveEntry
    {
        public int pieceId;
        public int x;
        public int y;
        public int z;
        public int tetraId;
        public int material;
    }

    [Serializable]
    public sealed class TetraWorldSaveData
    {
        public int schemaVersion = 1;
        public int tick;
        public int nextPieceId = 1;
        public long totalMoves;
        public Vector3Int boundsMin;
        public Vector3Int boundsMax;
        public string stateHashHex;
        public int pieceCount;
        public List<TetraPieceSaveEntry> pieces = new List<TetraPieceSaveEntry>();
    }

    public static class TetraSaveSystem
    {
        public const int CurrentSchemaVersion = 1;

        public static TetraWorldSaveData CreateSnapshot(TetraWorld world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            var inv = world.ValidateInvariants();
            if (!inv.IsValid)
                throw new InvalidOperationException($"Cannot snapshot invalid world: {inv.Error}");

            var sorted = world.GetSortedPiecesCanonical();
            var data = new TetraWorldSaveData
            {
                schemaVersion = CurrentSchemaVersion,
                tick = world.Tick,
                nextPieceId = world.NextPieceId,
                totalMoves = world.TotalMoves,
                boundsMin = world.BoundsMin,
                boundsMax = world.BoundsMax,
                stateHashHex = world.ComputeStateHash().ToString("X16"),
                pieceCount = sorted.Count,
                pieces = new List<TetraPieceSaveEntry>(sorted.Count)
            };

            for (int i = 0; i < sorted.Count; i++)
            {
                TetraPiece p = sorted[i];
                data.pieces.Add(new TetraPieceSaveEntry
                {
                    pieceId = p.PieceId,
                    x = p.Key.Cell.x,
                    y = p.Key.Cell.y,
                    z = p.Key.Cell.z,
                    tetraId = p.Key.TetraId,
                    material = (int)p.Material
                });
            }

            return data;
        }

        public static string SerializeToJson(TetraWorld world, bool prettyPrint = true)
        {
            return JsonUtility.ToJson(CreateSnapshot(world), prettyPrint);
        }

        public static void SaveToFile(TetraWorld world, string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path cannot be empty.", nameof(filePath));

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = SerializeToJson(world, true);
            string tmpPath = filePath + ".tmp";
            File.WriteAllText(tmpPath, json, new UTF8Encoding(false));

            if (File.Exists(filePath))
                File.Delete(filePath);
            File.Move(tmpPath, filePath);
        }

        public static bool TryDeserializeIntoWorld(string json, TetraWorld targetWorld, out string error)
        {
            if (targetWorld == null)
            {
                error = "Target world is null.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "JSON content is empty.";
                return false;
            }

            TetraWorldSaveData data;
            try
            {
                data = JsonUtility.FromJson<TetraWorldSaveData>(json);
            }
            catch (Exception ex)
            {
                error = $"JSON parse error: {ex.Message}";
                return false;
            }

            if (data == null)
            {
                error = "Deserialized save data is null.";
                return false;
            }
            if (data.schemaVersion != CurrentSchemaVersion)
            {
                error = $"Unsupported schemaVersion {data.schemaVersion} (expected {CurrentSchemaVersion}).";
                return false;
            }
            if (data.pieces == null)
            {
                error = "Save data pieces list is null.";
                return false;
            }
            if (data.pieceCount != data.pieces.Count)
            {
                error = $"pieceCount mismatch: header={data.pieceCount}, actual={data.pieces.Count}.";
                return false;
            }
            if (data.boundsMin.x > data.boundsMax.x
                || data.boundsMin.y > data.boundsMax.y
                || data.boundsMin.z > data.boundsMax.z)
            {
                error = $"Invalid bounds [{data.boundsMin}..{data.boundsMax}].";
                return false;
            }

            var restored = new List<TetraPiece>(data.pieces.Count);
            var seenKeys = new HashSet<TetraKey>();
            var seenIds = new HashSet<int>();
            int maxPieceId = 0;

            for (int i = 0; i < data.pieces.Count; i++)
            {
                TetraPieceSaveEntry entry = data.pieces[i];
                if (entry == null)
                {
                    error = $"Null entry at index {i}.";
                    return false;
                }
                if (entry.tetraId < 0 || entry.tetraId >= TetrahedronGeometry.TetraCount)
                {
                    error = $"Invalid tetraId {entry.tetraId} at index {i}.";
                    return false;
                }
                if (entry.pieceId <= 0)
                {
                    error = $"Invalid pieceId {entry.pieceId} at index {i}.";
                    return false;
                }
                if (!Enum.IsDefined(typeof(TetraMaterial), (byte)entry.material))
                {
                    error = $"Invalid material {entry.material} at index {i}.";
                    return false;
                }

                var cell = new Vector3Int(entry.x, entry.y, entry.z);
                if (cell.x < data.boundsMin.x || cell.x > data.boundsMax.x
                    || cell.y < data.boundsMin.y || cell.y > data.boundsMax.y
                    || cell.z < data.boundsMin.z || cell.z > data.boundsMax.z)
                {
                    error = $"Piece #{entry.pieceId} at {cell} is outside bounds [{data.boundsMin}..{data.boundsMax}].";
                    return false;
                }

                var key = new TetraKey(cell, entry.tetraId);
                if (!seenKeys.Add(key))
                {
                    error = $"Duplicate occupied slot {key} in save data.";
                    return false;
                }
                if (!seenIds.Add(entry.pieceId))
                {
                    error = $"Duplicate pieceId {entry.pieceId} in save data.";
                    return false;
                }

                if (entry.pieceId > maxPieceId)
                    maxPieceId = entry.pieceId;

                restored.Add(new TetraPiece(entry.pieceId, key, (TetraMaterial)(byte)entry.material));
            }

            if (data.nextPieceId <= maxPieceId)
            {
                error = $"nextPieceId {data.nextPieceId} must exceed maxPieceId {maxPieceId}.";
                return false;
            }

            targetWorld.RestoreState(
                data.boundsMin,
                data.boundsMax,
                data.tick,
                data.nextPieceId,
                data.totalMoves,
                restored);

            var inv = targetWorld.ValidateInvariants();
            if (!inv.IsValid)
            {
                error = $"Post-load invariant failed: {inv.Error}";
                return false;
            }

            if (!string.IsNullOrEmpty(data.stateHashHex))
            {
                string actualHash = targetWorld.ComputeStateHash().ToString("X16");
                if (!string.Equals(actualHash, data.stateHashHex, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"State hash mismatch after load: expected={data.stateHashHex}, actual={actualHash}.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        public static bool TryLoadFromFile(string filePath, TetraWorld targetWorld, out string error)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                error = $"Save file does not exist: {filePath}";
                return false;
            }

            string json = File.ReadAllText(filePath, Encoding.UTF8);
            return TryDeserializeIntoWorld(json, targetWorld, out error);
        }
    }
}
