using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace RaidableBases.Managers
{
    public sealed class RaidLootEntry
    {
        public ushort ItemId;
        public float ChancePercent = 100f;
        public int MinCopies = 1;
        public int MaxCopies = 1;

        public RaidLootEntry() { }
        internal RaidLootEntry(ushort id, float chance, int min, int max)
        {
            ItemId = id; ChancePercent = chance; MinCopies = min; MaxCopies = max;
        }
    }

    public sealed class RaidLootTable
    {
        public string Name;
        public int MaxItemsPerContainer = 6;
        public List<RaidLootEntry> Entries = new List<RaidLootEntry>();
    }

    public sealed class RaidLootRule
    {
        public string Template;
        public string Table;
    }

    public sealed class ProceduralLootRange
    {
        public string Archetype;
        public int MinContainers = 2;
        public int MaxContainers = 4;
    }

    public sealed class StorageLootRule
    {
        public ushort StorageItemId;
        public string Table;
    }

    public sealed class RaidLootWeight
    {
        public string Table;
        public int Weight = 1;
    }

    public sealed class ArchetypeLootWeightRule
    {
        public string Archetype;
        public List<RaidLootWeight> Weights = new List<RaidLootWeight>();
    }

    public sealed class ItemQualityCategoryRule
    {
        public string Category;
        public int MinimumItemQuality = 1;
        public int MaximumItemQuality = 100;
        public int FullQualityChancePercent = -1;
    }

    public sealed class RaidLootSettings
    {
        public bool Enabled = false;
        public bool ApplyToManualSpawns = true;
        public bool ApplyToAutomaticEvents = true;
        public string DefaultTable = "easy";
        // Disabled by default; missing pools retain the old fixed selection.
        public bool WeightedLootEnabled = false;
        public List<RaidLootWeight> LootTableWeights = new List<RaidLootWeight>();
        public List<ArchetypeLootWeightRule> ArchetypeLootWeights = new List<ArchetypeLootWeightRule>();
        public int MaxContainersPerBase = 12;
        public int MaxItemsPerBase = 30;
        public int BlacksiteMaxContainersPerBase = 80;
        public int BlacksiteMaxItemsPerBase = 400;
        // Opt-in bonuses to the ordinary item budgets; native capacity still applies.
        public bool SpecialRaidRewardsEnabled = false;
        public int SkybaseLootBudgetPercent = 130;
        public int UnderwaterLootBudgetPercent = 150;
        public int UnderwaterFortressLootBudgetPercent = 200;
        public int UnderwaterRewardChancePercent = 100;
        public int UnderwaterDivingCacheChancePercent = 100;
        public int UnderwaterJackpotChancePercent = 25;
        public int UnderwaterRareVariantChancePercent = 10;
        public int UnderwaterRareVariantBonusPercent = 25;
        public int UnderwaterDeepRewardCoverMeters = 12;
        public int UnderwaterDeepRewardBonusPercent = 25;
        // Optional randomized item-count targets; old XML retains equal-share allocation.
        public bool VariableContainerLootEnabled = false;
        public int SparseLootWeight = 30;
        public int HalfLootWeight = 45;
        public int FullLootWeight = 25;
        public int SparseLootMinPercent = 10;
        public int SparseLootMaxPercent = 30;
        public int HalfLootMinPercent = 40;
        public int HalfLootMaxPercent = 65;
        public int FullLootMinPercent = 100;
        public int FullLootMaxPercent = 100;
        // Standard tier mixing never exceeds the resolved per-container tier.
        public bool MixedContainerLootEnabled = false;
        public int MixedLootEasyWeight = 40;
        public int MixedLootMediumWeight = 30;
        public int MixedLootHardWeight = 20;
        public int MixedLootEliteWeight = 10;
        // The four vanilla rifle racks are always gun-only. Extra IDs are opt-in.
        public string RifleRackExtraItemIds = "";
        // Native ItemGunAsset includes bows and some tool-like weapons.
        public string RifleRackExcludedGunIds = "346,353,355,356,357,1165,1337";
        public int RifleRackMaxItems = 1;
        public bool PrioritizeRifleRacks = true;
        public bool GuaranteeRifleRackGun = true;
        public bool GuaranteeNonDecoyLoot = true;
        public bool RifleRackRandomDecoyEnabled = false;
        public int SavedContainerDecoyChancePercent = 0;
        public int LootFallbackMaxAttempts = 100;
        // Opt-in quantity balancing for the four standard tiers.
        public bool LootQuantityBalancingEnabled = false;
        public int EasyLootMinimumItems = 4;
        public int MediumLootMinimumItems = 4;
        public int HardLootMinimumItems = 4;
        public int EliteLootMinimumItems = 4;
        public int LootExtraRollPasses = 2;
        public bool LootPartialFallbackEnabled = true;
        public int LootTopUpMinChancePercent = 35;
        // Universal floor for eligible ordinary storage, including custom tables (0 disables).
        public int MinimumItemsPerContainer = 0;
        public bool MinimumItemsAllowLowChanceFallback = false;
        public bool LootDiversityEnabled = false;
        public int LootRepeatCommonPercent = 85;
        public int LootRepeatWeaponPercent = 35;
        public int LootRepeatRarePercent = 20;
        public int LootRareChanceThreshold = 20;
        public int LootEliteOnlyItemCap = 0;
        // Opt-in quality rolls; old configs keep ADMIN item quality.
        public bool RandomizeItemQuality = false;
        public int MinimumItemQuality = 20;
        public int MaximumItemQuality = 100;
        public int FullQualityChancePercent = 15;
        public int EasyMinimumItemQuality = 20;
        public int EasyMaximumItemQuality = 100;
        public int MediumMinimumItemQuality = 35;
        public int MediumMaximumItemQuality = 100;
        public int HardMinimumItemQuality = 50;
        public int HardMaximumItemQuality = 100;
        public int EliteMinimumItemQuality = 70;
        public int EliteMaximumItemQuality = 100;
        public List<ItemQualityCategoryRule> ItemQualityCategoryRules = new List<ItemQualityCategoryRule>();
        public bool LootCapacityAwareEnabled = true;
        public bool LootCapacityClampTargets = true;
        public bool AdvancedProceduralStorage = true;
        public bool ProceduralFloorTiers = true;
        public int ProceduralMaxFurnishedRooms = 0;
        public string ProceduralInteriorRoles = "bedroom,armory,treasure";
        public string ProceduralBedroomTable = "";
        public string ProceduralArmoryTable = "";
        public string ProceduralTreasureTable = "";
        public int ProceduralDecoyChancePercent = 10;
        public int ProceduralJackpotChancePercent = 0;
        public string ProceduralJackpotTable = "elite";
        public List<ProceduralLootRange> ProceduralContainerRanges = new List<ProceduralLootRange>();
        public List<StorageLootRule> StorageLootRules = new List<StorageLootRule>();
        public List<RaidLootTable> Tables = new List<RaidLootTable>();
        public List<RaidLootRule> TemplateRules = new List<RaidLootRule>();

        internal static RaidLootSettings Defaults()
        {
            RaidLootSettings config = new RaidLootSettings();
            config.Tables.Add(Table("easy", 5,
                new RaidLootEntry(13, 100, 1, 2), // Canned beans
                new RaidLootEntry(14, 80, 1, 2), // Bottled water
                new RaidLootEntry(95, 85, 1, 2), // Bandage
                new RaidLootEntry(15, 12, 1, 1))); // Medkit
            config.Tables.Add(Table("medium", 6,
                new RaidLootEntry(81, 90, 1, 2),
                new RaidLootEntry(95, 90, 1, 2),
                new RaidLootEntry(96, 55, 1, 1),
                new RaidLootEntry(15, 35, 1, 1),
                new RaidLootEntry(6, 45, 1, 2),
                new RaidLootEntry(363, 12, 1, 1)));
            config.Tables.Add(Table("hard", 7,
                new RaidLootEntry(81, 100, 1, 2),
                new RaidLootEntry(15, 65, 1, 2),
                new RaidLootEntry(6, 80, 1, 3),
                new RaidLootEntry(363, 35, 1, 1),
                new RaidLootEntry(310, 25, 1, 1)));
            config.Tables.Add(Table("elite", 9,
                new RaidLootEntry(81, 100, 2, 3),
                new RaidLootEntry(15, 85, 1, 2),
                new RaidLootEntry(6, 100, 2, 3),
                new RaidLootEntry(363, 60, 1, 1),
                new RaidLootEntry(17, 25, 1, 1),
                new RaidLootEntry(1169, 20, 1, 1)));
            config.Tables.Add(Table("blacksite-elite", 18,
                new RaidLootEntry(18, 24, 1, 1) /* Timberwolf */,
                new RaidLootEntry(297, 24, 1, 1) /* Grizzly */,
                new RaidLootEntry(300, 24, 1, 1) /* Shadowstalker */,
                new RaidLootEntry(1000, 24, 1, 1) /* Matamorez */,
                new RaidLootEntry(519, 24, 1, 1) /* Rocket Launcher */,
                new RaidLootEntry(1364, 24, 1, 1) /* Hell's Fury */,
                new RaidLootEntry(1382, 24, 1, 1) /* Ekho */,
                new RaidLootEntry(363, 40, 1, 1) /* Maplestrike */,
                new RaidLootEntry(132, 40, 1, 1) /* Dragonfang */,
                new RaidLootEntry(126, 40, 1, 1) /* Nykorev */,
                new RaidLootEntry(116, 40, 1, 1) /* PDW */,
                new RaidLootEntry(122, 40, 1, 1) /* Zubeknakov */,
                new RaidLootEntry(1037, 40, 1, 1) /* Heartbreaker */,
                new RaidLootEntry(1362, 40, 1, 1) /* Augewehr */,
                new RaidLootEntry(1375, 40, 1, 1) /* Fusilaut */,
                new RaidLootEntry(1377, 40, 1, 1) /* Nightraider */,
                new RaidLootEntry(1484, 40, 1, 1) /* Devil's Bane */,
                new RaidLootEntry(488, 40, 1, 1) /* Desert Falcon */,
                new RaidLootEntry(1477, 40, 1, 1) /* Maschinengewehr */,
                new RaidLootEntry(6, 68, 1, 2) /* Military Magazine */,
                new RaidLootEntry(17, 68, 1, 2) /* Military Drum */,
                new RaidLootEntry(20, 68, 1, 2) /* Timberwolf Magazine */,
                new RaidLootEntry(133, 68, 1, 2) /* Dragonfang Box */,
                new RaidLootEntry(127, 68, 1, 2) /* Nykorev Box */,
                new RaidLootEntry(125, 68, 1, 2) /* Ranger Drum */,
                new RaidLootEntry(298, 68, 1, 2) /* Grizzly Magazine */,
                new RaidLootEntry(301, 68, 1, 2) /* Rail */,
                new RaidLootEntry(1003, 68, 1, 2) /* Matamorez Magazine */,
                new RaidLootEntry(1005, 68, 1, 2) /* Matamorez Box */,
                new RaidLootEntry(520, 68, 1, 2) /* Rocket */,
                new RaidLootEntry(1365, 68, 1, 2) /* Hell's Fury Drum */,
                new RaidLootEntry(1384, 68, 1, 2) /* Ekho Magazine */,
                new RaidLootEntry(1485, 68, 1, 2) /* Devil's Bane Magazine */,
                new RaidLootEntry(489, 68, 1, 2) /* Desert Falcon Magazine */,
                new RaidLootEntry(1479, 68, 1, 2) /* Maschinengewehr Magazine */,
                new RaidLootEntry(7, 48, 1, 1) /* Military Suppressor */,
                new RaidLootEntry(144, 48, 1, 1) /* Ranger Suppressor */,
                new RaidLootEntry(143, 48, 1, 1) /* Bipod */,
                new RaidLootEntry(8, 48, 1, 1) /* Vertical Grip */,
                new RaidLootEntry(296, 48, 1, 1) /* 16x Scope */,
                new RaidLootEntry(1007, 48, 1, 1) /* Adaptive Chambering */,
                new RaidLootEntry(1008, 48, 1, 1) /* Rangefinder */,
                new RaidLootEntry(1201, 48, 1, 1) /* Military Nightvision Scope */,
                new RaidLootEntry(1169, 48, 1, 1) /* Spec Ops Vest */,
                new RaidLootEntry(1170, 48, 1, 1) /* Spec Ops Rucksack */,
                new RaidLootEntry(1171, 48, 1, 1) /* Spec Ops Top */,
                new RaidLootEntry(1172, 48, 1, 1) /* Spec Ops Bottom */,
                new RaidLootEntry(1525, 48, 1, 1) /* Spec Ops Helmet */,
                new RaidLootEntry(334, 48, 1, 1) /* Military Nightvision */,
                new RaidLootEntry(253, 48, 1, 1) /* Alicepack */,
                new RaidLootEntry(235, 48, 1, 1) /* Ghillie Top */,
                new RaidLootEntry(236, 48, 1, 1) /* Ghillie Bottom */,
                new RaidLootEntry(237, 48, 1, 1) /* Ghillie Hood */,
                new RaidLootEntry(238, 48, 1, 1) /* Ghillie Vest */,
                new RaidLootEntry(15, 73, 1, 2) /* Medkit */,
                new RaidLootEntry(395, 73, 1, 2) /* Bloodbag */,
                new RaidLootEntry(403, 73, 1, 2) /* Suturekit */,
                new RaidLootEntry(269, 73, 1, 2) /* Vaccine */,
                new RaidLootEntry(389, 73, 1, 2) /* Antibiotics */,
                new RaidLootEntry(387, 73, 1, 2) /* Adrenaline */,
                new RaidLootEntry(388, 73, 1, 2) /* Morphine */,
                new RaidLootEntry(394, 73, 1, 2) /* Dressing */,
                new RaidLootEntry(1241, 58, 1, 2) /* Demolition Charge */,
                new RaidLootEntry(1393, 58, 1, 2) /* Precision Charge */,
                new RaidLootEntry(1100, 58, 1, 2) /* Sticky Grenade */,
                new RaidLootEntry(1520, 58, 1, 2) /* Impact Grenade */,
                new RaidLootEntry(1240, 58, 1, 2) /* Detonator */,
                new RaidLootEntry(1178, 42, 1, 1) /* Diving Tank */,
                new RaidLootEntry(1179, 42, 1, 1) /* Wetsuit Top */,
                new RaidLootEntry(1180, 42, 1, 1) /* Wetsuit Bottom */,
                new RaidLootEntry(1181, 42, 1, 1) /* Snorkel */,
                new RaidLootEntry(1270, 42, 1, 1) /* Gasmask */,
                new RaidLootEntry(1191, 42, 1, 1) /* Ranger Barrel */));
            // Examples only; change template names to match /rb list.
            config.TemplateRules.Add(new RaidLootRule { Template = "wooden", Table = "easy" });
            config.TemplateRules.Add(new RaidLootRule { Template = "metal", Table = "hard" });
            return config;
        }

        private static RaidLootTable Table(string name, int cap, params RaidLootEntry[] entries)
        {
            return new RaidLootTable { Name = name, MaxItemsPerContainer = cap,
                Entries = new List<RaidLootEntry>(entries) };
        }

        internal List<RaidLootWeight> LootOptions(string template, out string source)
        {
            // Existing explicit fixed template rules always win.
            foreach(var rule in TemplateRules)
                if(string.Equals(rule.Template,template,StringComparison.OrdinalIgnoreCase))
                {
                    source="fixed template rule";
                    return Fixed(rule.Table);
                }
            if(WeightedLootEnabled)
            {
                foreach(var rule in ArchetypeLootWeights)
                {
                    var profile=ProceduralArchetypes.Find(rule.Archetype);
                    if(string.Equals(profile.TemplateName,template,StringComparison.OrdinalIgnoreCase))
                    {
                        source="archetype weights ("+profile.Id+")";
                        return rule.Weights;
                    }
                }
                if(LootTableWeights.Count>0)
                {
                    source="global weights";
                    return LootTableWeights;
                }
            }
            string suggested=ProceduralArchetypes.DefaultLoot(template);
            if(suggested!=null && FindTable(suggested)!=null)
            {
                source="fixed archetype default";
                return Fixed(suggested);
            }
            source="fixed default";
            return Fixed(DefaultTable);
        }

        private static List<RaidLootWeight> Fixed(string table)
        {
            return new List<RaidLootWeight>{new RaidLootWeight{Table=table,Weight=1}};
        }

        // Pure interval mapping, also used by selection. A zero-weight entry
        // occupies no interval, so it cannot be selected.
        internal static RaidLootWeight PickWeight(List<RaidLootWeight> pool,int roll)
        {
            if(roll<0)throw new ArgumentOutOfRangeException(nameof(roll));
            foreach(var option in pool)
            {
                if(roll<option.Weight)return option;
                roll-=option.Weight;
            }
            throw new InvalidDataException("Invalid loot weight roll.");
        }

        internal RaidLootTable Select(string template,Func<int,int> draw)
        {
            string source;
            var pool=LootOptions(template,out source);
            int total=0,positive=0;
            foreach(var option in pool) {total+=option.Weight;if(option.Weight>0)positive++;}
            if(total<=0)throw new InvalidDataException("No positive loot table weights.");
            // Preserve old fixed-selection RNG behavior, and don't consume a
            // random draw if there is only one possible result.
            int roll=positive==1?0:draw(total);
            if(roll<0 || roll>=total)throw new InvalidDataException("Loot weight draw out of range.");
            var selected=PickWeight(pool,roll);
            var table=FindTable(selected.Table);
            if(table==null)throw new InvalidDataException("Loot table not found: "+selected.Table);
            return table;
        }

        internal void ContainerRange(ProceduralArchetypes.Profile profile, out int min, out int max)
        {
            min=2; max=4;
            if(profile.IsBlacksite) {min=10;max=18;}
            else if(profile.Id=="warehouse") {min=4;max=8;}
            else if(profile.Id=="compound") {min=5;max=10;}
            else if(profile.Id=="bunker") {min=6;max=12;}
            else if(profile.Id=="watchtower") {min=2;max=5;}
            else if(profile.Id=="longhouse") {min=3;max=6;}
            else if(profile.Id=="fortress") {min=6;max=12;}
            else if(profile.Id=="safehouse") {min=2;max=5;}
            else if(profile.Id=="checkpoint") {min=3;max=6;}
            else if(profile.Id=="outpost") {min=3;max=7;}
            foreach(var range in ProceduralContainerRanges)
                if(string.Equals(range.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase))
                { min=range.MinContainers;max=range.MaxContainers;break; }
        }

        internal RaidLootTable FindTable(string name)
        {
            foreach(var t in Tables)
                if(string.Equals(t.Name,name,StringComparison.OrdinalIgnoreCase))return t;
            return null;
        }

        internal RaidLootTable ForStorage(RaidLootTable baseTable, ushort itemId, int floor, int stories, string role = null)
        {
            foreach(var rule in StorageLootRules)
                if(rule.StorageItemId==itemId)return FindTable(rule.Table);
            string roomTable = role=="bedroom"?ProceduralBedroomTable:
                role=="armory"?ProceduralArmoryTable:role=="treasure"?ProceduralTreasureTable:"";
            if(!string.IsNullOrEmpty(roomTable))return FindTable(roomTable);
            if(!ProceduralFloorTiers)return baseTable;
            string[] tiers={"easy","medium","hard","elite"};
            int rank=Array.FindIndex(tiers,t=>string.Equals(t,baseTable.Name,StringComparison.OrdinalIgnoreCase));
            if(rank<0)return baseTable;
            return FindTable(tiers[Math.Max(0,rank-(stories-1-floor))]) ?? baseTable;
        }

        internal HashSet<ushort> RifleRackIds()
        {
            var ids=new HashSet<ushort>{1202,1203,1204,1220};
            Check(RifleRackExtraItemIds!=null && RifleRackExtraItemIds.Length<=256,"RifleRackExtraItemIds");
            if(string.IsNullOrWhiteSpace(RifleRackExtraItemIds))return ids;
            foreach(string part in RifleRackExtraItemIds.Split(','))
            {
                ushort id;
                if(!ushort.TryParse(part.Trim(),out id) || id==0 || !ids.Add(id) || ids.Count>36)
                    throw new InvalidDataException("Invalid or duplicate RifleRackExtraItemIds (up to 32 additional IDs).");
            }
            return ids;
        }

        internal HashSet<ushort> RackExcludedGunIds()
        {
            var ids=new HashSet<ushort>();
            Check(RifleRackExcludedGunIds!=null && RifleRackExcludedGunIds.Length<=512,"RifleRackExcludedGunIds");
            if(string.IsNullOrWhiteSpace(RifleRackExcludedGunIds))return ids;
            foreach(string part in RifleRackExcludedGunIds.Split(','))
            {
                ushort id;
                if(!ushort.TryParse(part.Trim(),out id) || id==0 || !ids.Add(id) || ids.Count>64)
                    throw new InvalidDataException("Invalid or duplicate RifleRackExcludedGunIds (up to 64 IDs).");
            }
            return ids;
        }

        // Mirror explicit per-container precedence in ForStorage. Ordinary
        // standard-tier selections may mix; administrator-assigned tables do not.
        internal bool FixedStorageTable(ushort id,string role)
        {
            if(StorageLootRules.Exists(x=>x.StorageItemId==id))return true;
            if((role=="bedroom" && !string.IsNullOrEmpty(ProceduralBedroomTable)) ||
                (role=="armory" && !string.IsNullOrEmpty(ProceduralArmoryTable)) ||
                (role=="treasure" && !string.IsNullOrEmpty(ProceduralTreasureTable)))return true;
            return (role=="supply" || role=="workshop" || role=="lounge") && FindTable(role)!=null;
        }

        internal static readonly string[] QualityCategories = {
            "weapon","food","clothing","tool","medical","material","attachment","ammo","other"
        };

        // Global bounds constrain tier ranges; unnamed/custom tables use global.
        // Explicit category rules are independent overrides (e.g. food 50-80).
        internal void TierQualityRange(string table,out int min,out int max)
        {
            int low=MinimumItemQuality,high=MaximumItemQuality;
            switch((table??"").ToLowerInvariant())
            {
                case "easy":low=EasyMinimumItemQuality;high=EasyMaximumItemQuality;break;
                case "medium":low=MediumMinimumItemQuality;high=MediumMaximumItemQuality;break;
                case "hard":low=HardMinimumItemQuality;high=HardMaximumItemQuality;break;
                case "blacksite-elite":
                case "elite":low=EliteMinimumItemQuality;high=EliteMaximumItemQuality;break;
            }
            max=Math.Max(MinimumItemQuality,Math.Min(MaximumItemQuality,high));
            min=Math.Min(max,Math.Max(MinimumItemQuality,low));
        }

        internal void ItemQualityRange(string table,string category,out int min,out int max,out int full)
        {
            var rule=ItemQualityCategoryRules.Find(x=>string.Equals(x.Category,category,StringComparison.OrdinalIgnoreCase));
            full=FullQualityChancePercent;
            if(rule!=null)
            {
                min=rule.MinimumItemQuality;max=rule.MaximumItemQuality;
                if(rule.FullQualityChancePercent>=0)full=rule.FullQualityChancePercent;
            }
            else if(category=="weapon" || category=="food" || category=="clothing" || category=="tool")
                TierQualityRange(table,out min,out max);
            else
                min=max=100; // Preserve consumables/materials/unknown types by default.
            // Full-quality bonus never exceeds the effective range maximum.
            if(max<100)full=0;
        }

        private static void ValidateQualityRange(int min,int max,string name)
        {
            Check(min>=1 && min<=max && max<=100,name+" quality range (1-100)");
        }

        private void ValidateItemQuality()
        {
            ValidateQualityRange(MinimumItemQuality,MaximumItemQuality,"Global");
            ValidateQualityRange(EasyMinimumItemQuality,EasyMaximumItemQuality,"Easy");
            ValidateQualityRange(MediumMinimumItemQuality,MediumMaximumItemQuality,"Medium");
            ValidateQualityRange(HardMinimumItemQuality,HardMaximumItemQuality,"Hard");
            ValidateQualityRange(EliteMinimumItemQuality,EliteMaximumItemQuality,"Elite");
            Check(FullQualityChancePercent>=0 && FullQualityChancePercent<=100,"FullQualityChancePercent (0-100)");
            Check(ItemQualityCategoryRules!=null && ItemQualityCategoryRules.Count<=QualityCategories.Length,"ItemQualityCategoryRules");
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in ItemQualityCategoryRules)
            {
                Check(rule!=null && ValidName(rule.Category) &&
                    Array.Exists(QualityCategories,x=>string.Equals(x,rule.Category,StringComparison.OrdinalIgnoreCase)) &&
                    names.Add(rule.Category),"Unique known item quality category");
                ValidateQualityRange(rule.MinimumItemQuality,rule.MaximumItemQuality,rule.Category);
                Check(rule.FullQualityChancePercent>=-1 && rule.FullQualityChancePercent<=100,
                    "Category FullQualityChancePercent (-1 inherits, 0-100)");
            }
        }

        internal void Validate()
        {
            ValidateItemQuality();
            Check(MaxContainersPerBase >= 1 && MaxContainersPerBase <= 80, "MaxContainersPerBase (1-80)");
            Check(BlacksiteMaxContainersPerBase>=1 && BlacksiteMaxContainersPerBase<=80, "BlacksiteMaxContainersPerBase (1-80)");
            Check(BlacksiteMaxItemsPerBase>=6 && BlacksiteMaxItemsPerBase<=2000, "BlacksiteMaxItemsPerBase (6-2000)");
            Check(MaxItemsPerBase >= 1 && MaxItemsPerBase <= 2000, "MaxItemsPerBase (1-2000)");
            Check(SkybaseLootBudgetPercent>=100 && SkybaseLootBudgetPercent<=300 &&
                UnderwaterLootBudgetPercent>=100 && UnderwaterLootBudgetPercent<=300 &&
                UnderwaterFortressLootBudgetPercent>=100 && UnderwaterFortressLootBudgetPercent<=300,
                "Special raid budget percentages (100-300)");
            Check(UnderwaterRewardChancePercent>=0 && UnderwaterRewardChancePercent<=100 &&
                UnderwaterDivingCacheChancePercent>=0 && UnderwaterDivingCacheChancePercent<=100 &&
                UnderwaterJackpotChancePercent>=0 && UnderwaterJackpotChancePercent<=100 &&
                UnderwaterRareVariantChancePercent>=0 && UnderwaterRareVariantChancePercent<=100 &&
                UnderwaterRareVariantBonusPercent>=0 && UnderwaterRareVariantBonusPercent<=100 &&
                UnderwaterDeepRewardBonusPercent>=0 && UnderwaterDeepRewardBonusPercent<=100,
                "Underwater reward chances and additive bonus percentages (0-100)");
            Check(UnderwaterDeepRewardCoverMeters>=1 && UnderwaterDeepRewardCoverMeters<=30,
                "UnderwaterDeepRewardCoverMeters (1-30)");
            Check(SparseLootWeight >= 0 && SparseLootWeight <= 10000 &&
                HalfLootWeight >= 0 && HalfLootWeight <= 10000 &&
                FullLootWeight >= 0 && FullLootWeight <= 10000 &&
                SparseLootWeight+HalfLootWeight+FullLootWeight > 0,
                "Loot fill weights (0-10000 each, at least one positive)");
            Check(SparseLootMinPercent >= 1 && SparseLootMinPercent <= SparseLootMaxPercent &&
                SparseLootMaxPercent < HalfLootMinPercent && HalfLootMinPercent <= HalfLootMaxPercent &&
                HalfLootMaxPercent < FullLootMinPercent && FullLootMinPercent <= FullLootMaxPercent &&
                FullLootMaxPercent <= 100,"Loot fill percentages (1-100, sparse < half < full)");
            Check(MixedLootEasyWeight>=0 && MixedLootEasyWeight<=10000 &&
                MixedLootMediumWeight>=0 && MixedLootMediumWeight<=10000 &&
                MixedLootHardWeight>=0 && MixedLootHardWeight<=10000 &&
                MixedLootEliteWeight>=0 && MixedLootEliteWeight<=10000 &&
                MixedLootEasyWeight+MixedLootMediumWeight+MixedLootHardWeight+MixedLootEliteWeight>0,
                "Mixed loot weights (0-10000 each, at least one positive)");
            Check(RifleRackMaxItems>=1 && RifleRackMaxItems<=4,"RifleRackMaxItems (1-4)");
            RifleRackIds();RackExcludedGunIds();
            Check(SavedContainerDecoyChancePercent>=0 && SavedContainerDecoyChancePercent<=100,"SavedContainerDecoyChancePercent (0-100)");
            Check(LootFallbackMaxAttempts>=1 && LootFallbackMaxAttempts<=100,"LootFallbackMaxAttempts (1-100)");
            Check(EasyLootMinimumItems>=0 && EasyLootMinimumItems<=60 &&
                MediumLootMinimumItems>=0 && MediumLootMinimumItems<=60 &&
                HardLootMinimumItems>=0 && HardLootMinimumItems<=60 &&
                EliteLootMinimumItems>=0 && EliteLootMinimumItems<=60,"Tier minimum item targets (0-60)");
            Check(LootExtraRollPasses>=0 && LootExtraRollPasses<=5,"LootExtraRollPasses (0-5)");
            Check(LootTopUpMinChancePercent>=1 && LootTopUpMinChancePercent<=100,
                "LootTopUpMinChancePercent (1-100)");
            Check(MinimumItemsPerContainer>=0 && MinimumItemsPerContainer<=60,"MinimumItemsPerContainer (0-60)");
            Check(LootRepeatCommonPercent>=1 && LootRepeatCommonPercent<=100 &&
                LootRepeatWeaponPercent>=1 && LootRepeatWeaponPercent<=100 &&
                LootRepeatRarePercent>=1 && LootRepeatRarePercent<=100,"Loot repeat percentages (1-100)");
            Check(LootRareChanceThreshold>=0 && LootRareChanceThreshold<=100,"LootRareChanceThreshold (0-100)");
            Check(LootEliteOnlyItemCap>=0 && LootEliteOnlyItemCap<=2000,"LootEliteOnlyItemCap (0-2000)");
            Check(Tables != null && Tables.Count >= 1 && Tables.Count <= 32, "Tables (1-32)");
            Check(TemplateRules != null && TemplateRules.Count <= 200, "TemplateRules (0-200)");
            HashSet<string> tableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RaidLootTable table in Tables)
            {
                Check(table != null && ValidName(table.Name) && tableNames.Add(table.Name), "Unique table name");
                Check(table.MaxItemsPerContainer >= 1 && table.MaxItemsPerContainer <= 60, "MaxItemsPerContainer (1-60)");
                Check(table.Entries != null && table.Entries.Count >= 1 && table.Entries.Count <= 600, "Entries (1-600)");
                HashSet<ushort> ids = new HashSet<ushort>();
                foreach (RaidLootEntry entry in table.Entries)
                {
                    Check(entry != null && entry.ItemId != 0 && ids.Add(entry.ItemId), "Unique nonzero ItemId per table");
                    Check(!float.IsNaN(entry.ChancePercent) && !float.IsInfinity(entry.ChancePercent) &&
                        entry.ChancePercent >= 0 && entry.ChancePercent <= 100, "ChancePercent (0-100)");
                    Check(entry.MinCopies >= 1 && entry.MinCopies <= entry.MaxCopies && entry.MaxCopies <= 20,
                        "MinCopies/MaxCopies (1-20)");
                }
            }
            // This dedicated table is not a valid ordinary loot mapping.
            tableNames.Remove(BlacksiteManager.EliteTableName);
            ValidateWeights(LootTableWeights,tableNames,true,"LootTableWeights");
            Check(ArchetypeLootWeights!=null && ArchetypeLootWeights.Count<=ProceduralArchetypes.ProfileCount,"ArchetypeLootWeights");
            var weightedProfiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in ArchetypeLootWeights)
            {
                Check(rule!=null && ValidName(rule.Archetype),"Weighted archetype name");
                var profile=ProceduralArchetypes.Find(rule.Archetype);
                Check(weightedProfiles.Add(profile.Id),"Duplicate weighted archetype: "+profile.Id);
                ValidateWeights(rule.Weights,tableNames,false,"Weights for "+profile.Id);
            }
            Check(ProceduralMaxFurnishedRooms >= 0 && ProceduralMaxFurnishedRooms <= 3, "ProceduralMaxFurnishedRooms (0-3)");
            Check(ProceduralInteriorRoles!=null && ProceduralInteriorRoles.Length<=64,"ProceduralInteriorRoles");
            var interiorRoles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string input in ProceduralInteriorRoles.Split(','))
            {
                string role=input.Trim().ToLowerInvariant();
                if(role.Length==0)continue;
                Check((role=="bedroom" || role=="armory" || role=="treasure") && interiorRoles.Add(role),"Unique interior role");
            }
            foreach(string roomTable in new[]{ProceduralBedroomTable,ProceduralArmoryTable,ProceduralTreasureTable})
                Check(roomTable!=null && (roomTable.Length==0 || (ValidName(roomTable) && tableNames.Contains(roomTable))),"Interior room loot table");
            Check(ProceduralDecoyChancePercent >= 0 && ProceduralDecoyChancePercent <= 100, "ProceduralDecoyChancePercent (0-100)");
            Check(ProceduralJackpotChancePercent >= 0 && ProceduralJackpotChancePercent <= 100, "ProceduralJackpotChancePercent (0-100)");
            Check(ProceduralJackpotChancePercent == 0 || (ValidName(ProceduralJackpotTable) && tableNames.Contains(ProceduralJackpotTable)), "ProceduralJackpotTable");
            Check(ProceduralContainerRanges != null && ProceduralContainerRanges.Count <= ProceduralArchetypes.ProfileCount, "ProceduralContainerRanges");
            var profiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var range in ProceduralContainerRanges)
            {
                Check(range != null && ValidName(range.Archetype) && profiles.Add(range.Archetype), "Unique procedural archetype range");
                ProceduralArchetypes.Find(range.Archetype);
                Check(range.MinContainers>=1 && range.MinContainers<=range.MaxContainers && range.MaxContainers<=40, "Container range (1-40)");
            }
            Check(StorageLootRules != null && StorageLootRules.Count <= 100, "StorageLootRules");
            var storageIds=new HashSet<ushort>();
            foreach(var rule in StorageLootRules)
                Check(rule != null && rule.StorageItemId!=0 && storageIds.Add(rule.StorageItemId) && ValidName(rule.Table) && tableNames.Contains(rule.Table), "StorageLootRules");
            Check(ValidName(DefaultTable) && tableNames.Contains(DefaultTable), "DefaultTable");
            HashSet<string> templates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RaidLootRule rule in TemplateRules)
                Check(rule != null && ValidName(rule.Template) && templates.Add(rule.Template) &&
                    ValidName(rule.Table) && tableNames.Contains(rule.Table), "TemplateRules mapping");
        }

        private static void ValidateWeights(List<RaidLootWeight> pool,HashSet<string> tableNames,bool allowEmpty,string field)
        {
            Check(pool!=null && pool.Count<=32 && (allowEmpty || pool.Count>0),field+" list");
            if(pool.Count==0)return;
            int total=0;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var option in pool)
            {
                Check(option!=null && ValidName(option.Table) && tableNames.Contains(option.Table) && names.Add(option.Table),
                    field+" unique existing table name");
                Check(option.Weight>=0 && option.Weight<=10000,field+" Weight (0-10000)");
                total+=option.Weight;
            }
            Check(total>0,field+" must include a positive weight");
        }

        private static bool ValidName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 100 && name == name.Trim();
        }

        private static void Check(bool valid, string field)
        {
            if (!valid) throw new InvalidDataException("Invalid RaidLoot.xml: " + field);
        }
    }

    internal static class RaidLootSettingsManager
    {
        private static RaidLootSettings current;
        private static string error;
        private static string loadedPath;

        internal static RaidLootSettings Get()
        {
            if (loadedPath != PathForSettings() || !File.Exists(PathForSettings())) return Reload();
            if (error != null) throw new InvalidDataException(error);
            return current ?? Reload();
        }

        internal static RaidLootSettings Reload()
        {
            string path = PathForSettings();
            loadedPath = path;
            current = null;
            try
            {
                RaidLootSettings next=RaidXmlRecovery.Load(path,()=>RaidLootSettings.Defaults(),x=>x.Validate(),1048576);
                current = next;
                error = null;
                return current;
            }
            catch (Exception ex)
            {
                error = "Loot disabled until /rb lootreload succeeds: " + ex.Message;
                throw;
            }
        }

        private static string PathForSettings()
        {
            return Path.GetFullPath(Path.Combine(RaidableBasesPlugin.Instance.TemplatesDirectory, "..", "RaidLoot.xml"));
        }
    }
}
