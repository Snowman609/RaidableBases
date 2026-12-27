using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using SDG.Framework.Water;
using System.Reflection;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Synchronous, main-thread-only, bounded search. Does not spawn anything.
    internal static class RandomSiteManager
    {
        internal sealed class SearchResult
        {
            public TerrainManager.Placement Site;
            public float Yaw;
            // Attempts are expensive full site validations, not cheap probes.
            public int Attempts, Probes, DryCenters, WetCenters, ProbeLimit, CheckLimit, TimeLimit;
            public string Mode="ground";
            public bool AdaptiveTerrain;
            // Set only when actual site sampling exhausts a bounded search.
            public bool RetryableSiteFailure;
            public long Milliseconds;
            public string Reason, Diagnostics;
            public string ZombieClearance = "not checked";
            public float HalfExtent, Extent, CenterX, CenterZ;
            public readonly Dictionary<string,int> Rejections=new Dictionary<string,int>();
            public readonly Dictionary<string,int> Obstructions=new Dictionary<string,int>();
        }

        private sealed class Clearance
        {
            public Vector3 Center;
            public float Radius;
        }

        // Same padded rotated bounds as TerrainManager.Evaluate. Cheap screen
        // must never authorize spawning; that remains the full terrain check.
        private sealed class Footprint
        {
            public float Yaw, MinX, MaxX, MinZ, MaxZ;
            public Vector3[] ProbeOffsets, CoreProbeOffsets;
        }

        public static SearchResult Find(BaseTemplate template, float? requestedYaw,
            float lift, RaidSettings settings,int? probeBudget=null,int? checkBudget=null,int? timeBudget=null,bool allowSpecial=false,bool landingPad=false)
        {
            SearchResult result = new SearchResult();
            Stopwatch timer = Stopwatch.StartNew();
            int maxProbes=Math.Min(settings.MaxTerrainProbes,probeBudget??settings.MaxTerrainProbes);
            int maxChecks=Math.Min(settings.MaxSearchAttempts,checkBudget??settings.MaxSearchAttempts);
            int maxTime=Math.Min(settings.SearchBudgetMilliseconds,timeBudget??settings.SearchBudgetMilliseconds);
            result.ProbeLimit=maxProbes;result.CheckLimit=maxChecks;result.TimeLimit=maxTime;
            Func<bool> expired = () => timer.ElapsedMilliseconds >= maxTime;
            if(maxProbes<=0 || maxChecks<=0 || maxTime<=0)return Finish(result,timer,"No remaining search budget.");
            if (!Level.isLoaded)
                return Finish(result, timer, "World is not ready.");
            if (template == null || template.Pieces == null ||
                template.Pieces.Count == 0 || template.Pieces.Count > MultiLevelLayout.MaxPieceLimit)
                return Finish(result, timer, "Template must contain 1-" + MultiLevelLayout.MaxPieceLimit + " pieces.");

            bool sky=ProceduralArchetypes.IsSkybaseName(template.Name);
            bool wet=ProceduralArchetypes.IsUnderwaterName(template.Name);
            result.Mode=sky?"sky":wet?"underwater":"ground";
            if((sky || wet) && !allowSpecial)
                return Finish(result,timer,"Special base requires a generated arch or special event search.");
            if(sky && !settings.SkybaseEnabled)return Finish(result,timer,"Skybase generation disabled.");
            if(wet && (!settings.UnderwaterBaseEnabled ||
                (ProceduralArchetypes.IsSpecializedUnderwaterName(template.Name) && !settings.UnderwaterSpecializedEnabled)))
                return Finish(result,timer,"Underwater generation disabled.");

            if(requestedYaw.HasValue && !Finite(requestedYaw.Value))
                return Finish(result,timer,"Invalid requested rotation.");
            float radius = 0f;
            float highestPiece=float.MinValue,lowestFloor=float.MaxValue;
            foreach (BasePiece piece in template.Pieces)
            {
                if(expired())return Finish(result,timer,"Search time budget reached.");
                if (piece == null || !Finite(piece.PositionX) || !Finite(piece.PositionY) || !Finite(piece.PositionZ))
                    return Finish(result, timer, "Invalid template position.");
                if(wet)
                {
                    highestPiece=Mathf.Max(highestPiece,piece.PositionY);
                    if(!piece.IsBarricade)
                    {
                        Guid guid;
                        var asset=Guid.TryParse(piece.AssetGuid,out guid)?Assets.find(guid) as ItemStructureAsset:null;
                        if(asset!=null && asset.id==piece.ItemId && (string.Equals(asset.construct.ToString(),"FLOOR",StringComparison.OrdinalIgnoreCase) || string.Equals(asset.construct.ToString(),"FLOOR_POLY",StringComparison.OrdinalIgnoreCase)))
                            lowestFloor=Mathf.Min(lowestFloor,piece.PositionY);
                    }
                }
                radius = Mathf.Max(radius, HorizontalDistance(Vector3.zero,
                    new Vector3(piece.PositionX, 0f, piece.PositionZ)));
            }
            if(wet && lowestFloor==float.MaxValue)return Finish(result,timer,"Template needs at least one floor/foundation.");
            float wetCover=ProceduralArchetypes.IsSpecializedUnderwaterName(template.Name)?
                Mathf.Max(settings.UnderwaterMinRoofCover,settings.UnderwaterSpecializedMinRoofCover):settings.UnderwaterMinRoofCover;
            float wetRoofAboveGround=wet?Mathf.Max(3f,highestPiece-lowestFloor+lift+3f)+wetCover:0f;
            if (!Finite(radius) || radius > 100f)
                return Finish(result, timer, "Template exceeds the offset limit.");
            // Same known generated perimeter exclusion and padding as the
            // full validator. The radius still encloses the ENTIRE footprint.
            float fullPadding;
            var perimeter=PerimeterDefenseManager.AdaptiveGroundPieces(template,settings,out fullPadding);
            if(sky || wet){perimeter=null;fullPadding=3f;}
            result.AdaptiveTerrain=perimeter!=null;
            radius = (radius + fullPadding) * 1.414214f + 2f;
            float halfExtent = settings.SearchHalfExtent;
            if (halfExtent == 0f && !TryMapHalfExtent(out halfExtent))
                return Finish(result, timer, "Map width unavailable. Set SearchHalfExtent in RaidSettings.xml.");
            float extent = halfExtent - settings.MapEdgeBuffer - radius;
            result.HalfExtent=halfExtent;result.Extent=extent;
            result.CenterX=settings.SearchCenterX;result.CenterZ=settings.SearchCenterZ;
            if (!Finite(extent) || extent <= 0f)
                return Finish(result, timer, "Search area too small for the footprint and map-edge buffer.");

            float nativeHalf=0f;
            bool constrainNative=(sky || wet) && TryMapHalfExtent(out nativeHalf);
            var footprints=new List<Footprint>();
            for(int rotation=0;rotation<(requestedYaw.HasValue?1:4);rotation++)
            {
                float yaw=requestedYaw??rotation*90f;
                var q=Quaternion.Euler(0f,yaw,0f);
                var fp=new Footprint{Yaw=yaw,MinX=float.MaxValue,MaxX=float.MinValue,MinZ=float.MaxValue,MaxZ=float.MinValue};
                var core=new Footprint{Yaw=yaw,MinX=float.MaxValue,MaxX=float.MinValue,MinZ=float.MaxValue,MaxZ=float.MinValue};
                foreach(var piece in template.Pieces)
                {
                    if(expired())return Finish(result,timer,"Search time budget reached.");
                    var offset=q*new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                    fp.MinX=Mathf.Min(fp.MinX,offset.x);fp.MaxX=Mathf.Max(fp.MaxX,offset.x);
                    fp.MinZ=Mathf.Min(fp.MinZ,offset.z);fp.MaxZ=Mathf.Max(fp.MaxZ,offset.z);
                    if(perimeter!=null && !perimeter.Contains(piece))
                    {
                        core.MinX=Mathf.Min(core.MinX,offset.x);core.MaxX=Mathf.Max(core.MaxX,offset.x);
                        core.MinZ=Mathf.Min(core.MinZ,offset.z);core.MaxZ=Mathf.Max(core.MaxZ,offset.z);
                    }
                }
                fp.MinX-=fullPadding;fp.MaxX+=fullPadding;fp.MinZ-=fullPadding;fp.MaxZ+=fullPadding;
                if(fp.MaxX-fp.MinX<=66f && fp.MaxZ-fp.MinZ<=66f)
                {
                    fp.ProbeOffsets=BuildProbeOffsets(fp);
                    if(perimeter!=null && core.MinX!=float.MaxValue)
                    {
                        core.MinX-=3f;core.MaxX+=3f;core.MinZ-=3f;core.MaxZ+=3f;
                        fp.CoreProbeOffsets=BuildProbeOffsets(core);
                    }
                    footprints.Add(fp);
                }
            }
            if(footprints.Count==0)return Finish(result,timer,"Template exceeds the 66 m footprint limit at all requested rotations.");

            // Snapshot map-defined spawn positions once per bounded search, not
            // live zombies (a temporarily cleared town is still dangerous).
            ZombieSiteClearance zombies=null;
            if(settings.AvoidZombieSpawnAreas)
            {
                string zombieReason;
                if(!ZombieSiteClearance.TryCapture(expired,out zombies,out zombieReason))
                {
                    result.ZombieClearance=zombieReason;
                    return Finish(result,timer,"Zombie clearance unavailable: "+zombieReason);
                }
                result.ZombieClearance="spawn "+settings.MinZombieSpawnDistance.ToString("0",CultureInfo.InvariantCulture)+
                    "m / nav "+settings.MinZombieNavigationDistance.ToString("0",CultureInfo.InvariantCulture)+"m | "+zombies.Description;
            }
            else result.ZombieClearance="disabled";

            // Build a snapshot of the known raid footprints. Incomplete records
            // reserve extra space rather than guessing which pieces are gone.
            List<Clearance> raids = new List<Clearance>();
            foreach (ActiveBase active in ActiveBaseManager.GetAll())
            {
                if (expired()) return Finish(result, timer, "Search time budget reached.");
                if (!Finite(active.Origin.x) || !Finite(active.Origin.z))
                    return Finish(result, timer, "Invalid active raid position; inspect registry.");
                float otherRadius = ActiveBaseManager.IsFullyTracked(active) ? 0f : 160f;
                foreach (ActiveBasePiece piece in active.Pieces)
                {
                    if (expired()) return Finish(result, timer, "Search time budget reached.");
                    if (piece.Fingerprint != null)
                    {
                        float d = HorizontalDistance(active.Origin,
                            new Vector3(piece.Fingerprint.X, 0f, piece.Fingerprint.Z));
                        if (!Finite(d)) return Finish(result, timer, "Invalid active raid footprint.");
                        otherRadius = Mathf.Max(otherRadius, (d + 3f) * 1.414214f + 2f);
                    }
                }
                raids.Add(new Clearance { Center = active.Origin, Radius = otherRadius });
            }

            List<Vector3> players = new List<Vector3>();
            foreach (SteamPlayer client in Provider.clients)
            {
                if (expired()) return Finish(result, timer, "Search time budget reached.");
                if (client != null && client.player != null)
                    players.Add(client.player.transform.position);
            }

            // Randomized stratified sweep avoids repeatedly landing in one
            // ocean quadrant. Every third candidate explores around a dry
            // center when available. Hints are per-search and never approvals.
            int dimension=Mathf.CeilToInt(Mathf.Sqrt(maxProbes));
            var grid=new List<int>();
            for(int i=0;i<dimension*dimension;i++)grid.Add(i);
            for(int i=grid.Count-1;i>0;i--)
            {
                int j=UnityEngine.Random.Range(0,i+1),swap=grid[i];grid[i]=grid[j];grid[j]=swap;
            }
            int globalIndex=0;
            var dryAnchors=new List<Vector3>();
            string lastReason = "No candidate tested.";
            for (int i = 0; i < maxProbes && result.Attempts < maxChecks && !expired(); i++)
            {
                result.Probes++;
                Vector3 candidate;
                if(i%3==2 && dryAnchors.Count>0)
                {
                    var anchor=dryAnchors[UnityEngine.Random.Range(0,dryAnchors.Count)];
                    float step=Mathf.Max(18f,Mathf.Min(140f,radius*2f));
                    float angle=UnityEngine.Random.Range(0f,360f)*Mathf.Deg2Rad;
                    float distance=UnityEngine.Random.Range(step*.6f,step*2.4f);
                    candidate=new Vector3(
                        Mathf.Clamp(anchor.x+Mathf.Cos(angle)*distance,settings.SearchCenterX-extent,settings.SearchCenterX+extent),
                        0f,Mathf.Clamp(anchor.z+Mathf.Sin(angle)*distance,settings.SearchCenterZ-extent,settings.SearchCenterZ+extent));
                }
                else
                {
                    int tile=grid[globalIndex++];
                    float span=2f*extent/dimension;
                    candidate=new Vector3(settings.SearchCenterX-extent+(tile%dimension+UnityEngine.Random.Range(0f,1f))*span,
                        0f,settings.SearchCenterZ-extent+(tile/dimension+UnityEngine.Random.Range(0f,1f))*span);
                }
                Footprint fp=footprints[UnityEngine.Random.Range(0,footprints.Count)];
                if(constrainNative && (candidate.x+fp.MinX < -nativeHalf || candidate.x+fp.MaxX > nativeHalf ||
                    candidate.z+fp.MinZ < -nativeHalf || candidate.z+fp.MaxZ > nativeHalf))
                {lastReason="Location is outside native map bounds.";CountReject(result,"outside regions");continue;}
                float yaw=fp.Yaw;
                bool blocked=false;
                foreach (Clearance raid in raids)
                {
                    if (expired()) break;
                    if (HorizontalDistance(candidate, raid.Center) < settings.MinRaidDistance + radius + raid.Radius)
                    {
                        lastReason="Too close to an existing raid record.";
                        blocked=true;break;
                    }
                }
                if (expired()) break;
                if (blocked){CountReject(result,"raid clearance");continue;}
                foreach (Vector3 position in players)
                {
                    if (expired()) break;
                    if (HorizontalDistance(candidate, position) < settings.MinPlayerDistance + radius)
                    {
                        lastReason="Too close to an online player.";
                        blocked=true;break;
                    }
                }
                if (expired()) break;
                if (blocked){CountReject(result,"player clearance");continue;}

                // Use the padded, rotated full footprint, including fences.
                // Never relax this guard during retries or compact fallback.
                string zombieRejection;
                if(zombies!=null && zombies.Intersects(candidate.x+fp.MinX,candidate.z+fp.MinZ,
                    candidate.x+fp.MaxX,candidate.z+fp.MaxZ,settings.MinZombieSpawnDistance,
                    settings.MinZombieNavigationDistance,expired,out zombieRejection))
                {
                    if(expired())break;
                    lastReason=zombieRejection=="zombie navigation"?
                        "Too close to a zombie navigation area.":"Too close to a zombie spawn point.";
                    CountReject(result,zombieRejection);continue;
                }

                bool dryCenter;
                bool promising=sky || wet?ScreenSpecialTerrain(candidate,fp,settings,sky,wet,wetRoofAboveGround,expired,out dryCenter,out lastReason):
                    ScreenTerrain(candidate,fp,settings,expired,out dryCenter,out lastReason);
                if(!promising)
                {
                    if(dryCenter){if(wet)RememberWet(result,dryAnchors,candidate);else RememberDry(result,dryAnchors,candidate);}
                    if(expired())break;
                    CountReject(result,Category(lastReason));continue;
                }
                if(dryCenter){if(wet)RememberWet(result,dryAnchors,candidate);else RememberDry(result,dryAnchors,candidate);}
                if(expired())break;

                // Only promising candidates consume full checks. The cheap
                // pass is never a substitute for every 2m terrain sample,
                // existing construction, colliders, or perimeter validation.
                result.Attempts++;
                TerrainManager.Placement site=sky?SkySiteManager.Evaluate(template,candidate,yaw,lift,settings,landingPad,expired):
                    wet?UnderwaterSiteManager.Evaluate(template,candidate,yaw,lift,settings,expired):
                    TerrainManager.Evaluate(template,candidate,yaw,lift,settings,expired);
                lastReason=site.Reason;
                if(expired())break;
                if(!site.Allowed)
                {
                    CountReject(result,Category(lastReason));
                    RecordObstruction(result,lastReason);
                    // These failures will not improve by changing horizontal position.
                    if(IsTemplateFailure(lastReason))return Finish(result,timer,lastReason);
                    continue;
                }
                string defenseReason;
                if(!sky && !wet && !PerimeterDefenseManager.CheckGround(template,site,yaw,settings,out defenseReason,expired))
                {
                    lastReason=defenseReason;
                    if(expired())break;
                    CountReject(result,"perimeter ground");continue;
                }
                if(expired())break;
                result.Site=site;
                result.Yaw=yaw;
                return Finish(result,timer,site.Reason);
            }
            result.RetryableSiteFailure=result.Probes>0 && !result.Rejections.ContainsKey("other");
            return Finish(result,timer,(expired()?"Search time budget reached.":
                result.Attempts>=maxChecks?"Full site check limit reached.":"Terrain probe limit reached.")+
                " Last check: "+lastReason);
        }

        private static void RememberWet(SearchResult result,List<Vector3> anchors,Vector3 candidate)
        {
            result.WetCenters++;
            if(anchors.Count<64)anchors.Add(candidate);
            else
            {
                int index=UnityEngine.Random.Range(0,result.WetCenters);
                if(index<anchors.Count)anchors[index]=candidate;
            }
        }

        private static bool ScreenSpecialTerrain(Vector3 candidate,Footprint fp,RaidSettings settings,bool sky,bool wet,
            float roofAboveGround,Func<bool> expired,out bool center,out string reason)
        {
            center=false;float low=float.MaxValue,high=float.MinValue;
            // Sky requires dry reference ground, but never flat ground.
            // Underwater requires wet seabed and the existing seabed slope/spread.
            if(!ScreenPoints(candidate,fp.ProbeOffsets,wet?settings.UnderwaterMaxSlopeDegrees:settings.MaxSlopeDegrees,
                wet?settings.UnderwaterMaxGroundSpread:settings.MaxGroundSpread,wet,expired,
                ref center,ref low,ref high,out reason,wet,sky))return false;
            if(wet)
            {
                // Sample roof+cover against the highest of the cheap seabed
                // points, never use a water-surface estimate to approve a site.
                foreach(var offset in fp.ProbeOffsets)
                {
                    if(expired()){reason="Search time budget reached.";return false;}
                    if(!WaterUtility.isPointUnderwater(new Vector3(candidate.x+offset.x,high+roofAboveGround,candidate.z+offset.z)))
                    {reason="Insufficient water coverage above estimated underwater roof.";return false;}
                }
            }
            reason=null;return true;
        }

        private static void RememberDry(SearchResult result,List<Vector3> anchors,Vector3 candidate)
        {
            result.DryCenters++;
            // Bounded reservoir of recently encountered dry terrain.
            if(anchors.Count<64)anchors.Add(candidate);
            else
            {
                int index=UnityEngine.Random.Range(0,result.DryCenters);
                if(index<anchors.Count)anchors[index]=candidate;
            }
        }

        // Compute a subset of the SAME padded full grid once per yaw:
        // midpoint first, then corners and edge midpoints.
        private static Vector3[] BuildProbeOffsets(Footprint fp)
        {
            int nx=Mathf.Max(1,Mathf.CeilToInt((fp.MaxX-fp.MinX)/2f));
            int nz=Mathf.Max(1,Mathf.CeilToInt((fp.MaxZ-fp.MinZ)/2f));
            int mx=nx/2,mz=nz/2;
            int[] xs={mx,0,nx,nx,0,mx,nx,mx,0};
            int[] zs={mz,0,0,nz,nz,0,mz,nz,mz};
            var offsets=new Vector3[xs.Length];
            for(int i=0;i<offsets.Length;i++)
                offsets[i]=new Vector3(Mathf.Lerp(fp.MinX,fp.MaxX,(float)xs[i]/nx),0f,
                    Mathf.Lerp(fp.MinZ,fp.MaxZ,(float)zs[i]/nz));
            return offsets;
        }

        private static bool ScreenTerrain(Vector3 candidate,Footprint fp,RaidSettings settings,
            Func<bool> expired,out bool dryCenter,out string reason)
        {
            dryCenter=false;
            float low=float.MaxValue,high=float.MinValue;
            // In adaptive mode, screen the core first and the whole exterior
            // separately. Never compare perimeter elevations to core spread.
            bool adaptive=fp.CoreProbeOffsets!=null;
            var core=adaptive?fp.CoreProbeOffsets:fp.ProbeOffsets;
            if(!ScreenPoints(candidate,core,settings.MaxSlopeDegrees,settings.MaxGroundSpread,true,expired,
                ref dryCenter,ref low,ref high,out reason))return false;
            if(adaptive)
            {
                bool ignored=false;float exteriorLow=float.MaxValue,exteriorHigh=float.MinValue;
                if(!ScreenPoints(candidate,fp.ProbeOffsets,Mathf.Max(settings.AdaptiveOuterMaxSlope,settings.MaxSlopeDegrees),settings.MaxGroundSpread,false,expired,
                    ref ignored,ref exteriorLow,ref exteriorHigh,out reason))return false;
                // The full validator still samples the core and exterior at
                // 2m intervals and checks the exact gate/panel terrain.
            }
            return true;
        }

        private static bool ScreenPoints(Vector3 candidate,Vector3[] offsets,float slope,float spread,bool enforceSpread,
            Func<bool> expired,ref bool dryCenter,ref float low,ref float high,out string reason,bool requireWater=false,bool elevationOnly=false)
        {
            for(int i=0;i<offsets.Length;i++)
            {
                if(expired()){reason="Search time budget reached.";return false;}
                float x=candidate.x+offsets[i].x;
                float z=candidate.z+offsets[i].z;
                byte rx,rz;
                RaycastHit hit;
                if(!Finite(x) || !Finite(z) || !Regions.tryGetCoordinate(new Vector3(x,0f,z),out rx,out rz))
                {reason="Location is outside world regions.";return false;}
                if(!Physics.Raycast(new Vector3(x,2048f,z),Vector3.down,out hit,4096f,RayMasks.GROUND,QueryTriggerInteraction.Ignore) ||
                    !Finite(hit.point.x) || !Finite(hit.point.y) || !Finite(hit.point.z) ||
                    !Finite(hit.normal.x) || !Finite(hit.normal.y) || !Finite(hit.normal.z))
                {reason="No valid ground surface found.";return false;}
                if(WaterUtility.isPointUnderwater(hit.point+Vector3.up*.05f)!=requireWater)
                {reason=requireWater?"Seabed sample is not underwater.":"Ground is underwater.";return false;}
                if(i==0)dryCenter=true;
                if(!elevationOnly && Vector3.Angle(hit.normal,Vector3.up)>slope)
                {reason="Terrain is too steep.";return false;}
                low=Mathf.Min(low,hit.point.y);high=Mathf.Max(high,hit.point.y);
                if(enforceSpread && high-low>spread)
                {reason="Ground elevation changes more than "+spread.ToString("0.00",CultureInfo.InvariantCulture)+" m.";return false;}
            }
            reason=null;
            return true;
        }

        private static void RecordObstruction(SearchResult result,string reason)
        {
            string prefix="Spawn area obstructed by a world collider: ";
            if(string.IsNullOrEmpty(reason))return;
            if(reason.StartsWith("Skybase airspace obstructed by collider: ",StringComparison.Ordinal))prefix="Skybase airspace obstructed by collider: ";
            if(!reason.StartsWith(prefix,StringComparison.Ordinal))return;
            string name=reason.Substring(prefix.Length).Replace("\r"," ").Replace("\n"," ").Replace("|"," ");
            if(name.Length>64)name=name.Substring(0,64);
            int count;
            if(result.Obstructions.TryGetValue(name,out count))result.Obstructions[name]=count+1;
            else if(result.Obstructions.Count<8)result.Obstructions[name]=1;
        }

        private static bool IsTemplateFailure(string reason)
        {
            if(string.IsNullOrEmpty(reason))return false;
            return reason.StartsWith("Null template piece",StringComparison.Ordinal) || reason.StartsWith("Template ",StringComparison.Ordinal) ||
                reason.StartsWith("Missing or changed asset",StringComparison.Ordinal) ||
                reason.StartsWith("Invalid GUID",StringComparison.Ordinal) ||
                reason.StartsWith("Invalid saved rotation",StringComparison.Ordinal) ||
                reason.StartsWith("Wrong ",StringComparison.Ordinal) ||
                reason.StartsWith("Underwater volume exceeds",StringComparison.Ordinal) ||
                reason.StartsWith("Pieces extend below",StringComparison.Ordinal) ||
                reason.StartsWith("Invalid position, rotation or floor lift",StringComparison.Ordinal);
        }

        private static string Category(string reason)
        {
            if(string.IsNullOrEmpty(reason))return "other";
            if(reason.IndexOf("elevation changes",StringComparison.OrdinalIgnoreCase)>=0)return "uneven ground";
            if(reason.IndexOf("map bounds",StringComparison.OrdinalIgnoreCase)>=0)return "outside regions";
            if(reason.IndexOf("underwater",StringComparison.OrdinalIgnoreCase)>=0 ||
                reason.IndexOf("water coverage",StringComparison.OrdinalIgnoreCase)>=0)return "water";
            if(reason.IndexOf("aerial bounds",StringComparison.OrdinalIgnoreCase)>=0)return "airspace bounds";
            if(reason.IndexOf("steep",StringComparison.OrdinalIgnoreCase)>=0)return "slope";
            if(reason.IndexOf("world regions",StringComparison.OrdinalIgnoreCase)>=0)return "outside regions";
            if(reason.IndexOf("surface",StringComparison.OrdinalIgnoreCase)>=0)return "no ground";
            if(reason.IndexOf("construction",StringComparison.OrdinalIgnoreCase)>=0)return "construction";
            if(reason.IndexOf("collider",StringComparison.OrdinalIgnoreCase)>=0)return "obstruction";
            return "other";
        }

        private static void CountReject(SearchResult result,string category)
        {
            int count;result.Rejections.TryGetValue(category,out count);result.Rejections[category]=count+1;
        }

        private static SearchResult Finish(SearchResult result, Stopwatch timer, string reason)
        {
            result.Milliseconds=timer.ElapsedMilliseconds;
            var rows=new List<KeyValuePair<string,int>>(result.Rejections);
            rows.Sort((a,b)=>b.Value.CompareTo(a.Value));
            var details=new List<string>();
            foreach(var row in rows)details.Add(row.Key+" "+row.Value);
            result.Diagnostics="Mode "+result.Mode+" | Probes "+result.Probes+"/"+result.ProbeLimit+" | Dry centers "+result.DryCenters+" | Wet centers "+result.WetCenters+
                " | Full checks "+result.Attempts+"/"+result.CheckLimit+" | "+result.Milliseconds+"/"+result.TimeLimit+"ms"+
                " | Adaptive "+(result.AdaptiveTerrain?"on":"off")+
                " | Zombie clearance "+result.ZombieClearance+
                " | Rejections: "+(details.Count==0?"none":string.Join(", ",details.ToArray()))+
                " | Search half-width "+result.HalfExtent.ToString("0",CultureInfo.InvariantCulture)+
                " usable "+result.Extent.ToString("0",CultureInfo.InvariantCulture)+
                " center "+result.CenterX.ToString("0",CultureInfo.InvariantCulture)+","+result.CenterZ.ToString("0",CultureInfo.InvariantCulture);
            if(result.Obstructions.Count>0)
            {
                var objects=new List<KeyValuePair<string,int>>(result.Obstructions);
                objects.Sort((a,b)=>b.Value.CompareTo(a.Value));
                var names=new List<string>();
                for(int i=0;i<Math.Min(3,objects.Count);i++)names.Add(objects[i].Key+" ("+objects[i].Value+")");
                result.Diagnostics+=" | Obstructions: "+string.Join(", ",names.ToArray());
            }
            result.Reason=reason;
            return result;
        }

        internal static bool TryMapHalfExtent(out float half)
        {
            half = 0f;
            // Avoid binding directly to a version-specific Level.size member.
            // Only use a numeric width; enum values are not map dimensions.
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            PropertyInfo property = typeof(Level).GetProperty("size", flags);
            FieldInfo field = typeof(Level).GetField("size", flags);
            object raw = property != null ? property.GetValue(null, null) :
                field != null ? field.GetValue(null) : null;
            if (!(raw is byte || raw is ushort || raw is uint || raw is int ||
                raw is short || raw is float || raw is double || raw is long || raw is ulong))
                return false;
            float width = Convert.ToSingle(raw);
            if (!Finite(width) || width < 256f || width > 32768f)
                return false;
            half = width / 2f;
            return true;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        private static bool Finite(float f)
        {
            return !float.IsNaN(f) && !float.IsInfinity(f);
        }
    }

    // Main-thread, read-only native map snapshot. Reflection is restricted to
    // known collection names and strongly typed zombie points / Unity bounds;
    // unsupported server builds fail closed rather than silently passing.
    internal sealed class ZombieSiteClearance
    {
        private const float CellSize=128f;
        private const int MaxPoints=200000;
        private readonly Dictionary<long,List<Vector3>> cells=new Dictionary<long,List<Vector3>>();
        private readonly List<Vector3> points=new List<Vector3>();
        private readonly List<Bounds> navBounds=new List<Bounds>();
        private string source,navSource="native nav bounds unavailable";

        internal string Description
        {
            get { return points.Count+" spawn points ("+source+") | "+navBounds.Count+" nav bounds ("+navSource+")"+
                (points.Count==0 && navBounds.Count>0?" | nav-only coverage":""); }
        }

        private static bool Finite(float n)
        {
            return !float.IsNaN(n) && !float.IsInfinity(n) && Mathf.Abs(n)<=100000f;
        }

        private static bool Valid(Vector3 p)
        {
            return Finite(p.x) && Finite(p.y) && Finite(p.z);
        }

        private static int Cell(float n){return Mathf.FloorToInt(n/CellSize);}
        private static long Key(int x,int z){return ((long)x<<32) | (uint)z;}

        private void Add(Vector3 point)
        {
            if(!Valid(point) || points.Count>=MaxPoints)
                throw new InvalidOperationException("Invalid or excessive zombie spawn positions.");
            points.Add(point);
            long key=Key(Cell(point.x),Cell(point.z));
            List<Vector3> bucket;
            if(!cells.TryGetValue(key,out bucket))cells.Add(key,bucket=new List<Vector3>());
            bucket.Add(point);
        }

        // Support multidimensional arrays, jagged arrays and typed lists.
        // Do NOT interpret unrelated Vector3 lists as zombie spawn data.
        private static bool IsCollectionOf(Type type,Type leaf,int depth=0)
        {
            if(type==null || depth>4)return false;
            if(type.IsArray)
            {
                Type element=type.GetElementType();
                return element==leaf || IsCollectionOf(element,leaf,depth+1);
            }
            if(type==typeof(string))return false;
            var interfaces=new List<Type>(type.GetInterfaces());
            interfaces.Add(type);
            foreach(var it in interfaces)
                if(it.IsGenericType && it.GetGenericTypeDefinition()==typeof(IEnumerable<>))
                {
                    Type element=it.GetGenericArguments()[0];
                    if(element==leaf || IsCollectionOf(element,leaf,depth+1))return true;
                }
            return false;
        }

        private static MemberInfo FindCollection(Type owner, Type leaf, bool isStatic, params string[] names)
        {
            if(owner==null || leaf==null)return null;
            BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|
                (isStatic?BindingFlags.Static:BindingFlags.Instance);
            foreach(string name in names)
            {
                PropertyInfo p=owner.GetProperty(name,flags);
                if(p!=null && p.GetIndexParameters().Length==0 && p.GetGetMethod(true)!=null &&
                    IsCollectionOf(p.PropertyType,leaf))return p;
                FieldInfo f=owner.GetField(name,flags);
                if(f!=null && IsCollectionOf(f.FieldType,leaf))return f;
            }
            return null;
        }

        private static object Read(MemberInfo member,object target)
        {
            var p=member as PropertyInfo;
            if(p!=null)return p.GetValue(target,null);
            return ((FieldInfo)member).GetValue(target);
        }

        private static MemberInfo PointMember(Type leaf)
        {
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
            foreach(string name in new[]{"point","Point","_point"})
            {
                var p=leaf.GetProperty(name,flags);
                if(p!=null && p.PropertyType==typeof(Vector3) &&
                    p.GetIndexParameters().Length==0 && p.GetGetMethod(true)!=null)return p;
                var f=leaf.GetField(name,flags);
                if(f!=null && f.FieldType==typeof(Vector3))return f;
            }
            return null;
        }

        private static void Walk(object value,Type leaf,Action<object> onLeaf,Func<bool> expired,
            ref int visited,int depth=0)
        {
            if(expired())throw new TimeoutException("Zombie clearance index exceeded search budget.");
            if(++visited>500000 || depth>6)throw new InvalidOperationException("Zombie collection exceeds traversal limit.");
            if(value==null)return; // sparse region arrays can contain null cells
            if(leaf.IsInstanceOfType(value)){onLeaf(value);return;}
            var sequence=value as IEnumerable;
            if(sequence==null || value is string)
                throw new InvalidOperationException("Unexpected zombie collection entry.");
            foreach(object item in sequence)Walk(item,leaf,onLeaf,expired,ref visited,depth+1);
        }

        internal static bool TryCapture(Func<bool> expired,out ZombieSiteClearance snapshot,out string reason)
        {
            snapshot=null;reason=null;
            if(!Level.isLoaded){reason="World is not ready.";return false;}
            try
            {
                var result=new ZombieSiteClearance();
                var assembly=typeof(Level).Assembly;
                Type zombiePoint=assembly.GetType("SDG.Unturned.ZombieSpawnpoint");
                Type levelZombies=assembly.GetType("SDG.Unturned.LevelZombies");
                if(zombiePoint==null)throw new InvalidOperationException("ZombieSpawnpoint type unavailable.");
                MemberInfo pointMember=PointMember(zombiePoint);
                if(pointMember==null)throw new InvalidOperationException("ZombieSpawnpoint position unavailable.");
                var collection=FindCollection(levelZombies,zombiePoint,true,"spawns","_spawns","spawnpoints","Spawnpoints","Spawns");
                object data=collection==null?null:Read(collection,null);
                int visited=0;
                Action<object> add=p=>result.Add((Vector3)Read(pointMember,p));
                if(data!=null)
                {
                    Walk(data,zombiePoint,add,expired,ref visited);
                    result.source="LevelZombies."+collection.Name;
                }
                if(data==null || result.points.Count==0)
                {
                    // Some builds expose the original points through live
                    // zombie region spawn lists instead of LevelZombies.
                    Type regionType=assembly.GetType("SDG.Unturned.ZombieRegion");
                    Type managerType=assembly.GetType("SDG.Unturned.ZombieManager");
                    var regions=FindCollection(managerType,regionType,true,"regions","_regions","Regions");
                    var regionSpawns=FindCollection(regionType,zombiePoint,false,"spawnpoints","spawns","_spawnpoints","_spawns","Spawnpoints");
                    object regionData=regions==null?null:Read(regions,null);
                    if(regionData==null || regionSpawns==null)
                    {
                        if(data==null)throw new InvalidOperationException("No readable native zombie spawn collection. Run /rb zombiecheck.");
                    }
                    else
                    {
                        int innerVisited=0;
                        Walk(regionData,regionType,region=>{
                            object local=Read(regionSpawns,region);
                            if(local==null)throw new InvalidOperationException("Zombie region spawn data is not initialized.");
                            Walk(local,zombiePoint,add,expired,ref innerVisited);
                        },expired,ref visited);
                        // An empty fallback alone may be uninitialized, not a zombie-free map.
                        if(result.points.Count==0 && data==null)
                            throw new InvalidOperationException("No verified map spawn data in zombie regions.");
                        if(result.points.Count>0)result.source="ZombieManager."+regions.Name+"."+regionSpawns.Name;
                    }
                }

                // If the installed game exposes actual navigation Bounds,
                // exclude these rectangles as well. Never substitute flag
                // centers or guess the size of unsupported navmesh objects.
                Type levelNav=assembly.GetType("SDG.Unturned.LevelNavigation");
                var nav=FindCollection(levelNav,typeof(Bounds),true,"bounds","_bounds","navigationBounds","Bounds");
                object navData=nav==null?null:Read(nav,null);
                if(navData!=null)
                {
                    int navVisited=0;
                    Walk(navData,typeof(Bounds),value=>{
                        Bounds b=(Bounds)value;
                        if(!Valid(b.min) || !Valid(b.max) || b.min.x>b.max.x || b.min.z>b.max.z ||
                            result.navBounds.Count>=16384)
                            throw new InvalidOperationException("Invalid or excessive navigation bounds.");
                        result.navBounds.Add(b);
                    },expired,ref navVisited);
                    result.navSource="LevelNavigation."+nav.Name;
                }
                if(expired())throw new TimeoutException("Zombie clearance index exceeded search budget.");
                snapshot=result;
                return true;
            }
            catch(Exception ex)
            {
                reason=ex.GetBaseException().Message;
                return false;
            }
        }

        // Squared minimum horizontal gap between two axis-aligned rectangles.
        private static float GapSquared(float aMinX,float aMinZ,float aMaxX,float aMaxZ,
            float bMinX,float bMinZ,float bMaxX,float bMaxZ)
        {
            float dx=Mathf.Max(0f,Mathf.Max(aMinX-bMaxX,bMinX-aMaxX));
            float dz=Mathf.Max(0f,Mathf.Max(aMinZ-bMaxZ,bMinZ-aMaxZ));
            return dx*dx+dz*dz;
        }

        internal bool Intersects(float minX,float minZ,float maxX,float maxZ,float margin,float navMargin,
            Func<bool> expired,out string rejection)
        {
            // Two independent exclusions. Even a nav-only map never permits
            // placement inside or touching navigation bounds. No retry relaxes either.
            rejection="zombie navigation";
            float navThreshold=navMargin*navMargin;
            foreach(Bounds b in navBounds)
            {
                if(expired())return true;
                if(GapSquared(minX,minZ,maxX,maxZ,b.min.x,b.min.z,b.max.x,b.max.z)<=navThreshold)return true;
            }
            rejection="zombie spawn points";
            float threshold=margin*margin;
            // The square of potentially relevant cells covers every point
            // within the circular clearance distance, including negative coords.
            for(int x=Cell(minX-margin);x<=Cell(maxX+margin);x++)
                for(int z=Cell(minZ-margin);z<=Cell(maxZ+margin);z++)
                {
                    if(expired())return true;
                    List<Vector3> bucket;
                    if(!cells.TryGetValue(Key(x,z),out bucket))continue;
                    foreach(Vector3 p in bucket)
                    {
                        if(expired())return true;
                        if(GapSquared(minX,minZ,maxX,maxZ,p.x,p.z,p.x,p.z)<=threshold)return true;
                    }
                }
            return false;
        }

        internal static string DescribeAt(Vector3 position,RaidSettings settings)
        {
            var clock=Stopwatch.StartNew();
            Func<bool> expired=()=>clock.ElapsedMilliseconds>=250;
            ZombieSiteClearance data;
            string reason;
            if(!TryCapture(expired,out data,out reason))
                return "Zombie clearance "+(settings.AvoidZombieSpawnAreas?"BLOCKED":"DISABLED")+" | "+reason;
            float nearest=float.PositiveInfinity;
            foreach(Vector3 point in data.points)
            {
                if(expired())return data.Description+" | Nearest check timed out.";
                nearest=Mathf.Min(nearest,GapSquared(position.x,position.z,position.x,position.z,
                    point.x,point.z,point.x,point.z));
            }
            float nearestNav=float.PositiveInfinity;
            foreach(Bounds b in data.navBounds)
            {
                if(expired())return data.Description+" | Nearest check timed out.";
                nearestNav=Mathf.Min(nearestNav,GapSquared(position.x,position.z,position.x,position.z,
                    b.min.x,b.min.z,b.max.x,b.max.z));
            }
            return "Zombie clearance "+(settings.AvoidZombieSpawnAreas?"ON":"OFF")+" | Spawn buffer "+settings.MinZombieSpawnDistance+
                "m / nav buffer "+settings.MinZombieNavigationDistance+"m | "+
                data.Description+" | Nearest spawn "+(float.IsPositiveInfinity(nearest)?"none":Mathf.Sqrt(nearest).ToString("0.0",CultureInfo.InvariantCulture)+"m")+
                " | Nearest nav "+(float.IsPositiveInfinity(nearestNav)?"n/a":Mathf.Sqrt(nearestNav).ToString("0.0",CultureInfo.InvariantCulture)+"m");
        }
    }
}
