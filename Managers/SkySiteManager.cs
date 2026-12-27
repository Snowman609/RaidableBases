using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Manual aerial beta. Share asset/geometry validation and the highest
    // terrain elevation reference, but validate obstructions only in the
    // actual air volume. No ground-level placement approval is required.
    internal static class SkySiteManager
    {
        internal const int MaxStories = MultiLevelLayout.MaxStories;
        private const float Padding=3f;
        private const float CeilingMargin=.05f; // keep padded roof strictly inside native world bounds

        internal static void ValidateLayout(MultiLevelLayout layout,RaidSettings settings)
        {
            if(!layout.Core.Archetype.IsSkybase || !settings.SkybaseEnabled)
                throw new InvalidOperationException("Skybase generation is disabled. Set SkybaseEnabled=true in RaidSettings.xml, reloadsettings.");
            if(layout.Stories>MaxStories || layout.Stories>settings.SkybaseMaxStories)
                throw new InvalidOperationException("Skybase exceeds configured story limit "+settings.SkybaseMaxStories+".");
            if(layout.Core.Count>ProceduralLayout.SkyMaxCells || layout.Core.Count>settings.SkybaseMaxCells)
                throw new InvalidOperationException("Skybase exceeds configured core cell limit "+settings.SkybaseMaxCells+".");
        }

        internal static TerrainManager.Placement Evaluate(BaseTemplate template,Vector3 candidate,
            float yaw,float lift,RaidSettings settings,bool landingPad=false,Func<bool> stopRequested=null)
        {
            if(!settings.SkybaseEnabled || template==null || !ProceduralArchetypes.IsSkybaseName(template.Name))
                return new TerrainManager.Placement{Allowed=false,Origin=candidate,Reason="Skybase placement disabled or wrong template identity."};
            float requestedMin=settings.SkybaseRandomHeightEnabled?settings.SkybaseMinHeight:settings.SkybaseHeight;
            float requestedMax=settings.SkybaseRandomHeightEnabled?settings.SkybaseMaxHeight:settings.SkybaseHeight;
            if(!Finite(requestedMin) || !Finite(requestedMax) || requestedMin<15f || requestedMax<requestedMin || requestedMax>1024f)
                return new TerrainManager.Placement{Allowed=false,Origin=candidate,Reason="Invalid skybase elevation range (15-1024 m; min <= max)."};

            // Keep template integrity, footprint/height caps, region bounds
            // and the existing dry-land beta policy. Steepness and height
            // variation below the base are informational, not prohibitions.
            var site=TerrainManager.EvaluateSkyReference(template,candidate,yaw,lift,settings,stopRequested);
            if(!site.Allowed)return site;
            site.Allowed=false; // a reference is NOT a placement approval

            Quaternion q=Quaternion.Euler(0f,yaw,0f);
            Vector3 min=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
            Vector3 max=new Vector3(float.MinValue,float.MinValue,float.MinValue);
            foreach(var piece in template.Pieces)
            {
                if(stopRequested!=null && stopRequested())return Reject(site,"Search time budget reached.");
                Vector3 rotated=q*new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                min=Vector3.Min(min,rotated);max=Vector3.Max(max,rotated);
            }
            // Elevation is the same offset above the terrain-aligned reference
            // as the original fixed setting. Intersect the requested range with
            // the legal interval for this particular footprint and roof.
            float maxWorldTop=Level.HEIGHT;
            float legalMin=Mathf.Max(requestedMin,site.HighestGround-site.Origin.y-min.y+Padding+CeilingMargin);
            float legalMax=Mathf.Min(requestedMax,maxWorldTop-site.Origin.y-max.y-Padding-(landingPad?8f:0f)-CeilingMargin);
            if(!Finite(maxWorldTop) || !Finite(legalMin) || !Finite(legalMax) || legalMin>legalMax)
                return Reject(site,"Skybase requested elevation range cannot fit between terrain and world ceiling (Y "+maxWorldTop.ToString("0")+"; includes padded roof).");
            float selectedHeight=legalMin==legalMax?legalMin:UnityEngine.Random.Range(legalMin,legalMax);
            Vector3 skyOrigin=site.Origin+Vector3.up*selectedHeight;
            Vector3 lower=skyOrigin+min-Vector3.one*Padding;
            Vector3 upper=skyOrigin+max+Vector3.one*Padding;
            // Check conservative extra overhead for the reserved roof deck.
            // This is an obstruction test, not a guarantee of rotor fit.
            if(landingPad)upper.y+=8f;
            if(!Finite(lower.x) || !Finite(lower.y) || !Finite(lower.z) ||
                !Finite(upper.x) || !Finite(upper.y) || !Finite(upper.z) ||
                lower.y<=site.HighestGround || upper.y>maxWorldTop || !Level.isPointWithinValidHeight(upper.y))
                return Reject(site,"Skybase aerial bounds exceed safe beta clearance.");

            Vector3 center=(lower+upper)*.5f,half=(upper-lower)*.5f;
            float radius=half.magnitude+4f;
            var regions=new List<RegionCoordinate>();
            var structures=new List<Transform>();
            var barricades=new List<Transform>();
            if(stopRequested!=null && stopRequested())return Reject(site,"Search time budget reached.");
            Regions.getRegionsInRadius(center,radius,regions);
            StructureManager.getStructuresInRadius(center,radius*radius,regions,structures);
            BarricadeManager.getBarricadesInRadius(center,radius*radius,regions,barricades);
            if(stopRequested!=null && stopRequested())return Reject(site,"Search time budget reached.");
            if(HasNearbyBuilding(structures,center,half) || HasNearbyBuilding(barricades,center,half))
                return Reject(site,"Existing construction obstructs skybase volume.");

            // All layers including terrain: the aerial volume should not
            // intersect an island, object, vehicle, player or other collider.
            if(stopRequested!=null && stopRequested())return Reject(site,"Search time budget reached.");
            Collider[] colliders=Physics.OverlapBox(center,half,Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
            if(colliders.Length>0)
                return Reject(site,"Skybase airspace obstructed by collider: "+colliders[0].name);

            if(stopRequested!=null && stopRequested())return Reject(site,"Search time budget reached.");
            // Only a fully approved actual aerial volume receives a new origin.
            site.Origin=skyOrigin;
            site.SkyElevation=selectedHeight;
            site.ClearanceBottom=lower.y;
            site.ClearanceTop=upper.y;
            site.Allowed=true;
            site.Reason="Elevated airspace checks passed (ground slope and objects below ignored).";
            return site;
        }

        private static bool HasNearbyBuilding(List<Transform> models,Vector3 center,Vector3 half)
        {
            foreach(var model in models)
            {
                if(model==null)continue;
                Vector3 d=model.position-center;
                if(Mathf.Abs(d.x)<=half.x+2f && Mathf.Abs(d.y)<=half.y+3f && Mathf.Abs(d.z)<=half.z+2f)
                    return true;
            }
            return false;
        }

        private static TerrainManager.Placement Reject(TerrainManager.Placement site,string reason)
        {site.Allowed=false;site.Reason=reason;return site;}

        private static bool Finite(float value){return !float.IsNaN(value) && !float.IsInfinity(value);}
    }
}
