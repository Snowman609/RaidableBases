using System;
using System.Collections.Generic;

namespace RaidableBases.Managers
{
    // Data-only archetype definitions. Geometry and material assets still come
    // from the operator's measured calibration room.
    internal static class ProceduralArchetypes
    {
        internal enum Shape { Legacy, Compact, Sprawling, Dense, Warehouse, Watchtower, Longhouse, Fortress, Safehouse, Checkpoint, Outpost, SubBunker, SubLab, SubVault, SubCompound, SubFortress, Blacksite }

        internal sealed class Profile
        {
            public readonly string Id, DisplayName, Calibration, TemplateName, LootTable;
            public readonly int MinCells, MaxCells, Span, StorageCap;
            public readonly Shape Style;
            public bool IsBlacksite {get {return string.Equals(Id,"blacksite",StringComparison.OrdinalIgnoreCase);}}
            public bool IsSkybase {get {return string.Equals(Id,"skybase",StringComparison.OrdinalIgnoreCase);}}

            public bool IsSpecializedUnderwater {get {return Style==Shape.SubBunker || Style==Shape.SubLab || Style==Shape.SubVault || Style==Shape.SubCompound || Style==Shape.SubFortress;}}
            public bool IsUnderwater {get {return IsBlacksite || IsSpecializedUnderwater || string.Equals(Id,"underwater",StringComparison.OrdinalIgnoreCase);}}

            internal string[] UnderwaterRoomOrder()
            {
                switch(Style)
                {
                    case Shape.SubBunker:return new[]{"armory","treasure","supply","bedroom","workshop","lounge","decoy"};
                    case Shape.SubLab:return new[]{"workshop","supply","lounge","treasure","bedroom","armory","decoy"};
                    case Shape.SubVault:return new[]{"treasure","armory","decoy","supply","workshop","bedroom","lounge"};
                    case Shape.SubCompound:return new[]{"supply","bedroom","workshop","armory","lounge","treasure","decoy"};
                    case Shape.SubFortress:return new[]{"treasure","armory","workshop","bedroom","supply","lounge","decoy"};
                    default:throw new InvalidOperationException("Not a specialized underwater profile.");
                }
            }

            public Profile(string id, string display, string calibration, string templateName,
                string loot, int min, int max, int span, int storage, Shape style)
            {
                Id=id; DisplayName=display; Calibration=calibration; TemplateName=templateName;
                LootTable=loot; MinCells=min; MaxCells=max; Span=span; StorageCap=storage; Style=style;
            }

            internal bool Allows(int cells)
            {
                // One-cell physical test is permitted for every material palette.
                return IsBlacksite?cells==9:cells == 1 || (cells >= MinCells && cells <= MaxCells);
            }

            internal int StorageCount(int cells)
            {
                if (Style == Shape.Legacy) return cells >= 6 ? 2 : 1;
                if (cells == 1) return 1;
                if (IsSpecializedUnderwater) return Math.Min(StorageCap,Math.Max(1,cells/2));
                if (Style == Shape.Warehouse) return Math.Min(StorageCap, Math.Max(2, cells / 2));
                if (Style == Shape.Sprawling) return Math.Min(StorageCap, Math.Max(1, cells / 3));
                if (Style == Shape.Dense) return Math.Min(StorageCap, Math.Max(1, cells / 3));
                if (Style==Shape.Longhouse) return Math.Min(StorageCap,Math.Max(1,cells/2));
                if (Style==Shape.Watchtower || Style==Shape.Safehouse || Style==Shape.Fortress ||
                    Style==Shape.Checkpoint || Style==Shape.Outpost)
                    return Math.Min(StorageCap,Math.Max(1,cells/3));
                return 1;
            }
        }

        internal static readonly Profile Legacy = new Profile("legacy", "Original wooden",
            "proc_calibration", "procedural-wooden", null, 1, 12, 5, 2, Shape.Legacy);

