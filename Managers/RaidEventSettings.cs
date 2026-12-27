using System;
using System.IO;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;

namespace RaidableBases.Managers
{
    // -1 means inherit the global procedural setting. Weight 0 disables
    // this archetype in automatic events, not in manual spawn commands.
    public sealed class ProceduralArchetypeRule
    {
        public string Archetype;
        public int Weight = 1;
        public int MinCells = -1;
        public int MaxCells = -1;
        public int MinStories = -1;
        public int MaxStories = -1;
        public int MaxHoneycomb = -1;
        public int MaxExtraDoors = -1;
        public int MaxSetback = -1;
        // -1 inherits; -2 requests full compatible ground perimeter.
        public int MaxTriangles = -1;
        // -1 inherits, 0 ground only, 1 stack through supported stories.
        public int StackedTriangles = -1;
        // -1 inherits; -2 covers the complete top-floor perimeter.
        public int MaxRamparts = -1;
    }

    public sealed class RaidEventSettings
    {
        // Opt in after the upgrade on a test server.
        public bool Enabled = false;
        public int SpawnIntervalMinutes = 30;
        // Retry a failed site search, not an incomplete spawn or invalid config.
        public bool SiteRetryEnabled = true;
        public int SiteRetryDelaySeconds = 10;
        public int SiteRetryMaxDelaySeconds = 60;
        // 0 = unlimited retries; positive values count additional attempts.
        public int MaxSiteRetries = 0;
        public int LifetimeMinutes = 90;
        public int MaxActiveBases = 3;
        public int MinOnlinePlayers = 1;
        public float ExpiryPlayerClearance = 75f;
        public bool AnnounceEvents = true;
        // Blank selects from all saved templates; otherwise a comma-separated allowlist.
        public string TemplateNames = "";

        // Existing XML without these fields keeps the saved-template-only behavior.
        public int ProceduralChancePercent = 0;
        public bool RareBlacksiteEnabled = false;
        public int RareBlacksiteChancePerTenThousand = 25;
        // Separate rare slots, not normal procedural weights or saved templates.
        public bool SkybaseEventsEnabled = false;
        public int SkybaseEventChancePerTenThousand = 300;
        public int SkybaseEventMaxActive = 1;
        public int SkybaseEventMinCells = 4;
        public int SkybaseEventMaxCells = 9;
        public int SkybaseEventMinStories = 2;
        public int SkybaseEventMaxStories = 4;
        public bool UnderwaterEventsEnabled = false;
        public int UnderwaterEventChancePerTenThousand = 500;
        public int UnderwaterEventMaxActive = 1;
        public string UnderwaterEventTypes = "underwater,underwater-bunker,underwater-lab,underwater-vault,underwater-compound,underwater-fortress";
        public int UnderwaterEventMaxCells = 12;
        public int UnderwaterEventMinStories = 1;
        public int UnderwaterEventMaxStories = 2;
        public string ProceduralTypes = "hideout";
        public int ProceduralMinCells = 2;
        public int ProceduralMaxCells = 12;
        public int ProceduralMinStories = 1;
        public int ProceduralMaxStories = 1;
        public int ProceduralMaxHoneycomb = 0;
        public int ProceduralMaxExtraDoors = 0;
        public int ProceduralMaxSetback = 0;
        // -2 full; 0 off; 1-34 random numerical maximum.
        public int ProceduralMaxTriangles = 0;
        public bool ProceduralStackedTriangles = false;
        // -2 covers all exposed top-floor edges; 0 disables; 1-34 is a random maximum.
        public int ProceduralMaxRamparts = 0;
        public bool ProceduralFallbackOnBuildFailure = true;
        // One smaller candidate in the same rolled archetype, within the
        // same total placement budget. Never applies to saved templates.
        public bool ProceduralFallbackOnSiteFailure = false;
        public List<ProceduralArchetypeRule> ProceduralArchetypeRules = new List<ProceduralArchetypeRule>();

        internal sealed class Options
        {
            public int Weight, MinCells, MaxCells, MinStories, MaxStories;
            public int MaxHoneycomb, MaxExtraDoors, MaxSetback, MaxTriangles, MaxRamparts;
            public bool StackedTriangles;
        }

