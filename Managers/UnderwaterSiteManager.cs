using System;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // First submerged beta. Geometry is generated from an independent
    // measured palette, anchored to terrain and checked in actual water.
    // Used by manual and automatic dedicated searches; no dry-ground fallback.
    internal static class UnderwaterSiteManager
    {
        internal static void ValidateLayout(MultiLevelLayout layout,RaidSettings settings)
        {
            if(layout==null || !layout.Core.Archetype.IsUnderwater || !settings.UnderwaterBaseEnabled)
                throw new InvalidOperationException("Underwater generation is disabled. Set UnderwaterBaseEnabled=true and /rb reloadsettings.");
            if(layout.Core.Archetype.IsBlacksite)
            {
                BlacksiteManager.ValidateLayout(layout);
            }
            else if(layout.Core.Archetype.IsSpecializedUnderwater)
            {
                if(!settings.UnderwaterSpecializedEnabled)
                    throw new InvalidOperationException("Specialized underwater layouts are disabled. Set UnderwaterSpecializedEnabled=true.");
                if(layout.Core.Count>settings.UnderwaterSpecializedMaxCells || layout.Core.Count>16 ||
                    layout.Footprint.Count>settings.UnderwaterSpecializedMaxFootprint || layout.Footprint.Count>20)
                    throw new InvalidOperationException("Specialized underwater exceeds configured core or total footprint limit.");
                if(layout.Stories>settings.UnderwaterSpecializedMaxStories || layout.Stories>4)
                    throw new InvalidOperationException("Specialized underwater exceeds configured story limit "+settings.UnderwaterSpecializedMaxStories+".");
            }
            else
            {
                if(layout.Core.Count>settings.UnderwaterMaxCells || layout.Core.Count>8 || layout.Footprint.Count>12)
                    throw new InvalidOperationException("Underwater exceeds configured core cell limit or 12-cell total footprint.");
                if(layout.Stories>settings.UnderwaterMaxStories || layout.Stories>2)
                    throw new InvalidOperationException("Underwater exceeds configured story limit "+settings.UnderwaterMaxStories+".");
            }
            if(layout.Setback!=0 || layout.TriangleCount!=0 || layout.RampartCount!=0 || layout.Rooftop)
                throw new InvalidOperationException("Underwater beta uses closed square shells only; setback, triangles and ramparts must be 0.");
        }

        internal static int Bulkheads(ProceduralArchetypes.Profile profile,int cells,int requested,RaidSettings settings)
        {
            if(!profile.IsSpecializedUnderwater || !settings.UnderwaterSpecializedAutoBulkheads ||
                requested<0 || requested>6 || cells<=1)return requested;
            int target=profile.Style==ProceduralArchetypes.Shape.SubVault?cells-1:
                profile.Style==ProceduralArchetypes.Shape.SubFortress?Math.Max(3,cells/2):Math.Max(1,cells/3);
            return Math.Max(requested,Math.Min(6,Math.Min(cells-1,target)));
        }

        internal static TerrainManager.Placement Evaluate(BaseTemplate template,Vector3 candidate,
            float yaw,float lift,RaidSettings settings,Func<bool> stopRequested=null)
        {
            return TerrainManager.EvaluateUnderwater(template,candidate,yaw,lift,settings,stopRequested);
        }
    }
}
