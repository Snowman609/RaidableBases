using System;
using System.Collections.Generic;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Reflection;
using System.Globalization;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Native barricades, not plugin-owned entities. The same verified raid
    // registry and removal process manages their lifecycle. No refill timers.
    internal static class ActiveDefenseManager
    {
        private static readonly string[] Roles={"sentry","roofsentry","generator","claim","industrial"};
        private sealed class Sample
        {
            public BasePiece Piece;
            public Vector3 Position;
            public Quaternion Rotation;
        }
        private sealed class Slot
        {
            public string Role;
            public BasePiece Piece;
        }
        private sealed class Manifest
        {
            public HashSet<int> Reserved=new HashSet<int>();
            public List<Slot> Slots=new List<Slot>();
            public List<ushort> Weapons=new List<ushort>();
            public int WeaponSeed;
            public int GeneratorFuelPercent;
            public bool GeneratorAutoStart;
            public bool Attempted;
            public string Coverage="";
            public string InteriorReport="";
            public string ClaimReport="";
            public bool SentryAutoReload;
            public int SentrySpareMagazines,SentryReloadSeconds;
        }
        private sealed class Room
        {
            public int Cell,Floor,Access;
        }
        private static readonly ConditionalWeakTable<BaseTemplate,Manifest> manifests=
            new ConditionalWeakTable<BaseTemplate,Manifest>();
        private static bool Finite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
        private static float Horizontal(Vector3 v){return Mathf.Sqrt(v.x*v.x+v.z*v.z);}
        private static Vector3 Position(BasePiece p){return new Vector3(p.PositionX,p.PositionY,p.PositionZ);}
        private static int Key(int floor,int cell){return floor*ProceduralLayout.Grid*ProceduralLayout.Grid+cell;}
        private static bool IsSentry(string role){return role=="sentry" || role=="roofsentry";}
        private static string Suffix(string role){return role=="generator" || role=="claim" || role=="industrial"?"_room_"+role:"_"+role;}
        private static string Name(ProceduralArchetypes.Profile profile,string role,HashSet<string> names)
        {
            string specific=profile.Calibration+Suffix(role),shared="proc_calibration"+Suffix(role);
            if(profile.IsUnderwater)return role=="claim" && names.Contains(specific)?specific:null;
            return names.Contains(specific)?specific:names.Contains(shared)?shared:null;
        }
        private static bool Device(string role,ItemBarricadeAsset asset)
        {
            string kind=asset.build.ToString().ToUpperInvariant();
            if(IsSentry(role))return asset is ItemSentryAsset && (kind=="SENTRY" || kind=="SENTRY_FREEFORM");
            if(role=="generator" || role=="industrial")return asset is ItemGeneratorAsset && kind=="GENERATOR" && (role!="industrial" || asset.id==1230);
            return role=="claim" && kind=="CLAIM" && !(asset is ItemStorageAsset);
        }
        private static ProceduralBaseManager.Prototype Read(ProceduralArchetypes.Profile profile,
            ProceduralBaseManager.Palette p,string role,string name)
        {
            bool roof=role=="roofsentry";
            var t=TemplateManager.Load(name);
            if(t==null || t.Pieces==null || t.Pieces.Count!=(roof?8:3))
                throw new InvalidOperationException(name+": use two square foundations, one device"+(roof?", four pillars and one solid roof.":"."));
            var floors=new List<Sample>();
            var pillars=new List<Sample>();
            Sample device=null,ceiling=null;
            foreach(var piece in t.Pieces)
            {
                Guid guid;
                if(piece==null || !Guid.TryParse(piece.AssetGuid,out guid))
                    throw new InvalidOperationException("Invalid defense asset GUID.");
                var asset=Assets.find(guid) as ItemAsset;
                if(asset==null || asset.id!=piece.ItemId)throw new InvalidOperationException("Missing or changed defense asset.");
                var pos=Position(piece);
                var q=new Quaternion(piece.RotationX,piece.RotationY,piece.RotationZ,piece.RotationW);
                float norm=q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w;
                if(!Finite(pos.x)||!Finite(pos.y)||!Finite(pos.z)||pos.magnitude>100||!Finite(norm)||norm<.9f||norm>1.1f)
                    throw new InvalidOperationException("Invalid defense transform.");
                var sample=new Sample{Piece=piece,Position=pos,Rotation=q};
                if(piece.IsBarricade)
                {
                    var b=asset as ItemBarricadeAsset;
                    if(device!=null || b==null || !Device(role,b))throw new InvalidOperationException("Wrong device for "+role+".");
                    device=sample;
                }
                else
                {
                    var a=asset as ItemStructureAsset;
                    if(a==null)throw new InvalidOperationException("Invalid structural reference.");
                    string kind=a.construct.ToString().ToUpperInvariant();
                    if(kind=="FLOOR")floors.Add(sample);
                    else if(roof && kind=="ROOF" && ceiling==null)ceiling=sample;
                    else if(roof && kind=="PILLAR")pillars.Add(sample);
                    else throw new InvalidOperationException("Use only the specified reference structures.");
                }
            }
            if(floors.Count!=2 || device==null || (roof && (ceiling==null || pillars.Count!=4)) || floors[0].Piece.ItemId!=floors[1].Piece.ItemId)
                throw new InvalidOperationException("Missing reference foundations/device.");
            var anchor=Horizontal(device.Position-floors[0].Position)<Horizontal(device.Position-floors[1].Position)?floors[0]:floors[1];
            var other=ReferenceEquals(anchor,floors[0])?floors[1]:floors[0];
            var d=other.Position-anchor.Position;
            bool specific=!string.Equals(name,"proc_calibration"+Suffix(role),StringComparison.OrdinalIgnoreCase);
            if(Mathf.Abs(d.y)>.1f || Mathf.Abs(Horizontal(d)-p.Spacing)>.05f ||
                (specific && anchor.Piece.ItemId!=p.Floor.Piece.ItemId))
                throw new InvalidOperationException("Use matching snapped foundations and ordinary spacing.");
            d.y=0;
            var inv=Quaternion.Inverse(Quaternion.LookRotation(Quaternion.Euler(0,-90,0)*d.normalized,Vector3.up));
            var offset=inv*(device.Position-anchor.Position);
            float floorY=0;
            if(roof)
            {
                var r=inv*(ceiling.Position-anchor.Position);
                if(Horizontal(r)>.35f || Mathf.Abs(r.y-p.Roof.Offset.y)>.15f ||
                    (specific && ceiling.Piece.ItemId!=p.Roof.Piece.ItemId))
                    throw new InvalidOperationException("Solid roof must be centered above the device's anchor foundation at ordinary roof height.");
                var corners=new HashSet<int>();
                foreach(var pillar in pillars)
                {
                    var a=inv*(pillar.Position-anchor.Position);
                    if(Mathf.Abs(Mathf.Abs(a.x)-p.Spacing/2)>.4f || Mathf.Abs(Mathf.Abs(a.z)-p.Spacing/2)>.4f ||
                        (specific && (!p.HasPillars || pillar.Piece.ItemId!=p.Pillars[0].Piece.ItemId)) ||
                        !corners.Add((a.x>0?1:0)+(a.z>0?2:0)))
                        throw new InvalidOperationException("Use four matching corner pillars around the covered anchor.");
                }
                floorY=r.y;
            }
            float half=p.Spacing*.5f;
            // The industrial generator's larger body needs a nearly centered
            // pivot. Only the native industrial generator (1230) is eligible,
            // whether saved as a dedicated industrial or ordinary generator sample.
            // Preserve the existing side, height and foundation edge limits.
            bool industrial=(role=="industrial" || role=="generator") && device.Piece.ItemId==1230;
            float maxX=industrial?Mathf.Min(.75f,half-.15f):-.1f;
            if(offset.x>maxX || offset.x< -half+.15f || Mathf.Abs(offset.z)>half-.15f ||
                offset.y<floorY-.25f || offset.y>floorY+2f)
                throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                    "{0} pivot outside calibration limits: X {1:0.00}m (allowed {2:0.00} to {3:0.00}), lateral {4:0.00}m (+/-{5:0.00}), Y {6:0.00}m (allowed {7:0.00} to {8:0.00}). Place on anchor, away from bare reference; industrial may be near center.",
                    role,offset.x,-half+.15f,maxX,offset.z,half-.15f,offset.y,floorY-.25f,floorY+2f));
            return new ProceduralBaseManager.Prototype{Piece=device.Piece,Offset=offset,Rotation=inv*device.Rotation};
        }
        internal static string Check(ProceduralArchetypes.Profile profile,string role)
        {
            role=role.ToLowerInvariant();
            if(Array.IndexOf(Roles,role)<0)throw new ArgumentException("Use sentry, roofsentry, generator, industrial or claim.");
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            string name=Name(profile,role,names);
            if(profile.IsUnderwater && role!="claim")throw new InvalidOperationException("Underwater active defenses support claim flags only.");
            if(name==null)throw new InvalidOperationException("Missing "+profile.Calibration+Suffix(role)+(profile.IsUnderwater?"":" or proc_calibration"+Suffix(role)));
            var sample=Read(profile,ProceduralBaseManager.ReadCalibration(profile),role,name);
            return name+" passed | Item "+sample.Piece.ItemId+" | Verify physical fit and native behavior.";
        }
        private static ProceduralBaseManager.Prototype TryRead(ProceduralArchetypes.Profile profile,
            ProceduralBaseManager.Palette p,string role,HashSet<string> names)
        {
            string name=Name(profile,role,names);
            if(name==null)return null;
            try{return Read(profile,p,role,name);}
            catch(InvalidOperationException ex)
            {Rocket.Core.Logging.Logger.Log("RaidableBases active defense sample skipped: "+name+" | "+ex.Message);return null;}
        }
        private static bool Contains(ProceduralLayout.Plan core,MultiLevelLayout tower,int floor,int x,int z)
        {
            return x>=0 && z>=0 && x<ProceduralLayout.Grid && z<ProceduralLayout.Grid &&
                (tower==null?core.Contains(x,z)!=0:tower.ContainsAt(floor,MultiLevelLayout.Key(x,z)));
        }
        private static int Access(ProceduralLayout.Plan core,MultiLevelLayout tower,int floor,int x,int z,bool allowBuffer=false)
        {
            int k=MultiLevelLayout.Key(x,z),access=-1;
            int entrance=tower==null?MultiLevelLayout.Edge(MultiLevelLayout.Key(core.DoorX,core.DoorZ),core.DoorSide):tower.Entrance;
            // Utility rooms never occupy the entrance cell, shaft, buffer,
            // or a room with more than one traversable edge.
            if((floor==0 && k==entrance/4) || (tower!=null && ((!allowBuffer && tower.Buffers.Contains(k)) || (tower.IsAccessCell(k)))))return -1;
            for(int s=0;s<4;s++)
            {
                if(!Contains(core,tower,floor,x+ProceduralLayout.Dx[s],z+ProceduralLayout.Dz[s]))continue;
                int shared=MultiLevelLayout.Shared(k,s);
                if(tower!=null && tower.HasWallAt(floor,shared) && !tower.HasDoorAt(floor,shared))continue;
                if(access>=0)return -1;
                access=s;
            }
            return access;
        }
        private static Vector3 At(int k,int floor,float height,float w,float cx,float cz)
        {return new Vector3((k/ProceduralLayout.Grid-cx)*w,floor*height,(k%ProceduralLayout.Grid-cz)*w);}
        private static void Add(BaseTemplate template,Manifest m,string role,ProceduralBaseManager.Prototype sample,Vector3 at,float yaw)
        {
            var piece=ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(sample,yaw),at);
            template.Pieces.Add(piece);m.Slots.Add(new Slot{Role=role,Piece=piece});
        }
        internal static bool Reserved(BaseTemplate template,int cell,int floor)
        {
            Manifest m;return manifests.TryGetValue(template,out m) && m.Reserved.Contains(Key(floor,cell));
        }
        // Independently shuffle rooms and visit floors round-robin so a
        // multi-story interior budget does not always concentrate on floor 1.
        private static List<Room> InteriorRooms(List<Room> rooms,int seed)
        {
            var random=new System.Random(seed ^ 0x15AC79);
            var byFloor=new SortedDictionary<int,List<Room>>();
            foreach(var room in rooms)
            {
                List<Room> list;
                if(!byFloor.TryGetValue(room.Floor,out list))
                    byFloor.Add(room.Floor,list=new List<Room>());
                list.Add(room);
            }
            var floors=new List<List<Room>>(byFloor.Values);
            for(int i=floors.Count-1;i>0;i--){int j=random.Next(i+1);var tmp=floors[i];floors[i]=floors[j];floors[j]=tmp;}
            foreach(var list in floors)
                for(int i=list.Count-1;i>0;i--){int j=random.Next(i+1);var tmp=list[i];list[i]=list[j];list[j]=tmp;}
            var ordered=new List<Room>();
            for(int i=0;ordered.Count<rooms.Count;i++)
                foreach(var list in floors)if(i<list.Count)ordered.Add(list[i]);
            return ordered;
        }
        private static int InteriorTarget(ActiveDefenseArchetypeRule options,int seed)
        {
            return new System.Random(seed ^ 0x46579).Next(options.InteriorMinSentries,options.InteriorMaxSentries+1);
        }
        // Only enclosed, connected square buffer dead-ends are eligible.
        // Never use the entrance buffer, ladder shaft, triangles or through rooms.
        private static List<Room> InteriorFallbackRooms(ProceduralLayout.Plan core,MultiLevelLayout tower)
        {
            var rooms=new List<Room>();
            if(tower==null)return rooms;
            var cells=new List<int>(tower.Buffers);cells.Sort();
            for(int f=0;f<tower.Stories;f++)foreach(int k in cells)
            {
                if(k==tower.Entrance/4 || (tower.IsAccessCell(k)) || !tower.ContainsAt(f,k))continue;
                int access=Access(core,tower,f,k/ProceduralLayout.Grid,k%ProceduralLayout.Grid,true);
                if(access>=0 && !tower.Buffers.Contains(MultiLevelLayout.Adj(k,access)))rooms.Add(new Room{Cell=k,Floor=f,Access=access});
            }
            return rooms;
        }
        private static List<Room> InteriorOrder(List<Room> rooms,List<Room> fallback,int seed)
        {
            var result=InteriorRooms(rooms,seed);
            result.AddRange(InteriorRooms(fallback,seed));
            return result;
        }
        private static void ReportInterior(Manifest m,int target,int placed,int eligible,int fallback,
            int occupied,int noPower,bool calibration,bool cap)
        {
            m.InteriorReport=" | Indoor "+placed+"/"+target+" (core "+eligible+", buffer "+fallback;
            if(placed<target)
                m.InteriorReport+=", "+(!calibration?"calibration missing/invalid":eligible+fallback==0?"no eligible rooms":
                    "reserved "+occupied+", unpowered "+noPower+(cap?", cap reached":""));
            m.InteriorReport+=")";
        }
        internal static void Apply(BaseTemplate template,ProceduralBaseManager.Palette p,ProceduralLayout.Plan core,
            MultiLevelLayout tower,float height)
        {
            var settings=RaidSettingsManager.Get();
            bool sky=core.Archetype.IsSkybase;
            if(core.Archetype.IsUnderwater && settings.UnderwaterClaimEnabled)
            {ApplyUnderwaterClaims(template,p,core,tower,height,settings);return;}
            if(!settings.ActiveDefensesEnabled || (sky && !settings.SkybaseActiveDefensesEnabled) || core.Archetype.IsUnderwater)return;
            var options=settings.ActiveDefenseFor(core.Archetype);
            var random=new System.Random(core.Seed ^ 0x6420B);
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            var weapons=RaidSettings.ParseSentryWeapons(options.WeaponPool);
            if(weapons.Count==0 && options.WeaponId>0)weapons.Add((ushort)options.WeaponId);
            weapons.RemoveAll(id=>BlacksiteManager.ReservedItem(id));
            // Independent seed: changing a weapon pool never changes geometry.
            var m=new Manifest{Weapons=weapons,WeaponSeed=core.Seed ^ 0x25730B,GeneratorFuelPercent=options.GeneratorFuelPercent,GeneratorAutoStart=options.GeneratorAutoStart==1,SentryAutoReload=options.SentryAutoReload==1,SentrySpareMagazines=options.SentrySpareMagazines,SentryReloadSeconds=options.SentryReloadSeconds};
            manifests.Add(template,m);
            var footprint=tower==null?core:tower.Footprint;
            int stories=tower==null?1:tower.Stories,top=stories-1,limit=tower==null?200:tower.PieceLimit;
            float cx=(footprint.MinX+footprint.MaxX)/2f,cz=(footprint.MinZ+footprint.MaxZ)/2f;
            var rooms=new List<Room>();int coreSlots=0;
            bool legacyStorage=!RaidLootSettingsManager.Get().AdvancedProceduralStorage;
            var legacyLoot=tower==null?core.LootCells:tower.Loot;
            for(int f=0;f<stories;f++)
                for(int x=core.MinX;x<=core.MaxX;x++)for(int z=core.MinZ;z<=core.MaxZ;z++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    if(core.Contains(x,z)==0 || !Contains(core,tower,f,x,z) || tower!=null && tower.IsAccessCell(k))continue;
                    coreSlots++;
                    if(core.Archetype.IsBlacksite && tower!=null && f==1 && k==tower.BlacksiteVaultCell)continue;
                    if(legacyStorage && f==top && legacyLoot.Contains(k))continue;
                    int access=Access(core,tower,f,x,z);
                    if(access>=0)rooms.Add(new Room{Cell=k,Floor=f,Access=access});
                }
            var fallback=options.InteriorMaxSentries>0?InteriorFallbackRooms(core,tower):new List<Room>();
            // Skybases always use three-dimensional power planning, even if
            // the older ground coverage setting is disabled.
            if(sky || settings.ActiveDefenseAdaptiveCoverage)
            {
                ApplyCoverage(template,m,p,core,tower,height,settings,options,random,names,rooms,fallback,coreSlots,limit,cx,cz);
                return;
            }
            bool generator=false;
            foreach(string role in new[]{"generator","claim"})
            {
                int chance=role=="generator"?options.GeneratorChance:options.ClaimChance;
                if(random.Next(100)>=chance)continue;
                // The first claim flag is allocated before any sentries.
                if(rooms.Count==0 || m.Reserved.Count>=coreSlots-1 || template.Pieces.Count>=limit)
                {if(role=="claim")m.ClaimReport=" | First claim unavailable (room/piece cap)";continue;}
                var sample=TryRead(core.Archetype,p,role,names);
                if(sample==null){if(role=="claim")m.ClaimReport=" | First claim unavailable (calibration)";continue;}
                int index=role=="generator"?0:rooms.Count-1;
                var room=rooms[index];rooms.RemoveAt(index);
                Add(template,m,role,sample,At(room.Cell,room.Floor,height,p.Spacing,cx,cz),(room.Access-1)*90f);
                m.Reserved.Add(Key(room.Floor,room.Cell));
                if(role=="generator")generator=true;
            }
            if((options.MaxSentries==0 && options.InteriorMaxSentries==0) || (settings.ActiveDefenseRequireGenerator && !generator))
            {
                if(options.InteriorMaxSentries>0)m.InteriorReport=" | Indoor 0 (required generator unavailable)";
                return;
            }
            // Roll once per raid, independently of generator/claim rolls and
            // the existing sentry count/placement RNG. Default 100 preserves
            // layouts produced by earlier releases for the same seed.
            if(options.SentryChance==0 || (options.SentryChance<100 &&
                new System.Random(core.Seed ^ 0x719D3).Next(100)>=options.SentryChance))
            {if(options.InteriorMaxSentries>0)m.InteriorReport=" | Indoor 0 (sentry chance)";return;}
            int target=random.Next(options.MinSentries,options.MaxSentries+1);
            int interiorTarget=InteriorTarget(options,core.Seed);
            if(target==0 && interiorTarget==0){if(options.InteriorMaxSentries>0)m.InteriorReport=" | Indoor 0/0 (count roll)";return;}
            var roofSample=target>0?TryRead(core.Archetype,p,"roofsentry",names):null;
            var groundSample=TryRead(core.Archetype,p,"sentry",names);
            var roofCells=new List<Room>();
            if(roofSample!=null)
                for(int x=footprint.MinX;x<=footprint.MaxX;x++)for(int z=footprint.MinZ;z<=footprint.MaxZ;z++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    if(!Contains(core,tower,top,x,z) || tower!=null && tower.IsAccessCell(k) || SkyRoofExcluded(tower,k))continue;
                    var sides=new List<int>();
                    for(int s=0;s<4;s++)if(!Contains(core,tower,top,x+ProceduralLayout.Dx[s],z+ProceduralLayout.Dz[s]))sides.Add(s);
                    if(sides.Count>0)roofCells.Add(new Room{Cell=k,Floor=top,Access=sides[random.Next(sides.Count)]});
                }
            // One sentry per exposed solid roof tile. Shuffle deterministically.
            for(int i=roofCells.Count-1;i>0;i--){int j=random.Next(i+1);var tmp=roofCells[i];roofCells[i]=roofCells[j];roofCells[j]=tmp;}
            int placed=0;
            foreach(var room in roofCells)
            {
                if(placed>=target || template.Pieces.Count>=limit)break;
                Add(template,m,"roofsentry",roofSample,At(room.Cell,top,height,p.Spacing,cx,cz),(room.Access-3)*90f);placed++;
            }
            int interiorPlaced=0,occupied=0;
            if(groundSample!=null && interiorTarget>0)foreach(var room in InteriorOrder(rooms,fallback,core.Seed))
            {
                if(interiorPlaced>=interiorTarget || m.Reserved.Count>=coreSlots-1 || template.Pieces.Count>=limit)break;
                if(m.Reserved.Contains(Key(room.Floor,room.Cell))){occupied++;continue;}
                Add(template,m,"sentry",groundSample,At(room.Cell,room.Floor,height,p.Spacing,cx,cz),(room.Access-1)*90f);
                m.Reserved.Add(Key(room.Floor,room.Cell));interiorPlaced++;
            }
            if(options.InteriorMaxSentries>0)ReportInterior(m,interiorTarget,interiorPlaced,rooms.Count,fallback.Count,
                occupied,0,groundSample!=null,m.Reserved.Count>=coreSlots-1 || template.Pieces.Count>=limit);
            // Ground/interior sample faces the only access edge. Never occupy
            // a through room; reserve it before loot or furniture placement.
            if(groundSample!=null)foreach(var room in rooms)
            {
                if(placed>=target || m.Reserved.Count>=coreSlots-1 || template.Pieces.Count>=limit)break;
                if(room.Floor!=0)continue;
                if(m.Reserved.Contains(Key(room.Floor,room.Cell)))continue;
                Add(template,m,"sentry",groundSample,At(room.Cell,room.Floor,height,p.Spacing,cx,cz),(room.Access-1)*90f);
                m.Reserved.Add(Key(room.Floor,room.Cell));placed++;
            }
        }
        private sealed class Candidate
        {
            public Room Room;
            public string Role;
            public ProceduralBaseManager.Prototype Sample;
            public Vector3 At;
            public float Yaw;
            public Vector3 Pos;
        }
        private static Candidate CandidateAt(Room room,string role,ProceduralBaseManager.Prototype sample,
            float height,float spacing,float cx,float cz,float yaw)
        {
            var at=At(room.Cell,room.Floor,height,spacing,cx,cz);
            return new Candidate{Room=room,Role=role,Sample=sample,At=at,Yaw=yaw,
                Pos=at+ProceduralBaseManager.Rotate(sample,yaw).Offset};
        }
        private static float GeneratorRadius(ProceduralBaseManager.Prototype sample)
        {
            var asset=Assets.find(EAssetType.ITEM,sample.Piece.ItemId) as ItemGeneratorAsset;
            return GeneratorRadius(asset);
        }
        private static float GeneratorRadius(ItemGeneratorAsset asset)
        {
            if(asset==null)return 0;
            // Use the native public radius when exposed. Vanilla fallback only.
            var flags=BindingFlags.Public|BindingFlags.Instance|BindingFlags.IgnoreCase;
            foreach(string name in new[]{"wirerange","wireRange"})
            {
                try
                {
                    var prop=asset.GetType().GetProperty(name,flags);
                    var field=asset.GetType().GetField(name,flags);
                    object value=prop!=null && prop.GetIndexParameters().Length==0?prop.GetValue(asset,null):
                        field!=null?field.GetValue(asset):null;
                    if(value is float)
                    {
                        float radius=(float)value;
                        if(Finite(radius) && radius>=0 && radius<=256)return radius;
                    }
                }
                catch(Exception) { /* unsupported member; use known vanilla defaults */ }
            }
            return asset.id==1230?64f:asset.id==458?16f:0f;
        }
        private static bool Covered(Vector3 pos,List<Vector3> sources,float radius)
        {
            if(radius<=0)return false;
            foreach(var source in sources)if((source-pos).sqrMagnitude<=radius*radius)return true;
            return false;
        }
        private static void PlaceCandidate(BaseTemplate template,Manifest m,Candidate candidate,bool reserve)
        {
            Add(template,m,candidate.Role,candidate.Sample,candidate.At,candidate.Yaw);
            if(reserve)m.Reserved.Add(Key(candidate.Room.Floor,candidate.Room.Cell));
        }
        // Greedy maximum additional coverage; stable tie break by summed
        // distance to uncovered targets. Never allocate a second device
        // with no additional estimated coverage.
        private static List<Vector3> PlaceCoverageDevices(BaseTemplate template,Manifest m,List<Candidate> candidates,
            List<Vector3> targets,float radius,int maximum,int coreSlots,int limit,bool requireGround,List<Vector3> existing=null)
        {
            // A resumed pass retains coverage from the first protected device.
            // maximum is always the total cap, not an additional allowance.
            var sources=existing??new List<Vector3>();
            while(sources.Count<maximum && m.Reserved.Count<coreSlots-1 && template.Pieces.Count<limit)
            {
                Candidate best=null;int bestGain=-1;float bestDistance=float.MaxValue;
                // The uncovered target set is identical for every candidate
                // within this pass. Compute it once, particularly for 3D skies.
                var uncovered=new List<Vector3>();
                foreach(var t in targets)if(!Covered(t,sources,radius))uncovered.Add(t);
                foreach(var c in candidates)
                {
                    if(m.Reserved.Contains(Key(c.Room.Floor,c.Room.Cell)) || (requireGround && c.Room.Floor!=0))continue;
                    int gain=0;float distance=0;
                    foreach(var t in uncovered)
                    {
                        float d=(t-c.Pos).sqrMagnitude;distance+=d;
                        if(radius>0 && d<=radius*radius)gain++;
                    }
                    if(gain>bestGain || (gain==bestGain && distance<bestDistance))
                    {best=c;bestGain=gain;bestDistance=distance;}
                }
                if(best==null || (sources.Count>0 && bestGain<=0))break;
                PlaceCandidate(template,m,best,true);sources.Add(best.Pos);
            }
            return sources;
        }
        // Protect the pad and one tile around it. This keeps calibrated device
        // pivots clear of the landing surface and leaves additional rotor room.
        // Actual aircraft clearances still require live testing.
        private static bool SkyRoofExcluded(MultiLevelLayout tower,int k)
        {
            if(tower==null || !tower.Core.Archetype.IsSkybase)return false;
            foreach(int pad in tower.SkyLandingPad)
                if(Math.Abs(k/ProceduralLayout.Grid-pad/ProceduralLayout.Grid)<=1 &&
                    Math.Abs(k%ProceduralLayout.Grid-pad%ProceduralLayout.Grid)<=1)return true;
            return false;
        }
        // Underwater claims have their own switch and never plan power or sentries.
        private static void ApplyUnderwaterClaims(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,RaidSettings settings)
        {
            var m=new Manifest();manifests.Add(template,m);
            if(settings.UnderwaterMaxClaimFlags==0 ||
                new System.Random(core.Seed ^ 0x1862A).Next(100)>=settings.UnderwaterClaimChancePercent)
            {m.ClaimReport=" | Underwater claim chance/cap";return;}
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            var sample=TryRead(core.Archetype,p,"claim",names);
            if(sample==null){m.ClaimReport=" | Missing/invalid proc_calibration_underwater_room_claim";return;}
            var footprint=tower==null?core:tower.Footprint;
            int stories=tower==null?1:tower.Stories,limit=tower==null?200:tower.PieceLimit;
            float cx=(footprint.MinX+footprint.MaxX)/2f,cz=(footprint.MinZ+footprint.MaxZ)/2f;
            var candidates=new List<Candidate>();int coreSlots=0;
            bool legacyStorage=!RaidLootSettingsManager.Get().AdvancedProceduralStorage;
            var loot=tower==null?core.LootCells:tower.Loot;
            for(int f=0;f<stories;f++)
                for(int x=core.MinX;x<=core.MaxX;x++)for(int z=core.MinZ;z<=core.MaxZ;z++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    if(core.Contains(x,z)==0 || !Contains(core,tower,f,x,z) || tower!=null && tower.IsAccessCell(k))continue;
                    if(core.Archetype.IsBlacksite && tower!=null && f==1 && k==tower.BlacksiteVaultCell)continue;
                    coreSlots++;
                    if(legacyStorage && f==stories-1 && loot.Contains(k))continue;
                    int access=Access(core,tower,f,x,z);
                    if(access<0)continue;
                    var room=new Room{Cell=k,Floor=f,Access=access};
                    candidates.Add(CandidateAt(room,"claim",sample,height,p.Spacing,cx,cz,(access-1)*90f));
                }
            var targets=ClaimTargets(core,tower,p.Spacing,cx,cz,settings.ActiveDefenseClaimMargin,tower==null?p.Roof.Offset.y:height);
            float radius=Mathf.Max(0,settings.ActiveDefenseClaimRadius-2.7f);
            var flags=PlaceCoverageDevices(template,m,candidates,targets,radius,settings.UnderwaterMaxClaimFlags,coreSlots,limit,false);
            int covered=0;foreach(var t in targets)if(Covered(t,flags,radius))covered++;
            m.ClaimReport=flags.Count==0?" | Underwater claim unavailable (safe room/piece cap)":" | Underwater claims";
            m.Coverage=" | Claim probes "+covered+"/"+targets.Count+" (estimated 3D)";
        }

        private static List<Vector3> ClaimTargets(ProceduralLayout.Plan core,MultiLevelLayout tower,
            float spacing,float cx,float cz,float margin,float height)
        {
            var f=tower==null?core:tower.Footprint;
            float minX=(f.MinX-cx-.5f)*spacing,maxX=(f.MaxX-cx+.5f)*spacing;
            float minZ=(f.MinZ-cz-.5f)*spacing,maxZ=(f.MaxZ-cz+.5f)*spacing;
            if(tower!=null)foreach(int edge in tower.TriangleEdges)
            {
                int k=edge/4,s=edge%4;
                var tip=At(k,0,0,spacing,cx,cz)+new Vector3(ProceduralLayout.Dx[s],0,ProceduralLayout.Dz[s])*1.55f*spacing;
                minX=Mathf.Min(minX,tip.x-.2f*spacing);maxX=Mathf.Max(maxX,tip.x+.2f*spacing);
                minZ=Mathf.Min(minZ,tip.z-.2f*spacing);maxZ=Mathf.Max(maxZ,tip.z+.2f*spacing);
            }
            minX-=margin;maxX+=margin;minZ-=margin;maxZ+=margin;
            int nx=Mathf.Max(1,Mathf.CeilToInt((maxX-minX)/3f)),nz=Mathf.Max(1,Mathf.CeilToInt((maxZ-minZ)/3f));
            var targets=new List<Vector3>();
            // Ground bases retain the original horizontal claim model. Skybases
            // use a conservative enclosing volume from aerial foundation to roof,
            // rather than estimating coverage of the terrain far below them.
            float top=core.Archetype.IsUnderwater?Mathf.Max(0,height*(tower==null?1:tower.Stories)):
                core.Archetype.IsSkybase && tower!=null?Mathf.Max(0,height*tower.Stories):0;
            int ny=top>0?Mathf.Max(1,Mathf.CeilToInt(top/3f)):0;
            for(int y=0;y<=ny;y++)for(int x=0;x<=nx;x++)for(int z=0;z<=nz;z++)
                targets.Add(new Vector3(minX+(maxX-minX)*x/nx,ny==0?0:top*y/ny,minZ+(maxZ-minZ)*z/nz));
            return targets;
        }
        private static void ApplyCoverage(BaseTemplate template,Manifest m,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,RaidSettings settings,
            ActiveDefenseArchetypeRule options,System.Random random,HashSet<string> names,List<Room> rooms,List<Room> fallback,
            int coreSlots,int limit,float cx,float cz)
        {
            var footprint=tower==null?core:tower.Footprint;
            int top=tower==null?0:tower.Stories-1;
            bool genRoll=random.Next(100)<options.GeneratorChance,claimRoll=random.Next(100)<options.ClaimChance;
            bool sentryRoll=options.SentryChance>0 && new System.Random(core.Seed ^ 0x719D3).Next(100)<options.SentryChance;
            int target=sentryRoll?random.Next(options.MinSentries,options.MaxSentries+1):0;
            int interiorTarget=sentryRoll?InteriorTarget(options,core.Seed):0;
            var candidates=new List<Candidate>();
            var interiors=new List<Candidate>();
            bool indoorCalibration=false;
            int padExcluded=0;
            if(target>0 || interiorTarget>0)
            {
                var roof=target>0?TryRead(core.Archetype,p,"roofsentry",names):null;
                var ground=TryRead(core.Archetype,p,"sentry",names);
                indoorCalibration=ground!=null;
                if(roof!=null)
                    for(int x=footprint.MinX;x<=footprint.MaxX;x++)for(int z=footprint.MinZ;z<=footprint.MaxZ;z++)
                    {
                        int k=MultiLevelLayout.Key(x,z);
                        if(!Contains(core,tower,top,x,z) || tower!=null && tower.IsAccessCell(k))continue;
                        if(SkyRoofExcluded(tower,k)){padExcluded++;continue;}
                        var sides=new List<int>();
                        for(int s=0;s<4;s++)if(!Contains(core,tower,top,x+ProceduralLayout.Dx[s],z+ProceduralLayout.Dz[s]))sides.Add(s);
                        if(sides.Count>0)
                        {
                            int side=sides[random.Next(sides.Count)];
                            candidates.Add(CandidateAt(new Room{Cell=k,Floor=top,Access=side},"roofsentry",roof,height,p.Spacing,cx,cz,(side-3)*90f));
                        }
                    }
                for(int i=candidates.Count-1;i>0;i--){int j=random.Next(i+1);var tmp=candidates[i];candidates[i]=candidates[j];candidates[j]=tmp;}
                if(ground!=null && target>0)foreach(var room in rooms)
                    if(room.Floor==0)candidates.Add(CandidateAt(room,"sentry",ground,height,p.Spacing,cx,cz,(room.Access-1)*90f));
                if(ground!=null && interiorTarget>0)foreach(var room in InteriorOrder(rooms,fallback,core.Seed))
                    interiors.Add(CandidateAt(room,"sentry",ground,height,p.Spacing,cx,cz,(room.Access-1)*90f));
            }
            var generatorTargets=new List<Vector3>();
            foreach(var c in candidates)generatorTargets.Add(c.Pos);
            foreach(var c in interiors)if(target==0 || c.Room.Floor!=0 || (tower!=null && tower.Buffers.Contains(c.Room.Cell)))generatorTargets.Add(c.Pos);
            if(generatorTargets.Count==0)generatorTargets.Add(new Vector3(0,height*top*.5f,0));
            var genCandidates=new List<Candidate>();
            float radius=0;
            if(genRoll && options.MaxGenerators>0)
            {
                ProceduralBaseManager.Prototype generatorSample=null;
                if(options.IndustrialMinCells>0 && Math.Max(footprint.Count,coreSlots)>=options.IndustrialMinCells)
                    generatorSample=TryRead(core.Archetype,p,"industrial",names);
                if(generatorSample==null)generatorSample=TryRead(core.Archetype,p,"generator",names);
                if(generatorSample!=null)
                {
                    // Half-meter safety margin for differing device pivots.
                    radius=Mathf.Max(0,GeneratorRadius(generatorSample)-.5f);
                    foreach(var room in rooms)genCandidates.Add(CandidateAt(room,"generator",generatorSample,height,p.Spacing,cx,cz,(room.Access-1)*90f));
                }
            }
            var claimTargets=ClaimTargets(core,tower,p.Spacing,cx,cz,settings.ActiveDefenseClaimMargin,height);
            var claimCandidates=new List<Candidate>();
            if(claimRoll && options.MaxClaimFlags>0)
            {
                var flag=TryRead(core.Archetype,p,"claim",names);
                if(flag!=null)foreach(var room in rooms)
                    claimCandidates.Add(CandidateAt(room,"claim",flag,height,p.Spacing,cx,cz,(room.Access-1)*90f));
            }
            // Grid spacing <=3m. In flat geometry the conservative 2.2m
            // margin accounts for distance from a point to nearest probe.
            bool sky=core.Archetype.IsSkybase;
            float claimRadius=Mathf.Max(0,settings.ActiveDefenseClaimRadius-(sky?2.7f:2.2f));
            // Reserve the first generator, then the first claim flag before
            // additional generators, rooftop sentries or dedicated indoor slots.
            // In a skybase, give the first claim room priority even when there
            // is only one feasible utility room. Ground allocation order stays unchanged.
            List<Vector3> flags=sky?PlaceCoverageDevices(template,m,claimCandidates,claimTargets,claimRadius,Math.Min(1,options.MaxClaimFlags),coreSlots,limit,false):null;
            var sources=PlaceCoverageDevices(template,m,genCandidates,generatorTargets,radius,Math.Min(1,options.MaxGenerators),coreSlots,limit,false);
            if(!sky)flags=PlaceCoverageDevices(template,m,claimCandidates,claimTargets,claimRadius,Math.Min(1,options.MaxClaimFlags),coreSlots,limit,false);
            if(claimRoll && options.MaxClaimFlags>0 && flags.Count==0)
                m.ClaimReport=" | First claim unavailable (room/cap/calibration)";
            sources=PlaceCoverageDevices(template,m,genCandidates,generatorTargets,radius,options.MaxGenerators,coreSlots,limit,false,sources);
            // If no dedicated indoor target, keep additional flags ahead of sentries.
            if(interiorTarget==0)flags=PlaceCoverageDevices(template,m,claimCandidates,claimTargets,claimRadius,options.MaxClaimFlags,coreSlots,limit,false,flags);
            int placed=0,interiorPlaced=0,powered=0,claimed=0,occupied=0,noPower=0;
            bool indoorCap=false;
            // Roof-first regular quota, then dedicated interior quota, then
            // the original ground fallback for any unfilled regular slots.
            for(int phase=0;phase<3;phase++)
            {
                if(phase==2 && interiorTarget>0)
                    flags=PlaceCoverageDevices(template,m,claimCandidates,claimTargets,claimRadius,options.MaxClaimFlags,coreSlots,limit,false,flags);
                foreach(var c in phase==1?interiors:candidates)
                {
                    if(template.Pieces.Count>=limit)break;
                    if(phase==1 ? interiorPlaced>=interiorTarget : placed>=target)break;
                    bool ground=c.Role=="sentry";
                    if((phase==0 && ground) || (phase==2 && !ground))continue;
                    if(ground && (m.Reserved.Contains(Key(c.Room.Floor,c.Room.Cell)) || m.Reserved.Count>=coreSlots-1)){if(phase==1)occupied++;continue;}
                    bool inRange=Covered(c.Pos,sources,radius);
                    if(settings.ActiveDefenseRequireGenerator && !inRange){if(phase==1)noPower++;continue;}
                    PlaceCandidate(template,m,c,ground);
                    if(phase==1)interiorPlaced++;else placed++;
                    if(inRange)powered++;
                }
                if(phase==1)indoorCap=m.Reserved.Count>=coreSlots-1 || template.Pieces.Count>=limit;
            }
            if(options.InteriorMaxSentries>0)
            {
                if(!sentryRoll)m.InteriorReport=" | Indoor 0 (sentry chance)";
                else if(interiorTarget==0)m.InteriorReport=" | Indoor 0/0 (count roll)";
                else ReportInterior(m,interiorTarget,interiorPlaced,rooms.Count,fallback.Count,occupied,noPower,
                    indoorCalibration,indoorCap);
            }
            foreach(var t in claimTargets)if(Covered(t,flags,claimRadius))claimed++;
            m.Coverage=" | Planned power range "+powered+"/"+(placed+interiorPlaced)+" sentries (target "+(target+interiorTarget)+
                ") | Claim probes "+claimed+"/"+claimTargets.Count+" (estimated"+(sky?" aerial 3D":"")+")";
            if(sky)m.Coverage+=" | Sky utility rooms "+rooms.Count+", roof cells excluded by pad "+padExcluded;
        }
        internal static string Describe(BaseTemplate template,bool includeInterior=true)
        {
            Manifest m;if(!manifests.TryGetValue(template,out m))return "Active defenses: off";
            int sentry=0,roof=0,generator=0,claim=0,industrial=0;
            foreach(var s in m.Slots){if(s.Role=="sentry")sentry++;else if(s.Role=="roofsentry")roof++;else if(s.Role=="generator"){generator++;if(s.Piece.ItemId==1230)industrial++;}else if(s.Role=="claim")claim++;}
            return "Active defenses: "+(sentry+roof)+" sentries ("+roof+" roof, "+sentry+" interior), "+generator+" generator ("+industrial+" industrial), "+claim+" claim flag"+m.ClaimReport+(includeInterior?m.InteriorReport:"")+m.Coverage;
        }
        internal static string DescribeInterior(BaseTemplate template)
        {
            Manifest m;
            return manifests.TryGetValue(template,out m)?m.InteriorReport.TrimStart(' ','|'):"";
        }
        private static ActiveBasePiece MatchDevice(ActiveBase active,Slot slot,Quaternion q,bool generator)
        {
            ActiveBasePiece match=null;int matches=0;
            Vector3 expected=active.Origin+q*Position(slot.Piece);
            foreach(var piece in active.Pieces)
            {
                if(!piece.IsBarricade || piece.ItemId!=slot.Piece.ItemId || piece.Barricade==null ||
                    (generator?!(piece.Barricade.asset is ItemGeneratorAsset):!(piece.Barricade.asset is ItemSentryAsset)) || piece.Model==null || piece.Fingerprint==null ||
                    !ActiveBaseManager.IsAlive(piece) || !ActiveBasePersistence.Matches(piece,piece.Fingerprint))continue;
                if((expected-new Vector3(piece.Fingerprint.X,piece.Fingerprint.Y,piece.Fingerprint.Z)).sqrMagnitude>.09f)continue;
                match=piece;matches++;
            }
            if(matches!=1)return null;
            return match;
        }

        // Use a readable native power flag, not a guessed state-byte offset.
        private static bool ReadGeneratorPower(InteractableGenerator generator)
        {
            var type=typeof(InteractableGenerator);
            foreach(string name in new[]{"isPowered","IsPowered","isOn","IsOn"})
            {
                var property=type.GetProperty(name,BindingFlags.Public|BindingFlags.Instance);
                if(property!=null && property.PropertyType==typeof(bool) && property.GetGetMethod()!=null && property.GetIndexParameters().Length==0)
                    return (bool)property.GetValue(generator,null);
                var field=type.GetField(name,BindingFlags.Public|BindingFlags.Instance);
                if(field!=null && field.FieldType==typeof(bool))return (bool)field.GetValue(generator);
            }
            throw new MissingMemberException("Generator public power flag is unavailable. "+GeneratorApiDiagnostic());
        }

        // Bounded read-only diagnostics for version-specific API troubleshooting.
        private static string GeneratorApiDiagnostic()
        {
            var names=new List<string>();
            foreach(var method in typeof(InteractableGenerator).GetMethods(BindingFlags.Public|BindingFlags.Instance))
                if(method.Name.IndexOf("power",StringComparison.OrdinalIgnoreCase)>=0 ||
                    method.Name.IndexOf("toggle",StringComparison.OrdinalIgnoreCase)>=0 ||
                    method.Name.IndexOf("state",StringComparison.OrdinalIgnoreCase)>=0)
                    names.Add("Generator."+method);
            foreach(var method in typeof(BarricadeManager).GetMethods(BindingFlags.Public|BindingFlags.Static))
                if(method.Name.IndexOf("generator",StringComparison.OrdinalIgnoreCase)>=0 || method.Name.IndexOf("fuel",StringComparison.OrdinalIgnoreCase)>=0)names.Add("Manager."+method);
            names.Sort(StringComparer.Ordinal);
            if(names.Count>24)names.RemoveRange(24,names.Count-24);
            return "Public API: "+string.Join("; ",names.ToArray());
        }

        // Compatibility probe uses only named, public explicit-boolean
        // server setters, never client RPCs or private state writes.
        private static void StartGenerator(InteractableGenerator generator)
        {
            if(generator.fuel==0)throw new InvalidOperationException("Generator has no fuel.");
            if(ReadGeneratorPower(generator))return;
            // Confirmed on the user's server: the native server setter expects
            // the generator component itself, NOT its Transform.
            var nativeSetter=typeof(BarricadeManager).GetMethod("ServerSetGeneratorPowered",
                BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(InteractableGenerator),typeof(bool)},null);
            if(nativeSetter!=null && (nativeSetter.ReturnType==typeof(bool) || nativeSetter.ReturnType==typeof(void)))
            {
                object result=nativeSetter.Invoke(null,new object[]{generator,true});
                if(result is bool && !(bool)result)
                    throw new InvalidOperationException("Native ServerSetGeneratorPowered rejected activation.");
                if(!ReadGeneratorPower(generator))
                    throw new InvalidOperationException("Native ServerSetGeneratorPowered did not turn generator on.");
                return;
            }
            // Older server versions may expose the previous signatures.
            var flags=BindingFlags.Public|BindingFlags.Instance;
            foreach(string name in new[]{"ServerSetPowered","ServerSetIsPowered","ServerSetOn","ServerSetIsOn"})
            {
                var method=typeof(InteractableGenerator).GetMethod(name,flags,null,new[]{typeof(bool)},null);
                if(method==null || (method.ReturnType!=typeof(void) && method.ReturnType!=typeof(bool)))continue;
                method.Invoke(generator,new object[]{true});
                if(!ReadGeneratorPower(generator))throw new InvalidOperationException(name+" did not turn generator on.");
                return;
            }
            flags=BindingFlags.Public|BindingFlags.Static;
            foreach(string name in new[]{"sendToggleGenerator","ServerSetGeneratorPowered","ServerSetGeneratorIsPowered","ServerSetGeneratorPower","sendGenerator"})
            {
                var method=typeof(BarricadeManager).GetMethod(name,flags,null,new[]{typeof(Transform),typeof(bool)},null);
                if(method==null || (method.ReturnType!=typeof(void) && method.ReturnType!=typeof(bool)))continue;
                method.Invoke(null,new object[]{generator.transform,true});
                if(!ReadGeneratorPower(generator))throw new InvalidOperationException(name+" did not turn generator on.");
                return;
            }
            throw new MissingMethodException("No supported public generator power setter found on this server build. "+GeneratorApiDiagnostic());
        }

        // One bounded fresh-spawn sequence. Capture initial observations, not
        // native model objects; never refill or restart an existing/modified raid.
        private sealed class PendingGenerator
        {
            public Slot Slot;
            public ActiveBasePiece Original;
            public ushort Fuel,Capacity;
            public bool Powered,Ready,Activated;
        }
        private static bool FreshActive(ActiveBase active)
        {
            return active!=null && !active.RestoredFromDisk && !active.RecoveryBlocked &&
                active.FailedPieces==0 && ReferenceEquals(ActiveBaseManager.Get(active.Id),active) &&
                ActiveBaseManager.IsFullyTracked(active);
        }
        private static bool GeneratorPhaseAllowed(RaidableBasesPlugin host,ActiveBase active)
        {
            return host!=null && host.isActiveAndEnabled && ReferenceEquals(RaidableBasesPlugin.Instance,host) && FreshActive(active);
        }
        private static InteractableGenerator ResolvePendingGenerator(ActiveBase active,PendingGenerator pending,Quaternion q)
        {
            var match=MatchDevice(active,pending.Slot,q,true);
            if(match==null || !ReferenceEquals(match,pending.Original))
                throw new InvalidOperationException("Generator gone or identity changed.");
            var generator=match.Model.GetComponent<InteractableGenerator>();
            if(generator==null || generator.capacity==0 || generator.capacity!=pending.Capacity)
                throw new InvalidOperationException("Generator component or capacity changed.");
            return generator;
        }
        // The public fuel setter is already proven to update server fuel on the
        // user's native build. Its client delivery is not guaranteed by readback.
        private static void SetGeneratorFuel(InteractableGenerator generator,ushort target,bool replay=false)
        {
            if(target>generator.capacity)throw new InvalidOperationException("Fuel exceeds generator capacity.");
            var setter=typeof(BarricadeManager).GetMethod("sendFuel",BindingFlags.Public|BindingFlags.Static,
                null,new[]{typeof(Transform),typeof(ushort)},null);
            if(setter==null || (setter.ReturnType!=typeof(void) && setter.ReturnType!=typeof(bool)))
                throw new MissingMethodException("BarricadeManager.sendFuel(Transform, ushort). "+GeneratorApiDiagnostic());
            object result=setter.Invoke(null,new object[]{generator.transform,target});
            if(result is bool && !(bool)result && !replay)throw new InvalidOperationException("Native fuel setter rejected update.");
            if(generator.fuel!=target)throw new InvalidOperationException("Native generator fuel readback did not match.");
        }
        // At most one same-state call, using ONLY the known explicit
        // component+bool server API. No toggle or legacy fallback for replay.
        // A false return may mean no state change; it is not a client receipt.
        private static string ReplayGeneratorPower(InteractableGenerator generator)
        {
            if(generator.fuel==0 || !ReadGeneratorPower(generator))return "not on";
            var setter=typeof(BarricadeManager).GetMethod("ServerSetGeneratorPowered",
                BindingFlags.Public|BindingFlags.Static,null,new[]{typeof(InteractableGenerator),typeof(bool)},null);
            if(setter==null || (setter.ReturnType!=typeof(void) && setter.ReturnType!=typeof(bool)))return "explicit API unavailable";
            object result=setter.Invoke(null,new object[]{generator,true});
            if(!ReadGeneratorPower(generator))throw new InvalidOperationException("Power changed during same-state replay.");
            return result is bool && !(bool)result?"native no-op/rejected":"same-state call returned";
        }
        private static IEnumerator StartGeneratorsAfterSpawn(RaidableBasesPlugin host,ActiveBase active,List<PendingGenerator> pending,
            int fuelPercent,bool autoStart,int fuelDelay,int powerDelay,int syncDelay)
        {
            // Stage one: do not fuel on the same frame as world deployment.
            yield return new WaitForSecondsRealtime(fuelDelay);
            if(!GeneratorPhaseAllowed(host,active))
            {
                Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator fuel stage cancelled: plugin or raid no longer verified.");
                yield break;
            }
            var q=Quaternion.Euler(0,active.Rotation,0);
            int filled=0,skipped=0;var amounts=new List<string>();
            foreach(var entry in pending)
            {
                try
                {
                    var generator=ResolvePendingGenerator(active,entry,q);
                    // Never interfere with a player-operated or already-on device.
                    if(entry.Powered || ReadGeneratorPower(generator) || generator.fuel!=entry.Fuel)
                        throw new InvalidOperationException("Generator changed since spawn; initialization cancelled.");
                    if(fuelPercent>0)
                    {
                        ushort target=(ushort)Math.Max(1,(int)generator.capacity*fuelPercent/100);
                        if(generator.fuel<target)SetGeneratorFuel(generator,target);
                        if(generator.fuel<target || generator.fuel>generator.capacity)
                            throw new InvalidOperationException("Native generator fuel did not reach requested level.");
                        filled++;
                    }
                    entry.Fuel=generator.fuel;entry.Ready=true;
                    amounts.Add(generator.fuel+"/"+generator.capacity);
                }
                catch(Exception ex)
                {
                    entry.Ready=false;skipped++;
                    Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator fueling skipped: "+ex.GetBaseException().Message);
                }
            }
            Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" deferred generator fuel: "+
                (fuelPercent>0?filled+" ready, "+skipped+" skipped":"automatic filling off; "+skipped+" skipped")+
                " | "+(amounts.Count==0?"none":string.Join(",",amounts.ToArray()))+" | server readback only.");

            // Stage two: the fuel update gets its own interval before power.
            if(autoStart)
            {
                yield return new WaitForSecondsRealtime(powerDelay);
                if(!GeneratorPhaseAllowed(host,active))
                {
                    Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator power stage cancelled: plugin or raid no longer verified.");
                    yield break;
                }
                int started=0,startSkipped=0;
                foreach(var entry in pending)
                {
                    if(!entry.Ready){startSkipped++;continue;}
                    try
                    {
                        var generator=ResolvePendingGenerator(active,entry,q);
                        if(ReadGeneratorPower(generator) || generator.fuel!=entry.Fuel)
                            throw new InvalidOperationException("Generator changed after fuel stage; activation cancelled.");
                        StartGenerator(generator);started++;
                        entry.Activated=true;entry.Fuel=generator.fuel;
                    }
                    catch(Exception ex)
                    {
                        entry.Ready=false;startSkipped++;
                        Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator auto-start skipped: "+ex.GetBaseException().Message);
                    }
                }
                Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" deferred generator power: "+started+" on, "+startSkipped+" skipped. Use /rb powercheck "+active.Id+" for live state.");
            }

            // Stage three: a single current-value replay after clients have
            // had additional time to receive deployment and power messages.
            // No target fuel is used here. No OFF->ON transition is allowed.
            if(syncDelay==0)yield break;
            yield return new WaitForSecondsRealtime(syncDelay);
            if(!GeneratorPhaseAllowed(host,active))
            {
                Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator sync stage cancelled: plugin or raid no longer verified.");
                yield break;
            }
            int replayed=0,replaySkipped=0;
            foreach(var entry in pending)
            {
                if(!entry.Ready || (autoStart && !entry.Activated)){replaySkipped++;continue;}
                try
                {
                    var generator=ResolvePendingGenerator(active,entry,q);
                    bool on=ReadGeneratorPower(generator);
                    ushort current=generator.fuel;
                    // Fuel may naturally decrease when powered. Never add fuel
                    // again, and skip manual changes or disabled/empty devices.
                    if(on!=entry.Activated || current==0 || current>entry.Fuel ||
                        (!on && current!=entry.Fuel))
                        throw new InvalidOperationException("Generator changed or depleted; state replay cancelled.");
                    SetGeneratorFuel(generator,current,true);
                    if(ReadGeneratorPower(generator)!=on)throw new InvalidOperationException("Power changed during fuel replay.");
                    string outcome=on?ReplayGeneratorPower(generator):"off preserved";
                    replayed++;
                    Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator "+entry.Original.ItemId+
                        " sync attempt: current fuel "+current+"/"+generator.capacity+" | power "+outcome+" | no client acknowledgement.");
                }
                catch(Exception ex)
                {
                    replaySkipped++;
                    Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator sync skipped: "+ex.GetBaseException().Message);
                }
            }
            Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" one-shot generator sync: "+replayed+
                " state replay calls, "+replaySkipped+" skipped. Client confirmation requires observation.");
        }

        // Queue after creation; native fuel/power stages are independent of
        // loot and weapon validation. No immediate fuel or power mutation.
        private static string InitializeGenerators(ActiveBase active,Manifest m)
        {
            if(m.GeneratorFuelPercent==0 && !m.GeneratorAutoStart)return "Generator initialization: disabled.";
            var settings=RaidSettingsManager.Get();
            var q=Quaternion.Euler(0,active.Rotation,0);
            int skipped=0;
            var pending=new List<PendingGenerator>();
            foreach(var slot in m.Slots)
            {
                if(slot.Role!="generator")continue;
                try
                {
                    var match=MatchDevice(active,slot,q,true);
                    if(match==null)throw new InvalidOperationException("Generator identity unavailable.");
                    var generator=match.Model.GetComponent<InteractableGenerator>();
                    if(generator==null || generator.capacity==0)throw new InvalidOperationException("Generator component unavailable.");
                    pending.Add(new PendingGenerator{Slot=slot,Original=match,Fuel=generator.fuel,
                        Capacity=generator.capacity,Powered=ReadGeneratorPower(generator)});
                }
                catch(Exception ex)
                {
                    skipped++;Rocket.Core.Logging.Logger.Log("RaidableBases raid #"+active.Id+" generator queue skipped: "+ex.GetBaseException().Message);
                }
            }
            int fuelDelay=settings.ActiveDefenseGeneratorFuelDelaySeconds;
            int powerDelay=settings.ActiveDefenseGeneratorPowerDelaySeconds;
            int syncDelay=settings.ActiveDefenseGeneratorSyncDelaySeconds;
            if(pending.Count>0)
            {
                try
                {
                    var host=RaidableBasesPlugin.Instance;
                    host.StartCoroutine(StartGeneratorsAfterSpawn(host,active,pending,m.GeneratorFuelPercent,m.GeneratorAutoStart,fuelDelay,powerDelay,syncDelay));
                }
                catch(Exception ex)
                {
                    skipped+=pending.Count;pending.Clear();
                    Rocket.Core.Logging.Logger.Log("RaidableBases generator scheduling skipped: "+ex.GetBaseException().Message);
                }
            }
            int powerTime=fuelDelay+powerDelay;
            int syncTime=(m.GeneratorAutoStart?powerTime:fuelDelay)+syncDelay;
            return "Generator fuel: "+(m.GeneratorFuelPercent==0?"automatic filling off":pending.Count+" queued ("+fuelDelay+"s)")+
                " | "+skipped+" queue skipped. Generator power: "+(m.GeneratorAutoStart?pending.Count+" queued ("+powerTime+"s)":"auto-start off")+
                " | state replay: "+(syncDelay>0?syncTime+"s":"off")+". Check server console and /rb powercheck.";
        }

        // Read-only inspection of native public properties/fields. No private
        // state, network messages, generator toggles, or wiring refreshes.
        private static bool? ReadPublicBool(object obj,params string[] names)
        {
            if(obj==null)return null;
            var flags=BindingFlags.Public|BindingFlags.Instance;
            foreach(string name in names)
            {
                try
                {
                    var p=obj.GetType().GetProperty(name,flags);
                    if(p!=null && p.PropertyType==typeof(bool) && p.GetGetMethod()!=null && p.GetIndexParameters().Length==0)
                        return (bool)p.GetValue(obj,null);
                    var f=obj.GetType().GetField(name,flags);
                    if(f!=null && f.FieldType==typeof(bool))return (bool)f.GetValue(obj);
                }
                catch(Exception) { }
            }
            return null;
        }
        private static string BoolLabel(bool? value)
        {return value.HasValue?(value.Value?"yes":"no"):"unknown";}
        private sealed class LivePowerSource
        {
            public InteractableGenerator Generator;
            public ushort Id;
            public float Radius;
            public bool? On;
            public bool Raid;
        }
        internal static List<string> PowerCheck(ActiveBase active)
        {
            var lines=new List<string>();
            if(active==null){lines.Add("Raid not found.");return lines;}
            // Command is admin-only and on demand. Scan current scene generators
            // once, including nearby external bases, rather than polling every tick.
            var tracked=new HashSet<InteractableGenerator>();
            var sentries=new List<ActiveBasePiece>();
            int missing=0,unverified=0;
            foreach(var piece in active.Pieces)
            {
                if(!piece.IsBarricade)continue;
                var asset=Assets.find(EAssetType.ITEM,piece.ItemId);
                if(!(asset is ItemGeneratorAsset) && !(asset is ItemSentryAsset))continue;
                if(!ActiveBaseManager.IsAlive(piece)){missing++;continue;}
                if(piece.Model==null || piece.Fingerprint==null || !ActiveBasePersistence.Matches(piece,piece.Fingerprint))
                {unverified++;continue;}
                if(asset is ItemSentryAsset){sentries.Add(piece);continue;}
                var generator=piece.Model.GetComponent<InteractableGenerator>();
                if(generator==null){unverified++;continue;}
                tracked.Add(generator);
            }
            var sources=new List<LivePowerSource>();
            int unknownSources=0;
            foreach(var generator in UnityEngine.Object.FindObjectsOfType<InteractableGenerator>())
            {
                if(generator==null)continue;
                try
                {
                    var drop=BarricadeManager.FindBarricadeByRootTransform(generator.transform);
                    var asset=drop==null?null:drop.asset as ItemGeneratorAsset;
                    if(asset==null){unknownSources++;continue;}
                    sources.Add(new LivePowerSource{Generator=generator,Id=asset.id,Radius=GeneratorRadius(asset),
                        On=ReadPublicBool(generator,"isPowered","IsPowered","isOn","IsOn"),Raid=tracked.Contains(generator)});
                }
                catch(Exception){unknownSources++;}
            }
            lines.Add("Powercheck #"+active.Id+": "+tracked.Count+" verified raid generators, "+sentries.Count+
                " sentries, "+missing+" missing devices, "+unverified+" unverified.");
            int logged=0;
            foreach(var source in sources)
            {
                if(!source.Raid)continue;
                if(logged++>=16)break;
                lines.Add("Generator "+source.Id+" | on "+BoolLabel(source.On)+" | fuel "+
                    source.Generator.fuel+"/"+source.Generator.capacity+" | radius "+source.Radius.ToString("0.0",CultureInfo.InvariantCulture)+"m");
            }
            foreach(var piece in sentries)
            {
                if(lines.Count>=34){lines.Add("Additional sentries omitted; output capped.");break;}
                var component=piece.Model.GetComponent<InteractableStorage>();
                var wired=ReadPublicBool(component,"isWired","IsWired","isPowered","IsPowered");
                var requires=ReadPublicBool(Assets.find(EAssetType.ITEM,piece.ItemId),"RequiresPower","requiresPower","Requires_Power");
                int raid=0,external=0,unknown=0;
                float nearest=float.MaxValue;
                foreach(var source in sources)
                {
                    if(source.Generator==null || source.On==false || source.Generator.fuel==0)continue;
                    float d=Vector3.Distance(piece.Model.position,source.Generator.transform.position);
                    if(source.On==true && d<nearest)nearest=d;
                    if(source.Radius<=0 || !source.On.HasValue){if(d<=256f)unknown++;continue;}
                    if(d>source.Radius)continue;
                    if(source.Raid)raid++;else external++;
                }
                lines.Add("Sentry "+piece.ItemId+" | wired/powered "+BoolLabel(wired)+" | requires power "+BoolLabel(requires)+
                    " | in range raid "+raid+", external "+external+", unknown "+unknown+
                    " | nearest on "+(nearest==float.MaxValue?"none":nearest.ToString("0.0",CultureInfo.InvariantCulture)+"m")+ReloadStatus(active,piece));
                if(wired==true && raid==0 && external==0 && requires!=false)
                    lines.Add("WARNING: wired but no known fueled source in range; inspect native state.");
                if(!wired.HasValue && component!=null)
                {
                    var members=new List<string>();
                    foreach(var p in component.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance))
                        if(p.Name.IndexOf("wir",StringComparison.OrdinalIgnoreCase)>=0 || p.Name.IndexOf("power",StringComparison.OrdinalIgnoreCase)>=0)
                            members.Add(p.Name);
                    Rocket.Core.Logging.Logger.Log("RaidableBases sentry public power properties: "+string.Join(", ",members.ToArray()));
                }
            }
            lines.Add("Scene generator scan: "+sources.Count+" resolved, "+unknownSources+" unresolved. Range estimates only; native flags may be unavailable.");
            return lines;
        }

        // Finite, session-scoped virtual magazine reserves. Never written to an
        // item as custom metadata, never reconstructed for recovered raids.
        // After restart all unused reserves are deliberately forfeited.
        private sealed class ReloadSlot
        {
            public ActiveBasePiece Piece;
            public Item Weapon;
            public ushort Magazine;
            public byte Capacity;
            public int Remaining,DelaySeconds;
            public long EmptySince=-1;
            public string Status="waiting";
            public bool Retired;
            public MethodInfo UpdateState;
        }
        private static readonly ConditionalWeakTable<ActiveBase,List<ReloadSlot>> reloads=
            new ConditionalWeakTable<ActiveBase,List<ReloadSlot>>();
        // Standard 18-byte native gun state: magazine ID at 8/9 (little
        // endian), magazine rounds at 10. Reject other layouts; no private
        // writes and no changes to attachment IDs, durability or quality.
        private const int GunStateLength=18,MagazineOffset=8,AmmoOffset=10;
        private static byte[] GunState(Item item)
        {
            if(item==null)return null;
            var flags=BindingFlags.Public|BindingFlags.Instance;
            foreach(string name in new[]{"metadata","state","Metadata","State"})
            {
                var p=item.GetType().GetProperty(name,flags);
                if(p!=null && p.PropertyType==typeof(byte[]) && p.GetGetMethod()!=null && p.GetIndexParameters().Length==0)
                    return p.GetValue(item,null) as byte[];
                var f=item.GetType().GetField(name,flags);
                if(f!=null && f.FieldType==typeof(byte[]))return f.GetValue(item) as byte[];
            }
            return null;
        }
        private static ushort MagazineId(byte[] state)
        {return (ushort)(state[MagazineOffset]|(state[MagazineOffset+1]<<8));}
        private static byte MagazineCapacity(ItemMagazineAsset asset)
        {
            var flags=BindingFlags.Public|BindingFlags.Instance;
            foreach(string name in new[]{"amount","Amount"})
            {
                var p=asset.GetType().GetProperty(name,flags);
                if(p!=null && p.PropertyType==typeof(byte) && p.GetGetMethod()!=null && p.GetIndexParameters().Length==0)
                    return (byte)p.GetValue(asset,null);
                var f=asset.GetType().GetField(name,flags);
                if(f!=null && f.FieldType==typeof(byte))return (byte)f.GetValue(asset);
            }
            return 0;
        }
        private static ReloadSlot PrepareReload(ActiveBasePiece piece,InteractableStorage storage,ushort weapon,int count,int delay)
        {
            var jar=storage.items.getItem(0);
            if(jar==null || jar.item==null || jar.item.id!=weapon || !(Assets.find(EAssetType.ITEM,weapon) is ItemGunAsset))
                throw new InvalidOperationException("Original equipped weapon not verified.");
            var state=GunState(jar.item);
            if(state==null || state.Length!=GunStateLength)throw new InvalidOperationException("Unsupported gun metadata layout (expected 18 bytes).");
            ushort id=MagazineId(state);
            var magazine=Assets.find(EAssetType.ITEM,id) as ItemMagazineAsset;
            if(magazine==null)throw new InvalidOperationException("Gun has no valid attached magazine.");
            byte capacity=MagazineCapacity(magazine);
            if(capacity==0 || state[AmmoOffset]==0 || state[AmmoOffset]>capacity)
                throw new InvalidOperationException("Magazine capacity or initial ammunition could not be verified.");
            MethodInfo setter=null;
            foreach(string name in new[]{"updateState","updateMetadata","UpdateState","UpdateMetadata"})
            {
                var method=storage.items.GetType().GetMethod(name,BindingFlags.Public|BindingFlags.Instance,null,new[]{typeof(byte),typeof(byte[])},null);
                if(method!=null && method.ReturnType==typeof(void)){setter=method;break;}
            }
            if(setter==null)
            {
                var api=new List<string>();
                foreach(var method in storage.items.GetType().GetMethods(BindingFlags.Public|BindingFlags.Instance))
                    if(method.Name.IndexOf("state",StringComparison.OrdinalIgnoreCase)>=0 || method.Name.IndexOf("metadata",StringComparison.OrdinalIgnoreCase)>=0)
                        api.Add(method.ToString());
                throw new MissingMethodException("No supported public Items metadata update API. Available: "+string.Join("; ",api.ToArray()));
            }
            return new ReloadSlot{Piece=piece,Weapon=jar.item,Magazine=id,Capacity=capacity,
                Remaining=count,DelaySeconds=delay,UpdateState=setter};
        }
        private static void RetireReload(ReloadSlot slot,string reason)
        {
            slot.Retired=true;slot.Status=reason;slot.EmptySince=-1;
        }
        private static void CheckReload(ReloadSlot slot,long now)
        {
            if(slot.Retired)return;
            if(slot.Remaining<=0){RetireReload(slot,"exhausted");return;}
            var piece=slot.Piece;
            if(piece==null || piece.Model==null || !ActiveBaseManager.IsAlive(piece) ||
                piece.Fingerprint==null || !ActiveBasePersistence.Matches(piece,piece.Fingerprint))
            {RetireReload(slot,"device missing or changed");return;}
            var storage=piece.Model.GetComponent<InteractableStorage>();
            if(storage==null || storage.items==null || storage.items.getItemCount()!=1)
            {RetireReload(slot,"weapon removed or storage changed");return;}
            var jar=storage.items.getItem(0);
            // Same object, not just same item ID: never reload replacement loot.
            if(jar==null || !ReferenceEquals(jar.item,slot.Weapon))
            {RetireReload(slot,"weapon replaced");return;}
            var state=GunState(jar.item);
            if(state==null || state.Length!=GunStateLength || MagazineId(state)!=slot.Magazine || state[AmmoOffset]>slot.Capacity)
            {RetireReload(slot,"magazine or metadata changed");return;}
            if(jar.item.quality==0){RetireReload(slot,"weapon broken");return;}
            // Require affirmative native wiring status. Unknown == no reload.
            var wired=ReadPublicBool(storage,"isWired","IsWired","isPowered","IsPowered");
            if(wired!=true){slot.EmptySince=-1;slot.Status=wired.HasValue?"unpowered":"power unknown";return;}
            if(ReadPublicBool(storage,"isOpen","IsOpen")==true)
            {slot.EmptySince=-1;slot.Status="storage open";return;}
            if(state[AmmoOffset]!=0){slot.EmptySince=-1;slot.Status="loaded";return;}
            if(slot.EmptySince<0){slot.EmptySince=now;slot.Status="reloading";return;}
            if(now-slot.EmptySince<slot.DelaySeconds*1000L)return;
            // Debit before calling into native code: a throw or ambiguous readback
            // never refunds the magazine or triggers a retry. Only mutate a copy.
            byte[] next=(byte[])state.Clone();
            next[AmmoOffset]=slot.Capacity;
            slot.Remaining--;
            slot.EmptySince=-1;
            slot.UpdateState.Invoke(storage.items,new object[]{(byte)0,next});
            var after=storage.items.getItem(0);
            var actual=after==null?null:GunState(after.item);
            if(after==null || !ReferenceEquals(after.item,slot.Weapon) || actual==null || actual.Length!=GunStateLength ||
                MagazineId(actual)!=slot.Magazine || actual[AmmoOffset]!=slot.Capacity)
            {RetireReload(slot,"reload readback failed");return;}
            for(int i=0;i<actual.Length;i++)
                if(actual[i]!=next[i]){RetireReload(slot,"unexpected metadata change");return;}
            slot.Status=slot.Remaining==0?"exhausted":"loaded";
            if(slot.Remaining==0)slot.Retired=true;
        }
        private static IEnumerator ReloadLoop(RaidableBasesPlugin host,ActiveBase active,List<ReloadSlot> slots)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(host!=null && host.isActiveAndEnabled && ReferenceEquals(RaidableBasesPlugin.Instance,host) &&
                !active.RestoredFromDisk && !active.RecoveryBlocked && ReferenceEquals(ActiveBaseManager.Get(active.Id),active))
            {
                yield return new WaitForSecondsRealtime(1f);
                // Revalidate after waiting so a removal/unload cannot race a reload.
                if(host==null || !host.isActiveAndEnabled || !ReferenceEquals(RaidableBasesPlugin.Instance,host) ||
                    active.RestoredFromDisk || active.RecoveryBlocked || !ReferenceEquals(ActiveBaseManager.Get(active.Id),active))yield break;
                bool any=false;
                foreach(var slot in slots)
                {
                    if(slot.Retired)continue;
                    try{CheckReload(slot,clock.ElapsedMilliseconds);}
                    catch(Exception ex)
                    {
                        RetireReload(slot,"native reload failed");
                        Rocket.Core.Logging.Logger.Log("RaidableBases sentry reload stopped: "+ex.GetBaseException().Message);
                    }
                    if(!slot.Retired)any=true;
                }
                if(!any)yield break;
            }
        }
        private static string StartReloads(ActiveBase active,List<ReloadSlot> slots,Manifest m)
        {
            if(!m.SentryAutoReload || m.SentrySpareMagazines<=0)return " Auto-reload: off.";
            if(slots.Count==0)return " Auto-reload: no compatible sentries (see console).";
            try
            {
                reloads.Add(active,slots);
                var host=RaidableBasesPlugin.Instance;
                host.StartCoroutine(ReloadLoop(host,active,slots));
                return " Auto-reload: "+slots.Count+" sentries, "+m.SentrySpareMagazines+" virtual spares each, "+m.SentryReloadSeconds+"s delay.";
            }
            catch(Exception ex)
            {
                foreach(var slot in slots)RetireReload(slot,"scheduling failed");
                Rocket.Core.Logging.Logger.Log("RaidableBases sentry reload scheduling skipped: "+ex.GetBaseException().Message);
                return " Auto-reload scheduling failed.";
            }
        }
        private static string ReloadStatus(ActiveBase active,ActiveBasePiece piece)
        {
            List<ReloadSlot> slots;
            if(!reloads.TryGetValue(active,out slots))return " | reload off/unavailable";
            foreach(var slot in slots)
                if(ReferenceEquals(slot.Piece,piece))
                {
                    // Do not describe a removed weapon as a currently loaded one.
                    var storage=piece.Model==null?null:piece.Model.GetComponent<InteractableStorage>();
                    var jar=storage!=null && storage.items!=null && storage.items.getItemCount()==1?storage.items.getItem(0):null;
                    var state=jar!=null && ReferenceEquals(jar.item,slot.Weapon)?GunState(jar.item):null;
                    string ammo=state!=null && state.Length==GunStateLength?state[AmmoOffset].ToString():"unknown";
                    return " | rounds "+ammo+" | spares "+slot.Remaining+" | reload "+slot.Status;
                }
            return " | reload off/unavailable";
        }

        internal static string InitializeNewBase(ActiveBase active,BaseTemplate template)
        {
            Manifest m;
            if(template==null || !manifests.TryGetValue(template,out m) || m.Attempted)return "Active defense initialization: none";
            if(active==null || active.RestoredFromDisk || active.RecoveryBlocked || active.FailedPieces!=0 ||
                !ReferenceEquals(ActiveBaseManager.Get(active.Id),active) || !ActiveBaseManager.IsFullyTracked(active))
                return "Active defense initialization skipped: unverified base.";
            m.Attempted=true;
            if(ProceduralArchetypes.IsUnderwaterName(active.TemplateName))return Describe(template);
            string fuel=InitializeGenerators(active,m);
            if(m.Weapons.Count==0)return fuel+" Sentry weapons: disabled.";
            // Validate the whole pool before inserting any weapons; do not
            // silently substitute an invalid or non-gun asset.
            foreach(ushort id in m.Weapons)
                if(!(Assets.find(EAssetType.ITEM,id) is ItemGunAsset))return fuel+" Sentry weapons skipped: invalid gun ID "+id;
            var random=new System.Random(m.WeaponSeed);
            var bag=new List<ushort>(m.Weapons);
            int next=bag.Count;
            ushort previous=0;
            var loaded=new List<string>();
            int armed=0,skipped=0;var q=Quaternion.Euler(0,active.Rotation,0);
            var reload=new List<ReloadSlot>();
            foreach(var slot in m.Slots)
            {
                if(!IsSentry(slot.Role))continue;
                // Shuffle once per cycle. No repeated weapon until all pool
                // entries are assigned; avoid a repeated boundary as well.
                if(next==bag.Count)
                {
                    for(int i=bag.Count-1;i>0;i--){int j=random.Next(i+1);ushort tmp=bag[i];bag[i]=bag[j];bag[j]=tmp;}
                    if(bag.Count>1 && bag[0]==previous){int j=random.Next(1,bag.Count);ushort tmp=bag[0];bag[0]=bag[j];bag[j]=tmp;}
                    next=0;
                }
                ushort weapon=bag[next++];previous=weapon;
                var match=MatchDevice(active,slot,q,false);
                if(match==null){skipped++;continue;}
                try
                {
                    var storage=match.Model.GetComponent<InteractableStorage>();
                    if(storage==null || storage.items==null || storage.items.getItemCount()!=0){skipped++;continue;}
                    storage.items.tryAddItem(new Item(weapon,EItemOrigin.ADMIN));
                    if(storage.items.getItemCount()==1)
                    {
                        armed++;loaded.Add(weapon.ToString());
                        if(m.SentryAutoReload && m.SentrySpareMagazines>0)
                        {
                            try
                            {
                                var entry=PrepareReload(match,storage,weapon,m.SentrySpareMagazines,m.SentryReloadSeconds);
                                if(entry!=null)reload.Add(entry);
                            }
                            catch(Exception ex){Rocket.Core.Logging.Logger.Log("RaidableBases sentry reload unavailable: "+ex.GetBaseException().Message);}
                        }
                    }
                    else skipped++;
                }
                catch(Exception ex){skipped++;Rocket.Core.Logging.Logger.Log("RaidableBases sentry initialization skipped: "+ex.Message);}
            }
            string reloadReport=StartReloads(active,reload,m);
            return fuel+" Sentry weapons: "+armed+" loaded, "+skipped+" skipped | IDs: "+(loaded.Count==0?"none":string.Join(",",loaded.ToArray()))+"."+reloadReport;
        }
    }
}