        internal Options For(ProceduralArchetypes.Profile profile)
        {
            var r=ProceduralArchetypeRules.Find(x=>string.Equals(x.Archetype,profile.Id,StringComparison.OrdinalIgnoreCase))
                ?? new ProceduralArchetypeRule();
            return new Options {
                Weight=r.Weight,
                MinCells=Math.Max(profile.MinCells, Pick(r.MinCells,ProceduralMinCells)),
                MaxCells=Math.Min(profile.MaxCells, Pick(r.MaxCells,ProceduralMaxCells)),
                MinStories=Pick(r.MinStories,ProceduralMinStories),MaxStories=Pick(r.MaxStories,ProceduralMaxStories),
                MaxHoneycomb=Pick(r.MaxHoneycomb,ProceduralMaxHoneycomb),MaxExtraDoors=Pick(r.MaxExtraDoors,ProceduralMaxExtraDoors),
                MaxSetback=Pick(r.MaxSetback,ProceduralMaxSetback),MaxTriangles=Pick(r.MaxTriangles,ProceduralMaxTriangles),
                MaxRamparts=Pick(r.MaxRamparts,ProceduralMaxRamparts),
                StackedTriangles=Pick(r.StackedTriangles,ProceduralStackedTriangles?1:0)==1
            };
        }

        private static int Pick(int value,int fallback){return value==-1?fallback:value;}
        private static bool Optional(int value,int min,int max){return value==-1 || (value>=min && value<=max);}
        private static bool ValidTriangles(int value)
        {
            return value==MultiLevelLayout.FullTriangles || (value>=0 && value<=MultiLevelLayout.TriangleLimit);
        }
        private static bool ValidRamparts(int value)
        {
            return value==MultiLevelLayout.FullRamparts || (value>=0 && value<=MultiLevelLayout.RampartLimit);
        }


