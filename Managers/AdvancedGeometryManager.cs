using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    internal static class AdvancedGeometryManager
    {
        internal sealed class Triangle
        {
            public ProceduralBaseManager.Prototype Floor,Roof,Tip;
            public List<ProceduralBaseManager.Prototype> Walls=new List<ProceduralBaseManager.Prototype>();
            public int Side=3; // sample triangle attaches opposite the reference square
        }
        internal sealed class RoofDefense
        {
            public ProceduralBaseManager.Prototype Piece;
            public int Side;
        }
        private sealed class Sample
        {
            public BasePiece Piece;
            public Vector3 Pos;
            public Quaternion Rot;
            public string Kind;
        }
        private static List<Sample> Load(string name,int count)
        {
            var t=TemplateManager.Load(name);
            if(t==null || t.Pieces==null || t.Pieces.Count!=count)
                throw new InvalidOperationException(name+" needs exactly "+count+" pieces.");
            var result=new List<Sample>();
            foreach(var p in t.Pieces)
            {
                Guid guid;
                if(p==null || p.IsBarricade || !Guid.TryParse(p.AssetGuid,out guid))
                    throw new InvalidOperationException(name+": use structural pieces only.");
                var asset=Assets.find(guid) as ItemStructureAsset;
                if(asset==null || asset.id!=p.ItemId)throw new InvalidOperationException(name+": invalid asset "+p.ItemId);
                var pos=new Vector3(p.PositionX,p.PositionY,p.PositionZ);
                var rot=new Quaternion(p.RotationX,p.RotationY,p.RotationZ,p.RotationW);
                float norm=rot.x*rot.x+rot.y*rot.y+rot.z*rot.z+rot.w*rot.w;
                if(!Finite(pos.x)||!Finite(pos.y)||!Finite(pos.z)||pos.magnitude>100||!Finite(norm)||norm<.9f||norm>1.1f)
                    throw new InvalidOperationException(name+": invalid transform.");
                result.Add(new Sample{Piece=p,Pos=pos,Rot=rot,Kind=asset.construct.ToString().ToUpperInvariant()});
            }
            return result;
        }
        private static bool Finite(float n){return !float.IsNaN(n)&&!float.IsInfinity(n);}
        private static List<Sample> Kind(List<Sample> samples,string kind,int count)
        {
            var list=samples.FindAll(s=>s.Kind==kind);
            if(list.Count!=count)throw new InvalidOperationException("Expected "+count+" "+kind+" pieces, got "+list.Count+".");
            return list;
        }
        private static float Horiz(Vector3 v){return Mathf.Sqrt(v.x*v.x+v.z*v.z);}
        private static Sample Anchor(List<Sample> floors,Sample marker,ProceduralBaseManager.Palette p,out Quaternion inverse)
        {
            Sample a=Horiz(marker.Pos-floors[0].Pos)<Horiz(marker.Pos-floors[1].Pos)?floors[0]:floors[1];
            Sample b=ReferenceEquals(a,floors[0])?floors[1]:floors[0];
            Vector3 d=b.Pos-a.Pos;
            if(a.Piece.ItemId!=p.Floor.Piece.ItemId || b.Piece.ItemId!=p.Floor.Piece.ItemId ||
                Mathf.Abs(d.y)>.1f || Mathf.Abs(Horiz(d)-p.Spacing)>.05f)
                throw new InvalidOperationException("Use two matching snapped square foundations on the same level.");
            d.y=0;
            var axisX=d.normalized;
            inverse=Quaternion.Inverse(Quaternion.LookRotation(Quaternion.Euler(0,-90,0)*axisX,Vector3.up));
            return a;
        }
        private static ProceduralBaseManager.Prototype Proto(Sample s,Sample a,Quaternion inv)
        {return new ProceduralBaseManager.Prototype{Piece=s.Piece,Offset=inv*(s.Pos-a.Pos),Rotation=inv*s.Rot};}
        internal static Triangle ReadTriangle(ProceduralArchetypes.Profile profile,ProceduralBaseManager.Palette p)
        {
            if(!p.HasPillars)throw new InvalidOperationException("Triangle calibration requires pillars.");
            var samples=Load(profile.Calibration+"_triangle",9);
            var floors=Kind(samples,"FLOOR",2);
            var poly=Kind(samples,"FLOOR_POLY",1)[0];
            var roof=Kind(samples,"ROOF_POLY",1)[0];
            var walls=Kind(samples,"WALL",2);
            var pillars=Kind(samples,"PILLAR",3);
            Quaternion inv;var anchor=Anchor(floors,poly,p,out inv);
            var t=new Triangle{Floor=Proto(poly,anchor,inv),Roof=Proto(roof,anchor,inv)};
            float w=p.Spacing;
            if(t.Floor.Offset.x>-.25f*w || t.Floor.Offset.x< -1.5f*w || Mathf.Abs(t.Floor.Offset.z)>.35f ||
                Mathf.Abs(t.Floor.Offset.y)>.2f ||
                Mathf.Abs(t.Roof.Offset.y-p.Roof.Offset.y)>.2f)
                throw new InvalidOperationException("Triangle must snap opposite the bare square reference, with matching roof height.");
            bool left=false,right=false;
            Vector3 seamLeft=Vector3.zero,seamRight=Vector3.zero;
            foreach(var s in pillars)
            {
                var q=Proto(s,anchor,inv);
                if(q.Piece.ItemId!=p.Pillars[0].Piece.ItemId)
                    throw new InvalidOperationException("Use matching pillar material.");
                if(Mathf.Abs(q.Offset.x+w/2)<.4f && Mathf.Abs(Mathf.Abs(q.Offset.z)-w/2)<.4f)
                {
                    if(q.Offset.z<0){if(left)throw new InvalidOperationException("Duplicate seam pillar.");left=true;seamLeft=q.Offset;}
                    else{if(right)throw new InvalidOperationException("Duplicate seam pillar.");right=true;seamRight=q.Offset;}
                }
                else if(q.Offset.x<-.65f*w && q.Offset.x> -1.55f*w && Mathf.Abs(q.Offset.z)<.4f && t.Tip==null)t.Tip=q;
                else throw new InvalidOperationException("Expected two seam pillars and one triangle tip pillar.");
            }
            if(!left||!right||t.Tip==null)throw new InvalidOperationException("Missing triangle pillars.");
            // Vanilla polygon roof and floor models can have distinct pivots.
            // Check each separately against the captured three pillar footprint
            // instead of requiring the pivot centers to be directly aligned.
            // Never translate either measured asset; their transforms are copied.
            if(!InsideTriangle(t.Floor.Offset,seamLeft,seamRight,t.Tip.Offset,.35f))
                throw new InvalidOperationException("Triangle foundation pivot is outside its three pillar footprint.");
            if(!InsideTriangle(t.Roof.Offset,seamLeft,seamRight,t.Tip.Offset,.35f))
                throw new InvalidOperationException("Triangle roof pivot is outside its three pillar footprint.");

            bool negative=false,positive=false;
            foreach(var s in walls)
            {
                var q=Proto(s,anchor,inv);
                if(q.Piece.ItemId!=p.Walls[0].Piece.ItemId || q.Offset.x>-.4f*w || q.Offset.x< -1.55f*w ||
                    Mathf.Abs(q.Offset.z)>.7f*w || Mathf.Abs(q.Offset.z)<.1f)
                    throw new InvalidOperationException("Use matching solid walls along the two angled exterior edges.");
                if(q.Offset.z<0)negative=true;else positive=true;
                t.Walls.Add(q);
            }
            if(!negative||!positive)throw new InvalidOperationException("Triangle needs one wall on each angled side.");
            return t;
        }
        private static float CrossXZ(Vector3 a,Vector3 b,Vector3 point)
        {
            return (b.x-a.x)*(point.z-a.z)-(b.z-a.z)*(point.x-a.x);
        }
        private static bool InsideTriangle(Vector3 point,Vector3 a,Vector3 b,Vector3 c,float tolerance)
        {
            float area=CrossXZ(a,b,c);
            if(Mathf.Abs(area)<1f)return false;
            float sign=area>0f?1f:-1f;
            return sign*CrossXZ(a,b,point)>=-tolerance*Horiz(b-a) &&
                   sign*CrossXZ(b,c,point)>=-tolerance*Horiz(c-b) &&
                   sign*CrossXZ(c,a,point)>=-tolerance*Horiz(a-c);
        }

        internal static RoofDefense ReadRampart(ProceduralArchetypes.Profile profile,ProceduralBaseManager.Palette p)
        {
            if(!p.HasPillars)throw new InvalidOperationException("Rampart calibration requires pillars.");
            var samples=Load(profile.Calibration+"_rampart",8);
            var floors=Kind(samples,"FLOOR",2);
            var roof=Kind(samples,"ROOF",1)[0];
            var pillars=Kind(samples,"PILLAR",4);
            var rampart=Kind(samples,"RAMPART",1)[0];
            Quaternion inv;var anchor=Anchor(floors,roof,p,out inv);
            var r=Proto(roof,anchor,inv);var q=Proto(rampart,anchor,inv);
            if(r.Piece.ItemId!=p.Roof.Piece.ItemId || Horiz(r.Offset)>.35f ||
                Mathf.Abs(r.Offset.y-p.Roof.Offset.y)>.15f)
                throw new InvalidOperationException("Use matching solid roof over the reference square.");
            var corners=new HashSet<int>();
            foreach(var s in pillars)
            {
                var a=Proto(s,anchor,inv);
                if(a.Piece.ItemId!=p.Pillars[0].Piece.ItemId || Mathf.Abs(Mathf.Abs(a.Offset.x)-p.Spacing/2)>.4f ||
                    Mathf.Abs(Mathf.Abs(a.Offset.z)-p.Spacing/2)>.4f || !corners.Add((a.Offset.x>0?1:0)+(a.Offset.z>0?2:0)))
                    throw new InvalidOperationException("Use four matched lower corner pillars.");
            }
            float x=Mathf.Abs(q.Offset.x),z=Mathf.Abs(q.Offset.z);
            if(Mathf.Abs(Mathf.Max(x,z)-p.Spacing/2)>.45f || Mathf.Min(x,z)>.45f ||
                q.Offset.y<r.Offset.y-.2f || q.Offset.y>r.Offset.y+1.5f)
                throw new InvalidOperationException("Snap rampart to one roof edge.");
            return new RoofDefense{Piece=q,Side=x>z?(q.Offset.x>0?1:3):(q.Offset.z>0?0:2)};
        }
    }
}
