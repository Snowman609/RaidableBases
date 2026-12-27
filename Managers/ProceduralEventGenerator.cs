using System;
using System.Collections.Generic;
using System.Globalization;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Generates an in-memory candidate only. No world changes and no registry
    // writes here. All actual placement remains in the existing event scheduler.
    internal static class ProceduralEventGenerator
    {
        private sealed class Counts
        {
            public long Draws,Rejected,SiteRejected,Spawned;
            public string LastRejection="";
        }
        private static readonly Dictionary<string,Counts> counts=new Dictionary<string,Counts>(StringComparer.OrdinalIgnoreCase);
        private static Counts ForCount(string id)
        {
            Counts c;
            if(!counts.TryGetValue(id,out c)){c=new Counts();counts[id]=c;}
            return c;
        }
        private static void Reject(string id,string reason,List<string> errors)
        {
            string message=id+": "+reason;
            errors.Add(message);
            var c=ForCount(id);c.Rejected++;c.LastRejection=reason;
            Rocket.Core.Logging.Logger.Log("RaidableBases procedural candidate rejected: "+message);
        }
        internal static void RecordSiteReject(Candidate c,string reason)
        {
            if(c==null)return;
            var stats=ForCount(c.Plan.Archetype.Id);stats.SiteRejected++;stats.LastRejection=reason;
        }
        internal static void RecordSpawn(Candidate c)
        {if(c!=null)ForCount(c.Plan.Archetype.Id).Spawned++;}

        internal static List<string> Describe(RaidEventSettings config)
        {
            var rows=new List<string>();
            var eligible=Profiles(config);
            int total=0;
            foreach(var profile in eligible)total+=config.For(profile).Weight;
            rows.Add("Blacksite independent new-cycle chance "+(config.RareBlacksiteEnabled?(config.RareBlacksiteChancePerTenThousand/100.0).ToString("0.00",CultureInfo.InvariantCulture)+"%":"off")+" | one active at a time; never rolled on site retries");
            rows.Add("Skybase optional roll "+config.SkybaseEventChancePerTenThousand/100.0+"% | "+(config.SkybaseEventsEnabled?"on":"off")+" | Cap "+config.SkybaseEventMaxActive);
            rows.Add("Underwater optional roll "+config.UnderwaterEventChancePerTenThousand/100.0+"% | "+(config.UnderwaterEventsEnabled?"on":"off")+" | Cap "+config.UnderwaterEventMaxActive);
            foreach(var p in ProceduralArchetypes.All)
                if(p.IsSkybase || p.IsUnderwater)
                {
                    var c=ForCount(p.Id);
                    rows.Add(p.Id+" special: draws "+c.Draws+" | build rejects "+c.Rejected+" | site rejects "+c.SiteRejected+" | spawned "+c.Spawned+
                        (c.LastRejection.Length>0?" | Last: "+c.LastRejection:""));
                }
            rows.Add("Procedural source "+config.ProceduralChancePercent+"% | Fallback "+(config.ProceduralFallbackOnBuildFailure?"on":"off"));
            var displayed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string input in config.ProceduralTypes.Split(','))
            {
                if(string.IsNullOrWhiteSpace(input))continue;
                var p=ProceduralArchetypes.Find(input.Trim());
                if(!displayed.Add(p.Id))continue;
                var o=config.For(p);var c=ForCount(p.Id);
                bool enabled=eligible.Contains(p);
                double chance=enabled && total>0 ? o.Weight*100.0/total : 0;
                rows.Add(p.Id+" | Weight "+o.Weight+" | "+chance.ToString("0.0",CultureInfo.InvariantCulture)+"% first draw"+
                    (enabled?"":" (ineligible)")+" | Cells "+o.MinCells+"-"+o.MaxCells+" | Stories "+o.MinStories+"-"+o.MaxStories);
                rows.Add("  Draws "+c.Draws+" | Build rejects "+c.Rejected+" | Site rejects "+c.SiteRejected+" | Spawned "+c.Spawned);
                if(c.LastRejection.Length>0)rows.Add("  Last rejection: "+c.LastRejection);
            }
            return rows;
        }

        private static int WeightedIndex(List<ProceduralArchetypes.Profile> profiles,RaidEventSettings config)
        {
            int total=0;
            foreach(var p in profiles)total+=config.For(p).Weight;
            int roll=UnityEngine.Random.Range(0,total);
            for(int i=0;i<profiles.Count;i++)
            {
                roll-=config.For(profiles[i]).Weight;
                if(roll<0)return i;
            }
            throw new InvalidOperationException("Invalid procedural weights.");
        }

        internal sealed class Candidate
        {
            public BaseTemplate Template;
            public ProceduralLayout.Plan Plan;
            public int Stories, Honeycomb, ExtraDoors, Triangles, Ramparts;
            public bool LandingPad;
            public string Architecture;
            public string Description
            {
                get
                {
                    return Plan.Archetype.Id + " seed " + Plan.Seed + " core cells/story " +
                        Plan.Count + " stories " + Stories + " honeycomb/story " + Honeycomb +
                        " extra core doors/story " + ExtraDoors + " pieces " + Template.Pieces.Count + " | " + ProceduralStorageManager.Describe(Template) + " | " + PerimeterDefenseManager.Describe(Template) + " | " + ActiveDefenseManager.Describe(Template) + (Architecture==null?"":" | "+Architecture);
                }
            }
        }

        internal static List<ProceduralArchetypes.Profile> Profiles(RaidEventSettings config)
        {
            var result = new List<ProceduralArchetypes.Profile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string input in config.ProceduralTypes.Split(','))
            {
                string id = input.Trim();
                if (id.Length == 0) continue;
                var p = ProceduralArchetypes.Find(id);
                if(p.IsBlacksite)continue; // independent rare roll, never normal weights
                if (!seen.Add(p.Id) || p.IsSkybase || p.IsUnderwater) continue; // special families use dedicated rolls, never ordinary weights
                var options=config.For(p);
                if (options.Weight>0 && options.MinCells<=options.MaxCells)
                    result.Add(p);
            }
            return result;
        }

        internal static bool CanCompact(RaidEventSettings config,Candidate original)
        {
            if(original==null || original.Plan.Archetype.IsBlacksite)return false;
            if(original.Plan.Archetype.IsSkybase || original.Plan.Archetype.IsUnderwater)return false;
            var o=config.For(original.Plan.Archetype);
            return original.Plan.Count>o.MinCells || original.Stories>o.MinStories ||
                original.Honeycomb>0 || original.Triangles!=0 || original.Ramparts!=0;
        }

        internal static Candidate TryCompact(RaidEventSettings config,Candidate original,out string reason)
        {
            reason="Original event is already compact.";
            if(!CanCompact(config,original))return null;
            var profile=original.Plan.Archetype;
            var o=config.For(profile);
            try
            {
                var palette=ProceduralBaseManager.ReadCalibration(profile);
                if(!palette.HasPillars)throw new InvalidOperationException("Compact event needs four calibrated pillars.");
                int seed=UnityEngine.Random.Range(1,int.MaxValue);
                var plan=ProceduralLayout.Generate(o.MinCells,seed,profile);
                int stories=o.MinStories,doors=Math.Min(original.ExtraDoors,o.MaxExtraDoors);
                var candidate=new Candidate{Plan=plan,Stories=stories};
                if(stories==1 && doors==0)candidate.Template=ProceduralBaseManager.Build(palette,plan);
                else
                {
                    var layout=MultiLevelLayout.Generate(plan,stories,0,doors);
                    candidate.Template=MultiLevelBaseManager.Build(layout);
                    candidate.Honeycomb=layout.Buffers.Count;candidate.ExtraDoors=layout.ExtraDoors;
                    candidate.Architecture=layout.Architecture+" | Access: "+layout.VerticalAccessReport+" | Piece budget: "+layout.PieceLimit;
                }
                reason="";
                return candidate;
            }
            catch(InvalidOperationException ex){reason=ex.Message;}
            catch(ArgumentException ex){reason=ex.Message;}
            return null;
        }

        // Dedicated automatic family generation. The ordinary procedural
        // options and weights never coerce a sky or underwater base onto land.
        internal static Candidate TrySpecial(RaidEventSettings config,RaidSettings terrain,bool sky,out string reason)
        {
            reason="";
            try
            {
                var loot=RaidLootSettingsManager.Get();
                if(!loot.Enabled || !loot.ApplyToAutomaticEvents)
                    throw new InvalidOperationException("Special raids need enabled automatic loot.");
                var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
                var profiles=new List<ProceduralArchetypes.Profile>();
                if(sky)
                {
                    if(terrain.SkybaseEnabled && config.SkybaseEventMinCells<=Math.Min(config.SkybaseEventMaxCells,terrain.SkybaseMaxCells) &&
                        config.SkybaseEventMinStories<=Math.Min(config.SkybaseEventMaxStories,terrain.SkybaseMaxStories))
                        profiles.Add(ProceduralArchetypes.Find("skybase"));
                }
                else if(terrain.UnderwaterBaseEnabled)
                    foreach(string id in config.UnderwaterEventTypes.Split(','))
                    {
                        if(string.IsNullOrWhiteSpace(id))continue;
                        var p=ProceduralArchetypes.Find(id.Trim());
                        if(p.IsBlacksite || !p.IsUnderwater || (p.IsSpecializedUnderwater && !terrain.UnderwaterSpecializedEnabled) || config.For(p).Weight<=0)continue;
                        int cellCap=Math.Min(config.UnderwaterEventMaxCells,p.IsSpecializedUnderwater?
                            Math.Min(terrain.UnderwaterSpecializedMaxCells,terrain.UnderwaterSpecializedMaxFootprint):terrain.UnderwaterMaxCells);
                        int storyCap=Math.Min(config.UnderwaterEventMaxStories,p.IsSpecializedUnderwater?
                            terrain.UnderwaterSpecializedMaxStories:terrain.UnderwaterMaxStories);
                        if(p.MinCells<=cellCap && config.UnderwaterEventMinStories<=storyCap)profiles.Add(p);
                    }
                if(profiles.Count==0)throw new InvalidOperationException("No enabled calibrated-family layout range overlaps RaidSettings.");
                // Exactly one family/archetype draw. Bounded geometry retries
                // may change seed/size but do not reroll to a different marine profile.
                var profile=sky?profiles[0]:profiles[WeightedIndex(profiles,config)];
                var stats=ForCount(profile.Id);stats.Draws++;
                int minCells=sky?config.SkybaseEventMinCells:profile.MinCells;
                int maxCells=sky?Math.Min(config.SkybaseEventMaxCells,terrain.SkybaseMaxCells):
                    Math.Min(profile.MaxCells,Math.Min(config.UnderwaterEventMaxCells,profile.IsSpecializedUnderwater?
                        Math.Min(terrain.UnderwaterSpecializedMaxCells,terrain.UnderwaterSpecializedMaxFootprint):terrain.UnderwaterMaxCells));
                int minStories=sky?config.SkybaseEventMinStories:config.UnderwaterEventMinStories;
                int maxStories=sky?Math.Min(config.SkybaseEventMaxStories,terrain.SkybaseMaxStories):
                    Math.Min(config.UnderwaterEventMaxStories,profile.IsSpecializedUnderwater?terrain.UnderwaterSpecializedMaxStories:terrain.UnderwaterMaxStories);
                if(!names.Contains(profile.Calibration)){reason="Missing "+profile.Calibration;stats.Rejected++;stats.LastRejection=reason;return null;}
                if(!names.Contains(profile.Calibration+"_vertical"))
                {
                    if(minStories>1 || (sky && (terrain.SkybaseRoofAccess || terrain.SkybaseLandingPadSize>0)))
                    {reason="Missing "+profile.Calibration+"_vertical";stats.Rejected++;stats.LastRejection=reason;return null;}
                    maxStories=1;
                }
                for(int attempt=0;attempt<4;attempt++)
                {
                    try
                    {
                        int cells=UnityEngine.Random.Range(minCells,maxCells+1);
                        int stories=UnityEngine.Random.Range(minStories,maxStories+1);
                        int seed=UnityEngine.Random.Range(1,int.MaxValue);
                        int doors=sky?Math.Min(3,cells-1):UnderwaterSiteManager.Bulkheads(profile,cells,0,terrain);
                        var plan=ProceduralLayout.Generate(cells,seed,profile);
                        var layout=MultiLevelLayout.Generate(plan,stories,0,doors);
                        if(sky)
                        {
                            SkySiteManager.ValidateLayout(layout,terrain);
                            layout.SkyLandingPadSize=terrain.SkybaseLandingPadSize;
                            layout.SkyRoofAccessExplicit=terrain.SkybaseRoofAccess;
                            layout.SkyAllowRampartRemoval=terrain.SkybaseHelipadAllowRampartRemoval;
                            layout.SkyRoofAccess=terrain.SkybaseRoofAccess || layout.SkyLandingPadSize>0;
                        }
                        else UnderwaterSiteManager.ValidateLayout(layout,terrain);
                        layout.ConfigureAdvanced(0,0,0);
                        var template=MultiLevelBaseManager.Build(layout);
                        return new Candidate{Template=template,Plan=plan,Stories=stories,ExtraDoors=layout.ExtraDoors,
                            LandingPad=layout.SkyLandingPad.Count>0,Architecture=layout.Architecture+" | "+layout.VerticalAccessReport};
                    }
                    catch(InvalidOperationException ex){reason=ex.Message;}
                    catch(ArgumentException ex){reason=ex.Message;}
                }
                stats.Rejected++;stats.LastRejection=reason;
            }
            catch(Exception ex){reason=ex.Message;}
            return null;
        }

        internal static Candidate TryBlacksite(out string reason)
        {
            var profile=ProceduralArchetypes.Find("blacksite");
            reason="";
            try
            {
                if(!RaidSettingsManager.Get().UnderwaterBaseEnabled)throw new InvalidOperationException("Blacksite requires UnderwaterBaseEnabled=true.");
                BlacksiteManager.RequireLoot(true);
                var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
                if(!names.Contains(profile.Calibration))throw new InvalidOperationException("Missing "+profile.Calibration);
                BlacksiteManager.ValidatePalette(ProceduralBaseManager.ReadCalibration(profile));
                if(!names.Contains(profile.Calibration+"_vertical"))
                    throw new InvalidOperationException("Missing "+profile.Calibration+"_vertical");
                // Bound geometry retries; no second site-search budget.
                for(int attempt=0;attempt<4;attempt++)
                {
                    try
                    {
                        int seed=UnityEngine.Random.Range(1,int.MaxValue);
                        var plan=ProceduralLayout.Generate(9,seed,profile);
                        var layout=MultiLevelLayout.Generate(plan,3,2,6);
                        var template=MultiLevelBaseManager.Build(layout);
                        return new Candidate{Template=template,Plan=plan,Stories=3,Honeycomb=2,ExtraDoors=6,
                            Architecture="Classified Blacksite | Locked central middle-floor exclusive vault"};
                    }
                    catch(InvalidOperationException ex){reason=ex.Message;}
                    catch(ArgumentException ex){reason=ex.Message;}
                }
            }
            catch(Exception ex){reason=ex.Message;}
            return null;
        }

        internal static Candidate TryBuild(RaidEventSettings config, out string reason)
        {
            var profiles = Profiles(config);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in TemplateManager.List()) names.Add(name);
            var errors = new List<string>();
            // At most one attempt per enabled archetype (one per registered profile).
            // Failures before placement leave the world and registry untouched.
            while (profiles.Count > 0)
            {
                int index = WeightedIndex(profiles,config);
                var profile = profiles[index];
                profiles.RemoveAt(index);
                if(!config.ProceduralFallbackOnBuildFailure)profiles.Clear();
                var o=config.For(profile);
                ForCount(profile.Id).Draws++;
                Rocket.Core.Logging.Logger.Log("RaidableBases procedural draw: "+profile.Id+" (weight "+o.Weight+")");
                if (!names.Contains(profile.Calibration))
                {
                    Reject(profile.Id,"missing "+profile.Calibration,errors);
                    continue;
                }
                int maxStories = o.MaxStories;
                bool hasVertical = names.Contains(profile.Calibration + "_vertical");
                if (!hasVertical && maxStories > 1)
                {
                    if (o.MinStories > 1)
                    {
                        Reject(profile.Id,"missing "+profile.Calibration+"_vertical",errors);
                        continue;
                    }
                    maxStories = 1;
                    Rocket.Core.Logging.Logger.Log("RaidableBases: " + profile.Id +
                        " has no vertical sample; limiting this event to one story.");
                }
                try
                {
                    var palette = ProceduralBaseManager.ReadCalibration(profile);
                    if (!palette.HasPillars)
                    {
                        Reject(profile.Id,"multi-cell events need four calibrated pillars",errors);
                        continue;
                    }
                    int cells = UnityEngine.Random.Range(o.MinCells,o.MaxCells+1);
                    int seed = UnityEngine.Random.Range(1, int.MaxValue);
                    int stories = UnityEngine.Random.Range(o.MinStories, maxStories + 1);
                    int honey = UnityEngine.Random.Range(0, o.MaxHoneycomb + 1);
                    int doors = UnityEngine.Random.Range(0, o.MaxExtraDoors + 1);
                    int setback=stories>1?UnityEngine.Random.Range(0,o.MaxSetback+1):0;
                    int triangles=0;
                    if(names.Contains(profile.Calibration+"_triangle"))
                        triangles=o.MaxTriangles==MultiLevelLayout.FullTriangles?MultiLevelLayout.FullTriangles:
                            UnityEngine.Random.Range(0,o.MaxTriangles+1);
                    int ramparts=0;
                    if(hasVertical && names.Contains(profile.Calibration+"_rampart"))
                        ramparts=o.MaxRamparts==MultiLevelLayout.FullRamparts?MultiLevelLayout.FullRamparts:
                            UnityEngine.Random.Range(0,o.MaxRamparts+1);
                    var plan = ProceduralLayout.Generate(cells, seed, profile);
                    var candidate = new Candidate { Plan = plan, Stories = stories, Triangles=triangles, Ramparts=ramparts };
                    if (stories == 1 && honey == 0 && doors == 0 && triangles==0 && ramparts==0)
                        candidate.Template = ProceduralBaseManager.Build(palette, plan);
                    else
                    {
                        var layout = MultiLevelLayout.Generate(plan, stories, honey, doors);
                        if(setback>0 || triangles!=0 || ramparts!=0)
                        {
                            layout.ConfigureAdvanced(setback,triangles,ramparts,o.StackedTriangles);
                        }
                        candidate.Template = MultiLevelBaseManager.Build(layout);
                        if(layout.Levels!=null || layout.ImprovedVertical || layout.Stories>1)
                            candidate.Architecture=layout.Architecture+" | Access: "+layout.VerticalAccessReport+" | Piece budget: "+layout.PieceLimit;
                        candidate.Honeycomb = layout.Buffers.Count;
                        candidate.ExtraDoors = layout.ExtraDoors;
                    }
                    reason = "";
                    return candidate;
                }
                catch (InvalidOperationException ex)
                {
                    // Calibration validation or impossible bounded geometry.
                    Reject(profile.Id,ex.Message,errors);
                }
                catch (ArgumentException ex)
                {
                    Reject(profile.Id,ex.Message,errors);
                }
                // IO, unexpected API failures, etc. still pause the scheduler.
            }
            reason = errors.Count == 0 ? "no eligible archetypes" : string.Join("; ", errors.ToArray());
            return null;
        }
    }
}
