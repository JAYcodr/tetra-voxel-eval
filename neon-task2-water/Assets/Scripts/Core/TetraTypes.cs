using System;
using UnityEngine;

namespace TetraWater
{
    public enum TetraKind : byte
    {
        Empty = 0,
        Riverbed = 1,
        Bank = 2,
        Water = 3
    }

    public enum WaterZoneType : byte
    {
        None = 0,
        Shallow = 1,
        Deep = 2
    }

    public enum WalkabilityStatus : byte
    {
        WalkableLand = 0,
        WalkableShallow = 1,
        BlockedDeepWater = 2,
        BlockedNoGround = 3
    }

    [Serializable]
    public struct TetraCellData : IEquatable<TetraCellData>
    {
        public TetraKind Kind;
        public byte MaterialId;
        public float WaterDepth;
        public WaterZoneType WaterZone;
        public int ChannelId;

        public bool IsSolid => Kind == TetraKind.Riverbed || Kind == TetraKind.Bank;
        public bool IsWater => Kind == TetraKind.Water;
        public bool IsEmpty => Kind == TetraKind.Empty;

        public static TetraCellData CreateSolid(TetraKind kind, byte materialId = 0)
        {
            if (kind != TetraKind.Riverbed && kind != TetraKind.Bank)
            {
                throw new ArgumentException($"Solid kind must be Riverbed or Bank, got {kind}.", nameof(kind));
            }

            return new TetraCellData
            {
                Kind = kind,
                MaterialId = materialId == 0 ? (byte)kind : materialId,
                WaterDepth = 0f,
                WaterZone = WaterZoneType.None,
                ChannelId = 0
            };
        }

        public static TetraCellData CreateWater(byte materialId = 3)
        {
            return new TetraCellData
            {
                Kind = TetraKind.Water,
                MaterialId = materialId,
                WaterDepth = 0f,
                WaterZone = WaterZoneType.None,
                ChannelId = 0
            };
        }

        public bool Equals(TetraCellData other)
        {
            return Kind == other.Kind
                && MaterialId == other.MaterialId
                && Mathf.Abs(WaterDepth - other.WaterDepth) < 1e-4f
                && WaterZone == other.WaterZone
                && ChannelId == other.ChannelId;
        }

        public override bool Equals(object obj) => obj is TetraCellData other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Kind;
                hash = (hash * 397) ^ MaterialId;
                hash = (hash * 397) ^ Mathf.RoundToInt(WaterDepth * 1000f);
                hash = (hash * 397) ^ (int)WaterZone;
                hash = (hash * 397) ^ ChannelId;
                return hash;
            }
        }
    }

    public struct WalkabilityQueryResult
    {
        public WalkabilityStatus Status;
        public float GroundY;
        public float WaterDepth;
        public TetraCoord GroundTetra;
        public bool HasGroundTetra;
        public TetraCoord WaterTetra;
        public bool HasWaterTetra;

        public bool IsWalkable => Status == WalkabilityStatus.WalkableLand || Status == WalkabilityStatus.WalkableShallow;
    }

    public struct LocalUpdateResult
    {
        public TetraCoord RemovedCoord;
        public bool WaterFilledRemovedSlot;
        public int AffectedTetraCount;
        public int DirtyCellCount;
    }
}
