using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using SDG.Unturned;
using SDG.Framework.Water;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Per-template placement manifest; all defense pieces themselves are ordinary
    // BasePieces and are spawned, fingerprinted, persisted and removed by the
    // existing raid lifecycle. No new world registry or special trap hooks.
    internal static class PerimeterDefenseManager
    {
        private static readonly string[] Types={"wire","spikes","sandbags","barrier","fence"};
        private sealed class Sample
        {
            public BasePiece Piece;
            public Vector3 Pos;
            public Quaternion Rot;
        }
        private sealed class Variant
        {
            public string Role,Name;
            public ProceduralBaseManager.Prototype Prototype;
            public float RingPitch;
        }
        private sealed class GateSample
        {
            public List<ProceduralBaseManager.Prototype> Pieces=new List<ProceduralBaseManager.Prototype>();
        }
        private sealed class Slot
        {
            public string Role;
            public BasePiece Piece;
            public float CalibratedY,HalfSpan=.5f;
            public Vector3 Tangent=Vector3.right;
            public bool GateAssembly;
        }
        private sealed class Manifest
        {
            public List<Slot> Slots=new List<Slot>();
            public bool FullRing,GateFixedPitch;
            public float Pitch;
            public Vector3 GateAnchor,GateTangent;
            public float GateHalfSpan;
        }
        private static readonly ConditionalWeakTable<BaseTemplate,Manifest> manifests=
            new ConditionalWeakTable<BaseTemplate,Manifest>();

        internal static List<string> ParseTypes(string input)
        {
            if(input==null || input.Length>100)throw new InvalidOperationException("Invalid PerimeterTypes.");
            var result=new List<string>();
            foreach(string part in input.Split(','))
            {
                string role=part.Trim().ToLowerInvariant();
                if(role.Length==0)continue;
                if(Array.IndexOf(Types,role)<0 || result.Contains(role))
                    throw new InvalidOperationException("Unknown or duplicate perimeter type: "+role);
                result.Add(role);
            }
            return result;
        }
        private static bool Finite(float value){return !float.IsNaN(value)&&!float.IsInfinity(value);}
        private static float Horizontal(Vector3 v){return Mathf.Sqrt(v.x*v.x+v.z*v.z);}
        private static Vector3 Position(BasePiece p){return new Vector3(p.PositionX,p.PositionY,p.PositionZ);}
        private static string SharedName(string role){return "proc_calibration_perimeter_"+role;}
        private static string SampleName(ProceduralArchetypes.Profile profile,string role,HashSet<string> names)
        {
            string specific=profile.Calibration+"_perimeter_"+role;
            if(names.Contains(specific))return specific;
            string shared=SharedName(role);
            return names.Contains(shared)?shared:null;
        }
        private static bool ValidBuild(string role,ItemBarricadeAsset asset)
        {
            if(asset is ItemStorageAsset)return false;
            string kind=asset.build.ToString().ToUpperInvariant();
            if(role=="wire")return kind=="WIRE";
            if(role=="spikes")return kind=="SPIKE";
            // Dedicated fence role; the game also classifies both as SPIKE.
            // Keep the legacy spikes role intact for existing calibrations.
            if(role=="fence")return kind=="SPIKE" && (asset.id==1119 || asset.id==1131);
            return (role=="sandbags" || role=="barrier") && (kind=="FORTIFICATION" || kind=="BARRICADE");
        }
        private static Variant Read(ProceduralArchetypes.Profile profile,ProceduralBaseManager.Palette palette,string role,string name)
        {
            if(Array.IndexOf(Types,role)<0)throw new ArgumentException("Use wire, spikes, sandbags, barrier or fence.");
            var template=TemplateManager.Load(name);
            if(template==null || template.Pieces==null || (template.Pieces.Count!=3 && template.Pieces.Count!=4))
                throw new InvalidOperationException(name+": expected two square foundations and one exterior barricade, or two touching matching barricades.");
            var floors=new List<Sample>();
            var defenses=new List<Sample>();
            foreach(var piece in template.Pieces)
            {
                Guid guid;
                if(piece==null || !Guid.TryParse(piece.AssetGuid,out guid))
                    throw new InvalidOperationException("Invalid perimeter sample GUID.");
                ItemAsset asset=Assets.find(guid) as ItemAsset;
                if(asset==null || asset.id!=piece.ItemId)throw new InvalidOperationException("Missing or changed perimeter asset.");
                var pos=Position(piece);
                var rot=new Quaternion(piece.RotationX,piece.RotationY,piece.RotationZ,piece.RotationW);
                float norm=rot.x*rot.x+rot.y*rot.y+rot.z*rot.z+rot.w*rot.w;
                if(!Finite(pos.x)||!Finite(pos.y)||!Finite(pos.z)||pos.magnitude>100||!Finite(norm)||norm<.9f||norm>1.1f)
                    throw new InvalidOperationException("Invalid perimeter transform.");
                var sample=new Sample{Piece=piece,Pos=pos,Rot=rot};
                if(piece.IsBarricade)
                {
                    var barricade=asset as ItemBarricadeAsset;
                    if(defenses.Count>=2 || barricade==null || !ValidBuild(role,barricade))
                        throw new InvalidOperationException("Wrong barricade build type for "+role+".");
                    defenses.Add(sample);
                }
                else
                {
                    var structure=asset as ItemStructureAsset;
                    if(structure==null || !string.Equals(structure.construct.ToString(),"FLOOR",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Use square foundations only for the perimeter reference.");
                    floors.Add(sample);
                }
            }
            if(floors.Count!=2 || defenses.Count<1 || defenses.Count>2 || floors[0].Piece.ItemId!=floors[1].Piece.ItemId)
                throw new InvalidOperationException("Expected two identical square foundations and one or two matching defenses.");
            // Find the centered reference defense. A paired sample adds one
            // touching piece along the same straight line, not another row.
            bool fence=role=="fence";
            float centerTolerance=fence ? .75f : .3f;
            float maxPitch=fence?8f:5f;
            var rejected=new List<string>();
            foreach(var defense in defenses)
            {
                Sample anchor=Horizontal(defense.Pos-floors[0].Pos)<Horizontal(defense.Pos-floors[1].Pos)?floors[0]:floors[1];
                Sample other=ReferenceEquals(anchor,floors[0])?floors[1]:floors[0];
                Vector3 d=other.Pos-anchor.Pos;
                if(Mathf.Abs(d.y)>.1f || Mathf.Abs(Horizontal(d)-palette.Spacing)>.05f)
                    throw new InvalidOperationException("Reference floor spacing/level must match the normal calibration.");
                if(!string.Equals(name,SharedName(role),StringComparison.OrdinalIgnoreCase) &&
                    anchor.Piece.ItemId!=palette.Floor.Piece.ItemId)
                    throw new InvalidOperationException("Archetype-specific reference floor material must match.");
                d.y=0;
                var inv=Quaternion.Inverse(Quaternion.LookRotation(Quaternion.Euler(0,-90,0)*d.normalized,Vector3.up));
                Vector3 offset=inv*(defense.Pos-anchor.Pos);
                float gap=-offset.x-palette.Spacing/2f;
                // Tall native fence pivots may be higher than low traps;
                // retain the actual calibrated height, within a bounded range.
                // The wide native fence can be slightly off-center; ring
                // placement re-anchors its horizontal pivot onto the line.
                if(gap<.75f || gap>2.5f || Mathf.Abs(offset.z)>centerTolerance ||
                    offset.y< -1.2f || offset.y>(fence?2.5f:1.2f))
                {
                    rejected.Add(string.Format(CultureInfo.InvariantCulture,
                        "item {0}: gap {1:0.00}m, lateral {2:0.00}m, height {3:0.00}m",
                        defense.Piece.ItemId,gap,offset.z,offset.y));
                    continue;
                }
                float pitch=0;
                if(defenses.Count==2)
                {
                    Sample second=ReferenceEquals(defense,defenses[0])?defenses[1]:defenses[0];
                    Vector3 delta=inv*(second.Pos-defense.Pos);
                    pitch=Mathf.Abs(delta.z);
                    if(second.Piece.ItemId!=defense.Piece.ItemId ||
                        !string.Equals(second.Piece.AssetGuid,defense.Piece.AssetGuid,StringComparison.OrdinalIgnoreCase) ||
                        Mathf.Abs(delta.x)>.15f || Mathf.Abs(delta.y)>.15f ||
                        Quaternion.Angle(defense.Rot,second.Rot)>5f || pitch<.75f || pitch>maxPitch)
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "Paired {0} must be identical, touching on the same level, facing the same way: pitch {1:0.00}m (allowed 0.75-{2:0.##}m), row drift {3:0.00}m, height drift {4:0.00}m, angle {5:0.00} degrees.",
                            role,pitch,maxPitch,Mathf.Abs(delta.x),Mathf.Abs(delta.y),Quaternion.Angle(defense.Rot,second.Rot)));
                }
                return new Variant{Role=role,Name=name,RingPitch=pitch,Prototype=new ProceduralBaseManager.Prototype
                    {Piece=defense.Piece,Offset=offset,Rotation=inv*defense.Rot}};
            }
            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                "Put first {0} outside anchor opposite bare floor: gap 0.75-2.5m, lateral <= {1:0.##}m. Measured {2}.",
                role,centerTolerance,string.Join("; ",rejected.ToArray())));
        }

        // Vanilla locked Metal Gate (457) and matching Metal Garage (454).
        // Gate platform is intentionally outside the ring; its sample uses
        // the outer edge opposite the bare reference foundation.
        private static GateSample ReadGate(ProceduralArchetypes.Profile profile,ProceduralBaseManager.Palette palette,string name)
        {
            var template=TemplateManager.Load(name);
            if(template==null || template.Pieces==null || template.Pieces.Count!=6)
                throw new InvalidOperationException(name+": expected 2 identical square foundations, 2 pillars, Metal Garage (454), Metal Gate (457).");
            var floors=new List<Sample>();var pillars=new List<Sample>();Sample frame=null,gate=null;
            foreach(var piece in template.Pieces)
            {
                Guid guid;
                if(piece==null || !Guid.TryParse(piece.AssetGuid,out guid))throw new InvalidOperationException("Invalid gate asset GUID.");
                var asset=Assets.find(guid) as ItemAsset;
                if(asset==null || asset.id!=piece.ItemId)throw new InvalidOperationException("Missing or changed gate asset.");
                var pos=Position(piece);var rot=new Quaternion(piece.RotationX,piece.RotationY,piece.RotationZ,piece.RotationW);
                float norm=rot.x*rot.x+rot.y*rot.y+rot.z*rot.z+rot.w*rot.w;
                if(!Finite(pos.x)||!Finite(pos.y)||!Finite(pos.z)||pos.magnitude>100||!Finite(norm)||norm<.9f||norm>1.1f)
                    throw new InvalidOperationException("Invalid gate transform.");
                var sample=new Sample{Piece=piece,Pos=pos,Rot=rot};
                if(piece.IsBarricade)
                {
                    var b=asset as ItemBarricadeAsset;
                    if(gate!=null || b==null || b.id!=457 || !string.Equals(b.build.ToString(),"GATE",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Use one locked vanilla Metal Gate (457).");
                    gate=sample;
                }
                else
                {
                    var a=asset as ItemStructureAsset;
                    if(a==null)throw new InvalidOperationException("Invalid gate structure.");
                    string kind=a.construct.ToString().ToUpperInvariant();
                    if(kind=="FLOOR")floors.Add(sample);
                    else if(kind=="PILLAR")pillars.Add(sample);
                    else if(kind=="WALL" && a.id==454 && frame==null)frame=sample;
                    else throw new InvalidOperationException("Use the Metal Garage frame (454), two floors and two pillars only.");
                }
            }
            if(floors.Count!=2 || pillars.Count!=2 || gate==null || frame==null ||
                floors[0].Piece.ItemId!=floors[1].Piece.ItemId || pillars[0].Piece.ItemId!=pillars[1].Piece.ItemId)
                throw new InvalidOperationException("Wrong gate pieces; use two matching floors and two matching pillars, frame and gate.");
            Sample anchor=Horizontal(frame.Pos-floors[0].Pos)<Horizontal(frame.Pos-floors[1].Pos)?floors[0]:floors[1];
            Sample other=ReferenceEquals(anchor,floors[0])?floors[1]:floors[0];
            Vector3 d=other.Pos-anchor.Pos;float w=palette.Spacing;
            if(Mathf.Abs(d.y)>.1f || Mathf.Abs(Horizontal(d)-w)>.05f)
                throw new InvalidOperationException("Gate foundations must be snapped level at ordinary grid spacing.");
            d.y=0;
            var inv=Quaternion.Inverse(Quaternion.LookRotation(Quaternion.Euler(0,-90,0)*d.normalized,Vector3.up));
            Vector3 f=inv*(frame.Pos-anchor.Pos),g=inv*(gate.Pos-anchor.Pos);
            if(Mathf.Abs(f.x+w/2f)>.35f || Mathf.Abs(f.z)>.3f ||
                Mathf.Abs(g.x+w/2f)>.4f || Mathf.Abs(g.z)>.4f || Horizontal(g-f)>.5f ||
                f.y<-.5f || f.y>6f || g.y<-.5f || g.y>6f)
                throw new InvalidOperationException("Snap garage and closed gate to the anchor's FAR edge opposite the bare reference foundation.");
            var corners=new HashSet<int>();
            float? pillarHeight=null;
            foreach(var pillar in pillars)
            {
                Vector3 p=inv*(pillar.Pos-anchor.Pos);
                // Vanilla structure pivots are at mid-height, not at the
                // foundation. Compare to the captured garage frame pivot
                // and the matching pillar rather than assuming ground Y.
                // Use the ordinary room corner tolerance.
                if(Mathf.Abs(p.x+w/2f)>.4f || Mathf.Abs(Mathf.Abs(p.z)-w/2f)>.4f ||
                    Mathf.Abs(p.y-f.y)>.5f || (pillarHeight.HasValue && Mathf.Abs(p.y-pillarHeight.Value)>.15f) ||
                    !corners.Add(p.z>0?1:0))
                    throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                        "Gate pillar {0}: local ({1:0.00}, {2:0.00}, {3:0.00}); expected X={4:0.00}, Z=+/-{5:0.00}, Y near frame {6:0.00}; use opposite corners and matching height.",
                        pillar.Piece.ItemId,p.x,p.y,p.z,-w/2f,w/2f,f.y));
                pillarHeight=p.y;
            }
            var result=new GateSample();
            // Copy the platform, not the bare reference floor. Structure
            // spawner places structures before barricades as usual.
            foreach(var sample in new[]{anchor,pillars[0],pillars[1],frame,gate})
                result.Pieces.Add(new ProceduralBaseManager.Prototype{Piece=sample.Piece,Offset=inv*(sample.Pos-anchor.Pos),Rotation=inv*sample.Rot});
            return result;
        }

        internal static string Check(ProceduralArchetypes.Profile profile,string role)
        {
            role=role.ToLowerInvariant();
            if(role!="gate" && Array.IndexOf(Types,role)<0)throw new ArgumentException("Use wire, spikes, sandbags, barrier, fence or gate.");
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            string name=SampleName(profile,role,names);
            if(name==null)throw new InvalidOperationException("Missing "+profile.Calibration+"_perimeter_"+role+" or "+SharedName(role));
            if(role=="gate"){ReadGate(profile,ProceduralBaseManager.ReadCalibration(profile),name);return name+" passed | Locked Metal Gate 457 + garage 454 | 5 spawned pieces; verify native lock and physical seams.";}
            var sample=Read(profile,ProceduralBaseManager.ReadCalibration(profile),role,name);
            return name+" passed | Item "+sample.Prototype.Piece.ItemId+
                (sample.RingPitch>0?" | Measured ring pitch "+sample.RingPitch.ToString("0.00",CultureInfo.InvariantCulture)+"m":" | Uses configured ring pitch")+
                " | Verify physical fit on flat ground.";
        }
        private static Vector3 Direction(int side)
        {return new Vector3(ProceduralLayout.Dx[side],0,ProceduralLayout.Dz[side]);}

        // Only the outside faces of the ground footprint's bounding rectangle.
        // Reserve the entire entrance-facing direction, and more clearance near
        // the actual doorway/corridor. Avoid triangular wing neighboring cells.
        private static List<int> Edges(ProceduralLayout.Plan footprint,MultiLevelLayout tower,int entrance)
        {
            var edges=new List<int>();
            int g=ProceduralLayout.Grid;
            for(int x=footprint.MinX;x<=footprint.MaxX;x++)
            for(int z=footprint.MinZ;z<=footprint.MaxZ;z++)
            {
                int k=MultiLevelLayout.Key(x,z);
                if(footprint.Contains(x,z)==0)continue;
                if(tower!=null)
                {
                    bool nearTriangle=false;
                    foreach(int edge in tower.TriangleEdges)
                    {
                        int a=edge/4;
                        if(Math.Abs(a/g-x)<=1 && Math.Abs(a%g-z)<=1){nearTriangle=true;break;}
                    }
                    if(nearTriangle)continue;
                }
                for(int side=0;side<4;side++)
                {
                    if(side==entrance%4)continue;
                    bool outer=side==0?z==footprint.MaxZ:side==1?x==footprint.MaxX:side==2?z==footprint.MinZ:x==footprint.MinX;
                    if(outer)edges.Add(MultiLevelLayout.Edge(k,side));
                }
            }
            return edges;
        }
        private static Vector3 Cell(int k,float cx,float cz,float spacing)
        {return new Vector3((k/ProceduralLayout.Grid-cx)*spacing,0,(k%ProceduralLayout.Grid-cz)*spacing);}
        private static bool ClearEntrance(Vector3 position,Vector3 entrance,Vector3 forward,float clearance)
        {
            Vector3 delta=position-entrance;
            if(Horizontal(delta)<clearance)return false;
            float along=delta.x*forward.x+delta.z*forward.z;
            float lateral=Mathf.Abs(delta.x*forward.z-delta.z*forward.x);
            return along < 0f || lateral>=clearance;
        }

        // Build a single rectangular defensive line outside the complete
        // ground footprint. The bounds include the conservative triangular
        // wing envelope (tip at 1.55 tile widths, lateral reach 0.2).
        // Use one calibrated variant throughout for a consistent fence.
        private static Manifest BuildRing(ProceduralLayout.Plan footprint,MultiLevelLayout tower,
            ProceduralBaseManager.Palette palette,Variant variant,RaidSettings settings,
            float cx,float cz,Vector3 entry,Vector3 forward,int entranceSide,GateSample gate)
        {
            float w=palette.Spacing;
            float minX=(footprint.MinX-cx-.5f)*w,maxX=(footprint.MaxX-cx+.5f)*w;
            float minZ=(footprint.MinZ-cz-.5f)*w,maxZ=(footprint.MaxZ-cz+.5f)*w;
            if(tower!=null)foreach(int edge in tower.TriangleEdges)
            {
                // The seam is within the square footprint. Expand around
                // BOTH corners of the outer tip envelope.
                Vector3 anchor=Cell(edge/4,cx,cz,w),normal=Direction(edge%4);
                Vector3 tangent=new Vector3(-normal.z,0,normal.x);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Vector3 tip=anchor+normal*(1.55f*w)+tangent*(sign*.2f*w);
                    minX=Mathf.Min(minX,tip.x);maxX=Mathf.Max(maxX,tip.x);
                    minZ=Mathf.Min(minZ,tip.z);maxZ=Mathf.Max(maxZ,tip.z);
                }
            }
            // Preserve the existing sample's calibrated outward pivot gap.
            float gap=-variant.Prototype.Offset.x-w/2f;
            minX-=gap;maxX+=gap;minZ-=gap;maxZ+=gap;
            float spacing=variant.RingPitch>0?variant.RingPitch:settings.PerimeterRingSpacing;
            // Even tiny bases can fit a four-corner ring at large spacing.
            // Conservative pivot clearance only; collider width isn't known.
            if(maxX-minX<spacing){float mid=(maxX+minX)/2f;minX=mid-spacing/2f;maxX=mid+spacing/2f;}
            if(maxZ-minZ<spacing){float mid=(maxZ+minZ)/2f;minZ=mid-spacing/2f;maxZ=mid+spacing/2f;}
            // Keep the doorway projected onto the entrance side and leave
            // at least one pitch of wall on both sides of the full-width frame.
            // A wide fixed-width fence cannot be compressed to fill an
            // arbitrary gate-side interval. When a touching pair was measured,
            // extend the two corner bounds outward to whole calibrated panels.
            // The gate stays aligned with the base entrance.
            bool gateFixedPitch=gate!=null && variant.Role=="fence" && variant.RingPitch>0;
            if(gate!=null)
            {
                float margin=w/2f+spacing;
                if(entranceSide==0 || entranceSide==2){minX=Mathf.Min(minX,entry.x-margin);maxX=Mathf.Max(maxX,entry.x+margin);}
                else {minZ=Mathf.Min(minZ,entry.z-margin);maxZ=Mathf.Max(maxZ,entry.z+margin);}
                if(gateFixedPitch)
                {
                    if(entranceSide==0 || entranceSide==2)
                        ExtendGateBounds(ref minX,ref maxX,entry.x,w/2f,spacing);
                    else
                        ExtendGateBounds(ref minZ,ref maxZ,entry.z,w/2f,spacing);
                }
            }
            var corners=new[] {
                new Vector3(minX,0,maxZ),new Vector3(maxX,0,maxZ),
                new Vector3(maxX,0,minZ),new Vector3(minX,0,minZ)
            };
            var result=new Manifest{FullRing=true,Pitch=spacing,GateFixedPitch=gateFixedPitch};
            for(int side=0;side<4;side++)
            {
                Vector3 start=corners[side],end=corners[(side+1)%4];
                float length=Horizontal(end-start);
                int count=Mathf.Max(1,Mathf.CeilToInt(length/spacing));
                Vector3 tangent=(end-start).normalized;
                var proto=ProceduralBaseManager.Rotate(variant.Prototype,(side-3)*90f);
                if(gate!=null && side==entranceSide)
                {
                    float along=Vector3.Dot(entry-start,tangent);
                    Vector3 gateCenter=start+tangent*along;
                    Vector3 platform=gateCenter+forward*(w/2f);
                    result.GateAnchor=platform;result.GateTangent=tangent;result.GateHalfSpan=w/2f;
                    foreach(var pieceProto in gate.Pieces)
                    {
                        var piece=ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(pieceProto,(side-1)*90f),platform);
                        result.Slots.Add(new Slot{Piece=piece,Role="gate",GateAssembly=true,CalibratedY=piece.PositionY});
                    }
                    // Both intervals have whole-panel lengths for a measured
                    // fence; place at that pitch right up to the frame edges.
                    // Other defense types keep the existing maximum-pitch fit.
                    AddRingSegment(result,variant.Role,proto,start,gateCenter-tangent*(w/2f),spacing,tangent,gateFixedPitch);
                    AddRingSegment(result,variant.Role,proto,gateCenter+tangent*(w/2f),end,spacing,tangent,gateFixedPitch);
                    continue;
                }
                // Center each segment on its side so the end pieces meet
                // the adjacent row at the corner instead of leaving a wide gap.
                for(int i=0;i<count;i++)
                {
                    Vector3 pos=start+(end-start)*((i+.5f)/count);
                    if(gate==null && !ClearEntrance(pos,entry,forward,settings.PerimeterEntranceClearance+spacing*.5f))continue;
                    // Re-anchor the calibrated rotation and vertical offset
                    // at the ring pivot, without shifting its height.
                    var piece=ProceduralBaseManager.Copy(proto,
                        new Vector3(pos.x-proto.Offset.x,0,pos.z-proto.Offset.z));
                    result.Slots.Add(new Slot{Piece=piece,Role=variant.Role,CalibratedY=piece.PositionY,HalfSpan=spacing*.5f,Tangent=tangent});
                }
            }
            return result;
        }

        private static void ExtendGateBounds(ref float min,ref float max,float center,float halfGate,float pitch)
        {
            float left=center-halfGate,right=center+halfGate;
            // Always expand; never move inside the previously checked footprint.
            min=left-Mathf.Max(1,Mathf.CeilToInt((left-min)/pitch))*pitch;
            max=right+Mathf.Max(1,Mathf.CeilToInt((max-right)/pitch))*pitch;
        }

        private static void AddRingSegment(Manifest result,string role,ProceduralBaseManager.Prototype proto,
            Vector3 start,Vector3 end,float spacing,Vector3 tangent,bool fixedPitch)
        {
            float length=Horizontal(end-start);
            if(length<.001f)return;
            // Whole-panel bounds are already snapped. Round the count to
            // avoid adding a panel for floating-point error at an exact pitch.
            int count=Mathf.Max(1,fixedPitch?Mathf.RoundToInt(length/spacing):Mathf.CeilToInt(length/spacing));
            for(int i=0;i<count;i++)
            {
                Vector3 pos=start+(end-start)*((i+.5f)/count);
                var piece=ProceduralBaseManager.Copy(proto,new Vector3(pos.x-proto.Offset.x,0,pos.z-proto.Offset.z));
                result.Slots.Add(new Slot{Piece=piece,Role=role,CalibratedY=piece.PositionY,HalfSpan=spacing*.5f,Tangent=tangent});
            }
        }

        internal static void Apply(BaseTemplate template,ProceduralBaseManager.Palette palette,ProceduralLayout.Plan core,MultiLevelLayout tower)
        {
            var settings=RaidSettingsManager.Get();
            if(!settings.PerimeterEnabled || core.Archetype.IsUnderwater)return;
            int min,max;string types;bool fullRing;
            settings.PerimeterFor(core.Archetype,out min,out max,out types,out fullRing);
            bool gated=fullRing && settings.PerimeterGateFor(core.Archetype);
            if(!fullRing && max==0)return;
            var roles=ParseTypes(types);
            if(gated && !roles.Contains("barrier") && !roles.Contains("fence"))throw new InvalidOperationException("Gated perimeter needs barrier or fence in PerimeterTypes.");
            if(roles.Count==0)return;
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            var variants=new List<Variant>();
            foreach(string role in roles)
            {
                if(gated && role!="barrier" && role!="fence")continue;
                string name=SampleName(core.Archetype,role,names);
                if(name==null)continue;
                try {variants.Add(Read(core.Archetype,palette,role,name));}
                catch(InvalidOperationException ex)
                {Rocket.Core.Logging.Logger.Log("RaidableBases perimeter sample skipped: "+name+" | "+ex.Message);}
            }
            if(gated && variants.Count==0)throw new InvalidOperationException("Gated perimeter needs a valid barrier or fence calibration.");
            if(roles.Count==1 && roles[0]=="fence" && variants.Count==0)
                throw new InvalidOperationException("Missing or invalid proc_calibration_perimeter_fence (or archetype-specific sample). Use /rb defensecheck <type> fence.");
            if(variants.Count==0)return;
            GateSample gate=null;
            if(gated)
            {
                string name=SampleName(core.Archetype,"gate",names);
                if(name==null)throw new InvalidOperationException("Missing proc_calibration_perimeter_gate (or archetype-specific equivalent).");
                gate=ReadGate(core.Archetype,palette,name);
            }

            var footprint=tower==null?core:tower.Footprint;
            int entrance=tower==null?MultiLevelLayout.Edge(MultiLevelLayout.Key(core.DoorX,core.DoorZ),core.DoorSide):tower.Entrance;
            float cx=(footprint.MinX+footprint.MaxX)/2f,cz=(footprint.MinZ+footprint.MaxZ)/2f;
            Vector3 forward=Direction(entrance%4);
            Vector3 entry=Cell(entrance/4,cx,cz,palette.Spacing)+forward*(palette.Spacing/2f);
            var random=new System.Random(core.Seed ^ 0x31A96F23);
            int budget=tower==null?200:tower.PieceLimit;
            if(fullRing)
            {
                var ring=BuildRing(footprint,tower,palette,variants[random.Next(variants.Count)],settings,cx,cz,entry,forward,entrance%4,gate);
                // Never silently truncate a full ring or exceed the existing
                // build budget. Automatic events can retry another candidate.
                if(template.Pieces.Count+ring.Slots.Count>budget)
                    throw new InvalidOperationException("Full perimeter ring needs "+ring.Slots.Count+
                        " barricades; generated piece limit ("+budget+") would be exceeded.");
                if(ring.Slots.Count>0)
                {
                    foreach(var slot in ring.Slots)template.Pieces.Add(slot.Piece);
                    manifests.Add(template,ring);
                }
                return;
            }
            var candidates=Edges(footprint,tower,entrance);
            for(int i=candidates.Count-1;i>0;i--)
            {int j=random.Next(i+1);int t=candidates[i];candidates[i]=candidates[j];candidates[j]=t;}
            int target=random.Next(min,max+1);
            var manifest=new Manifest();
            foreach(int edge in candidates)
            {
                if(manifest.Slots.Count>=target || template.Pieces.Count>=budget)break;
                int first=random.Next(variants.Count);
                for(int j=0;j<variants.Count;j++)
                {
                    var variant=variants[(first+j)%variants.Count];
                    var proto=ProceduralBaseManager.Rotate(variant.Prototype,(edge%4-3)*90f);
                    var piece=ProceduralBaseManager.Copy(proto,Cell(edge/4,cx,cz,palette.Spacing));
                    Vector3 pos=Position(piece);
                    if(!ClearEntrance(pos,entry,forward,settings.PerimeterEntranceClearance))continue;
                    bool close=false;
                    foreach(var slot in manifest.Slots)
                        if(Horizontal(pos-Position(slot.Piece))<settings.PerimeterMinSpacing){close=true;break;}
                    if(close)continue;
                    template.Pieces.Add(piece);
                    manifest.Slots.Add(new Slot{Piece=piece,Role=variant.Role,CalibratedY=piece.PositionY});
                    break;
                }
            }
            if(manifest.Slots.Count>0)manifests.Add(template,manifest);
        }

        internal static string Describe(BaseTemplate template)
        {
            Manifest manifest;
            if(!manifests.TryGetValue(template,out manifest))return "Perimeter: 0";
            var counts=new List<string>();
            foreach(string role in new[]{"wire","spikes","sandbags","barrier","fence","gate"})
            {
                int count=manifest.Slots.FindAll(s=>s.Role==role).Count;
                if(count>0)counts.Add(role=="gate"?"gate:1 ("+count+" pieces)":role+":"+count);
            }
            return "Perimeter"+(manifest.FullRing?" (full ring)":"")+": "+manifest.Slots.Count+" ("+string.Join(", ",counts.ToArray())+")"+(manifest.FullRing?" | Pitch <= "+manifest.Pitch.ToString("0.00",CultureInfo.InvariantCulture)+"m":"")+(manifest.GateFixedPitch?" | Gate face: fixed pitch":"");
        }

        // Only known generated perimeter pieces may be separated from the
        // foundation support envelope. Saved templates keep the legacy check.
        internal static HashSet<BasePiece> AdaptiveGroundPieces(BaseTemplate template,RaidSettings settings,out float fullPadding)
        {
            fullPadding=3f;
            Manifest manifest;
            if(!settings.AdaptiveTerrainEnabled || !settings.PerimeterGroundSnap ||
                ProceduralArchetypes.IsSkybaseName(template.Name) || ProceduralArchetypes.IsUnderwaterName(template.Name) || !manifests.TryGetValue(template,out manifest) ||
                manifest.Slots.Count==0)return null;
            var pieces=new HashSet<BasePiece>();
            foreach(var slot in manifest.Slots)
            {
                pieces.Add(slot.Piece);
                // Include sampled span ends even at non-cardinal rotations.
                fullPadding=Mathf.Max(fullPadding,slot.GateAssembly?manifest.GateHalfSpan*1.414214f+.5f:slot.HalfSpan+.5f);
            }
            return pieces;
        }

        // Normal TerrainManager.Evaluate runs FIRST. It checks the entire padded
        // template including new defenses. This extra test samples each defense
        // pivot and four nearby ground points before a spawn can proceed.
        // Ground snapping retains the sampled pivot height but replaces the
        // foundation plane and lift with the local ground height. Only
        // commit after EVERY slot has passed, so rejected searches are inert.
        internal static bool CheckGround(BaseTemplate template,TerrainManager.Placement site,float yaw,
            RaidSettings settings,out string reason,Func<bool> stopRequested=null)
        {
            reason=null;
            Manifest manifest;
            if(!manifests.TryGetValue(template,out manifest))return true;
            Quaternion rotation=Quaternion.Euler(0f,yaw,0f);
            float expected=site.HighestGround;
            bool adaptive=site.AdaptiveTerrain && settings.PerimeterGroundSnap;
            float maxDelta=adaptive?settings.PerimeterMaxGroundDelta:settings.PerimeterGroundTolerance;
            var groundCenters=new List<float>();
            var corrected=new List<float>();
            float gateGround=0;bool gateChecked=false;
            foreach(var slot in manifest.Slots)
            {
                if(slot.GateAssembly)
                {
                    if(!gateChecked)
                    {
                        var center=site.Origin+rotation*manifest.GateAnchor;
                        var t=rotation*manifest.GateTangent;
                        var n=new Vector3(-t.z,0,t.x);
                        float gateLow=float.MaxValue,gateHigh=float.MinValue;
                        for(int i=0;i<5;i++)
                        {
                            if(stopRequested!=null && stopRequested()){reason="Search time budget reached during gate ground check.";return false;}
                            Vector3 offset=i==0?Vector3.zero:(t*((i&1)==0?1:-1)+n*(i<=2?1:-1))*manifest.GateHalfSpan;
                            var from=new Vector3(center.x+offset.x,2048f,center.z+offset.z);
                            RaycastHit hit;
                            if(!Physics.Raycast(from,Vector3.down,out hit,4096f,RayMasks.GROUND,QueryTriggerInteraction.Ignore) ||
                                !Finite(hit.point.y) || !Finite(hit.normal.x) || !Finite(hit.normal.y) || !Finite(hit.normal.z) ||
                                Vector3.Angle(hit.normal,Vector3.up)>settings.MaxSlopeDegrees ||
                                WaterUtility.isPointUnderwater(hit.point+Vector3.up*.05f) ||
                                Mathf.Abs(hit.point.y-expected)>maxDelta)
                            {reason="Gate platform needs flatter ground.";return false;}
                            if(i==0)gateGround=hit.point.y;
                            gateLow=Mathf.Min(gateLow,hit.point.y);gateHigh=Mathf.Max(gateHigh,hit.point.y);
                        }
                        if(gateHigh-gateLow>settings.PerimeterGroundTolerance){reason="Gate platform ground varies too much.";return false;}
                        gateChecked=true;
                    }
                    float gateTarget=gateGround+slot.CalibratedY+settings.PerimeterGroundOffset-site.Origin.y;
                    if(settings.PerimeterGroundSnap && (gateTarget+site.Origin.y<(adaptive?site.ClearanceBottom:site.LowestGround-.5f) ||
                        (adaptive && gateTarget+site.Origin.y>site.ClearanceTop-3f)))
                    {reason="Gate pivot outside checked clearance volume.";return false;}
                    corrected.Add(settings.PerimeterGroundSnap?gateTarget:slot.CalibratedY);
                    groundCenters.Add(gateGround);
                    continue;
                }
                var pos=site.Origin+rotation*Position(slot.Piece);
                float centerY=0,low=float.MaxValue,high=float.MinValue;
                Vector3 tangent=rotation*slot.Tangent,normal=new Vector3(-tangent.z,0,tangent.x);
                for(int i=0;i<5;i++)
                {
                    if(stopRequested!=null && stopRequested())
                    {reason="Search time budget reached during perimeter ground check.";return false;}
                    Vector3 offset=i==0?Vector3.zero:i==1?tangent*slot.HalfSpan:
                        i==2?-tangent*slot.HalfSpan:i==3?normal*.5f:-normal*.5f;
                    RaycastHit hit;
                    var from=new Vector3(pos.x+offset.x,2048f,pos.z+offset.z);
                    if(!Physics.Raycast(from,Vector3.down,out hit,4096f,RayMasks.GROUND,QueryTriggerInteraction.Ignore) ||
                        !Finite(hit.point.y) || !Finite(hit.normal.x) || !Finite(hit.normal.y) || !Finite(hit.normal.z) ||
                        Vector3.Angle(hit.normal,Vector3.up)>settings.MaxSlopeDegrees ||
                        WaterUtility.isPointUnderwater(hit.point+Vector3.up*.05f) ||
                                Mathf.Abs(hit.point.y-expected)>maxDelta)
                    {
                        reason="Perimeter "+slot.Role+" needs flatter ground (within "+
                            maxDelta.ToString("0.00",CultureInfo.InvariantCulture)+" m of foundation ground plane).";
                        return false;
                    }
                    if(i==0)centerY=hit.point.y;
                    low=Mathf.Min(low,hit.point.y);high=Mathf.Max(high,hit.point.y);
                }
                if(high-low>settings.PerimeterGroundTolerance)
                {reason="Perimeter "+slot.Role+" ground varies too much along its span.";return false;}
                // Native pivot height measured relative to the reference
                // foundation; adjustable offset compensates model-specific
                // reference/floor pivot mismatch. Do not tilt the prefab.
                float target=centerY+slot.CalibratedY+settings.PerimeterGroundOffset-site.Origin.y;
                // Stay inside the validated terrain/collider volume. The
                // original terrain check extends 0.5m below ground.
                if(settings.PerimeterGroundSnap && (target+site.Origin.y<(adaptive?site.ClearanceBottom:site.LowestGround-.5f) ||
                    (adaptive && target+site.Origin.y>site.ClearanceTop-3f)))
                {reason="Perimeter ground offset places pivot outside checked clearance volume.";return false;}
                corrected.Add(settings.PerimeterGroundSnap?target:slot.CalibratedY);
                groundCenters.Add(centerY);
            }
            // Preserve full-ring continuity: reject excessive steps between
            // nearby panels and the rigid gate rather than opening gaps.
            if(adaptive && manifest.FullRing)
            {
                var normal=new Vector3(-manifest.GateTangent.z,0,manifest.GateTangent.x);
                var gateFace=manifest.GateAnchor-normal*manifest.GateHalfSpan;
                for(int i=0;i<manifest.Slots.Count;i++)
                {
                    var a=manifest.Slots[i];
                    if(a.GateAssembly)continue;
                    for(int j=0;j<i;j++)
                    {
                        if(stopRequested!=null && stopRequested()){reason="Search time budget reached during perimeter seam check.";return false;}
                        var b=manifest.Slots[j];
                        if(b.GateAssembly)continue;
                        if(Horizontal(Position(a.Piece)-Position(b.Piece))<=a.HalfSpan+b.HalfSpan+.25f &&
                            Mathf.Abs(groundCenters[i]-groundCenters[j])>settings.PerimeterMaxStep)
                        {reason="Perimeter neighboring panels have too large a ground step.";return false;}
                    }
                    if(gateChecked && Horizontal(Position(a.Piece)-gateFace)<=a.HalfSpan+manifest.GateHalfSpan+.25f &&
                        Mathf.Abs(groundCenters[i]-gateGround)>settings.PerimeterMaxStep)
                    {reason="Perimeter gate and adjacent panel have too large a ground step.";return false;}
                }
            }
            if(stopRequested!=null && stopRequested())
            {reason="Search time budget reached during perimeter ground check.";return false;}
            for(int i=0;i<manifest.Slots.Count;i++)manifest.Slots[i].Piece.PositionY=corrected[i];
            return true;
        }
    }
}
