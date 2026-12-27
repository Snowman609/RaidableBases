using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;

namespace RaidableBases.Managers
{
    public sealed class PerimeterArchetypeRule
    {
        public string Archetype;
        public int MinPieces = -1;
        public int MaxPieces = -1;
        // -1 inherit; 0 random limited placement; 1 full ring.
        public int FullRing = -1;
        // -1 inherit; 0 open entrance; 1 calibrated locked gate.
        public int EntranceGate = -1;
        public string Types = "";
    }

    public sealed class ActiveDefenseArchetypeRule
    {
        public string Archetype;
        public int MinSentries=-1;
        public int SentryChance=-1;
        public int MaxSentries=-1;
        public int InteriorMinSentries=-1;
        public int InteriorMaxSentries=-1;
        public int GeneratorChance=-1;
        public int GeneratorFuelPercent=-1;
        public int GeneratorAutoStart=-1;
        public int ClaimChance=-1;
        public int MaxGenerators=-1;
        public int MaxClaimFlags=-1;
        public int IndustrialMinCells=-1;
        public int SentryAutoReload=-1;
        public int SentrySpareMagazines=-1;
        public int SentryReloadSeconds=-1;
        public int WeaponId=-1;
        // Nonempty replaces the inherited/fixed choice; blank preserves WeaponId semantics.
        public string WeaponPool="";
    }

    public sealed class StaircaseArchetypeRule
    {
        public string Archetype;
        public int Chance=-1;
    }

    public sealed class MapTerrainRule
    {
        public string Map;
        public int MaxTerrainProbes=-1, MaxSearchAttempts=-1, SearchBudgetMilliseconds=-1;
        public float MaxGroundSpread=-1, MaxSlopeDegrees=-1;
        public int AdaptiveTerrain=-1;
        public float PerimeterGroundDelta=-1, PerimeterMaxStep=-1;
        // -1 inherits global buffer. Map-specific search tuning is explicit.
        public float MinZombieNavigationDistance=-1, MinZombieSpawnDistance=-1, MapEdgeBuffer=-1;
        public bool OverrideSearchArea=false;
        public float SearchHalfExtent=0, SearchCenterX=0, SearchCenterZ=0;
    }

