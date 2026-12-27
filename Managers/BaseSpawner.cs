using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    public static class BaseSpawner
    {
        public static int Spawn(
            BaseTemplate template,
            Vector3 origin,
            float yaw,
            out int failed,
            out ActiveBase activeBase)
        {
            activeBase = null;
            failed = 0;
            int spawned = 0;

            if (template == null ||
                template.Pieces == null ||
                template.Pieces.Count == 0)
            {
                throw new InvalidOperationException(
                    "Template contains no building pieces.");
            }

            Quaternion baseRotation =
                Quaternion.Euler(0f, yaw, 0f);

            List<ItemAsset> assets =
                new List<ItemAsset>();

            // Validate every asset before spawning.
            foreach (BasePiece piece in template.Pieces)
            {
                Guid guid;

                if (!Guid.TryParse(piece.AssetGuid, out guid))
                {
                    throw new InvalidOperationException(
                        "Invalid asset GUID for item " +
                        piece.ItemId);
                }

                ItemAsset asset =
                    Assets.find(guid) as ItemAsset;

                if (asset == null)
                {
                    throw new InvalidOperationException(
                        "Missing asset for item " +
                        piece.ItemId);
                }

                if (piece.IsBarricade &&
                    !(asset is ItemBarricadeAsset))
                {
                    throw new InvalidOperationException(
                        "Invalid barricade asset: " +
                        piece.ItemId);
                }

                if (!piece.IsBarricade &&
                    !(asset is ItemStructureAsset))
                {
                    throw new InvalidOperationException(
                        "Invalid structure asset: " +
                        piece.ItemId);
                }

                assets.Add(asset);
            }
            activeBase = ActiveBaseManager.Create(
                template, origin, yaw);

            // Pass 0: Structures.
            // Pass 1: Barricades.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0;
                    i < template.Pieces.Count; i++)
                {
                    BasePiece piece = template.Pieces[i];

                    if (piece.IsBarricade != (pass == 1))
                        continue;

                    Vector3 offset = new Vector3(
                        piece.PositionX,
                        piece.PositionY,
                        piece.PositionZ);

                    Quaternion savedRotation =
                        new Quaternion(
                            piece.RotationX,
                            piece.RotationY,
                            piece.RotationZ,
                            piece.RotationW);

                    Vector3 position =
                        origin + baseRotation * offset;

                    Quaternion rotation =
                        baseRotation * savedRotation;

                    bool placementAttempted = false;
                    bool success = false;
                    try
                    {

                        if (piece.IsBarricade)
                        {
                            ItemBarricadeAsset asset =
                                (ItemBarricadeAsset)assets[i];

                            Barricade barricade =
                                new Barricade(asset);

                            placementAttempted = true;
                            Transform result =
                                BarricadeManager
                                .dropNonPlantedBarricade(
                                    barricade,
                                    position,
                                    rotation,
                                    0UL,
                                    0UL);

                            success = result != null;
                            if (success)
                            {
                                BarricadeDrop drop = BarricadeManager
                                    .FindBarricadeByRootTransform(result);

                                if (!ActiveBaseManager.TrackBarricade(activeBase, drop))
                                {
                                    activeBase.HasUnverifiedPlacements = true;
                                    Rocket.Core.Logging.Logger.LogError(
                                        "Could not verify spawned barricade " + piece.ItemId);
                                }
                            }
                        }
                        else
                        {
                            ItemStructureAsset asset =
                                (ItemStructureAsset)assets[i];

                            Structure structure =
                                new Structure(
                                    asset.id,
                                    asset.health,
                                    asset);
                            List<Transform> before =
                                FindNearbyStructures(position);

                            placementAttempted = true;
                            success = StructureManager
                                .dropReplicatedStructure(
                                    structure,
                                    position,
                                    rotation,
                                    0UL,
                                    0UL);

                            if (success)
                            {
                                List<Transform> after =
                                    FindNearbyStructures(position);

                                List<StructureDrop> candidates =
                                    new List<StructureDrop>();

                                foreach (Transform model in after)
                                {
                                    if (before.Contains(model))
                                        continue;

                                    StructureDrop drop = StructureManager
                                        .FindStructureByRootTransform(model);

                                    if (drop == null || drop.asset == null)
                                        continue;

                                    if (drop.asset.GUID != asset.GUID)
                                        continue;

                                    if (Vector3.Distance(
                                        model.position, position) > 0.1f)
                                        continue;

                                    candidates.Add(drop);
                                }

                                if (candidates.Count == 1)
                                {
                                    if (!ActiveBaseManager.TrackStructure(activeBase, candidates[0]))
                                    {
                                        activeBase.HasUnverifiedPlacements = true;
                                        Rocket.Core.Logging.Logger.LogError(
                                            "Could not verify spawned structure " + piece.ItemId);
                                    }
                                }
                                else
                                {
                                    activeBase.HasUnverifiedPlacements = true;
                                    Rocket.Core.Logging.Logger.LogError(
                                        "Could not uniquely track structure " +
                                        piece.ItemId);
                                }
                            }

                        }

                        if (success)
                            spawned++;
                        else
                            failed++;
                    }
                    catch (Exception ex)
                    {
                        // An exception after a placement attempt may leave
                        // a physical piece behind. Never silently retire it.
                        if (placementAttempted)
                            activeBase.HasUnverifiedPlacements = true;

                        if (success)
                            spawned++;
                        else
                            failed++;

                        Rocket.Core.Logging.Logger.LogError(
                            "Placement or tracking error for item " +
                            piece.ItemId + ": " + ex);
                    }
                }
            }
            activeBase.FailedPieces = failed;

            return spawned;
        }

        private static List<Transform> FindNearbyStructures(
            Vector3 position)
        {
            List<RegionCoordinate> regions =
                new List<RegionCoordinate>();

            List<Transform> structures =
                new List<Transform>();

            const float radius = 2f;

            Regions.getRegionsInRadius(
                position, radius, regions);

            StructureManager.getStructuresInRadius(
                position,
                radius * radius,
                regions,
                structures);

            return structures;
        }
    }
}
