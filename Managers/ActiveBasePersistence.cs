using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Disk records deliberately contain no Unity Transform or game drop objects.
    public static class ActiveBasePersistence
    {
        private sealed class Registry
        {
            public int FormatVersion;
            public string Map;
            public int NextId;
            public List<Record> Bases;
        }

        private sealed class Record
        {
            public int Id;
            public string TemplateName;
            public float X, Y, Z, Rotation;
            public DateTime SpawnedAt;
            public bool IsAutomaticEvent;
            public int GenerationSeed;
            public int GeneratedCells;
            public bool LootAttempted;
            public bool LootCompleted;
            public string LootTableName;
            public int LootItemsInserted;
            public int ExpectedPieces, FailedPieces;
            public bool HasUnverifiedPlacements;
            public List<PieceFingerprint> Pieces;
        }

        private static bool loaded;
        private static string loadedMap;
        private static string RegistryPath
        {
            get
            {
                return Path.Combine(
                    RaidableBasesPlugin.Instance.TemplatesDirectory,
                    "..", "ActiveBases.json");
            }
        }

        // Called from an in-game admin command, rather than during early plugin
        // Load(), so that the map's server-side region lists are available.
        public static void EnsureLoaded()
        {
            if (!Level.isLoaded || string.IsNullOrEmpty(Provider.map) ||
                StructureManager.regions == null || BarricadeManager.regions == null)
                throw new InvalidOperationException("World is not ready yet.");

            if (loaded)
            {
                if (!string.Equals(loadedMap, Provider.map, StringComparison.Ordinal))
                    throw new InvalidOperationException("Map changed. Restart the plugin before using raid management.");
                return;
            }

            string path = RegistryPath;
            if (File.Exists(path))
            {
                Registry registry = JsonConvert.DeserializeObject<Registry>(
                    File.ReadAllText(path));
                if (registry == null || registry.FormatVersion != 1 ||
                    registry.Bases == null || registry.NextId < 1)
                    throw new InvalidDataException("Invalid ActiveBases.json; do not delete it.");

                if (!string.Equals(registry.Map, Provider.map, StringComparison.Ordinal))
                    throw new InvalidDataException("ActiveBases.json belongs to another map. Back up and archive it before changing maps.");

                List<ActiveBase> restored = Recover(registry);
                ActiveBaseManager.RestoreRecords(restored, registry.NextId);
                Rocket.Core.Logging.Logger.Log("RaidableBases: restored " +
                    restored.Count + " raid records. Review recovered bases before removal.");
            }
            else if (File.Exists(path + ".bak") || File.Exists(path + ".tmp"))
            {
                throw new InvalidDataException("ActiveBases.json is missing but a backup or temporary file exists. Inspect or restore it before continuing.");
            }

            loadedMap = Provider.map;
            loaded = true;
        }

        public static void Save()
        {
            EnsureLoaded();
            Registry registry = new Registry
            {
                FormatVersion = 1,
                Map = loadedMap,
                NextId = ActiveBaseManager.NextId,
                Bases = new List<Record>()
            };

            foreach (ActiveBase active in ActiveBaseManager.GetAll())
            {
                Record record = new Record
                {
                    Id = active.Id,
                    TemplateName = active.TemplateName,
                    X = active.Origin.x, Y = active.Origin.y, Z = active.Origin.z,
                    Rotation = active.Rotation,
                    SpawnedAt = active.SpawnedAt,
                    IsAutomaticEvent = active.IsAutomaticEvent,
                    GenerationSeed = active.GenerationSeed,
                    GeneratedCells = active.GeneratedCells,
                    LootAttempted = active.LootAttempted,
                    LootCompleted = active.LootCompleted,
                    LootTableName = active.LootTableName,
                    LootItemsInserted = active.LootItemsInserted,
                    ExpectedPieces = active.ExpectedPieces,
                    FailedPieces = active.FailedPieces,
                    HasUnverifiedPlacements = active.HasUnverifiedPlacements,
                    Pieces = new List<PieceFingerprint>()
                };
                foreach (ActiveBasePiece piece in active.Pieces)
                {
                    if (piece.Fingerprint == null)
                        throw new InvalidOperationException("Cannot save an unidentified tracked piece.");
                    record.Pieces.Add(piece.Fingerprint);
                }
                registry.Bases.Add(record);
            }

            string path = RegistryPath;
            string temporary = path + ".tmp";
            string json = JsonConvert.SerializeObject(registry, Formatting.Indented);
            // Same-directory atomic replacement. Preserve the previous registry
            // as a backup. Never replace a registry we failed to load.
            using (FileStream stream = new FileStream(temporary, FileMode.Create,
                FileAccess.Write, FileShare.None))
            {
                using (StreamWriter writer = new StreamWriter(stream))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(true);
                }
            }
            if (File.Exists(path))
                File.Replace(temporary, path, path + ".bak");
            else
                File.Move(temporary, path);
        }

        public static PieceFingerprint Capture(ActiveBasePiece piece)
        {
            if (piece.Model == null)
                throw new InvalidOperationException("Missing building model.");

            PieceFingerprint f = new PieceFingerprint
            {
                InstanceId = piece.InstanceId,
                ItemId = piece.ItemId,
                IsBarricade = piece.IsBarricade,
                X = piece.Model.position.x,
                Y = piece.Model.position.y,
                Z = piece.Model.position.z,
                QX = piece.Model.rotation.x,
                QY = piece.Model.rotation.y,
                QZ = piece.Model.rotation.z,
                QW = piece.Model.rotation.w
            };

            if (piece.IsBarricade)
            {
                BarricadeData data = piece.Barricade.GetServersideData();
                if (data == null)
                    throw new InvalidOperationException("Missing barricade server data.");
                f.AssetGuid = piece.Barricade.asset.GUID.ToString();
                f.Owner = data.owner;
                f.Group = data.group;
            }
            else
            {
                StructureData data = piece.Structure.GetServersideData();
                if (data == null)
                    throw new InvalidOperationException("Missing structure server data.");
                f.AssetGuid = piece.Structure.asset.GUID.ToString();
                f.Owner = data.owner;
                f.Group = data.group;
            }

            return f;
        }

        public static bool Matches(ActiveBasePiece piece, PieceFingerprint saved)
        {
            PieceFingerprint current = Capture(piece);

            return current.InstanceId == saved.InstanceId &&
                current.IsBarricade == saved.IsBarricade &&
                current.ItemId == saved.ItemId &&
                string.Equals(current.AssetGuid, saved.AssetGuid,
                    StringComparison.OrdinalIgnoreCase) &&
                current.Owner == saved.Owner && current.Group == saved.Group &&
                Vector3.Distance(new Vector3(current.X, current.Y, current.Z),
                    new Vector3(saved.X, saved.Y, saved.Z)) <= 0.15f &&
                Quaternion.Angle(new Quaternion(current.QX,current.QY,current.QZ,current.QW),
                    new Quaternion(saved.QX,saved.QY,saved.QZ,saved.QW)) <= 3f;
        }

        // Keep the same fingerprint requirements as Matches; diagnostics do
        // not grant permission to remove an object.
        private static string MismatchDetails(ActiveBasePiece piece, PieceFingerprint saved)
        {
            if (saved == null) return "missing saved fingerprint";
            var current = Capture(piece);
            var fields = new List<string>();
            if (current.InstanceId != saved.InstanceId) fields.Add("instance ID");
            if (current.IsBarricade != saved.IsBarricade) fields.Add("piece type");
            if (current.ItemId != saved.ItemId) fields.Add("item ID");
            if (!string.Equals(current.AssetGuid, saved.AssetGuid, StringComparison.OrdinalIgnoreCase))
                fields.Add("asset GUID");
            if (current.Owner != saved.Owner) fields.Add("owner");
            if (current.Group != saved.Group) fields.Add("group");
            float distance = Vector3.Distance(new Vector3(current.X,current.Y,current.Z),
                new Vector3(saved.X,saved.Y,saved.Z));
            float angle = Quaternion.Angle(new Quaternion(current.QX,current.QY,current.QZ,current.QW),
                new Quaternion(saved.QX,saved.QY,saved.QZ,saved.QW));
            if (!(distance <= 0.15f)) fields.Add("position delta " + distance.ToString("F3") + "m");
            if (!(angle <= 3f)) fields.Add("rotation delta " + angle.ToString("F2") + "deg");
            return fields.Count == 0 ? "none" : string.Join(", ", fields.ToArray());
        }

        private static void LogConflict(int baseId, PieceFingerprint f, string reason, ActiveBasePiece candidate = null)
        {
            string position = " | saved XYZ " + f.X.ToString("F2") + "," + f.Y.ToString("F2") + "," + f.Z.ToString("F2");
            if (candidate != null && candidate.Model != null)
            {
                Vector3 at = candidate.Model.position;
                position += " | live XYZ " + at.x.ToString("F2") + "," + at.y.ToString("F2") + "," + at.z.ToString("F2");
            }
            Rocket.Core.Logging.Logger.Log("RaidableBases recovery #" + baseId +
                " | " + (f.IsBarricade ? "barricade" : "structure") +
                " | item " + f.ItemId + " | instance " + f.InstanceId + " | " + reason + position);
        }

        private static ActiveBasePiece Missing(PieceFingerprint f)
        {
            return new ActiveBasePiece {
                InstanceId = f.InstanceId, ItemId = f.ItemId, IsBarricade = f.IsBarricade,
                MissingOnRecovery = true, WasVerifiedInRegion = true, Fingerprint = f
            };
        }

        private sealed class RecoveryScan
        {
            public readonly List<ActiveBasePiece> CheckedPieces = new List<ActiveBasePiece>();
            public readonly List<ActiveBasePiece> Verified = new List<ActiveBasePiece>();
            public int Missing, Conflicts;
            public string Describe()
            {
                return "Verified survivors: " + Verified.Count + " | Missing: " + Missing +
                    " | Conflicts: " + Conflicts;
            }
        }

        // Read-only world classification shared by full and partial recovery.
        // No mutation of the registry, saved fingerprints or world objects.
        private static RecoveryScan InspectRecovered(ActiveBase active)
        {
            if (active == null || !active.RestoredFromDisk)
                throw new InvalidOperationException("No restored record for this ID.");
            if (active.HasUnverifiedPlacements || active.ExpectedPieces < 0 ||
                active.FailedPieces < 0 || active.FailedPieces > active.ExpectedPieces ||
                active.Pieces.Count != active.ExpectedPieces - active.FailedPieces)
                throw new InvalidOperationException("Original placement tracking is incomplete; recovery blocked.");

            var index = BuildWorldIndex();
            var scan = new RecoveryScan();
            var keys = new HashSet<string>();
            // An ID claimed by another tracked raid is not available for
            // recovery, even when its current physical fingerprint matches.
            var foreignKeys = new HashSet<string>();
            foreach (ActiveBase other in ActiveBaseManager.GetAll())
            {
                if (ReferenceEquals(other, active)) continue;
                foreach (ActiveBasePiece otherPiece in other.Pieces)
                {
                    if (otherPiece == null || otherPiece.Fingerprint == null)
                        throw new InvalidOperationException("Another raid has unidentified tracking; recovery blocked.");
                    foreignKeys.Add(Key(otherPiece.Fingerprint.IsBarricade, otherPiece.Fingerprint.InstanceId));
                }
            }
            foreach (ActiveBasePiece old in active.Pieces)
            {
                if (old == null || old.Fingerprint == null || !old.WasVerifiedInRegion)
                    throw new InvalidOperationException("Missing verified saved fingerprint.");
                var f = old.Fingerprint;
                if (old.ItemId != f.ItemId || old.InstanceId != f.InstanceId || old.IsBarricade != f.IsBarricade)
                    throw new InvalidOperationException("Saved tracking identity inconsistent.");
                string key = Key(f.IsBarricade, f.InstanceId);
                if (!keys.Add(key))
                    throw new InvalidOperationException("Duplicate saved building identity.");
                if (foreignKeys.Contains(key))
                {
                    LogConflict(active.Id, f, "identity also claimed by another tracked raid");
                    scan.Conflicts++;
                    continue;
                }
                List<ActiveBasePiece> candidates;
                if (!index.TryGetValue(key, out candidates))
                {
                    // A known reference that is still alive with a changed
                    // ID must not be misclassified as destroyed.
                    if (!old.MissingOnRecovery && ActiveBaseManager.IsAlive(old))
                        throw new InvalidOperationException("Live original absent from identity index.");
                    scan.CheckedPieces.Add(Missing(f));
                    scan.Missing++;
                    continue;
                }
                string why = null;
                ActiveBasePiece candidate = candidates.Count == 1 ? candidates[0] : null;
                if (candidate == null) why = "duplicate/ambiguous live instance ID";
                else if (candidate.IsBarricade && candidate.Barricade.IsChildOfVehicle)
                    why = "vehicle-attached barricade";
                else if (!old.MissingOnRecovery && (f.IsBarricade
                    ? !ReferenceEquals(old.Barricade, candidate.Barricade)
                    : !ReferenceEquals(old.Structure, candidate.Structure)))
                    why = "original drop reference changed";
                else
                {
                    try
                    {
                        if (!Matches(candidate, f)) why = MismatchDetails(candidate, f);
                        else if (!ActiveBaseManager.IsAlive(candidate)) why = "live membership not verified";
                    }
                    catch (Exception ex) { why = "verification exception: " + ex.Message; }
                }
                if (why != null)
                {
                    LogConflict(active.Id, f, why, candidate);
                    scan.Conflicts++;
                    continue;
                }
                candidate.Fingerprint = f;
                candidate.WasVerifiedInRegion = true;
                scan.CheckedPieces.Add(candidate);
                scan.Verified.Add(candidate);
            }
            return scan;
        }

        // Explicit admin retry. Never clear a blocked flag until every
        // historical piece has been verified as present or absent.
        public static bool RecheckRecovered(ActiveBase active, out string report)
        {
            if (active == null || !active.RestoredFromDisk)
            {
                report = "No restored record for this ID.";
                return false;
            }
            active.RecoveryApproved = false;
            active.RecoveryBlocked = true;
            try
            {
                var scan = InspectRecovered(active);
                report = scan.Describe();
                if (scan.Conflicts != 0) return false;
                active.Pieces = scan.CheckedPieces;
                active.RecoveryBlocked = false;
                return true;
            }
            catch (Exception ex)
            {
                Rocket.Core.Logging.Logger.LogError("RaidableBases recovery #" + active.Id + ": " + ex);
                report = "Recovery verification failed: " + ex.Message;
                return false;
            }
        }

        public static string PreviewPartialRecovery(ActiveBase active)
        {
            var scan = InspectRecovered(active);
            return scan.Describe() + (scan.Conflicts == 0
                ? " | No conflict: use normal recovery."
                : " | Preview only; conflicting pieces are excluded.");
        }

        // Only called by the explicit admin partial-confirm command.
        // No full-base approval, no positional tolerance change, no radius
        // destruction and no removal of historical fingerprints.
        public static List<string> RemoveVerifiedRecoveryPieces(ActiveBase active)
        {
            var report = new List<string>();
            var scan = InspectRecovered(active);
            report.Add("Preflight: " + scan.Describe());
            if (scan.Conflicts == 0)
            {
                report.Add("No conflicts. Use /rb recover " + active.Id + " confirm instead.");
                return report;
            }
            active.RecoveryApproved = false;
            active.RecoveryBlocked = true;
            if (scan.Verified.Count == 0)
            {
                report.Add("No verified survivors eligible. Conflict record retained.");
                return report;
            }

            // Persist the unchanged historical record before any deletion.
            Save();
            var requested = new List<ActiveBasePiece>();
            int changed = 0, gone = 0, failed = 0;
            // Same native deletion order as ordinary removal. A candidate
            // must still be the exact verified drop with a matching fingerprint.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (ActiveBasePiece piece in scan.Verified)
                {
                    if (piece.IsBarricade != (pass == 0)) continue;
                    try
                    {
                        if (!ActiveBaseManager.IsAlive(piece)) { gone++; continue; }
                        if (!Matches(piece, piece.Fingerprint))
                        {
                            changed++;
                            LogConflict(active.Id, piece.Fingerprint, "changed after preflight: " +
                                MismatchDetails(piece, piece.Fingerprint), piece);
                            continue;
                        }
                        if (piece.IsBarricade)
                            BarricadeManager.destroyBarricade(piece.Barricade, piece.RegionX, piece.RegionY, ushort.MaxValue);
                        else
                            StructureManager.destroyStructure(piece.Structure, piece.RegionX, piece.RegionY, Vector3.zero);
                        requested.Add(piece);
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        LogConflict(active.Id, piece.Fingerprint, "partial removal exception: " + ex.Message, piece);
                    }
                }
            }
            int confirmed = 0, pending = 0;
            foreach (ActiveBasePiece piece in requested)
            {
                try
                {
                    if (ActiveBaseManager.IsAlive(piece)) pending++;
                    else confirmed++;
                }
                catch (Exception ex)
                {
                    pending++;
                    LogConflict(active.Id, piece.Fingerprint, "partial removal verification: " + ex.Message, piece);
                }
            }
            report.Add("Removal requests: " + requested.Count + " | Confirmed removed: " + confirmed +
                " | Awaiting verification: " + pending);
            report.Add("Already gone during removal: " + gone + " | Newly changed: " + changed +
                " | Removal errors: " + failed);

            // Refresh only after the operation. If ANY conflict remains, the
            // original list and quarantine remain untouched across saves.
            string after;
            bool allVerified = RecheckRecovered(active, out after);
            Save();
            report.Add("After partial cleanup: " + after);
            report.Add(allVerified
                ? "No unresolved conflicts. Use normal recovery or /rb cleanup if empty."
                : "Unresolved record retained and blocked; check server console.");
            return report;
        }

        private static string Key(bool barricade, uint id)
        {
            return (barricade ? "B:" : "S:") + id;
        }

        private static Dictionary<string, List<ActiveBasePiece>> BuildWorldIndex()
        {
            // Build an index once. A duplicate ID is ambiguous, not a match.
            Dictionary<string, List<ActiveBasePiece>> index =
                new Dictionary<string, List<ActiveBasePiece>>();
            StructureRegion[,] sr = StructureManager.regions;
            BarricadeRegion[,] br = BarricadeManager.regions;
            if (sr == null || br == null || sr.Length == 0 || br.Length == 0)
                throw new InvalidOperationException("World region arrays are empty.");

            for (int x = 0; x < sr.GetLength(0); x++)
            for (int y = 0; y < sr.GetLength(1); y++)
            {
                StructureRegion region = sr[x, y];
                if (region == null) continue;
                if (region.drops == null) throw new InvalidOperationException("Structure region not ready.");
                foreach (StructureDrop drop in region.drops)
                {
                    if (drop == null) continue;
                    AddIndex(index, new ActiveBasePiece
                    {
                        InstanceId = drop.instanceID,
                        ItemId = drop.asset == null ? (ushort)0 : drop.asset.id,
                        Structure = drop, Model = drop.model,
                        RegionX = checked((byte)x), RegionY = checked((byte)y)
                    });
                }
            }
            for (int x = 0; x < br.GetLength(0); x++)
            for (int y = 0; y < br.GetLength(1); y++)
            {
                BarricadeRegion region = br[x, y];
                if (region == null) continue;
                if (region.drops == null) throw new InvalidOperationException("Barricade region not ready.");
                foreach (BarricadeDrop drop in region.drops)
                {
                    if (drop == null) continue;
                    AddIndex(index, new ActiveBasePiece
                    {
                        InstanceId = drop.instanceID,
                        ItemId = drop.asset == null ? (ushort)0 : drop.asset.id,
                        IsBarricade = true, Barricade = drop, Model = drop.model,
                        RegionX = checked((byte)x), RegionY = checked((byte)y)
                    });
                }
            }

            return index;
        }

        private static List<ActiveBase> Recover(Registry registry)
        {
            var index = BuildWorldIndex();
            List<ActiveBase> result = new List<ActiveBase>();
            HashSet<int> ids = new HashSet<int>();
            HashSet<string> savedIds = new HashSet<string>();
            foreach (Record record in registry.Bases)
            {
                if (record == null || record.Id < 1 || record.Id >= registry.NextId ||
                    !ids.Add(record.Id) || record.Pieces == null ||
                    record.ExpectedPieces < 0 || record.FailedPieces < 0 ||
                    record.FailedPieces > record.ExpectedPieces ||
                    !Finite(record.X) || !Finite(record.Y) || !Finite(record.Z) ||
                    !Finite(record.Rotation))
                    throw new InvalidDataException("Malformed raid record; registry retained.");

                ActiveBase active = new ActiveBase
                {
                    Id = record.Id,
                    TemplateName = record.TemplateName,
                    Origin = new Vector3(record.X,record.Y,record.Z),
                    Rotation = record.Rotation,
                    SpawnedAt = record.SpawnedAt,
                    IsAutomaticEvent = record.IsAutomaticEvent,
                    GenerationSeed = record.GenerationSeed,
                    GeneratedCells = record.GeneratedCells,
                    LootAttempted = record.LootAttempted,
                    LootCompleted = record.LootCompleted,
                    LootTableName = record.LootTableName,
                    LootItemsInserted = record.LootItemsInserted,
                    ExpectedPieces = record.ExpectedPieces,
                    FailedPieces = record.FailedPieces,
                    HasUnverifiedPlacements = record.HasUnverifiedPlacements,
                    RestoredFromDisk = true
                };

                foreach (PieceFingerprint f in record.Pieces)
                {
                    Guid guid;
                    if (f == null || !Guid.TryParse(f.AssetGuid, out guid) ||
                        !Finite(f.X) || !Finite(f.Y) || !Finite(f.Z) ||
                        !Finite(f.QX) || !Finite(f.QY) || !Finite(f.QZ) || !Finite(f.QW))
                        throw new InvalidDataException("Invalid saved piece fingerprint.");
                    string key = Key(f.IsBarricade, f.InstanceId);
                    if (!savedIds.Add(key))
                        throw new InvalidDataException("Duplicate saved building identity.");

                    List<ActiveBasePiece> candidates;
                    index.TryGetValue(key, out candidates);
                    ActiveBasePiece match = null;
                    if (candidates != null && candidates.Count == 1)
                    {
                        ActiveBasePiece candidate = candidates[0];
                        try
                        {
                            if (candidate.IsBarricade && candidate.Barricade.IsChildOfVehicle)
                                LogConflict(record.Id, f, "vehicle-attached barricade", candidate);
                            else if (Matches(candidate, f))
                                match = candidate;
                            else
                                LogConflict(record.Id, f, MismatchDetails(candidate, f), candidate);
                        }
                        catch (Exception ex)
                        {
                            Rocket.Core.Logging.Logger.LogError("Raid recovery check: " + ex);
                        }
                    }

                    if (candidates != null && candidates.Count != 1)
                        LogConflict(record.Id, f, "duplicate/ambiguous live instance ID");
                    if (match == null)
                    {
                        // Absent from the world index = no surviving matching world
                        // object. Present but mismatched/ambiguous = quarantine base.
                        if (candidates != null)
                            active.RecoveryBlocked = true;

                        match = new ActiveBasePiece
                        {
                            InstanceId = f.InstanceId,
                            ItemId = f.ItemId,
                            IsBarricade = f.IsBarricade,
                            MissingOnRecovery = true
                        };
                    }

                    match.Fingerprint = f;
                    match.WasVerifiedInRegion = true;
                    active.Pieces.Add(match);
                }
                result.Add(active);
            }
            return result;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void AddIndex(Dictionary<string, List<ActiveBasePiece>> index,
            ActiveBasePiece piece)
        {
            string key = Key(piece.IsBarricade, piece.InstanceId);
            List<ActiveBasePiece> list;
            if (!index.TryGetValue(key, out list))
            {
                list = new List<ActiveBasePiece>();
                index.Add(key, list);
            }
            list.Add(piece);
        }
    }
}