    public sealed class RaidSettings
    {
        // Native PvE only. Do not change the server's combat mode.
        public bool PveCompatibilityEnabled=false;
        public bool PveRaidSentryBypassEnabled=true;
        public bool PveProtectNonRaidBuildables=true;
        public bool PveProtectUnattributedBuildableDamage=true;
        public bool PveBlockZombieDamageToRaids=true;
        // Opt-in calibrated switchback stairs; zero preserves ladder generation.
        // Higher budgets are opt-in; unchanged files retain the old cap.
        public int TowerPieceLimit=MultiLevelLayout.DefaultPieceLimit;
        // Manual aerial placement beta; disabled unless explicitly enabled.
        public bool SkybaseEnabled=false;
        // Separate opt-in: the global active defense master must also be enabled.
        public bool SkybaseActiveDefensesEnabled=false;
        public float SkybaseHeight=40f;
        public bool SkybaseRandomHeightEnabled=false;
        public float SkybaseMinHeight=40f;
        public float SkybaseMaxHeight=1024f;
        public int SkybaseMaxCells=ProceduralLayout.SkyMaxCells;
        public int SkybaseMaxStories=10;
        public bool SkybaseRoofAccess=false;
        // 0 disables the clear deck; 2 or 3 is the side length in roof cells.
        public int SkybaseLandingPadSize=0;
        // Preserve the requested roof parapet by default. Explicit override
        // permits the minimum required rampart removal for a landing deck.
        public bool SkybaseHelipadAllowRampartRemoval=false;
        // Physical storage budget, separate from RaidLoot's population cap.
        public bool SkybaseScaledStorage=true;
        public int SkybaseStorageSmallMin=4, SkybaseStorageSmallMax=8;
        public int SkybaseStorageMediumMin=8, SkybaseStorageMediumMax=16;
        public int SkybaseStorageLargeMin=16, SkybaseStorageLargeMax=30;
        public int SkybaseMaxFurnishedRooms=6;
        // Manual submerged seabed beta; separate from the dry-ground and sky modes.
        public bool UnderwaterBaseEnabled=false;
        public bool UnderwaterClaimEnabled=false;
        public int UnderwaterClaimChancePercent=100;
        public int UnderwaterMaxClaimFlags=2;
        public int UnderwaterMaxCells=8;
        public int UnderwaterMaxStories=1;
        public float UnderwaterMaxGroundSpread=1.25f;
        public float UnderwaterMaxSlopeDegrees=15f;
        public float UnderwaterMinRoofCover=2f;
        // Specialized underwater layouts are a separate opt-in.
        public bool UnderwaterSpecializedEnabled=false;
        public int UnderwaterSpecializedMaxCells=16;
        public int UnderwaterSpecializedMaxStories=2;
        public int UnderwaterSpecializedMaxFootprint=20;
        public float UnderwaterSpecializedMinRoofCover=3f;
        public bool UnderwaterSpecializedAutoBulkheads=true;
        public int UnderwaterSpecializedStorageMinPerFloor=3;
        public int UnderwaterSpecializedStorageMaxPerFloor=8;
        public int UnderwaterSpecializedMaxFurnishedRooms=8;
        public int UnderwaterSpecializedMaxRoomsPerFloor=3;
        public string UnderwaterSpecializedRoomRoles="treasure,armory,bedroom,supply,workshop,lounge";
        // Extended towers only; zero restores legacy furnishing/loot layout.
        public int TallTowerMaxFurnishedRooms=8;
        // Opt-in, independent of legacy sky storage ranges and loot population.
        public bool InteriorDensityEnabled=false;
        // Independent ground-only expansion. Uses existing calibrated density room placement.
        public bool GroundRoomExpansionEnabled=false;
        public int GroundSmallMaxFurnishedRooms=6;
        public int GroundMediumMaxFurnishedRooms=12;
        public int GroundLargeMaxFurnishedRooms=24;
        public int GroundMegaMaxFurnishedRooms=48;
        public int GroundMaxRoomsPerFloor=8;
        public int DensityStorageSmallMin=4,DensityStorageSmallMax=10;
        public int DensityStorageMediumMin=10,DensityStorageMediumMax=20;
        public int DensityStorageLargeMin=20,DensityStorageLargeMax=40;
        public int DensityStorageMegaMin=40,DensityStorageMegaMax=80;
        public int DensityMaxFurnishedRooms=30,DensityMaxRoomsPerFloor=4;
        public string DensityExtraRoomRoles="supply,workshop,lounge,decoy";
        public int StaircaseChance=0;
        public int StaircaseMinCoreCells=4;
        public string StaircaseItemIds="316,317,318,375";
        public List<StaircaseArchetypeRule> StaircaseArchetypeRules=new List<StaircaseArchetypeRule>();
        // Exterior defense generation is opt-in and shares existing terrain checks.
        public bool PerimeterEnabled = false;
        public bool PerimeterFullRing = false;
        public bool PerimeterEntranceGate = false;
        public int PerimeterMinPieces = 0;
        public int PerimeterMaxPieces = 0;
        public string PerimeterTypes = "wire,spikes,sandbags,barrier";
        public float PerimeterMinSpacing = 3.5f;
        // Full rings use a maximum center pitch, independent of scattered spacing.
        public float PerimeterRingSpacing = 1.8f;
        public bool PerimeterGroundSnap = true;
        public float PerimeterGroundOffset = 0f;
        public float PerimeterEntranceClearance = 4f;
        public float PerimeterGroundTolerance = .35f;
        public List<PerimeterArchetypeRule> PerimeterArchetypeRules = new List<PerimeterArchetypeRule>();
        // Active devices are opt-in. A weapon ID of 0 leaves sentries empty.
        public bool ActiveDefensesEnabled=false;
        public bool ActiveDefenseRequireGenerator=true;
        public int ActiveDefenseMinSentries=0;
        public int ActiveDefenseSentryChance=100;
        public int ActiveDefenseMaxSentries=2;
        // Additional interior-only quota, independent of the roof-first quota.
        public int ActiveDefenseInteriorMinSentries=0;
        public int ActiveDefenseInteriorMaxSentries=0;
        public int ActiveDefenseGeneratorChance=100;
        public int ActiveDefenseGeneratorFuelPercent=100;
        public bool ActiveDefenseGeneratorAutoStart=true;
        // One fresh-spawn sequence: settle, fuel, settle, power, optional same-state replay.
        public int ActiveDefenseGeneratorFuelDelaySeconds=3;
        public int ActiveDefenseGeneratorPowerDelaySeconds=2;
        public int ActiveDefenseGeneratorSyncDelaySeconds=3;
        public int ActiveDefenseClaimChance=100;
        public bool ActiveDefenseAdaptiveCoverage=false;
        public int ActiveDefenseMaxGenerators=3;
        public int ActiveDefenseMaxClaimFlags=3;
        public int ActiveDefenseIndustrialMinCells=8;
        public float ActiveDefenseClaimRadius=32f;
        public float ActiveDefenseClaimMargin=6f;
        public bool ActiveDefenseSentryAutoReload=false;
        public int ActiveDefenseSentrySpareMagazines=3;
        public int ActiveDefenseSentryReloadSeconds=5;
        public int ActiveDefenseWeaponId=0;
        public string ActiveDefenseWeaponPool="";
        public List<ActiveDefenseArchetypeRule> ActiveDefenseArchetypeRules=new List<ActiveDefenseArchetypeRule>();
        public float MaxGroundSpread = 2f;
        public float MaxSlopeDegrees = 20f;
        public float MaxBelowFloor = 2f;
        public float DefaultFloorLift = 0.25f;
        public int MaxSearchAttempts = 40;
        // Cheap land/footprint probes are separate from expensive site checks.
        public int MaxTerrainProbes = 1024;
        // Generated ground perimeters only, and only when ground snap is on.
        public bool AdaptiveTerrainEnabled=true;
        public float AdaptiveOuterMaxSlope=30f;
        public float PerimeterMaxGroundDelta=2f;
        public float PerimeterMaxStep=.35f;
        public List<MapTerrainRule> MapTerrainRules=new List<MapTerrainRule>();
        public int SearchBudgetMilliseconds = 150;
        public float MinRaidDistance = 150f;
        public float MinPlayerDistance = 75f;
        // Random ground placement: clearance from padded base footprint to map zombie spawns.
        public bool AvoidZombieSpawnAreas = true;
        public float MinZombieSpawnDistance = 100f;
        // Navigation bounds already enclose the zombie movement area.
        // Maintain a separate positive buffer from their outer edges.
        public float MinZombieNavigationDistance = 50f;
        public float MapEdgeBuffer = 150f;
        // Zero means automatic map width. Otherwise set a square search area.
        public float SearchHalfExtent = 0f;
        public float SearchCenterX = 0f;
        public float SearchCenterZ = 0f;

