using System;
using System.Collections.Generic;
using UnityEngine;
using SDG.Unturned;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    internal static class MultiLevelBaseManager
    {
        internal static ProceduralBaseManager.Palette Vertical(ProceduralArchetypes.Profile profile,
            ProceduralBaseManager.Palette p)
        {
            var v=ProceduralBaseManager.ReadCalibration(profile,true);
            var errors=new List<string>();
            if(!p.HasPillars || !v.HasPillars) errors.Add("four pillars required");
            if(Mathf.Abs(p.Spacing-v.Spacing)>.05f) errors.Add("foundation spacing "+p.Spacing+" vs "+v.Spacing);
            Compare(errors,"foundation",p.Floor,v.Floor);
            Compare(errors,"solid wall",p.Walls[0],v.Walls[0]);
            Compare(errors,"doorway",p.Doorway,v.Doorway);
            Compare(errors,"door",p.Door,v.Door);
            if(p.HasPillars && v.HasPillars) Compare(errors,"pillar",p.Pillars[0],v.Pillars[0]);
            if(p.Roof.Piece.ItemId==v.Roof.Piece.ItemId) errors.Add("hole roof must differ from solid roof ID "+p.Roof.Piece.ItemId);
            if(Mathf.Abs(p.Roof.Offset.y-v.Roof.Offset.y)>.15f) errors.Add("roof height "+p.Roof.Offset.y+" vs "+v.Roof.Offset.y);
            if(Mathf.Abs(p.Roof.Offset.y-v.StoryHeight)>.4f) errors.Add("story height "+v.StoryHeight+" vs roof "+p.Roof.Offset.y);
            if(profile.IsUnderwater && (!IsLockedDoor(p.Door) || !IsLockedHatch(v.Hatch)))
                errors.Add("underwater needs a verified locked door and hatch");
            if(profile.IsBlacksite && (!IsLockedHatch(v.Hatch) || v.Hatch.Piece.ItemId!=1332))
                errors.Add("Blacksite needs a locked metal hatch 1332");
            if(errors.Count>0)throw new InvalidOperationException(profile.Id+" vertical mismatch: "+string.Join("; ",errors.ToArray()));
            return v;
        }
        private static void Compare(List<string> errors,string role,ProceduralBaseManager.Prototype a,ProceduralBaseManager.Prototype b)
        {
            if(a.Piece.ItemId!=b.Piece.ItemId)errors.Add(role+" ID "+a.Piece.ItemId+" vs "+b.Piece.ItemId+" (ordinary vs vertical)");
        }
        // Two physically snapped alternating flights, each replacing a roof
        // tile. Offsets are normalized to the local cell and measured story.
        internal sealed class StairCalibration
        {
            public readonly ProceduralBaseManager.Prototype[] Stair=new ProceduralBaseManager.Prototype[2];
            public readonly ProceduralBaseManager.Prototype[] Landing=new ProceduralBaseManager.Prototype[2];
            public ProceduralBaseManager.Palette LockedDoorPalette;
        }

        private static Vector3 Pos(BasePiece p){return new Vector3(p.PositionX,p.PositionY,p.PositionZ);}
        private static Quaternion Rot(BasePiece p){return new Quaternion(p.RotationX,p.RotationY,p.RotationZ,p.RotationW);}
        private static float Horizontal(Vector3 p){p.y=0;return p.magnitude;}
        private static bool Finite(float f){return !float.IsNaN(f) && !float.IsInfinity(f);}
        private static bool SameAsset(BasePiece a,BasePiece b)
        {return a.ItemId==b.ItemId && string.Equals(a.AssetGuid,b.AssetGuid,StringComparison.OrdinalIgnoreCase);}
        private static ProceduralBaseManager.Prototype StairProto(BasePiece piece,Vector3 origin,Quaternion inverse,float y)
        {
            return new ProceduralBaseManager.Prototype{Piece=piece,
                Offset=inverse*(Pos(piece)-origin-Vector3.up*y),Rotation=inverse*Rot(piece)};
        }

        internal static StairCalibration ReadStairs(ProceduralArchetypes.Profile profile,
            ProceduralBaseManager.Palette p,ProceduralBaseManager.Palette v)
        {
            var template=TemplateManager.Load(profile.Calibration+"_stairs");
            if(template==null || template.Pieces==null || template.Pieces.Count!=18)
                throw new InvalidOperationException("Stair sample needs 18 pieces: 2 foundations, 12 pillars, 2 stairs, 2 solid roofs.");
            var allowed=RaidSettingsManager.Get().StairIds();
            var floors=new List<BasePiece>();var pillars=new List<BasePiece>();
            var stairs=new List<BasePiece>();var landings=new List<BasePiece>();
            foreach(var piece in template.Pieces)
            {
                Guid guid;
                if(piece==null || piece.IsBarricade || !Guid.TryParse(piece.AssetGuid,out guid))
                    throw new InvalidOperationException("Stair sample must contain only identified structures.");
                var asset=Assets.find(guid) as ItemStructureAsset;
                if(asset==null || asset.id!=piece.ItemId)throw new InvalidOperationException("Stair sample asset missing/changed.");
                Vector3 pos=Pos(piece);Quaternion q=Rot(piece);
                float norm=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;
                if(!Finite(pos.x)||!Finite(pos.y)||!Finite(pos.z)||pos.magnitude>100 ||
                    !Finite(norm)||norm<.9f||norm>1.1f)
                    throw new InvalidOperationException("Invalid stair sample transform.");
                string kind=asset.construct.ToString().ToUpperInvariant();
                if(kind=="FLOOR" && SameAsset(piece,p.Floor.Piece))floors.Add(piece);
                else if(kind=="PILLAR" && SameAsset(piece,p.Pillars[0].Piece))pillars.Add(piece);
                else if(kind=="ROOF" && SameAsset(piece,p.Roof.Piece))landings.Add(piece);
                else if(kind=="ROOF" && allowed.Contains(piece.ItemId) && piece.ItemId!=v.Roof.Piece.ItemId)stairs.Add(piece);
                else throw new InvalidOperationException("Unexpected stair sample piece "+piece.ItemId+" ("+kind+"). Match ordinary palette and allowed stair IDs.");
            }
            if(floors.Count!=2 || pillars.Count!=12 || stairs.Count!=2 || landings.Count!=2 ||
                !SameAsset(stairs[0],stairs[1]))
                throw new InvalidOperationException("Stair sample needs matching two flights, two ordinary roof landings and twelve ordinary pillars.");
            stairs.Sort((a,b)=>a.PositionY.CompareTo(b.PositionY));
            landings.Sort((a,b)=>a.PositionY.CompareTo(b.PositionY));
            // The lower flight identifies A, the adjacent landing column B.
            if(Horizontal(Pos(stairs[0])-Pos(floors[0]))>Horizontal(Pos(stairs[0])-Pos(floors[1])))
            {var tmp=floors[0];floors[0]=floors[1];floors[1]=tmp;}
            Vector3 a0=Pos(floors[0]),b0=Pos(floors[1]),delta=b0-a0;
            if(Mathf.Abs(delta.y)>.1f || Mathf.Abs(Horizontal(delta)-p.Spacing)>.10f)
                throw new InvalidOperationException("Snap two matching foundations side by side on one level.");
            delta.y=0;
            Vector3 axisX=delta.normalized;
            Vector3 axisZ=Quaternion.Euler(0,-90,0)*axisX;
            Quaternion inverse=Quaternion.Inverse(Quaternion.LookRotation(axisZ,Vector3.up));
            float h=v.StoryHeight;
            // Both flights must be above different cells and exactly one story apart.
            // Stair pivot may differ from solid roof pivot; preserve the measured offset.
            float firstY=Pos(stairs[0]).y-a0.y;
            if(Horizontal(Pos(stairs[0])-a0)>p.Spacing*.32f ||
                Horizontal(Pos(stairs[1])-b0)>p.Spacing*.32f ||
                firstY<-.5f || firstY>h+.5f ||
                Mathf.Abs(Pos(stairs[1]).y-Pos(stairs[0]).y-h)>.15f ||
                Horizontal(Pos(landings[0])-b0)>.35f || Horizontal(Pos(landings[1])-a0)>.35f ||
                Mathf.Abs(Pos(landings[0]).y-b0.y-h)>.15f ||
                Mathf.Abs(Pos(landings[1]).y-a0.y-2*h)>.15f)
                throw new InvalidOperationException("Use staircase A + solid roof B on level 1, then staircase B + solid roof A on level 2.");
            // The two flights should be opposite in yaw (switchback), using
            // the same native asset orientation up to the 180-degree yaw.
            if(Quaternion.Angle(Quaternion.Euler(0,180,0)*Rot(stairs[0]),Rot(stairs[1]))>5f)
                throw new InvalidOperationException("Second staircase must face opposite the first (180 degree switchback).");
            // Verify all six shared corner pillars on each of the two stories.
            var occupied=new HashSet<int>();float half=p.Spacing/2f;
            foreach(var pillar in pillars)
            {
                Vector3 at=inverse*(Pos(pillar)-a0);
                int ix=Mathf.RoundToInt((at.x+half)/p.Spacing);
                int iz=at.z<0?0:1;
                int level=Mathf.RoundToInt((at.y-p.Pillars[0].Offset.y)/h);
                if(ix<0 || ix>2 || iz<0 || iz>1 || level<0 || level>1 ||
                    Mathf.Abs(at.x-(ix*p.Spacing-half))>.4f ||
                    Mathf.Abs(at.z-(iz==0?-half:half))>.4f ||
                    Mathf.Abs(at.y-(p.Pillars[0].Offset.y+level*h))>.2f ||
                    !occupied.Add(level*6+ix*2+iz))
                    throw new InvalidOperationException("Snap six distinct pillars per story at shared foundation corners.");
            }
            if(occupied.Count!=12)throw new InvalidOperationException("Missing staircase bay pillars.");
            var result=new StairCalibration();
            result.Stair[0]=StairProto(stairs[0],a0,inverse,0);
            result.Landing[0]=StairProto(landings[0],b0,inverse,0);
            result.Stair[1]=StairProto(stairs[1],b0,inverse,h);
            result.Landing[1]=StairProto(landings[1],a0,inverse,h);
            return result;
        }

        // Use the native lock flag when it is publicly exposed; never assume
        // a wooden door is secured. Known locked vanilla doors are the safe
        // fallback for older server assemblies with no public lock member.
        internal static bool IsLockedDoor(ProceduralBaseManager.Prototype door)
        {return IsLockedBarricade(door,"DOOR");}

        internal static bool IsLockedHatch(ProceduralBaseManager.Prototype hatch)
        {return IsLockedBarricade(hatch,"HATCH");}

        private static bool IsLockedBarricade(ProceduralBaseManager.Prototype door,string kind)
        {
            Guid guid;
            if(door==null || !Guid.TryParse(door.Piece.AssetGuid,out guid))return false;
            var asset=Assets.find(guid) as ItemBarricadeAsset;
            if(asset==null || asset.id!=door.Piece.ItemId ||
                !string.Equals(asset.build.ToString(),kind,StringComparison.OrdinalIgnoreCase))return false;
            foreach(string name in new[]{"isLocked","IsLocked","locked","Locked"})
            {
                var property=asset.GetType().GetProperty(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public);
                if(property!=null && property.PropertyType==typeof(bool) && property.GetIndexParameters().Length==0)
                {
                    try{return (bool)property.GetValue(asset,null);}catch{return false;}
                }
                var field=asset.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public);
                if(field!=null && field.FieldType==typeof(bool))
                {
                    try{return (bool)field.GetValue(asset);}catch{return false;}
                }
            }
            // Vanilla metal hatch ID 1332; require matching asset and HATCH kind above.
            if(kind=="HATCH")return asset.id==1332;
            return asset.id==284 || asset.id==286 || asset.id==378;
        }

        internal static ProceduralBaseManager.Palette ReadStairDoor(ProceduralArchetypes.Profile profile,
            ProceduralBaseManager.Palette ordinary)
        {
            if(IsLockedDoor(ordinary.Door))return ordinary;
            // Optional full ordinary calibration with a native locked door.
            // Use its own measured doorway/door transforms as a rigid pair;
            // never guess a new door prefab's pivot from the wooden door.
            var sample=ProceduralBaseManager.ReadCalibration(profile,false,profile.Calibration+"_stairdoor");
            if(!sample.HasPillars || !ordinary.HasPillars ||
                Mathf.Abs(sample.Spacing-ordinary.Spacing)>.05f ||
                !SameAsset(sample.Floor.Piece,ordinary.Floor.Piece) ||
                !SameAsset(sample.Roof.Piece,ordinary.Roof.Piece) ||
                !SameAsset(sample.Walls[0].Piece,ordinary.Walls[0].Piece) ||
                !SameAsset(sample.Doorway.Piece,ordinary.Doorway.Piece) ||
                !SameAsset(sample.Pillars[0].Piece,ordinary.Pillars[0].Piece) ||
                !IsLockedDoor(sample.Door))
                throw new InvalidOperationException("Stairwell door sample must match ordinary structure palette and use a native locked door (284, 286 or 378, or verified locked workshop door).");
            return sample;
        }

        private static StairCalibration ChooseStairs(MultiLevelLayout m,ProceduralBaseManager.Palette p,ProceduralBaseManager.Palette v)
        {
            m.VerticalAccessReport=m.Stories>1 || m.Rooftop?"Ladder":"No vertical access needed";
            if(m.Stories<2)return null;
            var settings=RaidSettingsManager.Get();
            int chance=settings.StairChanceFor(m.Core.Archetype);
            if(chance==0 || new System.Random(m.Core.Seed ^ 0x4AB271).Next(100)>=chance)return null;
            int a,side;
            if(!m.TryFindStairBay(settings.StaircaseMinCoreCells,out a,out side))
            {m.VerticalAccessReport="Ladder fallback: no supported two-cell stair bay with spare core space";return null;}
            StairCalibration sample;
            try {sample=ReadStairs(m.Core.Archetype,p,v);}
            catch(Exception ex)
            {
                if(!(ex is InvalidOperationException || ex is System.IO.IOException || ex is System.IO.InvalidDataException ||
                    ex is ArgumentException || ex is Newtonsoft.Json.JsonException))throw;
                m.VerticalAccessReport="Ladder fallback: stair calibration missing/invalid";
                Rocket.Core.Logging.Logger.Log("RaidableBases stairs "+m.Core.Archetype.Id+": "+ex.Message);
                return null;
            }
            try {sample.LockedDoorPalette=ReadStairDoor(m.Core.Archetype,p);}
            catch(Exception ex)
            {
                if(!(ex is InvalidOperationException || ex is System.IO.IOException || ex is System.IO.InvalidDataException ||
                    ex is ArgumentException || ex is Newtonsoft.Json.JsonException))throw;
                m.VerticalAccessReport="Ladder fallback: locked stairwell door sample missing/invalid";
                Rocket.Core.Logging.Logger.Log("RaidableBases stair door "+m.Core.Archetype.Id+": "+ex.Message);
                return null;
            }
            m.ReserveStairBay(a,side);
            m.VerticalAccessReport="Switchback stairs | Secured stairwell doors/floor: "+m.StairDoorsPerFloor;
            return sample;
        }

        internal static BaseTemplate Build(MultiLevelLayout m)
        {
            m.PieceLimit=RaidSettingsManager.Get().TowerPieceLimit;
            bool sky=m.Core.Archetype.IsSkybase;
            if(sky)SkySiteManager.ValidateLayout(m,RaidSettingsManager.Get());
            bool underwater=m.Core.Archetype.IsUnderwater;
            if(underwater)UnderwaterSiteManager.ValidateLayout(m,RaidSettingsManager.Get());
            m.TallInteriorLimit=m.Stories>=MultiLevelLayout.ExtendedTowerMinStories &&
                RaidLootSettingsManager.Get().AdvancedProceduralStorage?RaidSettingsManager.Get().TallTowerMaxFurnishedRooms:0;
            bool blacksite=m.Core.Archetype.IsBlacksite;
            if(blacksite)BlacksiteManager.ValidateLayout(m);
            var p=ProceduralBaseManager.ReadCalibration(m.Core.Archetype);
            if(blacksite)BlacksiteManager.ValidatePalette(p);
            if(underwater && (!p.HasPillars || !IsLockedDoor(p.Door)))throw new InvalidOperationException("Underwater sample requires four pillars and a verified locked door (e.g. metal door 378).");
            var v=m.Stories>1 || m.Rooftop ? Vertical(m.Core.Archetype,p) : null;
            if(blacksite && (v==null || !IsLockedHatch(v.Hatch) || v.Hatch.Piece.ItemId!=1332))
                throw new InvalidOperationException("Blacksite requires a calibrated locked metal hatch (1332).");
            if(underwater && v!=null && !IsLockedHatch(v.Hatch))throw new InvalidOperationException("Underwater vertical sample requires a verified locked hatch.");
            if(!p.HasPillars && (m.Footprint.Count>1 || m.Stories>1))
                throw new InvalidOperationException("Four corner pillars required.");
            StairCalibration staircase;
            if(sky && m.Rooftop)
            {
                // A protected hatch is a closed entry; the existing open
                // switchback stair is not a secure roof entry.
                if(v==null || !IsLockedHatch(v.Hatch))
                    throw new InvalidOperationException("Skybase rooftop needs a verified locked hatch in proc_calibration_skybase_vertical (vanilla metal hatch 1332).");
                m.VerticalAccessReport="Secured ladder / locked rooftop hatch";
                staircase=null;
            }
            else if(underwater)
            {
                // Basic and specialized submerged bases both use an unobstructed
                // swimming shaft and locked hatch, never stairs or ladders.
                m.VerticalAccessReport=m.Stories>1?"Swim shaft / locked underwater hatch (no ladder)":"No vertical access needed";
                staircase=null;
            }
            else if(blacksite){staircase=null;m.VerticalAccessReport="Blacksite locked ladder hatches";}
            else staircase=ChooseStairs(m,p,v);
            var f=m.Footprint;
            var triangle=m.TriangleCount>0?AdvancedGeometryManager.ReadTriangle(m.Core.Archetype,p):null;
            // The lower polygon roof doubles as the upper triangle's floor.
            // Reject a vertical calibration that would leave a gap at the seam.
            if(triangle!=null && m.StackTriangles && m.Stories>1 &&
                Mathf.Abs(triangle.Roof.Offset.y-v.StoryHeight)>.2f)
                throw new InvalidOperationException(m.Core.Archetype.Id+" stacked triangle roof height must match vertical story height (within 0.2).");
            var rampart=m.RampartEdges.Count>0?AdvancedGeometryManager.ReadRampart(m.Core.Archetype,p):null;
            var result=new BaseTemplate { Name=m.Core.Archetype.TemplateName, Pieces=new List<BasePiece>() };
            var barricades=new List<BasePiece>();
            float cx=(f.MinX+f.MaxX)/2f,cz=(f.MinZ+f.MaxZ)/2f;
            for(int level=0;level<m.Stories;level++)
            {
                var vertices=new HashSet<int>();
                var supports=new List<BasePiece>(); var walls=new List<BasePiece>(); var roofs=new List<BasePiece>();
                for(int x=f.MinX;x<=f.MaxX;x++) for(int z=f.MinZ;z<=f.MaxZ;z++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    if(!m.ContainsAt(level,k))continue;
                    var at=new Vector3((x-cx)*p.Spacing, v==null?0:level*v.StoryHeight,(z-cz)*p.Spacing);
                    if(level==0) result.Pieces.Add(ProceduralBaseManager.Copy(p.Floor,at));
                    bool shaft=v!=null && m.IsAccessCell(k);
                    bool opening=shaft && (level<m.Stories-1 || m.Rooftop);
                    // Treat the calibrated roof/hatch (and above-water ladder) as one rigid assembly.
                    // Keep the measured tile orientation at every story; only
                    // the cell position and final whole-base yaw are applied.
                    var roof=opening?v.Roof:p.Roof;
                    if(opening && staircase!=null)
                    {
                        int parity=level%2;
                        bool flight=k==(parity==0?m.StairA:m.StairB);
                        var measured=flight?staircase.Stair[parity]:staircase.Landing[parity];
                        roof=ProceduralBaseManager.Rotate(measured,(m.StairSide-1)*90f);
                    }
                    roofs.Add(ProceduralBaseManager.Copy(roof,at));
                    if(opening && staircase==null)
                    {
                        if(!underwater)barricades.Add(ProceduralBaseManager.Copy(v.Ladder,at));
                        barricades.Add(ProceduralBaseManager.Copy(v.Hatch,at));
                    }
                    if(p.HasPillars) for(int c=0;c<4;c++)
                    {
                        int vx=x*2+((c&1)==0?-1:1),vz=z*2+((c&2)==0?-1:1);
                        if(vertices.Add((vx+2)*32+vz+2))supports.Add(ProceduralBaseManager.Copy(p.Pillars[c],at));
                    }
                    for(int s=0;s<4;s++)
                    {
                        int e=MultiLevelLayout.Edge(k,s), n=MultiLevelLayout.Adj(k,s);
                        bool outer=!m.ContainsAt(level,n);
                        int shared=MultiLevelLayout.Shared(k,s);
                        if(!outer && e!=shared)continue;
                        bool door=outer ? level==0 && e==m.Entrance : m.HasDoorAt(level,shared);
                        if(door)
                        {
                            // Only stairwell boundary doors use the verified
                            // locked palette; all other doors keep ordinary material.
                            var doorPalette=staircase!=null && m.IsStairBoundary(level,shared)
                                ?staircase.LockedDoorPalette:p;
                            float angle=(s-doorPalette.DoorSide)*90f;
                            walls.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(doorPalette.Doorway,angle),at));
                            barricades.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(doorPalette.Door,angle),at));
                        }
                        else if(outer || m.HasWallAt(level,shared))walls.Add(ProceduralBaseManager.Copy(p.Walls[s],at));
                    }

                }
                if(triangle!=null)
                {
                    foreach(int edge in m.TriangleEdgesAt(level))
                    {
                        int k=edge/4;
                        var at=new Vector3((k/ProceduralLayout.Grid-cx)*p.Spacing,v==null?0:level*v.StoryHeight,(k%ProceduralLayout.Grid-cz)*p.Spacing);
                        float angle=(edge%4-triangle.Side)*90f;
                        // Only ground level gets a foundation. The previous
                        // story's roof already supplies the upper floor.
                        if(level==0)result.Pieces.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(triangle.Floor,angle),at));
                        supports.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(triangle.Tip,angle),at));
                        foreach(var w in triangle.Walls)walls.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(w,angle),at));
                        roofs.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(triangle.Roof,angle),at));
                    }
                }
                result.Pieces.AddRange(supports);result.Pieces.AddRange(walls);result.Pieces.AddRange(roofs);
                if(level==m.Stories-1 && rampart!=null)
                    foreach(int edge in m.RampartEdges)
                    {
                        int k=edge/4;
                        var at=new Vector3((k/ProceduralLayout.Grid-cx)*p.Spacing,level*v.StoryHeight,(k%ProceduralLayout.Grid-cz)*p.Spacing);
                        result.Pieces.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(rampart.Piece,(edge%4-rampart.Side)*90f),at));
                    }
            }
            result.Pieces.AddRange(barricades);
            // A tall shell that already exceeds the cap cannot fit additional systems.
            if(result.Pieces.Count>m.PieceLimit)
                throw new InvalidOperationException("Tower shell needs "+result.Pieces.Count+
                    " pieces (limit "+m.PieceLimit+"). Reduce cells, stories or honeycomb, increase setbacks, or adjust TowerPieceLimit.");
            // The active-defense manager independently gates skybases and leaves
            // ground behavior unchanged. Use measured height even for a one-story skybase.
            ActiveDefenseManager.Apply(result,p,m.Core,m,v==null?(sky?p.Roof.Offset.y:0):v.StoryHeight);
            // Reserve the complete perimeter before optional tall furnishings.
            // Legacy towers retain their original allocation order.
            var roomSettings=RaidSettingsManager.Get();
            bool denseGround=!sky && (roomSettings.InteriorDensityEnabled || roomSettings.GroundRoomExpansionApplies(m.Core,m)) &&
                RaidLootSettingsManager.Get().AdvancedProceduralStorage;
            if(!sky && m.TallInteriorLimit>0)PerimeterDefenseManager.Apply(result,p,m.Core,m);
            else if(denseGround)PerimeterDefenseManager.Apply(result,p,m.Core,m);
            ProceduralStorageManager.Add(result,p,m.Core,m,v==null?0:v.StoryHeight);
            if(!sky && m.TallInteriorLimit==0 && !denseGround)PerimeterDefenseManager.Apply(result,p,m.Core,m);
            if(result.Pieces.Count>m.PieceLimit)throw new InvalidOperationException("Tower needs "+result.Pieces.Count+" pieces (limit "+m.PieceLimit+"). Reduce cells, stories or defenses, increase setbacks, or adjust TowerPieceLimit.");
            return result;
        }
    }
}
