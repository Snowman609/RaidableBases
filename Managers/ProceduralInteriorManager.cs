using System;
using System.Collections.Generic;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // A decorated room is a calibrated storage + furniture cluster. Only
    // terminal core rooms are eligible, so it never occupies a through corridor.
    internal static class ProceduralInteriorManager
    {
        private static readonly string[] Roles={"treasure","armory","bedroom"};
        private static readonly string[] DenseRoles={"treasure","armory","bedroom","supply","workshop","lounge","decoy"};
        private static bool MultiStorageRole(string role)
        {
            return role=="armory" || role=="treasure" || role=="supply" || role=="workshop" || role=="decoy";
        }

        private sealed class Sample
        {
            public ProceduralBaseManager.Palette Palette;
            public List<ProceduralBaseManager.Prototype> Props;
            public List<ProceduralBaseManager.Prototype> ExtraStorage;
        }

        private static string Name(ProceduralArchetypes.Profile profile,string role)
        {
            return profile.Calibration+"_room_"+role;
        }

        private static Sample Read(ProceduralArchetypes.Profile profile,ProceduralBaseManager.Palette ordinary,string role)
        {
            if(Array.IndexOf(DenseRoles,role)<0)
                throw new ArgumentException("Use bedroom, armory, treasure, supply, workshop, lounge or decoy.");
            var props=new List<ProceduralBaseManager.Prototype>();
            var extraStorage=new List<ProceduralBaseManager.Prototype>();
            var room=ProceduralBaseManager.ReadCalibration(profile,false,Name(profile,role),props,MultiStorageRole(role)?extraStorage:null);
            var mismatches=new List<string>();
            if(!ordinary.HasPillars || !room.HasPillars)mismatches.Add("four pillars required");
            if(Mathf.Abs(ordinary.Spacing-room.Spacing)>.05f)mismatches.Add("foundation spacing");
            if(Mathf.Abs(ordinary.Roof.Offset.y-room.Roof.Offset.y)>.15f)mismatches.Add("roof height");
            Compare(mismatches,"foundation",ordinary.Floor,room.Floor);
            Compare(mismatches,"roof",ordinary.Roof,room.Roof);
            Compare(mismatches,"wall",ordinary.Walls[0],room.Walls[0]);
            Compare(mismatches,"doorway",ordinary.Doorway,room.Doorway);
            Compare(mismatches,"door",ordinary.Door,room.Door);
            if(ordinary.HasPillars && room.HasPillars)Compare(mismatches,"pillar",ordinary.Pillars[0],room.Pillars[0]);
            if(mismatches.Count>0)throw new InvalidOperationException("Interior sample must match ordinary structural palette: "+string.Join("; ",mismatches.ToArray()));
            if((role=="bedroom" || role=="lounge") && props.Count==0)
                throw new InvalidOperationException(role+" needs at least one calibrated furniture piece.");
            // Reject coincident pivots, not physical mesh overlap. Operator must
            // walk through the completed sample before using it in production.
            var offsets=new List<Vector3>{room.Storage.Offset};
            // Storage manifest matches same-item pivots within 0.30 m.
            // Keep all storage pivots over 0.60 m apart to avoid ambiguity.
            foreach(var storage in extraStorage)
            {
                foreach(var offset in offsets)
                    if((storage.Offset-offset).sqrMagnitude<=.36f)
                        throw new InvalidOperationException("Interior storage pivots must be more than 0.60 m apart.");
                offsets.Add(storage.Offset);
            }
            foreach(var prop in props)
            {
                foreach(var offset in offsets)
                    if((prop.Offset-offset).sqrMagnitude<.04f)
                        throw new InvalidOperationException("Interior pieces have overlapping pivots.");
                offsets.Add(prop.Offset);
            }
            return new Sample{Palette=room,Props=props,ExtraStorage=extraStorage};

        }

        private static void Compare(List<string> errors,string role,ProceduralBaseManager.Prototype ordinary,ProceduralBaseManager.Prototype room)
        {
            if(ordinary.Piece.ItemId!=room.Piece.ItemId)
                errors.Add(role+" expected "+ordinary.Piece.ItemId+", got "+room.Piece.ItemId);
        }

        internal static string Check(ProceduralArchetypes.Profile profile,string role)
        {
            role=role.ToLowerInvariant();
            var s=Read(profile,ProceduralBaseManager.ReadCalibration(profile),role);
            var ids=new List<string>{s.Palette.Storage.Piece.ItemId.ToString()};
            foreach(var extra in s.ExtraStorage)ids.Add(extra.Piece.ItemId.ToString());
            return Name(profile,role)+" passed | Storage "+ids.Count+" (IDs "+string.Join(", ",ids.ToArray())+")"+
                " | Furniture "+s.Props.Count+" | Physically test door and walking clearance.";
        }

        // Return the ONLY open or door edge. Three solid walls match calibration.
        // A real shaft, honeycomb and through route must never get furniture.
        internal static int AccessSide(ProceduralLayout.Plan core,MultiLevelLayout tower,
            ProceduralStorageManager.Slot slot)
        {
            if(tower!=null && (tower.Buffers.Contains(slot.Cell) ||
                tower.IsAccessCell(slot.Cell)))return -1;
            int entrance=tower==null? MultiLevelLayout.Edge(core.DoorX*ProceduralLayout.Grid+core.DoorZ,core.DoorSide):tower.Entrance;
            int side=-1;
            for(int s=0;s<4;s++)
            {
                int n=MultiLevelLayout.Adj(slot.Cell,s);
                int e=MultiLevelLayout.Edge(slot.Cell,s);
                bool neighbor=tower==null?core.Contains(n/ProceduralLayout.Grid,n%ProceduralLayout.Grid)!=0:tower.ContainsAt(slot.Floor,n);
                bool traversable=neighbor ?
                    tower==null || tower.HasDoorAt(slot.Floor,MultiLevelLayout.Shared(slot.Cell,s)) || !tower.HasWallAt(slot.Floor,MultiLevelLayout.Shared(slot.Cell,s))
                    : slot.Floor==0 && e==entrance;
                if(!traversable)continue;
                if(side>=0)return -1;
                side=s;
            }
            return side;
        }

        internal static void Apply(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,
            ProceduralStorageManager.Manifest manifest,RaidLootSettings settings)
        {
            if(manifest.DenseInteriors)
            {
                ApplyDense(template,p,core,tower,height,manifest,settings);
                return;
            }
            if(settings.ProceduralMaxFurnishedRooms==0 && !manifest.SkyScaled)return;
            if(manifest.SkyScaled && manifest.RoomLimit==0)return;
            bool tall=tower!=null && (tower.TallInteriorLimit>0 || manifest.SkyScaled);
            if(!tall && manifest.Slots.Count==0)return;
            var allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string role in settings.ProceduralInteriorRoles.Split(','))allowed.Add(role.Trim());
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            var candidates=new List<ProceduralStorageManager.Slot>();
            foreach(var slot in manifest.Slots)
                if(slot.Role!=BlacksiteManager.RoomRole && AccessSide(core,tower,slot)>=0)candidates.Add(slot);
            if(!tall && candidates.Count==0)return;
            var footprint=tower==null?core:tower.Footprint;
            float cx=(footprint.MinX+footprint.MaxX)/2f,cz=(footprint.MinZ+footprint.MaxZ)/2f;
            int pieceLimit=tower==null?200:tower.PieceLimit;
            int furnished=0;
            int rangeMin,rangeMax;
            settings.ContainerRange(core.Archetype,out rangeMin,out rangeMax);
            int containerLimit=manifest.SkyScaled?manifest.PhysicalContainerLimit:core.Archetype.IsBlacksite?Math.Min(settings.BlacksiteMaxContainersPerBase,rangeMax):Math.Min(settings.MaxContainersPerBase,rangeMax);
            int furnishedLimit=manifest.SkyScaled?manifest.RoomLimit:(tall?tower.TallInteriorLimit:settings.ProceduralMaxFurnishedRooms);
            var furnishedFloors=new HashSet<int>();
            var samples=new Dictionary<string,Sample>();
            var failed=new HashSet<string>();
            // At most one pass per allowed room in the old layout; tall
            // layouts may repeat roles, bounded by the configured room cap.
            for(int round=0;round<(tall?furnishedLimit:1) && furnished<furnishedLimit;round++)
            {
                int before=furnished;
                foreach(string role in Roles)
                {
                    if(furnished>=furnishedLimit || candidates.Count==0)break;
                    if(!allowed.Contains(role) || !names.Contains(Name(core.Archetype,role)) || failed.Contains(role))continue;
                    Sample sample;
                    try { if(!samples.TryGetValue(role,out sample)){sample=Read(core.Archetype,p,role);samples.Add(role,sample);} }
                    catch(InvalidOperationException ex)
                    {
                        Rocket.Core.Logging.Logger.Log("RaidableBases interior sample skipped: "+Name(core.Archetype,role)+" | "+ex.Message);
                        failed.Add(role);continue;
                    }
                    // Treasure and armory prefer high floors; bedroom prefers low.
                    int index=0;
                    for(int i=1;i<candidates.Count;i++)
                    {
                        bool candidateNew=!furnishedFloors.Contains(candidates[i].Floor), currentNew=!furnishedFloors.Contains(candidates[index].Floor);
                        if(tall && candidateNew!=currentNew){if(candidateNew)index=i;continue;}
                        if(tall?candidates[i].Floor>candidates[index].Floor:
                            (role=="bedroom"?candidates[i].Floor<candidates[index].Floor:candidates[i].Floor>candidates[index].Floor))index=i;
                    }
                    var slot=candidates[index];
                    // A single calibrated furnishing per floor takes priority
                    // over duplicating rooms on already-furnished levels.
                    if(tall && furnishedFloors.Contains(slot.Floor))continue;
                    int access=AccessSide(core,tower,slot);
                    float yaw=(access-sample.Palette.DoorSide)*90f;
                    var at=new Vector3((slot.Cell/ProceduralLayout.Grid-cx)*p.Spacing,slot.Floor*height,
                        (slot.Cell%ProceduralLayout.Grid-cz)*p.Spacing);
                    if(!template.Pieces.Contains(slot.Piece))continue;
                    int extraCount=sample.ExtraStorage.Count;
                    // When the base is already at its configured cap, relocate
                    // undecorated ordinary storage into the furnished room. Never remove
                    // a completed furnished room, and never partially fit a sample.
                    int needed=Math.Max(0,manifest.Slots.Count+extraCount-containerLimit);
                    var donors=new List<ProceduralStorageManager.Slot>();
                    var floorCounts=new int[manifest.Stories];
                    foreach(var occupied in manifest.Slots)floorCounts[occupied.Floor]++;
                    for(int j=manifest.Slots.Count-1;j>=0 && donors.Count<needed;j--)
                    {
                        var donor=manifest.Slots[j];
                        if(donor!=slot && donor.Role==null && template.Pieces.Contains(donor.Piece) &&
                            (!tall || floorCounts[donor.Floor]>1))
                        {donors.Add(donor);floorCounts[donor.Floor]--;}
                    }
                    if(donors.Count!=needed || template.Pieces.Count+sample.Props.Count+extraCount-donors.Count>pieceLimit)
                    {
                        Rocket.Core.Logging.Logger.Log("RaidableBases interior skipped: "+Name(core.Archetype,role)+" | container or piece cap");
                        continue;
                    }
                    var replacement=ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(sample.Palette.Storage,yaw),at);
                    var props=new List<BasePiece>();
                    foreach(var prop in sample.Props)
                        props.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(prop,yaw),at));
                    var extras=new List<BasePiece>();
                    foreach(var storage in sample.ExtraStorage)
                        extras.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(storage,yaw),at));
                    foreach(var donor in donors)
                    {
                        template.Pieces.Remove(donor.Piece);
                        manifest.Slots.Remove(donor);
                        candidates.Remove(donor);
                    }
                    int pieceIndex=template.Pieces.IndexOf(slot.Piece);
                    template.Pieces[pieceIndex]=replacement;
                    template.Pieces.AddRange(props);
                    slot.Piece=replacement;
                    slot.Role=role;
                    foreach(var storage in extras)
                    {
                        template.Pieces.Add(storage);
                        manifest.Slots.Add(new ProceduralStorageManager.Slot{Cell=slot.Cell,Floor=slot.Floor,Role=role,Piece=storage});
                    }
                    candidates.Remove(slot);
                    furnished++;furnishedFloors.Add(slot.Floor);
                }
                if(furnished==before)break;
            }
            // A calibrated bedroom prop cluster may decorate a previously
            // unoccupied terminal room on an otherwise unfurnished upper
            // floor. No container, loot role or new calibration is added.
            if(tall && furnished<furnishedLimit && allowed.Contains("bedroom") &&
                names.Contains(Name(core.Archetype,"bedroom")) && !failed.Contains("bedroom"))
            {
                Sample bedroom;
                try { if(!samples.TryGetValue("bedroom",out bedroom))bedroom=Read(core.Archetype,p,"bedroom"); }
                catch(InvalidOperationException ex)
                {Rocket.Core.Logging.Logger.Log("RaidableBases decorative bedroom skipped: "+ex.Message);return;}
                for(int floor=tower.Stories-1;floor>=1 && furnished<furnishedLimit;floor--)
                {
                    if(furnishedFloors.Contains(floor))continue;
                    if(template.Pieces.Count+bedroom.Props.Count>pieceLimit)break;
                    bool placed=false;
                    for(int x=core.MinX;x<=core.MaxX && !placed;x++)for(int z=core.MinZ;z<=core.MaxZ && !placed;z++)
                    {
                        int k=MultiLevelLayout.Key(x,z);
                        if(core.Contains(x,z)==0 || !tower.ContainsAt(floor,k) ||
                            tower.IsAccessCell(k) || ActiveDefenseManager.Reserved(template,k,floor) ||
                            manifest.Slots.Exists(s=>s.Cell==k && s.Floor==floor))continue;
                        var empty=new ProceduralStorageManager.Slot{Cell=k,Floor=floor};
                        int access=AccessSide(core,tower,empty);
                        if(access<0)continue;
                        var at=new Vector3((x-cx)*p.Spacing,floor*height,(z-cz)*p.Spacing);
                        float yaw=(access-bedroom.Palette.DoorSide)*90f;
                        foreach(var prop in bedroom.Props)
                            template.Pieces.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(prop,yaw),at));
                        manifest.DecorativeFloors.Add(floor);furnishedFloors.Add(floor);furnished++;placed=true;
                    }
                }
            }
        }
        // Density mode uses real terminal cells rather than counting containers as rooms.
        // Existing ordinary slots and empty terminal cells are both candidates.
        private static void ApplyDense(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,
            ProceduralStorageManager.Manifest manifest,RaidLootSettings settings)
        {
            if(manifest.RoomLimit==0)return;
            var allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string role in settings.ProceduralInteriorRoles.Split(','))
                if(settings.ProceduralMaxFurnishedRooms>0 || manifest.SkyScaled || manifest.GroundExpanded)allowed.Add(role.Trim());
            allowed.UnionWith(RaidSettingsManager.Get().DensityRoles());
            string[] roles=DenseRoles;
            if(core.Archetype.IsSpecializedUnderwater)
            {
                allowed=RaidSettingsManager.Get().UnderwaterRoomRoles();
                roles=core.Archetype.UnderwaterRoomOrder();
            }
            var names=new HashSet<string>(TemplateManager.List(),StringComparer.OrdinalIgnoreCase);
            var samples=new Dictionary<string,Sample>();
            foreach(string role in roles)
            {
                if(!allowed.Contains(role) || !names.Contains(Name(core.Archetype,role)))continue;
                try {samples.Add(role,Read(core.Archetype,p,role));}
                catch(InvalidOperationException ex)
                {Rocket.Core.Logging.Logger.Log("RaidableBases density room skipped: "+Name(core.Archetype,role)+" | "+ex.Message);}
            }
            manifest.ValidRoomSamples=samples.Count;
            var candidates=new List<ProceduralStorageManager.Slot>();
            for(int floor=tower.Stories-1;floor>=0;floor--)
                for(int x=core.MinX;x<=core.MaxX;x++)for(int z=core.MinZ;z<=core.MaxZ;z++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    if(core.Contains(x,z)==0 || !tower.ContainsAt(floor,k) || tower.IsAccessCell(k) ||
                        (floor==0 && k==tower.Entrance/4) || ActiveDefenseManager.Reserved(template,k,floor))continue;
                    var slot=new ProceduralStorageManager.Slot{Cell=k,Floor=floor};
                    if(AccessSide(core,tower,slot)>=0)candidates.Add(slot);
                }
            manifest.EligibleTerminalRooms=candidates.Count;
            if(samples.Count==0)return;
            var perFloor=new int[tower.Stories];
            float cx=(tower.Footprint.MinX+tower.Footprint.MaxX)/2f,cz=(tower.Footprint.MinZ+tower.Footprint.MaxZ)/2f;
            for(int round=0;round<manifest.RoomLimit && manifest.FurnishedRooms<manifest.RoomLimit;round++)
            {
                int before=manifest.FurnishedRooms;
                foreach(string role in roles)
                {
                    Sample sample;
                    if(manifest.FurnishedRooms>=manifest.RoomLimit || !samples.TryGetValue(role,out sample))continue;
                    // Spread across floors before placing a second or third room.
                    // Existing storage is preferred for equal floor occupancy.
                    var ordered=new List<ProceduralStorageManager.Slot>(candidates);
                    ordered.Sort((a,b)=>{
                        int cmp=perFloor[a.Floor].CompareTo(perFloor[b.Floor]);
                        if(cmp!=0)return cmp;
                        bool aOccupied=manifest.Slots.Exists(s=>s.Cell==a.Cell && s.Floor==a.Floor);
                        bool bOccupied=manifest.Slots.Exists(s=>s.Cell==b.Cell && s.Floor==b.Floor);
                        if(aOccupied!=bOccupied)return aOccupied?-1:1;
                        cmp=(role=="bedroom" || role=="lounge")?a.Floor.CompareTo(b.Floor):b.Floor.CompareTo(a.Floor);
                        return cmp!=0?cmp:a.Cell.CompareTo(b.Cell);
                    });
                    foreach(var cell in ordered)
                    {
                        if(perFloor[cell.Floor]>=manifest.RoomPerFloorLimit)continue;
                        if(!TryDenseRoom(template,p,core,tower,height,cx,cz,manifest,cell,role,sample))continue;
                        candidates.Remove(cell);perFloor[cell.Floor]++;manifest.FurnishedRooms++;
                        break;
                    }
                }
                if(manifest.FurnishedRooms==before)break;
            }
        }

        private static bool TryDenseRoom(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,float cx,float cz,
            ProceduralStorageManager.Manifest manifest,ProceduralStorageManager.Slot cell,string role,Sample sample)
        {
            var existing=manifest.Slots.Find(s=>s.Cell==cell.Cell && s.Floor==cell.Floor);
            if(existing!=null && (existing.Role!=null || !template.Pieces.Contains(existing.Piece)))return false;
            int access=AccessSide(core,tower,cell);
            if(access<0)return false;
            float yaw=(access-sample.Palette.DoorSide)*90f;
            var at=new Vector3((cell.Cell/ProceduralLayout.Grid-cx)*p.Spacing,cell.Floor*height,
                (cell.Cell%ProceduralLayout.Grid-cz)*p.Spacing);
            var storage=new List<BasePiece>{ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(sample.Palette.Storage,yaw),at)};
            foreach(var proto in sample.ExtraStorage)
                storage.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(proto,yaw),at));
            var props=new List<BasePiece>();
            foreach(var proto in sample.Props)
                props.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(proto,yaw),at));

            int additional=storage.Count-(existing==null?0:1);
            // Relocate ordinary storage only, preserving the last piece on each
            // occupied floor and all completed furnishings. No partial cluster.
            int needed=Math.Max(0,manifest.Slots.Count+additional-manifest.PhysicalContainerLimit);
            var donors=new List<ProceduralStorageManager.Slot>();
            var floorCounts=new int[manifest.Stories];
            foreach(var slot in manifest.Slots)floorCounts[slot.Floor]++;
            // Prefer moving nonterminal containers first so room choices remain.
            for(int pass=0;pass<2 && donors.Count<needed;pass++)
                for(int j=manifest.Slots.Count-1;j>=0 && donors.Count<needed;j--)
                {
                    var donor=manifest.Slots[j];
                    if(donor==existing || donor.Role!=null || donors.Contains(donor) ||
                        floorCounts[donor.Floor]<=1 || !template.Pieces.Contains(donor.Piece) ||
                        (pass==0 && AccessSide(core,tower,donor)>=0))continue;
                    donors.Add(donor);floorCounts[donor.Floor]--;
                }
            bool fits=donors.Count==needed && template.Pieces.Count+additional+props.Count-donors.Count<=tower.PieceLimit;
            // A dedicated decoy must not consume the last possible genuine
            // loot target, including any ordinary donors used for its cluster.
            if(role=="decoy" && !manifest.Slots.Exists(s=>s.Role!="decoy" && s!=existing && !donors.Contains(s)))fits=false;
            if(fits)
                foreach(var piece in storage)
                {
                    var position=new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                    foreach(var slot in manifest.Slots)
                    {
                        if(slot==existing || donors.Contains(slot) || slot.Piece.ItemId!=piece.ItemId)continue;
                        var other=new Vector3(slot.Piece.PositionX,slot.Piece.PositionY,slot.Piece.PositionZ);
                        if((position-other).sqrMagnitude<=.36f){fits=false;break;}
                    }
                    if(!fits)break;
                }
            if(!fits)
            {
                // Only an empty terminal room can receive a decorative-only
                // cluster; no loot containers or existing slot is overwritten.
                if(existing!=null || (role!="bedroom" && role!="lounge" && role!="workshop") ||
                    props.Count==0 || template.Pieces.Count+props.Count>tower.PieceLimit)return false;
                template.Pieces.AddRange(props);
                manifest.DecorativeFloors.Add(cell.Floor);
                manifest.DecorativeRooms.Add(role+" F"+(cell.Floor+1));
                return true;
            }

            foreach(var donor in donors)
            {template.Pieces.Remove(donor.Piece);manifest.Slots.Remove(donor);}
            if(existing!=null)
            {template.Pieces.Remove(existing.Piece);manifest.Slots.Remove(existing);}
            template.Pieces.AddRange(props);
            foreach(var piece in storage)
            {
                template.Pieces.Add(piece);
                manifest.Slots.Add(new ProceduralStorageManager.Slot{Cell=cell.Cell,Floor=cell.Floor,Role=role,Piece=piece});
            }
            return true;
        }

    }
}
