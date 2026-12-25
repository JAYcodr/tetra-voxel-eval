using System;
using UnityEngine;

namespace TetraWater
{
    public enum TetCategory : byte
    {
        Empty = 0,
        Land = 1,
        Rock = 2,
        Riverbed = 3,
        Riverbank = 4,
        Water = 5
    }

    public enum PlacementResult
    {
        Success = 0,
        InvalidTetIndex = 1,
        BlockedByWater = 2,
        BlockedByRock = 3,
        BlockedBySolid = 4,
        BlockedByRiverbed = 5,
        BlockedByRiverbank = 6,
        NotFound = 7
    }

    public enum WalkabilityStatus
    {
        NoSupport = 0,
        DryLand = 1,
        ShallowShore = 2,
        DeepWater = 3,
        BlockedRock = 4,
        SteepSlope = 5
    }

    [Serializable]
    public struct WaterTetData : IEquatable<WaterTetData>
    {
        public int ChannelId;
        public float FlowHintX;
        public float FlowHintZ;
        public float Salinity;
        public bool IsShallowEdge;

        public bool Equals(WaterTetData other)
        {
            return ChannelId == other.ChannelId
                   && Mathf.Approximately(FlowHintX, other.FlowHintX)
                   && Mathf.Approximately(FlowHintZ, other.FlowHintZ)
                   && Mathf.Approximately(Salinity, other.Salinity)
                   && IsShallowEdge == other.IsShallowEdge;
        }
    }

    [Serializable]
    public struct RiverbedTetData : IEquatable<RiverbedTetData>
    {
        public string Substrate;
        public float Roughness;
        public float Stability;

        public bool Equals(RiverbedTetData other)
        {
            return string.Equals(Substrate, other.Substrate, StringComparison.Ordinal)
                   && Mathf.Approximately(Roughness, other.Roughness)
                   && Mathf.Approximately(Stability, other.Stability);
        }
    }

    [Serializable]
    public struct RiverbankTetData : IEquatable<RiverbankTetData>
    {
        public string BankMaterial;
        public float SlopeAngleDeg;
        public bool IsErodible;
        public bool IsShallowShore;

        public bool Equals(RiverbankTetData other)
        {
            return string.Equals(BankMaterial, other.BankMaterial, StringComparison.Ordinal)
                   && Mathf.Approximately(SlopeAngleDeg, other.SlopeAngleDeg)
                   && IsErodible == other.IsErodible
                   && IsShallowShore == other.IsShallowShore;
        }
    }

    [Serializable]
    public struct SolidTerrainTetData : IEquatable<SolidTerrainTetData>
    {
        public bool IsRock;
        public string MaterialTag;

        public bool Equals(SolidTerrainTetData other)
        {
            return IsRock == other.IsRock
                   && string.Equals(MaterialTag, other.MaterialTag, StringComparison.Ordinal);
        }
    }

    public struct WalkRulesConfig
    {
        public float MaxShallowDepth;
        public float MaxWalkableSlopeDeg;
        public float MaxStepHeight;

        public static WalkRulesConfig Default => new WalkRulesConfig
        {
            MaxShallowDepth = 0.45f,
            MaxWalkableSlopeDeg = 52f,
            MaxStepHeight = 0.55f
        };
    }

    public struct ColumnSampleResult
    {
        public bool HasGround;
        public float GroundY;
        public Vector3 GroundNormal;
        public TetCategory GroundCategory;
        public TetCoord GroundTet;
        public float SlopeAngleDeg;

        public bool HasWaterAboveGround;
        public float WaterMinY;
        public float WaterMaxY;
        public float WaterDepth;
        public int WaterChannelId;
        public TetCoord TopWaterTet;

        public bool IsWalkable;
        public WalkabilityStatus Status;
        public string Reason;
    }

    public struct WorldValidationReport
    {
        public bool IsValid;
        public int WaterCount;
        public int RiverbedCount;
        public int RiverbankCount;
        public int LandCount;
        public int RockCount;
        public int OverlapCount;
        public int InvalidCoordCount;
        public int WaterChannelCount;
        public int MaxChannelSize;
        public string Summary;
    }

    public struct BoundaryFaceRecord
    {
        public TetCoord OwnerTet;
        public int FaceIndex;
        public TetCoord NeighborTet;
        public TetCategory OwnerCategory;
        public TetCategory NeighborCategory;
        public Vector3 WorldCenter;
        public Vector3 WorldNormal;
    }
}
