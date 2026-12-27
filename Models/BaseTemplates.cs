using System;
using System.Collections.Generic;

namespace RaidableBases.Models
{
    [Serializable]
    public class BaseTemplate
    {
        public int FormatVersion = 1;

        public string Name;

        public List<BasePiece> Pieces =
            new List<BasePiece>();
    }

    [Serializable]
    public class BasePiece
    {
        public ushort ItemId;

        public string AssetGuid;

        public bool IsBarricade;

        public float PositionX;
        public float PositionY;
        public float PositionZ;

        public float RotationX;
        public float RotationY;
        public float RotationZ;
        public float RotationW;
    }
}
