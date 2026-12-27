using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Read-only public discovery on the Unity main thread. Never performs cleanup,
    // save, spawning, teleport, loot generation, or recovery approval.
    internal static class RaidDiscoveryManager
    {
        private static readonly Stopwatch clock = Stopwatch.StartNew();
        private static readonly Dictionary<string, long> lastCommand = new Dictionary<string, long>();
        private static readonly List<ActiveBase> cached = new List<ActiveBase>();
        private static long nextRefresh;
        private static string cachedMap;
        private static bool partial;
        private static bool refreshFailed;
        private static bool refreshing;

        internal sealed class RaidInfo
        {
            public ActiveBase Base;
            public float Distance;
            public string Bearing;
            public string Relative;
        }

        internal sealed class Results
        {
            public List<RaidInfo> Raids = new List<RaidInfo>();
            public bool Partial;
        }

        internal static void Invalidate()
        {
            cached.Clear();
            cachedMap = null;
            nextRefresh = 0;
            partial = false;
            refreshFailed = false;
            lastCommand.Clear();
        }

        internal static bool CanQuery(string playerId, int cooldown, out int waitSeconds)
        {
            long now = clock.ElapsedMilliseconds;
            long previous;
            if (lastCommand.TryGetValue(playerId, out previous) && now - previous < cooldown * 1000L)
            {
                waitSeconds = (int)((cooldown * 1000L - (now - previous) + 999) / 1000);
                return false;
            }
            if (lastCommand.Count >= 4096)
            {
                List<string> expired = new List<string>();
                foreach (KeyValuePair<string, long> entry in lastCommand)
                    if (now - entry.Value >= 60000L) expired.Add(entry.Key);
                foreach (string id in expired) lastCommand.Remove(id);
                if (lastCommand.Count >= 4096 && !lastCommand.ContainsKey(playerId))
                {
                    waitSeconds = 60;
                    return false;
                }
            }
            lastCommand[playerId] = now;
            waitSeconds = 0;
            return true;
        }

        internal static Results Get(Vector3 position, Vector3 facing, RaidDiscoverySettings settings)
        {
            if (!Level.isLoaded || string.IsNullOrEmpty(Provider.map))
                throw new InvalidOperationException("World is not ready.");
            if (!Finite(position.x) || !Finite(position.z))
                throw new InvalidOperationException("Player position unavailable.");

            if (cachedMap != Provider.map || clock.ElapsedMilliseconds >= nextRefresh)
                Refresh(settings);
            if (refreshFailed || refreshing)
                throw new InvalidOperationException("Raid list temporarily unavailable.");

            Results result = new Results { Partial = partial };
            foreach (ActiveBase active in cached)
            {
                // Do not advertise removed records, even before the cache expires.
                if (!ReferenceEquals(ActiveBaseManager.Get(active.Id), active) ||
                    !Eligible(active, settings))
                    continue;
                float dx = active.Origin.x - position.x;
                float dz = active.Origin.z - position.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (!Finite(distance)) continue;

                string bearing = "At site";
                string relative = "Near raid origin";
                if (distance >= 1f)
                {
                    float angle = (Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + 360f) % 360f;
                    string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
                    int sector = Mathf.FloorToInt((angle + 22.5f) / 45f) % 8;
                    bearing = names[sector] + " " + (Mathf.RoundToInt(angle) % 360) + " deg";
                    relative = RelativeDirection(facing, dx, dz);
                }
                result.Raids.Add(new RaidInfo { Base = active, Distance = distance,
                    Bearing = bearing, Relative = relative });
            }
            result.Raids.Sort((a, b) =>
            {
                int comparison = a.Distance.CompareTo(b.Distance);
                return comparison != 0 ? comparison : a.Base.Id.CompareTo(b.Base.Id);
            });
            return result;
        }

        private static void Refresh(RaidDiscoverySettings settings)
        {
            // Share a short-lived bounded snapshot across players to avoid repeated
            // world checks when an entire server requests /raids simultaneously.
            cached.Clear();
            cachedMap = Provider.map;
            nextRefresh = clock.ElapsedMilliseconds + settings.RefreshSeconds * 1000L;
            partial = false;
            refreshFailed = false;
            refreshing = true;
            try
            {
                ActiveBasePersistence.EnsureLoaded();
                Stopwatch budget = Stopwatch.StartNew();
                int inspected = 0;
                foreach (ActiveBase active in ActiveBaseManager.GetAll())
                {
                    if (++inspected > 250 || budget.ElapsedMilliseconds >= 40)
                    {
                        partial = true;
                        break;
                    }
                    if (!Eligible(active, settings)) continue;
                    if (HasVerifiedSurvivor(active, budget))
                        cached.Add(active);
                }
                if (budget.ElapsedMilliseconds >= 40) partial = true;
            }
            catch (Exception ex)
            {
                cached.Clear();
                refreshFailed = true;
                Rocket.Core.Logging.Logger.LogError("RaidableBases discovery unavailable: " + ex);
                throw;
            }
            finally
            {
                refreshing = false;
                nextRefresh = clock.ElapsedMilliseconds + settings.RefreshSeconds * 1000L;
            }
        }

        private static bool Eligible(ActiveBase active, RaidDiscoverySettings settings)
        {
            return active != null && (active.IsAutomaticEvent || settings.IncludeManualRaids) &&
                !active.RecoveryBlocked && active.FailedPieces == 0 &&
                ActiveBaseManager.IsFullyTracked(active) &&
                Finite(active.Origin.x) && Finite(active.Origin.z);
        }

        private static bool HasVerifiedSurvivor(ActiveBase active, Stopwatch budget)
        {
            // Check original references in their recorded regions. Unlike IsAlive,
            // this does not fall back to scanning the whole world when destroyed.
            // A moved object or unavailable region is conservatively omitted.
            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (budget.ElapsedMilliseconds >= 40) return false;
                if (piece == null || piece.MissingOnRecovery || piece.Model == null ||
                    piece.Fingerprint == null) continue;
                if (piece.IsBarricade)
                {
                    BarricadeRegion[,] regions = BarricadeManager.regions;
                    if (piece.Barricade == null || regions == null ||
                        piece.RegionX >= regions.GetLength(0) || piece.RegionY >= regions.GetLength(1))
                        continue;
                    BarricadeRegion region = regions[piece.RegionX, piece.RegionY];
                    if (region == null || region.drops == null) continue;
                    foreach (BarricadeDrop drop in region.drops)
                    {
                        if (budget.ElapsedMilliseconds >= 40) return false;
                        if (!ReferenceEquals(drop, piece.Barricade)) continue;
                        if (!drop.IsChildOfVehicle && drop.model != null && drop.model == piece.Model && drop.asset != null &&
                            drop.instanceID == piece.InstanceId && drop.asset.id == piece.ItemId &&
                            ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                            return true;
                        break;
                    }
                }
                else
                {
                    StructureRegion[,] regions = StructureManager.regions;
                    if (piece.Structure == null || regions == null ||
                        piece.RegionX >= regions.GetLength(0) || piece.RegionY >= regions.GetLength(1))
                        continue;
                    StructureRegion region = regions[piece.RegionX, piece.RegionY];
                    if (region == null || region.drops == null) continue;
                    foreach (StructureDrop drop in region.drops)
                    {
                        if (budget.ElapsedMilliseconds >= 40) return false;
                        if (!ReferenceEquals(drop, piece.Structure)) continue;
                        if (drop.model != null && drop.model == piece.Model && drop.asset != null &&
                            drop.instanceID == piece.InstanceId && drop.asset.id == piece.ItemId &&
                            ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                            return true;
                        break;
                    }
                }
            }
            return false;
        }

        private static string RelativeDirection(Vector3 facing, float dx, float dz)
        {
            if (!Finite(facing.x) || !Finite(facing.z) ||
                facing.x * facing.x + facing.z * facing.z < 0.0001f)
                return "Facing unavailable";
            float target = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            float own = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            float turn = Mathf.DeltaAngle(own, target);
            if (Mathf.Abs(turn) <= 10f) return "Straight ahead";
            if (Mathf.Abs(turn) >= 170f) return "Turn around";
            return "Turn " + (turn > 0 ? "right " : "left ") +
                Mathf.RoundToInt(Mathf.Abs(turn)) + " deg";
        }

        internal static string DistanceLabel(float distance)
        {
            return distance >= 1000f
                ? (distance / 1000f).ToString("0.00", CultureInfo.InvariantCulture) + " km"
                : distance.ToString("0", CultureInfo.InvariantCulture) + " m";
        }

        internal static string Tier(ActiveBase active)
        {
            if (!active.LootAttempted || string.IsNullOrEmpty(active.LootTableName))
                return "Unrated";
            return SafeText(active.LootTableName, 24);
        }

        internal static string SafeText(string value, int limit)
        {
            if (string.IsNullOrEmpty(value)) return "Unknown";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (char c in value)
            {
                if (sb.Length >= limit) break;
                if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);
            }
            return sb.Length == 0 ? "Unknown" : sb.ToString();
        }

        private static bool Finite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }
    }
}
