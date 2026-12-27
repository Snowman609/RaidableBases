using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    public static class ActiveBaseManager
    {
        private static int nextId = 1;
        private static readonly Dictionary<int, ActiveBase> activeBases =
            new Dictionary<int, ActiveBase>();

        internal static int NextId { get { return nextId; } }

        internal static void RestoreRecords(List<ActiveBase> records, int savedNextId)
        {
            if (activeBases.Count != 0)
                throw new InvalidOperationException("Registry is already populated.");
            foreach (ActiveBase active in records)
                activeBases.Add(active.Id, active);
            nextId = savedNextId;
        }

        public static ActiveBase Create(BaseTemplate template, Vector3 origin,
            float rotation)
        {
            if (nextId == int.MaxValue)
                throw new InvalidOperationException("Raid base ID limit reached.");

            ActiveBase active = new ActiveBase
            {
                Id = nextId++,
                TemplateName = template.Name,
                Origin = origin,
                Rotation = rotation,
                SpawnedAt = DateTime.UtcNow,
                ExpectedPieces = template.Pieces.Count
            };

            activeBases.Add(active.Id, active);
            return active;
        }

        public static ActiveBase Get(int id)
        {
            ActiveBase active;
            activeBases.TryGetValue(id, out active);
            return active;
        }

        public static List<ActiveBase> GetAll()
        {
            List<ActiveBase> result = new List<ActiveBase>(activeBases.Values);
            result.Sort((a, b) => a.Id.CompareTo(b.Id));
            return result;
        }

        public static bool TrackStructure(ActiveBase active, StructureDrop drop)
        {
            if (drop == null || drop.model == null || drop.asset == null)
                return false;

            ActiveBasePiece piece = new ActiveBasePiece
            {
                InstanceId = drop.instanceID,
                ItemId = drop.asset.id,
                IsBarricade = false,
                Model = drop.model,
                Structure = drop
            };

            return AddVerifiedPiece(active, piece);
        }

        public static bool TrackBarricade(ActiveBase active, BarricadeDrop drop)
        {
            if (drop == null || drop.model == null || drop.asset == null ||
                drop.IsChildOfVehicle)
                return false;

            ActiveBasePiece piece = new ActiveBasePiece
            {
                InstanceId = drop.instanceID,
                ItemId = drop.asset.id,
                IsBarricade = true,
                Model = drop.model,
                Barricade = drop
            };

            return AddVerifiedPiece(active, piece);
        }

        private static bool AddVerifiedPiece(ActiveBase active, ActiveBasePiece piece)
        {
            // Reject a duplicate, even if it is already tracked by another base.
            foreach (ActiveBase other in activeBases.Values)
            {
                foreach (ActiveBasePiece tracked in other.Pieces)
                {
                    if (tracked.IsBarricade != piece.IsBarricade)
                        continue;

                    if (piece.IsBarricade
                        ? ReferenceEquals(tracked.Barricade, piece.Barricade)
                        : ReferenceEquals(tracked.Structure, piece.Structure))
                        return false;
                }
            }

            byte x;
            byte y;
            if (Regions.tryGetCoordinate(piece.Model.position, out x, out y))
            {
                piece.RegionX = x;
                piece.RegionY = y;
            }

            // Prove that the newly placed object is present in the live region.
            if (!IsAlive(piece))
                return false;

            piece.Fingerprint = ActiveBasePersistence.Capture(piece);
            piece.WasVerifiedInRegion = true;
            active.Pieces.Add(piece);
            return true;
        }

        // Look in the cached region first, then the model's current region,
        // then other regions (admin edit mode can move a world object).
        // Compare the original object reference, NOT just its instance ID:
        // a reused ID must never authorize removal of a different object.
        private static bool TryLocate<TRegion, TDrop>(
            TRegion[,] regions,
            Func<TRegion, IEnumerable<TDrop>> getDrops,
            TDrop original,
            ActiveBasePiece piece,
            out byte x, out byte y)
            where TRegion : class
            where TDrop : class
        {
            x = piece.RegionX;
            y = piece.RegionY;
            if (regions == null || regions.Length == 0 || original == null)
                throw new InvalidOperationException("Live region lookup unavailable.");

            if (ContainsDrop(regions, getDrops, original, x, y))
                return true;

            byte currentX;
            byte currentY;
            if (piece.Model != null &&
                Regions.tryGetCoordinate(piece.Model.position, out currentX, out currentY) &&
                (currentX != x || currentY != y) &&
                ContainsDrop(regions, getDrops, original, currentX, currentY))
            {
                x = currentX;
                y = currentY;
                return true;
            }

            // A missing entry must be confirmed, not inferred from Unity's
            // Transform reference (which can outlive destruction).
            for (int rx = 0; rx < regions.GetLength(0); rx++)
            {
                for (int ry = 0; ry < regions.GetLength(1); ry++)
                {
                    if (rx == piece.RegionX && ry == piece.RegionY)
                        continue;

                    if (!ContainsDrop(regions, getDrops, original, rx, ry))
                        continue;

                    x = checked((byte)rx);
                    y = checked((byte)ry);
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsDrop<TRegion, TDrop>(
            TRegion[,] regions, Func<TRegion, IEnumerable<TDrop>> getDrops,
            TDrop original, int x, int y)
            where TRegion : class
            where TDrop : class
        {
            if (x < 0 || y < 0 || x >= regions.GetLength(0) ||
                y >= regions.GetLength(1))
                return false;

            TRegion region = regions[x, y];
            if (region == null)
                return false;

            IEnumerable<TDrop> drops = getDrops(region);
            if (drops == null)
                throw new InvalidOperationException("Live region drop list unavailable.");

            foreach (TDrop candidate in drops)
            {
                if (ReferenceEquals(candidate, original))
                    return true;
            }

            return false;
        }

        private static bool TryLocatePiece(ActiveBasePiece piece, out byte x, out byte y)
        {
            x = piece.RegionX;
            y = piece.RegionY;
            if (piece.MissingOnRecovery)
                return false;

            bool found;
            if (piece.IsBarricade)
            {
                found = TryLocate<BarricadeRegion, BarricadeDrop>(
                    BarricadeManager.regions, region => region.drops,
                    piece.Barricade, piece, out x, out y);

                if (found)
                {
                    if (piece.Barricade.instanceID != piece.InstanceId ||
                        piece.Barricade.asset == null ||
                        piece.Barricade.asset.id != piece.ItemId ||
                        piece.Barricade.IsChildOfVehicle)
                        throw new InvalidOperationException("Barricade identity changed.");

                    piece.Model = piece.Barricade.model;
                }
            }
            else
            {
                found = TryLocate<StructureRegion, StructureDrop>(
                    StructureManager.regions, region => region.drops,
                    piece.Structure, piece, out x, out y);

                if (found)
                {
                    if (piece.Structure.instanceID != piece.InstanceId ||
                        piece.Structure.asset == null ||
                        piece.Structure.asset.id != piece.ItemId)
                        throw new InvalidOperationException("Structure identity changed.");

                    piece.Model = piece.Structure.model;
                }
            }

            if (found)
            {
                piece.RegionX = x;
                piece.RegionY = y;
            }

            return found;
        }

        public static bool IsAlive(ActiveBasePiece piece)
        {
            byte x;
            byte y;
            return TryLocatePiece(piece, out x, out y);
        }

        public static int CountRemaining(ActiveBase active)
        {
            int remaining = 0;
            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (IsAlive(piece))
                    remaining++;
            }

            return remaining;
        }

        public static bool IsFullyTracked(ActiveBase active)
        {
            if (active.HasUnverifiedPlacements || active.RecoveryBlocked ||
                active.Pieces.Count != active.ExpectedPieces - active.FailedPieces)
                return false;

            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (!piece.WasVerifiedInRegion)
                    return false;
            }

            return true;
        }

        public static RemovalResult Remove(int id)
        {
            RemovalResult result = new RemovalResult();
            ActiveBase active = Get(id);
            if (active == null)
                return result;

            if (active.RecoveryBlocked ||
                (active.RestoredFromDisk && !active.RecoveryApproved))
            {
                result.SkippedBases++;
                return result;
            }

            if (active.RestoredFromDisk)
            {
                try
                {
                    foreach (ActiveBasePiece piece in active.Pieces)
                    {
                        if (IsAlive(piece) &&
                            !ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                            throw new InvalidOperationException("Recovered identity changed.");
                    }
                }
                catch (Exception ex)
                {
                    active.RecoveryBlocked = true;
                    result.SkippedBases++;
                    Rocket.Core.Logging.Logger.LogError("Raid recovery preflight: " + ex);
                    return result;
                }
            }

            List<ActiveBasePiece> requested = new List<ActiveBasePiece>();

            // Barricades first, structures second. Never delete by radius.
            for (int pass = 0; pass < 2 && !active.RecoveryBlocked; pass++)
            {
                foreach (ActiveBasePiece piece in active.Pieces)
                {
                    if (piece.IsBarricade != (pass == 0))
                        continue;

                    try
                    {
                        byte x;
                        byte y;
                        // Verify membership AND the original identity directly
                        // before each call. Skip pieces already gone.
                        if (!TryLocatePiece(piece, out x, out y))
                            continue;

                        if (active.RestoredFromDisk &&
                            !ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                        {
                            active.RecoveryBlocked = true;
                            result.Failed++;
                            break;
                        }

                        if (piece.IsBarricade)
                        {
                            BarricadeManager.destroyBarricade(
                                piece.Barricade, x, y, ushort.MaxValue);
                        }
                        else
                        {
                            StructureManager.destroyStructure(
                                piece.Structure, x, y, Vector3.zero);
                        }

                        requested.Add(piece);
                        result.Requested++;
                    }
                    catch (Exception ex)
                    {
                        result.Failed++;
                        Rocket.Core.Logging.Logger.LogError(
                            "RaidableBases: removal call failed for base #" + id +
                            ", item " + piece.ItemId + ", instance " +
                            piece.InstanceId + ": " + ex);
                    }
                }
            }

            // Distinguish successful requests from verified disappearance.
            // A still-registered piece is unconfirmed, not a false failure.
            foreach (ActiveBasePiece piece in requested)
            {
                try
                {
                    if (IsAlive(piece))
                        result.Unconfirmed++;
                    else
                        result.Confirmed++;
                }
                catch (Exception ex)
                {
                    result.Unconfirmed++;
                    Rocket.Core.Logging.Logger.LogError(
                        "RaidableBases: removal verification failed for instance " +
                        piece.InstanceId + ": " + ex);
                }
            }

            TryRetire(active);
            return result;
        }

        public static RemovalResult RemoveAll()
        {
            RemovalResult total = new RemovalResult();
            foreach (ActiveBase active in GetAll())
            {
                RemovalResult result = Remove(active.Id);
                total.Requested += result.Requested;
                total.Confirmed += result.Confirmed;
                total.Unconfirmed += result.Unconfirmed;
                total.Failed += result.Failed;
                total.SkippedBases += result.SkippedBases;
            }

            return total;
        }

        private static bool TryRetire(ActiveBase active)
        {
            if (!IsFullyTracked(active))
                return false;

            try
            {
                if (CountRemaining(active) != 0)
                    return false;

                return activeBases.Remove(active.Id);
            }
            catch (Exception ex)
            {
                // A lookup issue is NOT proof that the base has disappeared.
                Rocket.Core.Logging.Logger.LogError(
                    "RaidableBases: retained base #" + active.Id +
                    " because verification failed: " + ex);
                return false;
            }
        }

        public static int Cleanup()
        {
            int cleaned = 0;
            foreach (ActiveBase active in GetAll())
            {
                if (TryRetire(active))
                    cleaned++;
            }

            return cleaned;
        }

        // Read-only diagnostic if the region lists still disagree with the
        // visible world. Print counts per type plus uncertainty.
        public static string Debug(ActiveBase active)
        {
            int presentStructures = 0;
            int presentBarricades = 0;
            int transformMatches = 0;
            int dataMatches = 0;
            int errors = 0;

            foreach (ActiveBasePiece piece in active.Pieces)
            {
                try
                {
                    if (IsAlive(piece))
                    {
                        if (piece.IsBarricade)
                        {
                            presentBarricades++;
                            if (piece.Barricade.GetServersideData() != null)
                                dataMatches++;
                        }
                        else
                        {
                            presentStructures++;
                            if (piece.Structure.GetServersideData() != null)
                                dataMatches++;
                        }
                    }

                    if (piece.Model != null)
                    {
                        if (piece.IsBarricade)
                        {
                            if (ReferenceEquals(BarricadeManager
                                .FindBarricadeByRootTransform(piece.Model), piece.Barricade))
                                transformMatches++;
                        }
                        else if (ReferenceEquals(StructureManager
                            .FindStructureByRootTransform(piece.Model), piece.Structure))
                            transformMatches++;
                    }
                }
                catch (Exception ex)
                {
                    errors++;
                    Rocket.Core.Logging.Logger.LogError(
                        "RaidableBases debug: instance " + piece.InstanceId + ": " + ex);
                }
            }

            return "Tracked: " + active.Pieces.Count +
                " | Live region structures: " + presentStructures +
                " | Live region barricades: " + presentBarricades +
                " | Old lookup matches: " + transformMatches +
                " | Live entries with server data: " + dataMatches +
                " | Lookup errors: " + errors +
                " | Complete tracking: " + IsFullyTracked(active);
        }
    }
}
