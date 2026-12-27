using System;
using System.Collections.Generic;
using System.Globalization;
using SDG.Unturned;
using SDG.Framework.Water;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Main-thread only. No changes to the world occur during these checks.
    public static class TerrainManager
    {
        public const float DefaultLift = 0.25f;
        public const float MaxLift = 1.5f;
        private const float Padding = 3f;
        private const float SampleSpacing = 2f;
        private const float MaxFootprint = 66f;
        private const float MaxOffset = 100f;
        // Up to ten calibrated stories (6 m each), plus roof/pivot allowance.
        private const float MaxHeight = 70f;
        private const int MaxPieces = MultiLevelLayout.MaxPieceLimit;

        public sealed class Placement
        {
            public bool Allowed;
            public string Reason;
            public Vector3 Origin;
            public float LowestGround;
            public float HighestGround;
            public float MaxSlope;
            public int Samples;
            public float Width;
            public float Depth;
            public float Lift;
            public bool AdaptiveTerrain;
            public float ClearanceBottom, ClearanceTop;
            public float SkyElevation;
            internal float ConfirmedWaterCover;
            internal Vector3 WaterCenter;
            public float FullLowestGround, FullHighestGround;
        }

        // This same entry point is used for preview and actual spawn.
        public static Placement Evaluate(BaseTemplate template, Vector3 candidate,
            float yaw, float lift, RaidSettings settings = null, Func<bool> stopRequested = null)
        {
            if(template!=null && ProceduralArchetypes.IsSkybaseName(template.Name))
                return new Placement{Allowed=false,Origin=candidate,Reason="Skybase template requires dedicated airspace validation."};
            if(template!=null && ProceduralArchetypes.IsUnderwaterName(template.Name))
                return new Placement{Allowed=false,Origin=candidate,Reason="Underwater template requires dedicated seabed validation."};
            return EvaluateInternal(template,candidate,yaw,lift,settings,stopRequested,false);
        }

        // Only the dedicated skybase placement path may request a reference.
        // Reference success is not permission to spawn: SkySiteManager must
        // still approve the actual elevated volume.
        internal static Placement EvaluateSkyReference(BaseTemplate template,Vector3 candidate,
            float yaw,float lift,RaidSettings settings,Func<bool> stopRequested=null)
        {
            if(settings==null || !settings.SkybaseEnabled || template==null ||
                !ProceduralArchetypes.IsSkybaseName(template.Name))
                return new Placement{Allowed=false,Origin=candidate,Reason="Invalid skybase elevation reference request."};
            return EvaluateInternal(template,candidate,yaw,lift,settings,stopRequested,true);
        }

        internal static Placement EvaluateUnderwater(BaseTemplate template,Vector3 candidate,
            float yaw,float lift,RaidSettings settings,Func<bool> stopRequested=null)
        {
            if(settings==null || !settings.UnderwaterBaseEnabled || template==null ||
                !ProceduralArchetypes.IsUnderwaterName(template.Name) ||
                (ProceduralArchetypes.IsSpecializedUnderwaterName(template.Name) && !settings.UnderwaterSpecializedEnabled))
                return new Placement{Allowed=false,Origin=candidate,Reason="Invalid or disabled underwater placement request."};
            return EvaluateInternal(template,candidate,yaw,lift,settings,stopRequested,false,true);
        }

        // Optional reward-only test. Never changes the placement decision.
        // Check continuous sampled cover above the already validated envelope.
        internal static bool ConfirmRewardCover(Placement site,int meters)
        {
            if(site==null || !site.Allowed || site.ConfirmedWaterCover<=0 || meters<1 || meters>30)return false;
            if(site.ConfirmedWaterCover>=meters)return true;
            int nx=Mathf.Max(1,Mathf.CeilToInt(site.Width/SampleSpacing));
            int nz=Mathf.Max(1,Mathf.CeilToInt(site.Depth/SampleSpacing));
            int ny=Mathf.Max(1,Mathf.CeilToInt((meters-site.ConfirmedWaterCover)/SampleSpacing));
            if((long)(nx+1)*(nz+1)*(ny+1)>20000L)return false;
            try
            {
                for(int x=0;x<=nx;x++)for(int z=0;z<=nz;z++)for(int y=0;y<=ny;y++)
                    if(!WaterUtility.isPointUnderwater(new Vector3(
                        site.WaterCenter.x-site.Width/2+site.Width*x/nx,
                        site.ClearanceTop+Mathf.Lerp(site.ConfirmedWaterCover,meters,(float)y/ny),
                        site.WaterCenter.z-site.Depth/2+site.Depth*z/nz)))return false;
                return true;
            }
            catch(Exception){return false;}
        }

        private static Placement EvaluateInternal(BaseTemplate template,Vector3 candidate,
            float yaw,float lift,RaidSettings settings,Func<bool> stopRequested,bool skyReference,bool underwater=false)
        {
            settings = settings ?? RaidSettingsManager.Get();
            Placement result = new Placement { Lift = lift, Origin = candidate };
            if (!Level.isLoaded)
                return Reject(result, "World is not ready.");
            if (template == null || template.Pieces == null ||
                template.Pieces.Count == 0 || template.Pieces.Count > MaxPieces)
                return Reject(result, "Template must contain 1-" + MaxPieces + " pieces.");
            if (!Finite(candidate) || !Finite(yaw) || !Finite(lift) ||
                lift < 0f || lift > MaxLift)
                return Reject(result, "Invalid position, rotation or floor lift.");

            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            float floorY = float.MaxValue;
            float fullPadding;
            var perimeter=PerimeterDefenseManager.AdaptiveGroundPieces(template,settings,out fullPadding);
            bool adaptive=perimeter!=null && !skyReference && !underwater;
            if(skyReference)fullPadding=Padding;
            if(underwater)fullPadding=Padding;
            result.AdaptiveTerrain=adaptive;
            Vector3 coreMin=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
            Vector3 coreMax=new Vector3(float.MinValue,float.MinValue,float.MinValue);

            foreach (BasePiece piece in template.Pieces)
            {
                if (stopRequested != null && stopRequested())
                    return Reject(result, "Search time budget reached.");
                if (piece == null) return Reject(result, "Null template piece.");
                Vector3 offset = new Vector3(piece.PositionX, piece.PositionY, piece.PositionZ);
                if (!Finite(offset) || offset.magnitude > MaxOffset)
                    return Reject(result, "Template contains an invalid or distant piece.");

                Guid guid;
                if (!Guid.TryParse(piece.AssetGuid, out guid))
                    return Reject(result, "Invalid GUID on item " + piece.ItemId);
                ItemAsset asset = Assets.find(guid) as ItemAsset;
                if (asset == null || asset.id != piece.ItemId)
                    return Reject(result, "Missing or changed asset: " + piece.ItemId);

                Quaternion saved = new Quaternion(piece.RotationX, piece.RotationY,
                    piece.RotationZ, piece.RotationW);
                float norm = saved.x * saved.x + saved.y * saved.y +
                    saved.z * saved.z + saved.w * saved.w;
                if (!Finite(norm) || norm < 0.9f || norm > 1.1f)
                    return Reject(result, "Invalid saved rotation: " + piece.ItemId);

                Vector3 offsetRotated = rotation * offset;
                min = Vector3.Min(min, offsetRotated);
                max = Vector3.Max(max, offsetRotated);
                bool core=!adaptive || !perimeter.Contains(piece);
                if(core)
                {coreMin=Vector3.Min(coreMin,offsetRotated);coreMax=Vector3.Max(coreMax,offsetRotated);}

                if (piece.IsBarricade)
                {
                    if (!(asset is ItemBarricadeAsset))
                        return Reject(result, "Wrong barricade asset type: " + piece.ItemId);
                }
                else
                {
                    ItemStructureAsset structure = asset as ItemStructureAsset;
                    if (structure == null)
                        return Reject(result, "Wrong structure asset type: " + piece.ItemId);

                    string construct = structure.construct.ToString();
                    if (core && (string.Equals(construct, "FLOOR", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(construct, "FLOOR_POLY", StringComparison.OrdinalIgnoreCase)))
                        floorY = Mathf.Min(floorY, offsetRotated.y);
                }
            }

            // Version 1 templates have no source terrain or foundation geometry.
            // Estimate placement from the lowest actual floor pivot, not player Y.
            if (floorY == float.MaxValue)
                return Reject(result, "Template needs at least one floor/foundation.");
            if (floorY - min.y > settings.MaxBelowFloor)
                return Reject(result, "Pieces extend below the lowest floor; use a ground-level template.");

            min.x -= fullPadding;
            min.z -= fullPadding;
            max.x += fullPadding;
            max.z += fullPadding;
            coreMin.x-=Padding;coreMin.z-=Padding;coreMax.x+=Padding;coreMax.z+=Padding;
            result.Width = max.x - min.x;
            result.Depth = max.z - min.z;
            float height = max.y - min.y;
            if (result.Width > MaxFootprint || result.Depth > MaxFootprint)
                return Reject(result, "Template footprint " +
                    result.Width.ToString("0.0", CultureInfo.InvariantCulture) + " x " +
                    result.Depth.ToString("0.0", CultureInfo.InvariantCulture) +
                    " m exceeds the " + MaxFootprint.ToString("0", CultureInfo.InvariantCulture) + " m limit.");
            if (height > MaxHeight)
                return Reject(result, "Template height " +
                    height.ToString("0.0", CultureInfo.InvariantCulture) +
                    " m exceeds the " + MaxHeight.ToString("0", CultureInfo.InvariantCulture) + " m limit.");

            if(underwater)
            {
                // Manual ocean placements still need a real map boundary;
                // region coordinates alone may include terrain beyond it.
                float halfExtent=settings.SearchHalfExtent;
                if(halfExtent==0f && !RandomSiteManager.TryMapHalfExtent(out halfExtent))
                    return Reject(result,"Map width unavailable. Set SearchHalfExtent in RaidSettings.xml.");
                // Explicit search center is used only with its configured extent.
                float cx=settings.SearchHalfExtent>0f?settings.SearchCenterX:0f;
                float cz=settings.SearchHalfExtent>0f?settings.SearchCenterZ:0f;
                float nativeHalf;
                if(RandomSiteManager.TryMapHalfExtent(out nativeHalf) &&
                    (candidate.x+min.x < -nativeHalf || candidate.x+max.x > nativeHalf ||
                     candidate.z+min.z < -nativeHalf || candidate.z+max.z > nativeHalf))
                    return Reject(result,"Underwater footprint exceeds native map bounds.");
                if(!Finite(halfExtent) || halfExtent<=0f ||
                    candidate.x+min.x<cx-halfExtent || candidate.x+max.x>cx+halfExtent ||
                    candidate.z+min.z<cz-halfExtent || candidate.z+max.z>cz+halfExtent)
                    return Reject(result,"Underwater footprint exceeds configured map bounds.");
            }

            int stepsX = Mathf.Max(1, Mathf.CeilToInt(result.Width / SampleSpacing));
            int stepsZ = Mathf.Max(1, Mathf.CeilToInt(result.Depth / SampleSpacing));
            result.LowestGround = float.MaxValue;
            result.HighestGround = float.MinValue;
            result.FullLowestGround=float.MaxValue;
            result.FullHighestGround=float.MinValue;

            // The core keeps the original flatness and slope limits. Sample
            // its own padded grid so exterior slopes cannot lift the base.
            if(adaptive)
            {
                int sx=Mathf.Max(1,Mathf.CeilToInt((coreMax.x-coreMin.x)/SampleSpacing));
                int sz=Mathf.Max(1,Mathf.CeilToInt((coreMax.z-coreMin.z)/SampleSpacing));
                for(int ix=0;ix<=sx;ix++)for(int iz=0;iz<=sz;iz++)
                {
                    if(stopRequested!=null && stopRequested())return Reject(result,"Search time budget reached.");
                    float x=candidate.x+Mathf.Lerp(coreMin.x,coreMax.x,(float)ix/sx);
                    float z=candidate.z+Mathf.Lerp(coreMin.z,coreMax.z,(float)iz/sz);
                    RaycastHit hit;string error;
                    if(!TryGround(x,z,settings.MaxSlopeDegrees,out hit,out error))return Reject(result,error);
                    result.Samples++;
                    result.LowestGround=Mathf.Min(result.LowestGround,hit.point.y);
                    result.HighestGround=Mathf.Max(result.HighestGround,hit.point.y);
                    result.FullLowestGround=Mathf.Min(result.FullLowestGround,hit.point.y);
                    result.FullHighestGround=Mathf.Max(result.FullHighestGround,hit.point.y);
                    result.MaxSlope=Mathf.Max(result.MaxSlope,Vector3.Angle(hit.normal,Vector3.up));
                    if(result.HighestGround-result.LowestGround>settings.MaxGroundSpread)
                        return Reject(result,"Foundation ground elevation changes more than "+settings.MaxGroundSpread.ToString("0.00",CultureInfo.InvariantCulture)+" m.");
                }
            }

            // Axis-aligned bounding box of rotated piece centers + conservative
            // padding. Includes corners and interior, not just the center.
            for (int ix = 0; ix <= stepsX; ix++)
            for (int iz = 0; iz <= stepsZ; iz++)
            {
                if (stopRequested != null && stopRequested())
                    return Reject(result, "Search time budget reached.");
                float x = candidate.x + Mathf.Lerp(min.x, max.x, (float)ix / stepsX);
                float z = candidate.z + Mathf.Lerp(min.z, max.z, (float)iz / stepsZ);
                RaycastHit hit;
                string error;
                bool core=!adaptive || (x-candidate.x>=coreMin.x && x-candidate.x<=coreMax.x &&
                    z-candidate.z>=coreMin.z && z-candidate.z<=coreMax.z);
                if(underwater)
                {
                    if(!TryGround(x,z,settings.UnderwaterMaxSlopeDegrees,out hit,out error,false,true))
                        return Reject(result,error);
                }
                else if (!TryGround(x, z, core?settings.MaxSlopeDegrees:settings.AdaptiveOuterMaxSlope, out hit, out error,skyReference))
                    return Reject(result, error);

                result.Samples++;
                result.FullLowestGround=Mathf.Min(result.FullLowestGround,hit.point.y);
                result.FullHighestGround=Mathf.Max(result.FullHighestGround,hit.point.y);
                if(core)
                {
                    result.LowestGround=Mathf.Min(result.LowestGround,hit.point.y);
                    result.HighestGround=Mathf.Max(result.HighestGround,hit.point.y);
                }
                result.MaxSlope = Mathf.Max(result.MaxSlope,
                    Vector3.Angle(hit.normal, Vector3.up));

                if(underwater && result.HighestGround-result.LowestGround>settings.UnderwaterMaxGroundSpread)
                    return Reject(result,"Seabed elevation changes more than configured underwater spread "+settings.UnderwaterMaxGroundSpread.ToString("0.00",CultureInfo.InvariantCulture)+" m.");
                if (!underwater && !skyReference && result.HighestGround - result.LowestGround > settings.MaxGroundSpread)
                    return Reject(result, "Ground elevation changes more than " +
                        settings.MaxGroundSpread.ToString("0.00", CultureInfo.InvariantCulture) + " m.");
            }

            if (result.Samples == 0)
                return Reject(result, "No terrain samples.");

            Vector3 origin = candidate;
            origin.y = result.HighestGround + lift - floorY;
            result.Origin = origin;

            if(skyReference)
            {
                // Preserve the highest terrain reference and actual rotated
                // footprint, without testing terrain flatness or any world
                // structures, trees, colliders or occupants at ground level.
                // SkySiteManager must test and approve the elevated volume.
                result.Allowed=true;
                result.Reason="Terrain elevation reference established; airspace not yet checked.";
                return result;
            }

            // Check a conservative volume including extra height and below-floor
            // space. Ground layer excluded to avoid detecting terrain itself.
            float bottom = result.FullLowestGround - 0.5f;
            float top = Mathf.Max(origin.y + max.y + 3f, bottom + 3f);
            if(adaptive)
            {
                // Bound exterior terrain variation too; the perimeter must
                // remain accessible and cannot straddle a cliff or deep trench.
                float delta=settings.PerimeterMaxGroundDelta+settings.MaxGroundSpread;
                if(result.FullHighestGround-result.HighestGround>delta ||
                    result.HighestGround-result.FullLowestGround>delta)
                    return Reject(result,"Exterior ground elevation changes too much for the perimeter.");
                top=Mathf.Max(top,result.FullHighestGround+Mathf.Max(0f,max.y-floorY)+4f);
            }
            if(underwater)
            {
                // Test the entire padded rotated footprint, not just the
                // center. Include the volume above the tallest piece and
                // an additional configurable roof-to-water clearance.
                float wetBottom=result.HighestGround+0.05f;
                float wetTop=top+settings.UnderwaterMinRoofCover;
                if(ProceduralArchetypes.IsSpecializedUnderwaterName(template.Name))
                    wetTop=top+Mathf.Max(settings.UnderwaterMinRoofCover,settings.UnderwaterSpecializedMinRoofCover);
                int waterSteps=Mathf.Max(1,Mathf.CeilToInt((wetTop-wetBottom)/SampleSpacing));
                if((long)(stepsX+1)*(stepsZ+1)*(waterSteps+1)>20000L)
                    return Reject(result,"Underwater volume exceeds 20000 water samples; reduce footprint or stories.");
                for(int ix=0;ix<=stepsX;ix++)for(int iz=0;iz<=stepsZ;iz++)
                {
                    float x=candidate.x+Mathf.Lerp(min.x,max.x,(float)ix/stepsX);
                    float z=candidate.z+Mathf.Lerp(min.z,max.z,(float)iz/stepsZ);
                    for(int iy=0;iy<=waterSteps;iy++)
                    {
                        if(stopRequested!=null && stopRequested())return Reject(result,"Search time budget reached.");
                        if(!WaterUtility.isPointUnderwater(new Vector3(x,Mathf.Lerp(wetBottom,wetTop,(float)iy/waterSteps),z)))
                            return Reject(result,"Insufficient continuous water coverage over the padded base volume; find deeper water or reduce stories.");
                    }
                }
                result.ConfirmedWaterCover=wetTop-top;
                result.WaterCenter=new Vector3(candidate.x+(min.x+max.x)/2f,top,candidate.z+(min.z+max.z)/2f);
            }
            result.ClearanceBottom=bottom;result.ClearanceTop=top;
            Vector3 center = new Vector3(origin.x + (min.x + max.x) / 2f,
                (bottom + top) / 2f, origin.z + (min.z + max.z) / 2f);
            Vector3 half = new Vector3(result.Width / 2f, (top - bottom) / 2f,
                result.Depth / 2f);

            // Use the same region-based search as the working scanner, so
            // existing building roots are detected even without a collider.
            float radius = half.magnitude + 4f;
            List<RegionCoordinate> regions = new List<RegionCoordinate>();
            List<Transform> structures = new List<Transform>();
            List<Transform> barricades = new List<Transform>();
            if (stopRequested != null && stopRequested())
                return Reject(result, "Search time budget reached.");
            Regions.getRegionsInRadius(center, radius, regions);
            StructureManager.getStructuresInRadius(center, radius * radius, regions, structures);
            BarricadeManager.getBarricadesInRadius(center, radius * radius, regions, barricades);

            if (HasNearbyBuilding(structures, center, half) ||
                HasNearbyBuilding(barricades, center, half))
                return Reject(result, "Existing construction is too close to this footprint.");

            if (stopRequested != null && stopRequested())
                return Reject(result, "Search time budget reached.");
            Collider[] colliders = Physics.OverlapBox(center, half,
                Quaternion.identity, ~RayMasks.GROUND, QueryTriggerInteraction.Ignore);
            if (colliders.Length > 0)
                return Reject(result, "Spawn area obstructed by a world collider: " +
                    colliders[0].name);

            if (stopRequested != null && stopRequested())
                return Reject(result, "Search time budget reached.");
            result.Allowed = true;
            result.Reason = underwater?"Submerged seabed, sampled water cover and obstruction checks passed.":"Terrain and clearance checks passed.";
            return result;
        }

        private static bool HasNearbyBuilding(List<Transform> models, Vector3 center,
            Vector3 half)
        {
            foreach (Transform model in models)
            {
                if (model == null) continue;
                Vector3 relative = model.position - center;
                if (Mathf.Abs(relative.x) <= half.x + 2f &&
                    Mathf.Abs(relative.y) <= half.y + 3f &&
                    Mathf.Abs(relative.z) <= half.z + 2f)
                    return true;
            }
            return false;
        }

        private static bool TryGround(float x, float z, float maxSlope,
            out RaycastHit hit, out string error,bool elevationOnly=false,bool requireWater=false)
        {
            hit = default(RaycastHit);
            byte regionX, regionY;
            if (!Finite(x) || !Finite(z) ||
                !Regions.tryGetCoordinate(new Vector3(x, 0f, z), out regionX, out regionY))
            {
                error = "Location is outside world regions.";
                return false;
            }

            // Raycast against terrain only. Do not align to roofs or objects.
            if (!Physics.Raycast(new Vector3(x, 2048f, z), Vector3.down, out hit,
                4096f, RayMasks.GROUND, QueryTriggerInteraction.Ignore) ||
                !Finite(hit.point) || !Finite(hit.normal))
            {
                error = "No valid ground surface found.";
                return false;
            }

            if (!elevationOnly && Vector3.Angle(hit.normal, Vector3.up) > maxSlope)
            {
                error = "Terrain is too steep.";
                return false;
            }

            if (WaterUtility.isPointUnderwater(hit.point + Vector3.up * 0.05f) != requireWater)
            {
                error = requireWater?"Seabed sample is not underwater.":"Ground is underwater.";
                return false;
            }

            error = null;
            return true;
        }

        // Try multiple approaches outside original saved building centers.
        // Never teleport to an unchecked point if all approaches fail.
        public static bool TryFindTeleport(ActiveBase active, out Vector3 destination,
            out float facing)
        {
            destination = Vector3.zero;
            facing = active.Rotation;
            if (!Level.isLoaded || active.RecoveryBlocked ||
                !ActiveBaseManager.IsFullyTracked(active))
                return false;

            float radius = 20f;
            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (piece.Fingerprint == null)
                    return false;

                Vector3 original = new Vector3(piece.Fingerprint.X, 0f, piece.Fingerprint.Z);
                Vector3 center = new Vector3(active.Origin.x, 0f, active.Origin.z);
                radius = Mathf.Max(radius, Vector3.Distance(original, center) + 10f);

                if (ActiveBaseManager.IsAlive(piece) && piece.Model != null)
                {
                    Vector3 live = piece.Model.position;
                    live.y = 0f;
                    radius = Mathf.Max(radius, Vector3.Distance(live, center) + 10f);
                }
            }

            if (!Finite(radius) || radius > 160f)
                return false;

            for (int ring = 0; ring < 3; ring++)
            for (int i = 0; i < 16; i++)
            {
                float angle = i * (360f / 16f) * Mathf.Deg2Rad;
                float distance = radius + ring * 5f;
                float x = active.Origin.x + Mathf.Sin(angle) * distance;
                float z = active.Origin.z + Mathf.Cos(angle) * distance;
                RaycastHit hit;
                string ignored;
                if (!TryGround(x, z, 12f, out hit, out ignored))
                    continue;

                // Confirm terrain at the edge of a player-sized landing area.
                bool flat = true;
                for (int j = 0; j < 4; j++)
                {
                    float a = j * 90f * Mathf.Deg2Rad;
                    RaycastHit edge;
                    if (!TryGround(x + Mathf.Sin(a) * 0.6f, z + Mathf.Cos(a) * 0.6f,
                        12f, out edge, out ignored) ||
                        Mathf.Abs(edge.point.y - hit.point.y) > 0.25f)
                    {
                        flat = false;
                        break;
                    }
                }
                if (!flat) continue;

                Vector3 feet = hit.point + Vector3.up * 0.2f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.4f,
                    feet + Vector3.up * 1.5f, 0.35f, ~0,
                    QueryTriggerInteraction.Ignore))
                    continue;

                destination = feet;
                Vector3 look = active.Origin - destination;
                facing = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                return true;
            }
            return false;
        }

        private static Placement Reject(Placement result, string reason)
        {
            result.Allowed = false;
            result.Reason = reason;
            return result;
        }

        private static bool Finite(Vector3 v)
        {
            return Finite(v.x) && Finite(v.y) && Finite(v.z);
        }

        private static bool Finite(float f)
        {
            return !float.IsNaN(f) && !float.IsInfinity(f);
        }
    }
}