        internal void Validate()
        {
            Check(SpawnIntervalMinutes >= 1 && SpawnIntervalMinutes <= 1440, "SpawnIntervalMinutes (1-1440)");
            Check(SiteRetryDelaySeconds >= 10 && SiteRetryDelaySeconds <= 300, "SiteRetryDelaySeconds (10-300)");
            Check(SiteRetryMaxDelaySeconds >= SiteRetryDelaySeconds && SiteRetryMaxDelaySeconds <= 300, "SiteRetryMaxDelaySeconds (delay-300)");
            Check(MaxSiteRetries >= 0 && MaxSiteRetries <= 1000, "MaxSiteRetries (0-1000; 0 unlimited)");
            Check(LifetimeMinutes >= 0 && LifetimeMinutes <= 10080, "LifetimeMinutes (0-10080)");
            Check(MaxActiveBases >= 1 && MaxActiveBases <= 20, "MaxActiveBases (1-20)");
            Check(MinOnlinePlayers >= 0 && MinOnlinePlayers <= 250, "MinOnlinePlayers (0-250)");
            Check(!float.IsNaN(ExpiryPlayerClearance) && !float.IsInfinity(ExpiryPlayerClearance)
                && ExpiryPlayerClearance >= 10f && ExpiryPlayerClearance <= 500f, "ExpiryPlayerClearance (10-500)");
            Check(TemplateNames != null && TemplateNames.Length <= 4096, "TemplateNames");
            Check(RareBlacksiteChancePerTenThousand>=0 && RareBlacksiteChancePerTenThousand<=10000,"RareBlacksiteChancePerTenThousand (0-10000)");
            Check(SkybaseEventChancePerTenThousand>=0 && SkybaseEventChancePerTenThousand<=10000 &&
                UnderwaterEventChancePerTenThousand>=0 && UnderwaterEventChancePerTenThousand<=10000 &&
                (SkybaseEventsEnabled?SkybaseEventChancePerTenThousand:0)+(UnderwaterEventsEnabled?UnderwaterEventChancePerTenThousand:0)<=10000,
                "Skybase/underwater chances (0-10000; sum <=10000)");
            Check(SkybaseEventMaxActive>=1 && SkybaseEventMaxActive<=20 &&
                UnderwaterEventMaxActive>=1 && UnderwaterEventMaxActive<=20,"Special family active caps (1-20)");
            Check(SkybaseEventMinCells>=2 && SkybaseEventMinCells<=SkybaseEventMaxCells &&
                SkybaseEventMaxCells<=ProceduralLayout.SkyMaxCells,"Skybase event cells (2-25)");
            Check(SkybaseEventMinStories>=1 && SkybaseEventMinStories<=SkybaseEventMaxStories &&
                SkybaseEventMaxStories<=MultiLevelLayout.MaxStories,"Skybase event stories (1-10)");
            Check(UnderwaterEventMaxCells>=2 && UnderwaterEventMaxCells<=16 &&
                UnderwaterEventMinStories>=1 && UnderwaterEventMinStories<=UnderwaterEventMaxStories &&
                UnderwaterEventMaxStories<=4,"Underwater event cells (2-16) and stories (1-4)");
            Check(UnderwaterEventTypes!=null && UnderwaterEventTypes.Length<=256,"UnderwaterEventTypes");
            var wetTypes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string id in UnderwaterEventTypes.Split(','))
            {
                if(string.IsNullOrWhiteSpace(id))continue;
                var wet=ProceduralArchetypes.Find(id.Trim());
                Check(wet.IsUnderwater && !wet.IsBlacksite && wetTypes.Add(wet.Id),"UnderwaterEventTypes: unique underwater archetypes");
            }
            Check(!UnderwaterEventsEnabled || wetTypes.Count>0,"UnderwaterEventTypes: select at least one underwater archetype");
            Check(ProceduralChancePercent >= 0 && ProceduralChancePercent <= 100, "ProceduralChancePercent (0-100)");
            Check(ProceduralTypes != null && ProceduralTypes.Length <= 256, "ProceduralTypes");
            Check(ProceduralMinCells >= 2 && ProceduralMaxCells <= 12 && ProceduralMinCells <= ProceduralMaxCells,
                "ProceduralMinCells/ProceduralMaxCells (2-12, min <= max)");
            Check(ProceduralMinStories >= 1 && ProceduralMaxStories <= MultiLevelLayout.MaxStories && ProceduralMinStories <= ProceduralMaxStories,
                "ProceduralMinStories/ProceduralMaxStories (1-"+MultiLevelLayout.MaxStories+", min <= max)");
            Check(ProceduralMaxHoneycomb >= 0 && ProceduralMaxHoneycomb <= 4, "ProceduralMaxHoneycomb (0-4)");
            Check(ProceduralMaxExtraDoors >= 0 && ProceduralMaxExtraDoors <= 6, "ProceduralMaxExtraDoors (0-6)");
            Check(ProceduralMaxSetback>=0 && ProceduralMaxSetback<=4,"ProceduralMaxSetback (0-4)");
            Check(ValidTriangles(ProceduralMaxTriangles),"ProceduralMaxTriangles (0-34 or -2 for full)");
            Check(ValidRamparts(ProceduralMaxRamparts),"ProceduralMaxRamparts (0-34 or -2 for full)");
            Check(ProceduralArchetypeRules!=null && ProceduralArchetypeRules.Count<=ProceduralArchetypes.ProfileCount,"Too many ProceduralArchetypeRules");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var r in ProceduralArchetypeRules)
            {
                Check(r!=null && !string.IsNullOrWhiteSpace(r.Archetype) && seen.Add(r.Archetype), "Unique archetype rule");
                var profile=ProceduralArchetypes.Find(r.Archetype);
                Check(r.Weight>=0 && r.Weight<=10000,profile.Id+" Weight (0-10000)");
                Check(Optional(r.MinCells,2,12) && Optional(r.MaxCells,2,12) &&
                    Pick(r.MinCells,ProceduralMinCells)<=Pick(r.MaxCells,ProceduralMaxCells),profile.Id+" cell range (2-12 or -1)");
                Check(Optional(r.MinStories,1,MultiLevelLayout.MaxStories) && Optional(r.MaxStories,1,MultiLevelLayout.MaxStories) &&
                    Pick(r.MinStories,ProceduralMinStories)<=Pick(r.MaxStories,ProceduralMaxStories),profile.Id+" story range (1-"+MultiLevelLayout.MaxStories+" or -1)");
                Check(Optional(r.StackedTriangles,0,1),profile.Id+" StackedTriangles (-1 inherit, 0 off, 1 on)");
                Check(Optional(r.MaxHoneycomb,0,4) && Optional(r.MaxExtraDoors,0,6) &&
                    Optional(r.MaxSetback,0,4) && (r.MaxTriangles==-1 || ValidTriangles(r.MaxTriangles)) &&
                    (r.MaxRamparts==-1 || ValidRamparts(r.MaxRamparts)),profile.Id+" defense limits (or -1; triangles/ramparts -2 for full)");
            }
            if (ProceduralChancePercent > 0)
            {
                var profiles = ProceduralEventGenerator.Profiles(this);
                Check(profiles.Count > 0, "ProceduralTypes: no positive-weight archetypes overlap their configured cell ranges");
            }
        }

        private static void Check(bool valid, string field)
        {
            if (!valid) throw new InvalidDataException("Invalid raid event setting: " + field);
        }

        internal static RaidEventSettings Load()
        {
            return RaidXmlRecovery.Load(RaidXmlRecovery.PathFor("RaidEvents.xml"),
                ()=>new RaidEventSettings(),x=>x.Validate(),65536);
        }
    }
}
