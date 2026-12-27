using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    public static class BaseScanner
    {
        private static void FindPieces(
            Vector3 center,
            float radius,
            List<Transform> structures,
            List<Transform> barricades)
        {
            List<RegionCoordinate> regions =
                new List<RegionCoordinate>();

            Regions.getRegionsInRadius(
                center, radius, regions);

            StructureManager.getStructuresInRadius(
                center, radius * radius,
                regions, structures);

            BarricadeManager.getBarricadesInRadius(
                center, radius * radius,
                regions, barricades);
        }

        public static void Scan(
            Vector3 center,
            float radius,
            out int structureCount,
            out int barricadeCount)
        {
            List<Transform> structures =
                new List<Transform>();

            List<Transform> barricades =
                new List<Transform>();

            FindPieces(center, radius,
                structures, barricades);

            structureCount = structures.Count;
            barricadeCount = barricades.Count;
        }

        public static BaseTemplate Capture(
            string name,
            Vector3 center,
            float radius)
        {
            BaseTemplate template = new BaseTemplate();
            template.Name = name;

            List<Transform> structures =
                new List<Transform>();

            List<Transform> barricades =
                new List<Transform>();

            FindPieces(center, radius,
                structures, barricades);

            foreach (Transform model in structures)
            {
                StructureDrop drop =
                    StructureManager
                    .FindStructureByRootTransform(model);

                if (drop == null || drop.asset == null)
                    throw new InvalidOperationException(
                        "Could not identify a structure.");

                template.Pieces.Add(CreatePiece(
                    drop.asset.id,
                    drop.asset.GUID.ToString(),
                    false,
                    model,
                    center));
            }

            foreach (Transform model in barricades)
            {
                BarricadeDrop drop =
                    BarricadeManager
                    .FindBarricadeByRootTransform(model);

                if (drop == null || drop.asset == null)
                    throw new InvalidOperationException(
                        "Could not identify a barricade.");

                template.Pieces.Add(CreatePiece(
                    drop.asset.id,
                    drop.asset.GUID.ToString(),
                    true,
                    model,
                    center));
            }

            return template;
        }

        private static BasePiece CreatePiece(
            ushort itemId,
            string assetGuid,
            bool isBarricade,
            Transform model,
            Vector3 center)
        {
            Vector3 position = model.position - center;
            Quaternion rotation = model.rotation;

            return new BasePiece
            {
                ItemId = itemId,
                AssetGuid = assetGuid,
                IsBarricade = isBarricade,

                PositionX = position.x,
                PositionY = position.y,
                PositionZ = position.z,

                RotationX = rotation.x,
                RotationY = rotation.y,
                RotationZ = rotation.z,
                RotationW = rotation.w
            };
        }
    }
}