        internal void Validate()
        {
            Range(nameof(TowerPieceLimit),TowerPieceLimit,MultiLevelLayout.DefaultPieceLimit,MultiLevelLayout.MaxPieceLimit);
            Range(nameof(SkybaseHeight),SkybaseHeight,15f,1024f);
            Range(nameof(SkybaseMinHeight),SkybaseMinHeight,15f,1024f);
            Range(nameof(SkybaseMaxHeight),SkybaseMaxHeight,SkybaseMinHeight,1024f);
            Range(nameof(SkybaseMaxCells),SkybaseMaxCells,1,ProceduralLayout.SkyMaxCells);
            Range(nameof(SkybaseMaxStories),SkybaseMaxStories,1,MultiLevelLayout.MaxStories);
            if(SkybaseLandingPadSize!=0 && SkybaseLandingPadSize!=2 && SkybaseLandingPadSize!=3)
                throw new InvalidDataException("SkybaseLandingPadSize must be 0, 2 or 3.");
            ValidateSkyStorageRange("small",SkybaseStorageSmallMin,SkybaseStorageSmallMax);
            ValidateSkyStorageRange("medium",SkybaseStorageMediumMin,SkybaseStorageMediumMax);
            ValidateSkyStorageRange("large",SkybaseStorageLargeMin,SkybaseStorageLargeMax);
            Range(nameof(SkybaseMaxFurnishedRooms),SkybaseMaxFurnishedRooms,0,MultiLevelLayout.MaxStories);
            Range(nameof(UnderwaterClaimChancePercent),UnderwaterClaimChancePercent,0,100);
            Range(nameof(UnderwaterMaxClaimFlags),UnderwaterMaxClaimFlags,0,8);
            Range(nameof(UnderwaterMaxCells),UnderwaterMaxCells,1,8);
            Range(nameof(UnderwaterMaxStories),UnderwaterMaxStories,1,2);
            Range(nameof(UnderwaterMaxGroundSpread),UnderwaterMaxGroundSpread,0f,3f);
            Range(nameof(UnderwaterMaxSlopeDegrees),UnderwaterMaxSlopeDegrees,1f,25f);
            Range(nameof(UnderwaterMinRoofCover),UnderwaterMinRoofCover,1f,15f);
            Range(nameof(UnderwaterSpecializedMaxCells),UnderwaterSpecializedMaxCells,1,16);
            Range(nameof(UnderwaterSpecializedMaxStories),UnderwaterSpecializedMaxStories,1,4);
            Range(nameof(UnderwaterSpecializedMaxFootprint),UnderwaterSpecializedMaxFootprint,1,20);
            Range(nameof(UnderwaterSpecializedMinRoofCover),UnderwaterSpecializedMinRoofCover,1f,15f);
            Range(nameof(UnderwaterSpecializedStorageMinPerFloor),UnderwaterSpecializedStorageMinPerFloor,1,20);
            Range(nameof(UnderwaterSpecializedStorageMaxPerFloor),UnderwaterSpecializedStorageMaxPerFloor,UnderwaterSpecializedStorageMinPerFloor,20);
            Range(nameof(UnderwaterSpecializedMaxFurnishedRooms),UnderwaterSpecializedMaxFurnishedRooms,0,30);
            Range(nameof(UnderwaterSpecializedMaxRoomsPerFloor),UnderwaterSpecializedMaxRoomsPerFloor,1,8);
            UnderwaterRoomRoles();
            Range(nameof(TallTowerMaxFurnishedRooms),TallTowerMaxFurnishedRooms,0,MultiLevelLayout.MaxStories);
            ValidateDensityRange("small",DensityStorageSmallMin,DensityStorageSmallMax);
            ValidateDensityRange("medium",DensityStorageMediumMin,DensityStorageMediumMax);
            ValidateDensityRange("large",DensityStorageLargeMin,DensityStorageLargeMax);
            ValidateDensityRange("mega",DensityStorageMegaMin,DensityStorageMegaMax);
            Range(nameof(DensityMaxFurnishedRooms),DensityMaxFurnishedRooms,0,30);
            Range(nameof(DensityMaxRoomsPerFloor),DensityMaxRoomsPerFloor,1,8);
            Range(nameof(GroundSmallMaxFurnishedRooms),GroundSmallMaxFurnishedRooms,0,80);
            Range(nameof(GroundMediumMaxFurnishedRooms),GroundMediumMaxFurnishedRooms,0,80);
            Range(nameof(GroundLargeMaxFurnishedRooms),GroundLargeMaxFurnishedRooms,0,80);
            Range(nameof(GroundMegaMaxFurnishedRooms),GroundMegaMaxFurnishedRooms,0,80);
            Range(nameof(GroundMaxRoomsPerFloor),GroundMaxRoomsPerFloor,1,12);
            DensityRoles();
            if(StaircaseChance<0 || StaircaseChance>100 || StaircaseMinCoreCells<3 || StaircaseMinCoreCells>12)
                throw new InvalidDataException("Staircases: chance 0-100, minimum core cells 3-12.");
            StairIds();
            if(StaircaseArchetypeRules==null || StaircaseArchetypeRules.Count>ProceduralArchetypes.ProfileCount)
                throw new InvalidDataException("Invalid staircase archetype rules.");
            var stairProfiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in StaircaseArchetypeRules)
                if(rule==null || string.IsNullOrWhiteSpace(rule.Archetype) ||
                    !stairProfiles.Add(ProceduralArchetypes.Find(rule.Archetype).Id) || rule.Chance< -1 || rule.Chance>100)
                    throw new InvalidDataException("Invalid or duplicate staircase archetype rule.");
            ValidateActiveDefense(ActiveDefenseMinSentries,ActiveDefenseMaxSentries,ActiveDefenseGeneratorChance,ActiveDefenseClaimChance,ActiveDefenseWeaponId);
            ValidateInteriorSentries(ActiveDefenseInteriorMinSentries,ActiveDefenseInteriorMaxSentries);
            ParseSentryWeapons(ActiveDefenseWeaponPool);
            Range(nameof(ActiveDefenseMaxGenerators),ActiveDefenseMaxGenerators,0,8);
            Range(nameof(ActiveDefenseMaxClaimFlags),ActiveDefenseMaxClaimFlags,0,8);
            Range(nameof(ActiveDefenseIndustrialMinCells),ActiveDefenseIndustrialMinCells,0,100);
            Range(nameof(ActiveDefenseClaimRadius),ActiveDefenseClaimRadius,1,128);
            Range(nameof(ActiveDefenseClaimMargin),ActiveDefenseClaimMargin,0,20);
            Range(nameof(ActiveDefenseSentrySpareMagazines),ActiveDefenseSentrySpareMagazines,0,20);
            Range(nameof(ActiveDefenseSentryReloadSeconds),ActiveDefenseSentryReloadSeconds,1,60);
            Range(nameof(ActiveDefenseGeneratorFuelPercent),ActiveDefenseGeneratorFuelPercent,0,100);
            Range(nameof(ActiveDefenseGeneratorFuelDelaySeconds),ActiveDefenseGeneratorFuelDelaySeconds,1,15);
            Range(nameof(ActiveDefenseGeneratorPowerDelaySeconds),ActiveDefenseGeneratorPowerDelaySeconds,1,15);
            Range(nameof(ActiveDefenseGeneratorSyncDelaySeconds),ActiveDefenseGeneratorSyncDelaySeconds,0,15);
            Range(nameof(ActiveDefenseSentryChance),ActiveDefenseSentryChance,0,100);
            if(ActiveDefenseArchetypeRules==null || ActiveDefenseArchetypeRules.Count>ProceduralArchetypes.ProfileCount)
                throw new InvalidDataException("Invalid active defense archetype rules.");
            var defenseIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in ActiveDefenseArchetypeRules)
            {
                if(rule==null || string.IsNullOrWhiteSpace(rule.Archetype) || !defenseIds.Add(ProceduralArchetypes.Find(rule.Archetype).Id) ||
                    rule.MinSentries< -1 || rule.SentryChance< -1 || rule.MaxSentries< -1 || rule.InteriorMinSentries< -1 || rule.InteriorMaxSentries< -1 || rule.GeneratorChance< -1 || rule.GeneratorFuelPercent< -1 || rule.GeneratorAutoStart< -1 || rule.GeneratorAutoStart>1 || rule.ClaimChance< -1 || rule.WeaponId< -1 || rule.MaxGenerators< -1 || rule.MaxClaimFlags< -1 || rule.IndustrialMinCells< -1 || rule.SentryAutoReload< -1 || rule.SentryAutoReload>1 || rule.SentrySpareMagazines< -1 || rule.SentryReloadSeconds< -1)
                    throw new InvalidDataException("Invalid or duplicate active defense rule.");
                ValidateActiveDefense(Pick(rule.MinSentries,ActiveDefenseMinSentries),Pick(rule.MaxSentries,ActiveDefenseMaxSentries),
                    Pick(rule.GeneratorChance,ActiveDefenseGeneratorChance),Pick(rule.ClaimChance,ActiveDefenseClaimChance),Pick(rule.WeaponId,ActiveDefenseWeaponId));
                ValidateInteriorSentries(Pick(rule.InteriorMinSentries,ActiveDefenseInteriorMinSentries),Pick(rule.InteriorMaxSentries,ActiveDefenseInteriorMaxSentries));
                ParseSentryWeapons(rule.WeaponPool);
                Range(nameof(rule.MaxGenerators),Pick(rule.MaxGenerators,ActiveDefenseMaxGenerators),0,8);
                Range(nameof(rule.MaxClaimFlags),Pick(rule.MaxClaimFlags,ActiveDefenseMaxClaimFlags),0,8);
                Range(nameof(rule.IndustrialMinCells),Pick(rule.IndustrialMinCells,ActiveDefenseIndustrialMinCells),0,100);
                Range(nameof(rule.SentrySpareMagazines),Pick(rule.SentrySpareMagazines,ActiveDefenseSentrySpareMagazines),0,20);
                Range(nameof(rule.SentryReloadSeconds),Pick(rule.SentryReloadSeconds,ActiveDefenseSentryReloadSeconds),1,60);
                Range(nameof(rule.GeneratorFuelPercent),Pick(rule.GeneratorFuelPercent,ActiveDefenseGeneratorFuelPercent),0,100);
                Range(nameof(rule.SentryChance),Pick(rule.SentryChance,ActiveDefenseSentryChance),0,100);
            }
            ValidatePerimeterRange(PerimeterMinPieces,PerimeterMaxPieces);
            PerimeterDefenseManager.ParseTypes(PerimeterTypes);
            Range(nameof(PerimeterMinSpacing),PerimeterMinSpacing,3f,10f);
            Range(nameof(PerimeterRingSpacing),PerimeterRingSpacing,.75f,5f);
            Range(nameof(PerimeterGroundOffset),PerimeterGroundOffset,-.5f,.5f);
            Range(nameof(PerimeterEntranceClearance),PerimeterEntranceClearance,3f,10f);
            Range(nameof(PerimeterGroundTolerance),PerimeterGroundTolerance,.1f,.5f);
            if(PerimeterArchetypeRules==null || PerimeterArchetypeRules.Count>ProceduralArchetypes.ProfileCount)
                throw new InvalidDataException("Invalid perimeter archetype rules.");
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in PerimeterArchetypeRules)
            {
                if(rule==null || string.IsNullOrWhiteSpace(rule.Archetype) || !ids.Add(ProceduralArchetypes.Find(rule.Archetype).Id))
                    throw new InvalidDataException("Invalid or duplicate perimeter archetype rule.");
                if(rule.MinPieces< -1 || rule.MaxPieces< -1 || rule.FullRing< -1 || rule.FullRing>1 || rule.EntranceGate< -1 || rule.EntranceGate>1 || rule.Types==null)
                    throw new InvalidDataException("Invalid perimeter rule override.");
                ValidatePerimeterRange(rule.MinPieces==-1?PerimeterMinPieces:rule.MinPieces,
                    rule.MaxPieces==-1?PerimeterMaxPieces:rule.MaxPieces);
                if(rule.Types.Length>0)PerimeterDefenseManager.ParseTypes(rule.Types);
            }
            Range(nameof(MaxGroundSpread), MaxGroundSpread, 0f, 5f);
            Range(nameof(MaxSlopeDegrees), MaxSlopeDegrees, 1f, 35f);
            Range(nameof(MaxBelowFloor), MaxBelowFloor, 0f, 3f);
            Range(nameof(DefaultFloorLift), DefaultFloorLift, 0f, TerrainManager.MaxLift);
            Range(nameof(MaxSearchAttempts), MaxSearchAttempts, 1, 80);
            Range(nameof(MaxTerrainProbes), MaxTerrainProbes, 32, 2048);
            Range(nameof(AdaptiveOuterMaxSlope),AdaptiveOuterMaxSlope,1f,35f);
            Range(nameof(PerimeterMaxGroundDelta),PerimeterMaxGroundDelta,.35f,3f);
            Range(nameof(PerimeterMaxStep),PerimeterMaxStep,.1f,.5f);
            ValidateMapRules();
            Range(nameof(SearchBudgetMilliseconds), SearchBudgetMilliseconds, 20, 250);
            Range(nameof(MinRaidDistance), MinRaidDistance, 0f, 2000f);
            Range(nameof(MinPlayerDistance), MinPlayerDistance, 0f, 1000f);
            Range(nameof(MinZombieSpawnDistance), MinZombieSpawnDistance, 25f, 500f);
            Range(nameof(MinZombieNavigationDistance), MinZombieNavigationDistance, 25f, 500f);
            Range(nameof(MapEdgeBuffer), MapEdgeBuffer, 0f, 1000f);
            Range(nameof(SearchHalfExtent), SearchHalfExtent, 0f, 16000f);
            Range(nameof(SearchCenterX), SearchCenterX, -16000f, 16000f);
            Range(nameof(SearchCenterZ), SearchCenterZ, -16000f, 16000f);
            if (SearchHalfExtent == 0f && (SearchCenterX != 0f || SearchCenterZ != 0f))
                throw new InvalidDataException("Custom search center requires SearchHalfExtent.");
        }

        internal HashSet<ushort> StairIds()
        {
            var ids=new HashSet<ushort>();
            if(string.IsNullOrWhiteSpace(StaircaseItemIds) || StaircaseItemIds.Length>256)
                throw new InvalidDataException("StaircaseItemIds must list allowed roof-type staircase item IDs.");
            foreach(string value in StaircaseItemIds.Split(','))
            {
                ushort id;
                if(!ushort.TryParse(value.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out id) ||
                    id==0 || !ids.Add(id) || ids.Count>32)
                    throw new InvalidDataException("StaircaseItemIds needs 1-32 unique positive item IDs.");
            }
            return ids;
        }
        // No mutation of the loaded XML object. Map rules apply only to
        // their exact map name; defaults remain available across map changes.
        internal RaidSettings ForMap(string map)
        {
            var rule=MapTerrainRules.Find(r=>string.Equals(r.Map,map,StringComparison.OrdinalIgnoreCase));
            if(rule==null)return this;
            var effective=(RaidSettings)MemberwiseClone();
            if(rule.MaxTerrainProbes!=-1)effective.MaxTerrainProbes=rule.MaxTerrainProbes;
            if(rule.MaxSearchAttempts!=-1)effective.MaxSearchAttempts=rule.MaxSearchAttempts;
            if(rule.SearchBudgetMilliseconds!=-1)effective.SearchBudgetMilliseconds=rule.SearchBudgetMilliseconds;
            if(rule.MaxGroundSpread!=-1)effective.MaxGroundSpread=rule.MaxGroundSpread;
            if(rule.MaxSlopeDegrees!=-1)effective.MaxSlopeDegrees=rule.MaxSlopeDegrees;
            if(rule.AdaptiveTerrain!=-1)effective.AdaptiveTerrainEnabled=rule.AdaptiveTerrain==1;
            if(rule.PerimeterGroundDelta!=-1)effective.PerimeterMaxGroundDelta=rule.PerimeterGroundDelta;
            if(rule.PerimeterMaxStep!=-1)effective.PerimeterMaxStep=rule.PerimeterMaxStep;
            if(rule.MinZombieNavigationDistance!=-1)effective.MinZombieNavigationDistance=rule.MinZombieNavigationDistance;
            if(rule.MinZombieSpawnDistance!=-1)effective.MinZombieSpawnDistance=rule.MinZombieSpawnDistance;
            if(rule.MapEdgeBuffer!=-1)effective.MapEdgeBuffer=rule.MapEdgeBuffer;
            if(rule.OverrideSearchArea)
            {
                effective.SearchHalfExtent=rule.SearchHalfExtent;
                effective.SearchCenterX=rule.SearchCenterX;effective.SearchCenterZ=rule.SearchCenterZ;
            }
            return effective;
        }
        private void ValidateMapRules()
        {
            if(MapTerrainRules==null || MapTerrainRules.Count>32)throw new InvalidDataException("Invalid MapTerrainRules.");
            var maps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var rule in MapTerrainRules)
            {
                if(rule==null || string.IsNullOrWhiteSpace(rule.Map) || rule.Map.Length>128 ||
                    rule.Map!=rule.Map.Trim() || !maps.Add(rule.Map))
                    throw new InvalidDataException("MapTerrainRules need unique exact map names.");
                if(rule.MaxTerrainProbes!=-1)Range("Map MaxTerrainProbes",rule.MaxTerrainProbes,32,2048);
                if(rule.MaxSearchAttempts!=-1)Range("Map MaxSearchAttempts",rule.MaxSearchAttempts,1,80);
                if(rule.SearchBudgetMilliseconds!=-1)Range("Map SearchBudgetMilliseconds",rule.SearchBudgetMilliseconds,20,250);
                if(rule.MaxGroundSpread!=-1)Range("Map MaxGroundSpread",rule.MaxGroundSpread,0,5);
                if(rule.MaxSlopeDegrees!=-1)Range("Map MaxSlopeDegrees",rule.MaxSlopeDegrees,1,35);
                Range("Map AdaptiveTerrain",rule.AdaptiveTerrain,-1,1);
                if(rule.PerimeterGroundDelta!=-1)Range("Map PerimeterGroundDelta",rule.PerimeterGroundDelta,.35f,3);
                if(rule.PerimeterMaxStep!=-1)Range("Map PerimeterMaxStep",rule.PerimeterMaxStep,.1f,.5f);
                if(rule.MinZombieNavigationDistance!=-1)Range("Map MinZombieNavigationDistance",rule.MinZombieNavigationDistance,25f,500f);
                if(rule.MinZombieSpawnDistance!=-1)Range("Map MinZombieSpawnDistance",rule.MinZombieSpawnDistance,25f,500f);
                if(rule.MapEdgeBuffer!=-1)Range("Map MapEdgeBuffer",rule.MapEdgeBuffer,0f,1000f);
                if(rule.OverrideSearchArea)
                {
                    Range("Map SearchHalfExtent",rule.SearchHalfExtent,1,16000);
                    Range("Map SearchCenterX",rule.SearchCenterX,-16000,16000);
                    Range("Map SearchCenterZ",rule.SearchCenterZ,-16000,16000);
                }
            }
        }

        internal int StairChanceFor(ProceduralArchetypes.Profile profile)
        {
            var r=StaircaseArchetypeRules.Find(x=>string.Equals(x.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase));
            return r==null || r.Chance<0?StaircaseChance:r.Chance;
        }

        private static int Pick(int value,int fallback){return value==-1?fallback:value;}
        private static void ValidateActiveDefense(int min,int max,int generator,int claim,int weapon)
        {
            if(min<0 || max>8 || min>max || generator<0 || generator>100 || claim<0 || claim>100 || weapon<0 || weapon>65535)
                throw new InvalidDataException("Active defenses: sentries 0-8, min<=max; chances 0-100; weapon ID 0-65535.");
        }
        private static void ValidateInteriorSentries(int min,int max)
        {
            if(min<0 || max>8 || min>max)
                throw new InvalidDataException("Interior sentries: 0-8 additional sentries, min <= max.");
        }
        internal static List<ushort> ParseSentryWeapons(string input)
        {
            var result=new List<ushort>();
            if(input==null || input.Length>256)throw new InvalidDataException("Invalid sentry weapon pool.");
            if(string.IsNullOrWhiteSpace(input))return result;
            var seen=new HashSet<ushort>();
            foreach(string part in input.Split(','))
            {
                ushort id;
                if(!ushort.TryParse(part.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out id) ||
                    id==0 || !seen.Add(id) || result.Count>=32)
                    throw new InvalidDataException("Sentry weapon pool needs 1-32 unique positive item IDs (1-65535), comma separated.");
                result.Add(id);
            }
            return result;
        }
        internal ActiveDefenseArchetypeRule ActiveDefenseFor(ProceduralArchetypes.Profile profile)
        {
            var rule=ActiveDefenseArchetypeRules.Find(r=>string.Equals(r.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase))??new ActiveDefenseArchetypeRule();
            return new ActiveDefenseArchetypeRule{
                Archetype=profile.Id,SentryChance=Pick(rule.SentryChance,ActiveDefenseSentryChance),
                MinSentries=Pick(rule.MinSentries,ActiveDefenseMinSentries),MaxSentries=Pick(rule.MaxSentries,ActiveDefenseMaxSentries),
                InteriorMinSentries=Pick(rule.InteriorMinSentries,ActiveDefenseInteriorMinSentries),
                InteriorMaxSentries=Pick(rule.InteriorMaxSentries,ActiveDefenseInteriorMaxSentries),
                GeneratorChance=Pick(rule.GeneratorChance,ActiveDefenseGeneratorChance),
                GeneratorFuelPercent=Pick(rule.GeneratorFuelPercent,ActiveDefenseGeneratorFuelPercent),
                GeneratorAutoStart=Pick(rule.GeneratorAutoStart,ActiveDefenseGeneratorAutoStart?1:0),ClaimChance=Pick(rule.ClaimChance,ActiveDefenseClaimChance),
                MaxGenerators=Pick(rule.MaxGenerators,ActiveDefenseMaxGenerators),
                MaxClaimFlags=Pick(rule.MaxClaimFlags,ActiveDefenseMaxClaimFlags),
                IndustrialMinCells=Pick(rule.IndustrialMinCells,ActiveDefenseIndustrialMinCells),
                SentryAutoReload=Pick(rule.SentryAutoReload,ActiveDefenseSentryAutoReload?1:0),
                SentrySpareMagazines=Pick(rule.SentrySpareMagazines,ActiveDefenseSentrySpareMagazines),
                SentryReloadSeconds=Pick(rule.SentryReloadSeconds,ActiveDefenseSentryReloadSeconds),
                WeaponId=Pick(rule.WeaponId,ActiveDefenseWeaponId),
                WeaponPool=!string.IsNullOrWhiteSpace(rule.WeaponPool)?rule.WeaponPool:
                    rule.WeaponId>=0?"":ActiveDefenseWeaponPool};
        }
        private static void ValidatePerimeterRange(int min,int max)
        {
            if(min<0 || max>12 || min>max)
                throw new InvalidDataException("Invalid perimeter piece range (0-12, min <= max).");
        }

        internal void PerimeterFor(ProceduralArchetypes.Profile profile,out int min,out int max,out string types,out bool fullRing)
        {
            min=PerimeterMinPieces;max=PerimeterMaxPieces;types=PerimeterTypes;fullRing=PerimeterFullRing;
            foreach(var rule in PerimeterArchetypeRules)
                if(string.Equals(rule.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase))
                {
                    if(rule.MinPieces>=0)min=rule.MinPieces;
                    if(rule.MaxPieces>=0)max=rule.MaxPieces;
                    if(rule.Types.Length>0)types=rule.Types;
                    if(rule.FullRing>=0)fullRing=rule.FullRing==1;
                    break;
                }
        }

        internal bool PerimeterGateFor(ProceduralArchetypes.Profile profile)
        {
            foreach(var rule in PerimeterArchetypeRules)
                if(string.Equals(rule.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase) && rule.EntranceGate>=0)
                    return rule.EntranceGate==1;
            return PerimeterEntranceGate;
        }
        internal void SkyStorageRange(int stories,out int min,out int max)
        {
            if(stories<=3){min=SkybaseStorageSmallMin;max=SkybaseStorageSmallMax;}
            else if(stories<=6){min=SkybaseStorageMediumMin;max=SkybaseStorageMediumMax;}
            else {min=SkybaseStorageLargeMin;max=SkybaseStorageLargeMax;}
        }
        internal HashSet<string> UnderwaterRoomRoles()
        {
            var roles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(UnderwaterSpecializedRoomRoles==null || UnderwaterSpecializedRoomRoles.Length>100)
                throw new InvalidDataException("Invalid UnderwaterSpecializedRoomRoles.");
            foreach(string token in UnderwaterSpecializedRoomRoles.Split(','))
            {
                string role=token.Trim().ToLowerInvariant();
                if(role.Length==0)continue;
                if((role!="treasure" && role!="armory" && role!="bedroom" && role!="supply" &&
                    role!="workshop" && role!="lounge" && role!="decoy") || !roles.Add(role))
                    throw new InvalidDataException("Unique underwater room roles required.");
            }
            return roles;
        }
        internal HashSet<string> DensityRoles()
        {
            var roles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(DensityExtraRoomRoles==null || DensityExtraRoomRoles.Length>64)
                throw new InvalidDataException("Invalid DensityExtraRoomRoles.");
            foreach(string token in DensityExtraRoomRoles.Split(','))
            {
                string role=token.Trim().ToLowerInvariant();
                if(role.Length==0)continue;
                if((role!="supply" && role!="workshop" && role!="lounge" && role!="decoy") || !roles.Add(role))
                    throw new InvalidDataException("DensityExtraRoomRoles: unique supply, workshop, lounge, decoy.");
            }
            return roles;
        }
        internal bool GroundRoomExpansionApplies(ProceduralLayout.Plan core,MultiLevelLayout tower)
        {
            return GroundRoomExpansionEnabled && tower!=null && !core.Archetype.IsSkybase &&
                !core.Archetype.IsUnderwater && (core.Count>=6 || tower.Stories>=3);
        }
        internal int GroundRoomLimit(int cells)
        {
            if(cells<=12)return GroundSmallMaxFurnishedRooms;
            if(cells<=40)return GroundMediumMaxFurnishedRooms;
            if(cells<=100)return GroundLargeMaxFurnishedRooms;
            return GroundMegaMaxFurnishedRooms;
        }
        internal int DensityRange(int cells,out int min,out int max)
        {
            int rooms;
            if(cells<=12){min=DensityStorageSmallMin;max=DensityStorageSmallMax;rooms=3;}
            else if(cells<=40){min=DensityStorageMediumMin;max=DensityStorageMediumMax;rooms=6;}
            else if(cells<=100){min=DensityStorageLargeMin;max=DensityStorageLargeMax;rooms=15;}
            else {min=DensityStorageMegaMin;max=DensityStorageMegaMax;rooms=30;}
            return Math.Min(DensityMaxFurnishedRooms,rooms);
        }
        private static void ValidateDensityRange(string tier,int min,int max)
        {
            if(min<1 || max<min || max>80)
                throw new InvalidDataException("Density "+tier+" storage range must be 1-80, min <= max.");
        }
        private static void ValidateSkyStorageRange(string tier,int min,int max)
        {
            if(min<1 || max<min || max>40)
                throw new InvalidDataException("Skybase "+tier+" storage range must be 1-40, min <= max.");
        }
        private static void Range(string name, float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                throw new InvalidDataException("Invalid setting: " + name + " (allowed " + min + " to " + max + ").");
        }
    }

    internal static class RaidSettingsManager
    {
        private static RaidSettings current;
        private static string loadedPath;
        private static RaidSettings effective;
        private static string effectiveMap;

        public static string SettingsPath
        {
            get
            {
                return Path.GetFullPath(Path.Combine(
                    RaidableBasesPlugin.Instance.TemplatesDirectory, "..", "RaidSettings.xml"));
            }
        }

        public static RaidSettings Get()
        {
            if (current == null || loadedPath != SettingsPath || !File.Exists(SettingsPath))
                return Reload();
            string map=SDG.Unturned.Provider.map??"";
            if(effective==null || !string.Equals(effectiveMap,map,StringComparison.OrdinalIgnoreCase))
            {
                effective=current.ForMap(map);effectiveMap=map;
            }
            return effective;
        }

        public static RaidSettings Reload()
        {
            string path = SettingsPath;
            RaidSettings next=RaidXmlRecovery.Load(path,()=>new RaidSettings(),x=>x.Validate(),65536);
            // A failed reload leaves the last valid settings untouched.
            current = next;
            loadedPath = path;
            effectiveMap=SDG.Unturned.Provider.map??"";
            effective=current.ForMap(effectiveMap);
            PveCompatibilityManager.ApplySettings(effective);
            return effective;
        }
    }
}