        private static readonly Profile[] profiles = {
            new Profile("hideout", "Survivor hideout", "proc_calibration",
                "procedural-hideout", "easy", 1, 5, 3, 1, Shape.Compact),
            new Profile("compound", "Military compound", "proc_calibration_compound",
                "procedural-compound", "hard", 5, 12, 5, 3, Shape.Sprawling),
            new Profile("bunker", "Armored bunker", "proc_calibration_bunker",
                "procedural-bunker", "elite", 3, 9, 4, 2, Shape.Dense),
            new Profile("warehouse", "Smuggler warehouse", "proc_calibration_warehouse",
                "procedural-warehouse", "medium", 6, 12, 5, 4, Shape.Warehouse),
            new Profile("watchtower", "Watchtower", "proc_calibration_watchtower",
                "procedural-watchtower", "medium", 2, 6, 3, 2, Shape.Watchtower),
            new Profile("longhouse", "Survivor longhouse", "proc_calibration_longhouse",
                "procedural-longhouse", "medium", 4, 10, 5, 4, Shape.Longhouse),
            new Profile("fortress", "Courtyard fortress", "proc_calibration_fortress",
                "procedural-fortress", "elite", 7, 12, 5, 4, Shape.Fortress),
            new Profile("safehouse", "Hidden safehouse", "proc_calibration_safehouse",
                "procedural-safehouse", "easy", 4, 8, 4, 2, Shape.Safehouse),
            new Profile("checkpoint", "Security checkpoint", "proc_calibration_checkpoint",
                "procedural-checkpoint", "hard", 6, 9, 5, 3, Shape.Checkpoint),
            new Profile("outpost", "Frontier outpost", "proc_calibration_outpost",
                "procedural-outpost", "hard", 5, 9, 5, 3, Shape.Outpost),
            new Profile("blacksite", "Classified Blacksite (rare)", "proc_calibration_blacksite",
                "procedural-blacksite", "elite", 9, 9, 3, 6, Shape.Blacksite),
            // Independent palette and identity; compact dense geometry for the first aerial test.
            new Profile("skybase", "Aerial fortress", "proc_calibration_skybase",
                "procedural-skybase", "elite", 2, ProceduralLayout.SkyMaxCells, 5, 4, Shape.Dense),
            new Profile("underwater", "Submerged bunker", "proc_calibration_underwater",
                "procedural-underwater", "hard", 2, 8, 4, 4, Shape.Dense),
            // Share the proven underwater palette, including vertical and room samples.
            new Profile("underwater-bunker", "Armored seabed bunker", "proc_calibration_underwater",
                "procedural-underwater-bunker", "hard", 3, 8, 4, 4, Shape.SubBunker),
            new Profile("underwater-lab", "Submerged laboratory", "proc_calibration_underwater",
                "procedural-underwater-lab", "hard", 5, 10, 5, 5, Shape.SubLab),
            new Profile("underwater-vault", "Deep-water vault", "proc_calibration_underwater",
                "procedural-underwater-vault", "elite", 4, 8, 5, 4, Shape.SubVault),
            new Profile("underwater-compound", "Seabed compound", "proc_calibration_underwater",
                "procedural-underwater-compound", "hard", 7, 12, 5, 6, Shape.SubCompound),
            new Profile("underwater-fortress", "Deep-sea fortress", "proc_calibration_underwater",
                "procedural-underwater-fortress", "elite", 10, 16, 5, 8, Shape.SubFortress)
        };

        internal static IEnumerable<Profile> All { get { return profiles; } }
        internal static int ProfileCount { get { return profiles.Length+1; } }

        internal static Profile Find(string id)
        {
            if (string.Equals(id, Legacy.Id, StringComparison.OrdinalIgnoreCase)) return Legacy;
            foreach (Profile p in profiles)
                if (string.Equals(id, p.Id, StringComparison.OrdinalIgnoreCase)) return p;
            throw new ArgumentException("Unknown archetype. Use /rb archetypes for available types.");
        }

        internal static bool IsCalibration(string name)
        {
            // Reserve the whole namespace, so future palettes cannot accidentally
            // be selected by the saved-template event scheduler.
            return !string.IsNullOrEmpty(name) &&
                (string.Equals(name, Legacy.Calibration, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("proc_calibration_", StringComparison.OrdinalIgnoreCase));
        }

        internal static bool IsBlacksiteName(string name)
        {return string.Equals(name,"procedural-blacksite",StringComparison.OrdinalIgnoreCase);}

        internal static bool IsSkybaseName(string name)
        {return string.Equals(name,"procedural-skybase",StringComparison.OrdinalIgnoreCase);}

        internal static bool IsUnderwaterName(string name)
        {
            foreach(var profile in profiles)
                if(profile.IsUnderwater && string.Equals(name,profile.TemplateName,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }

        internal static bool IsSpecializedUnderwaterName(string name)
        {
            foreach(var profile in profiles)
                if(profile.IsSpecializedUnderwater && string.Equals(name,profile.TemplateName,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }

        internal static bool IsGeneratedName(string name)
        {
            if (string.Equals(name, Legacy.TemplateName, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (Profile p in profiles)
                if (string.Equals(name, p.TemplateName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string DefaultLoot(string generatedName)
        {
            foreach (Profile p in profiles)
                if (string.Equals(generatedName, p.TemplateName, StringComparison.OrdinalIgnoreCase))
                    return p.LootTable;
            return null;
        }
    }
}
