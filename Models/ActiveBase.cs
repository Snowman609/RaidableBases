using System;
using System.Collections.Generic;
using UnityEngine;
using SDG.Unturned;

namespace RaidableBases.Models
{
    public class ActiveBase
    {
        public int Id;

        public string TemplateName;

        public Vector3 Origin;

        public float Rotation;

        public DateTime SpawnedAt;
        // Only scheduler-created bases are eligible for automatic expiry.
        public bool IsAutomaticEvent;
        public int GenerationSeed;
        public int GeneratedCells;
        public bool LootAttempted;
        public bool LootCompleted;
        public string LootTableName;
        public int LootItemsInserted;

        public int ExpectedPieces;

        public int FailedPieces;

        // A placement or tracking result was ambiguous: keep the record.
        public bool HasUnverifiedPlacements;
        public bool RestoredFromDisk;
        public bool RecoveryApproved;
        public bool RecoveryBlocked;

        public List<ActiveBasePiece> Pieces =
            new List<ActiveBasePiece>();
    }

    public class ActiveBasePiece
    {
        public uint InstanceId;

        public ushort ItemId;

        public bool IsBarricade;

        public Transform Model;

        // Store the exact drop object created during this server session.
        // Do not rely on a cached Transform lookup for removal.
        public StructureDrop Structure;
        public BarricadeDrop Barricade;
        public byte RegionX;
        public byte RegionY;
        public bool WasVerifiedInRegion;
        public bool MissingOnRecovery;
        public PieceFingerprint Fingerprint;
    }

    public class PieceFingerprint
    {
        public uint InstanceId;
        public ushort ItemId;
        public bool IsBarricade;
        public string AssetGuid;
        public ulong Owner;
        public ulong Group;
        public float X, Y, Z;
        public float QX, QY, QZ, QW;
    }

    public class RemovalResult
    {
        public int Requested;
        public int Confirmed;
        public int Unconfirmed;
        public int Failed;
        public int SkippedBases;
    }
}
