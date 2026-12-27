using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Ephemeral per-template manifest: no world state and no persisted refill path.
    internal static class ProceduralStorageManager
    {
        internal sealed class Slot
        {
            public int Cell, Floor;
            public string Role;
            public BasePiece Piece;
        }
        internal sealed class Manifest
        {
            public int Stories;
            public int EligibleFloors;
            public bool TallInteriors;
            public bool SkyScaled, DenseInteriors, GroundExpanded;
            public int FurnishedRooms, RoomPerFloorLimit, EligibleTerminalRooms, ValidRoomSamples;
            public List<string> DecorativeRooms=new List<string>();
            public int PhysicalContainerLimit, RequestedContainers, EligibleSlots, RoomLimit;
            public List<int> DecorativeFloors=new List<int>();
            public List<Slot> Slots=new List<Slot>();
        }
        private static readonly ConditionalWeakTable<BaseTemplate,Manifest> manifests =
            new ConditionalWeakTable<BaseTemplate,Manifest>();

        internal static Manifest Get(BaseTemplate template)
        {
            Manifest manifest;
            return template!=null && manifests.TryGetValue(template,out manifest)?manifest:null;
        }

        internal static Slot Find(Manifest manifest,ActiveBase active,ActiveBasePiece piece)
        {
            if(manifest==null || piece.Fingerprint==null)return null;
            var q=Quaternion.Euler(0f,active.Rotation,0f);
            Slot match=null;
            foreach(var slot in manifest.Slots)
            {
                var p=slot.Piece;
                if(p.ItemId!=piece.ItemId)continue;
                var pos=active.Origin+q*new Vector3(p.PositionX,p.PositionY,p.PositionZ);
                var actual=new Vector3(piece.Fingerprint.X,piece.Fingerprint.Y,piece.Fingerprint.Z);
                if((pos-actual).sqrMagnitude>.09f)continue;
                if(match!=null)return null; // ambiguous; never assign the wrong loot role
                match=slot;
            }
            return match;
        }

        private sealed class StorageCluster
        {
            public string Name;
            public int DoorSide;
            public readonly List<ProceduralBaseManager.Prototype> Pieces=new List<ProceduralBaseManager.Prototype>();
        }

        private static List<ProceduralBaseManager.Prototype> Variants(ProceduralBaseManager.Palette p, ProceduralArchetypes.Profile profile,List<StorageCluster> clusters)
        {
            var result=new List<ProceduralBaseManager.Prototype>{p.Storage};
            string prefix=profile.Calibration+"_storage_";
            var names=new List<string>();
            foreach(string name in TemplateManager.List())
                if(name!=null && name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))names.Add(name);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            var ids=new HashSet<ushort>{p.Storage.Piece.ItemId};
            int attempts=0;
            foreach(string name in names)
            {
                if(++attempts>8)break;
                try
                {
                    var extra=new List<ProceduralBaseManager.Prototype>();
                    var v=ProceduralBaseManager.ReadCalibration(profile,false,name,null,extra,true);
                    if(Mathf.Abs(p.Spacing-v.Spacing)>.05f || Mathf.Abs(p.Roof.Offset.y-v.Roof.Offset.y)>.15f || p.Floor.Piece.ItemId!=v.Floor.Piece.ItemId ||
                        p.Roof.Piece.ItemId!=v.Roof.Piece.ItemId || p.Walls[0].Piece.ItemId!=v.Walls[0].Piece.ItemId ||
                        p.Doorway.Piece.ItemId!=v.Doorway.Piece.ItemId || p.Door.Piece.ItemId!=v.Door.Piece.ItemId ||
                        p.HasPillars!=v.HasPillars || (p.HasPillars && p.Pillars[0].Piece.ItemId!=v.Pillars[0].Piece.ItemId))
                        throw new InvalidOperationException("Storage sample must match the ordinary room except its storage.");
                    if(extra.Count>0)
                    {
                        var cluster=new StorageCluster{Name=name,DoorSide=v.DoorSide};
                        cluster.Pieces.Add(v.Storage);cluster.Pieces.AddRange(extra);
                        clusters.Add(cluster);
                    }
                    else if(ids.Add(v.Storage.Piece.ItemId))
                        result.Add(ProceduralBaseManager.Rotate(v.Storage,(p.DoorSide-v.DoorSide)*90f));
                }
                catch(InvalidOperationException ex)
                { Rocket.Core.Logging.Logger.Log("RaidableBases storage sample skipped: "+name+" | "+ex.Message); }
            }
            return result;
        }

        internal static void Add(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core, MultiLevelLayout tower, float height=0)
        {
            int stories=tower==null?1:tower.Stories;
            var footprint=tower==null?core:tower.Footprint;
            int entrance=tower==null?core.DoorX*ProceduralLayout.Grid+core.DoorZ:tower.Entrance/4;
            float cx=(footprint.MinX+footprint.MaxX)/2f, cz=(footprint.MinZ+footprint.MaxZ)/2f;
            var settings=RaidLootSettingsManager.Get();
            bool blacksite=core.Archetype.IsBlacksite;
            if(blacksite && !settings.AdvancedProceduralStorage)
                throw new InvalidOperationException("Blacksite requires advanced procedural storage.");
            if(!settings.AdvancedProceduralStorage)
            {
                foreach(int k in tower==null?core.LootCells:tower.Loot)
                    if((tower==null || (tower.ContainsAt(stories-1,k) && !tower.IsAccessCell(k))) && !ActiveDefenseManager.Reserved(template,k,stories-1)) template.Pieces.Add(ProceduralBaseManager.Copy(p.Storage,At(k,stories-1,height,p.Spacing,cx,cz)));
                return;
            }

            var raidSettings=RaidSettingsManager.Get();
            bool skyScaled=tower!=null && core.Archetype.IsSkybase && raidSettings.SkybaseScaledStorage;
            bool groundExpanded=raidSettings.GroundRoomExpansionApplies(core,tower);
            bool dense=tower!=null && (raidSettings.InteriorDensityEnabled || groundExpanded) && (!core.Archetype.IsSkybase || skyScaled);
            bool specialized=tower!=null && core.Archetype.IsSpecializedUnderwater;
            if(specialized)dense=true;
            bool tall=tower!=null && (tower.TallInteriorLimit>0 || skyScaled || dense);
            var manifest=new Manifest{Stories=stories,TallInteriors=tall,SkyScaled=skyScaled,
                RoomLimit=skyScaled?raidSettings.SkybaseMaxFurnishedRooms:0,DenseInteriors=dense,GroundExpanded=groundExpanded,RoomPerFloorLimit=raidSettings.DensityMaxRoomsPerFloor};
            var random=new System.Random(core.Seed ^ 0x589E53);
            var cells=new List<int>();
            for(int x=core.MinX;x<=core.MaxX;x++)for(int z=core.MinZ;z<=core.MaxZ;z++)
            {
                int k=x*ProceduralLayout.Grid+z;
                if(core.Contains(x,z)!=0 && (tower==null || !tower.IsAccessCell(k)))cells.Add(k);
            }
            // One freestanding container per core cell per story. Never occupy
            // ladder shaft or honeycomb rooms. Prefer cells away from entrance.
            var candidates=new List<Slot>();
            var byFloor=new List<List<Slot>>();
            for(int floor=stories-1;floor>=0;floor--)
            {
                var shuffled=new List<int>(cells);
                if(tower!=null)shuffled.RemoveAll(k=>!tower.ContainsAt(floor,k));
                shuffled.RemoveAll(k=>ActiveDefenseManager.Reserved(template,k,floor));
                if(dense)shuffled.RemoveAll(k=>!HasSolidSide(tower,k,floor));
                for(int i=shuffled.Count-1;i>0;i--)
                {int j=random.Next(i+1),tmp=shuffled[i];shuffled[i]=shuffled[j];shuffled[j]=tmp;}
                // Leave the entrance clear when a different core room is possible.
                // A one-cell closed-roof smoke test still gets its original storage.
                if(dense && floor==0 && core.Count>1)shuffled.Remove(entrance);
                else if(skyScaled && floor==0 && core.Count>1)shuffled.Remove(entrance);
                else if(floor==0 && shuffled.Count>1 && shuffled.Remove(entrance))shuffled.Add(entrance);
                // Stable partition: furniture-ready terminal rooms get first
                // choice without changing seeded ordering within each group.
                if(dense || skyScaled || (tall && settings.ProceduralMaxFurnishedRooms>0))
                {
                    var terminal=shuffled.FindAll(k=>ProceduralInteriorManager.AccessSide(core,tower,new Slot{Cell=k,Floor=floor})>=0);
                    var other=shuffled.FindAll(k=>!terminal.Contains(k));
                    terminal.AddRange(other);shuffled=terminal;
                }
                var slots=new List<Slot>();
                foreach(int cell in shuffled)slots.Add(new Slot{Cell=cell,Floor=floor});
                byFloor.Add(slots);
            }
            for(int i=0;i<cells.Count;i++)foreach(var slots in byFloor)
                if(i<slots.Count)candidates.Add(slots[i]);
            int min,max;settings.ContainerRange(core.Archetype,out min,out max);
            int count;
            if(dense || skyScaled)
            {
                if(specialized)
                {
                    min=raidSettings.UnderwaterSpecializedStorageMinPerFloor*stories;
                    max=raidSettings.UnderwaterSpecializedStorageMaxPerFloor*stories;
                    manifest.RoomLimit=raidSettings.UnderwaterSpecializedMaxFurnishedRooms;
                    manifest.RoomPerFloorLimit=raidSettings.UnderwaterSpecializedMaxRoomsPerFloor;
                }
                else if(dense)manifest.RoomLimit=raidSettings.DensityRange(candidates.Count,out min,out max);
                else raidSettings.SkyStorageRange(stories,out min,out max);
                if(groundExpanded)
                {
                    manifest.RoomLimit=raidSettings.GroundRoomLimit(candidates.Count);
                    manifest.RoomPerFloorLimit=raidSettings.GroundMaxRoomsPerFloor;
                }
                manifest.RequestedContainers=random.Next(min,max+1);
                manifest.EligibleSlots=candidates.Count;
                int remaining=Math.Max(0,tower.PieceLimit-template.Pieces.Count);
                // Ordinary cells are not the physical container ceiling:
                // a calibrated terminal room may hold multiple containers.
                manifest.PhysicalContainerLimit=Math.Min(max,remaining);
                count=Math.Min(candidates.Count,Math.Min(manifest.PhysicalContainerLimit,manifest.RequestedContainers));
            }
            else
            {
                if(candidates.Count==0){manifests.Add(template,manifest);return;}
                count=Math.Min(Math.Min(blacksite?settings.BlacksiteMaxContainersPerBase:settings.MaxContainersPerBase,candidates.Count),random.Next(min,max+1));
            }
            if(tall)
            {
                var first=new List<Slot>();
                foreach(var slots in byFloor)if(slots.Count>0)first.Add(slots[0]);
                manifest.EligibleFloors=first.Count;
                // Use spare configured capacity to cover eligible levels;
                // never raise either container cap or the loot-item budget.
                int cap=dense?Math.Min(manifest.PhysicalContainerLimit,candidates.Count):skyScaled?Math.Min(manifest.PhysicalContainerLimit,candidates.Count):blacksite?Math.Min(Math.Min(settings.BlacksiteMaxContainersPerBase,max),candidates.Count):Math.Min(Math.Min(settings.MaxContainersPerBase,max),candidates.Count);
                int remaining=Math.Max(0,tower.PieceLimit-template.Pieces.Count);
                if(count>remaining)throw new InvalidOperationException("Tall tower has insufficient piece budget for its rolled storage; reduce defenses or increase TowerPieceLimit.");
                count=Math.Min(remaining,Math.Max(count,Math.Min(cap,first.Count)));
                if(count<first.Count && count>0)
                {
                    // Spread a scarce allocation across the full height,
                    // rather than filling only consecutive upper floors.
                    var spaced=new List<Slot>();
                    for(int i=0;i<count;i++)
                        spaced.Add(first[count==1?0:i*(first.Count-1)/(count-1)]);
                    candidates.RemoveAll(s=>spaced.Contains(s));
                    spaced.AddRange(candidates);candidates=spaced;
                }
            }
            // Round-robin over levels, beginning at top; ensure variety before
            // filling additional cells on the same floor.
            Slot vault=null;
            if(blacksite)
            {
                if(tower==null || count<1 || template.Pieces.Count>=tower.PieceLimit)
                    throw new InvalidOperationException("Blacksite vault has no storage/piece budget.");
                int best=-1;
                foreach(var choice in candidates)
                {
                    if(choice.Floor!=1 || choice.Cell!=tower.BlacksiteVaultCell || tower.IsAccessCell(choice.Cell) || tower.Buffers.Contains(choice.Cell))continue;
                    int access=ProceduralInteriorManager.AccessSide(core,tower,choice);
                    if(access<0 || !tower.HasDoorAt(choice.Floor,MultiLevelLayout.Shared(choice.Cell,access)))continue;
                    int shaft=tower.Shaft/4;
                    int distance=Math.Abs(choice.Cell/ProceduralLayout.Grid-shaft/ProceduralLayout.Grid)+
                        Math.Abs(choice.Cell%ProceduralLayout.Grid-shaft%ProceduralLayout.Grid);
                    if(distance>best){vault=choice;best=distance;}
                }
                if(vault==null)throw new InvalidOperationException("Blacksite seed has no isolated locked central middle-floor vault; try another seed.");
                candidates.Remove(vault);candidates.Insert(0,vault);
            }
            if((dense || skyScaled) && count==0){manifests.Add(template,manifest);return;}
            var clusters=new List<StorageCluster>();
            var prototypes=Variants(p,core.Archetype,clusters);
            int variantStart=random.Next(prototypes.Count);
            for(int i=0;i<count;i++)
            {
                var slot=candidates[i];
                var proto=prototypes[(variantStart+i)%prototypes.Count];
                if(slot==vault)
                {
                    int access=ProceduralInteriorManager.AccessSide(core,tower,slot);
                    proto=ProceduralBaseManager.Rotate(p.Storage,(access-p.DoorSide)*90f);
                    slot.Role=BlacksiteManager.RoomRole;
                }
                else proto=Orient(proto,core,tower,slot);
                slot.Piece=ProceduralBaseManager.Copy(proto,At(slot.Cell,slot.Floor,height,p.Spacing,cx,cz));
                template.Pieces.Add(slot.Piece);manifest.Slots.Add(slot);
            }
            ProceduralInteriorManager.Apply(template,p,core,tower,height,manifest,settings);
            // Dedicated storage uses any remaining ordinary terminal room,
            // after armories, treasure and bedroom roles have first choice.
            int physicalLimit=(dense || skyScaled)?manifest.PhysicalContainerLimit:Math.Min(blacksite?settings.BlacksiteMaxContainersPerBase:settings.MaxContainersPerBase,max);
            ApplyClusters(template,p,core,tower,height,cx,cz,manifest,clusters,physicalLimit,entrance);
            manifests.Add(template,manifest);
        }

        private static void ApplyClusters(BaseTemplate template,ProceduralBaseManager.Palette p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,float height,float cx,float cz,Manifest manifest,
            List<StorageCluster> clusters,int physicalLimit,int entrance)
        {
            if(clusters.Count==0 || physicalLimit<2)return;
            int pieceLimit=tower==null?200:tower.PieceLimit;
            var random=new System.Random(core.Seed ^ 0x6A4F13);
            int start=random.Next(clusters.Count);
            var candidates=new List<Slot>(manifest.Slots);
            foreach(var slot in candidates)
            {
                if(slot.Role!=null || !manifest.Slots.Contains(slot) || !template.Pieces.Contains(slot.Piece) ||
                    (slot.Floor==0 && slot.Cell==entrance) || ActiveDefenseManager.Reserved(template,slot.Cell,slot.Floor))
                    continue;
                int access=ProceduralInteriorManager.AccessSide(core,tower,slot);
                if(access<0)continue; // only matches calibrated three-solid-wall room
                for(int i=0;i<clusters.Count;i++)
                {
                    var cluster=clusters[(start+i)%clusters.Count];
                    int extra=cluster.Pieces.Count-1;
                    int need=Math.Max(0,manifest.Slots.Count+extra-physicalLimit);
                    var donors=new List<Slot>();
                    var floorCounts=new int[manifest.Stories];
                    foreach(var s in manifest.Slots)floorCounts[s.Floor]++;
                    for(int j=manifest.Slots.Count-1;j>=0 && donors.Count<need;j--)
                    {
                        var donor=manifest.Slots[j];
                        if(donor!=slot && donor.Role==null && floorCounts[donor.Floor]>1 && template.Pieces.Contains(donor.Piece))
                        {donors.Add(donor);floorCounts[donor.Floor]--;}
                    }
                    if(donors.Count!=need || template.Pieces.Count+extra-donors.Count>pieceLimit)continue;
                    // Construct every replacement before mutating the manifest.
                    // Rotate the measured arrangement as a single rigid cluster.
                    float yaw=(access-cluster.DoorSide)*90f;
                    var at=At(slot.Cell,slot.Floor,height,p.Spacing,cx,cz);
                    var placed=new List<BasePiece>();
                    foreach(var proto in cluster.Pieces)
                        placed.Add(ProceduralBaseManager.Copy(ProceduralBaseManager.Rotate(proto,yaw),at));
                    bool ambiguous=false;
                    foreach(var piece in placed)
                    {
                        var position=new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                        foreach(var existing in manifest.Slots)
                        {
                            if(existing==slot || donors.Contains(existing) || existing.Piece.ItemId!=piece.ItemId)continue;
                            var otherPosition=new Vector3(existing.Piece.PositionX,existing.Piece.PositionY,existing.Piece.PositionZ);
                            if((position-otherPosition).sqrMagnitude<=.36f){ambiguous=true;break;}
                        }
                        if(ambiguous)break;
                    }
                    if(ambiguous)continue;
                    foreach(var donor in donors)
                    {template.Pieces.Remove(donor.Piece);manifest.Slots.Remove(donor);}
                    int index=template.Pieces.IndexOf(slot.Piece);
                    template.Pieces[index]=placed[0];slot.Piece=placed[0];slot.Role="storage";
                    for(int j=1;j<placed.Count;j++)
                    {
                        template.Pieces.Add(placed[j]);
                        manifest.Slots.Add(new Slot{Cell=slot.Cell,Floor=slot.Floor,Role="storage",Piece=placed[j]});
                    }
                    start=(start+i+1)%clusters.Count;
                    break;
                }
            }
        }

        // A four-way open cell is a junction, not a storage location.
        // Ordinary dense storage still needs manual collider/door clearance checks.
        private static bool HasSolidSide(MultiLevelLayout tower,int cell,int floor)
        {
            for(int side=0;side<4;side++)
            {
                int edge=MultiLevelLayout.Edge(cell,side);
                if(!tower.ContainsAt(floor,MultiLevelLayout.Adj(cell,side)))
                {
                    if(floor!=0 || edge!=tower.Entrance)return true;
                }
                else if(tower.HasWallAt(floor,MultiLevelLayout.Shared(cell,side)) &&
                    !tower.HasDoorAt(floor,MultiLevelLayout.Shared(cell,side)))return true;
            }
            return false;
        }

        private static Vector3 At(int k,int floor,float height,float spacing,float cx,float cz)
        {
            return new Vector3((k/ProceduralLayout.Grid-cx)*spacing,floor*height,(k%ProceduralLayout.Grid-cz)*spacing);
        }

        private static ProceduralBaseManager.Prototype Orient(ProceduralBaseManager.Prototype p,
            ProceduralLayout.Plan core,MultiLevelLayout tower,Slot slot)
        {
            // Prefer the sampled storage orientation facing away from open edges
            // and doorways. This is a pivot heuristic, not collider validation.
            float best=float.NegativeInfinity;
            var chosen=p;
            for(int r=0;r<4;r++)
            {
                var candidate=ProceduralBaseManager.Rotate(p,r*90);
                float score=0;
                for(int s=0;s<4;s++)
                {
                    int e=MultiLevelLayout.Edge(slot.Cell,s),n=MultiLevelLayout.Adj(slot.Cell,s);
                    bool outer=tower==null?core.Contains(n/ProceduralLayout.Grid,n%ProceduralLayout.Grid)==0:!tower.ContainsAt(slot.Floor,n);
                    bool open=outer ? slot.Floor==0 && e==(tower==null?MultiLevelLayout.Edge(core.DoorX*ProceduralLayout.Grid+core.DoorZ,core.DoorSide):tower.Entrance)
                        : tower==null || !tower.HasWallAt(slot.Floor,MultiLevelLayout.Shared(slot.Cell,s));
                    if(open)score-=Mathf.Max(0,candidate.Offset.x*ProceduralLayout.Dx[s]+candidate.Offset.z*ProceduralLayout.Dz[s]);
                }
                if(score>best){best=score;chosen=candidate;}
            }
            return chosen;
        }

        internal static string Check(ProceduralArchetypes.Profile profile)
        {
            var p=ProceduralBaseManager.ReadCalibration(profile);
            var clusters=new List<StorageCluster>();
            var variants=Variants(p,profile,clusters);
            var unique=new HashSet<ushort>();
            var ids=new List<string>();
            foreach(var v in variants)if(unique.Add(v.Piece.ItemId))ids.Add(v.Piece.ItemId.ToString());
            var details=new List<string>();
            foreach(var cluster in clusters)
            {
                foreach(var v in cluster.Pieces)if(unique.Add(v.Piece.ItemId))ids.Add(v.Piece.ItemId.ToString());
                details.Add(cluster.Name.Substring((profile.Calibration+"_storage_").Length)+":"+cluster.Pieces.Count);
            }
            return profile.Id+" storage types: "+ids.Count+" | Item IDs: "+string.Join(", ",ids.ToArray())+
                " | Clusters: "+clusters.Count+(details.Count==0?"":" ("+string.Join(", ",details.ToArray())+")")+
                " | See console for rejected samples.";
        }

        internal static string Describe(BaseTemplate template)
        {
            var m=Get(template);
            if(m==null)return "Legacy storage placement.";
            var ids=new HashSet<ushort>();
            int[] floors=new int[m.Stories];
            foreach(var s in m.Slots){ids.Add(s.Piece.ItemId);floors[s.Floor]++;}
            var counts=new List<string>();for(int i=0;i<floors.Length;i++)counts.Add("F"+(i+1)+":"+floors[i]);
            var roles=new List<string>();
            var seenRooms=new HashSet<string>();
            foreach(var slot in m.Slots)
                if(slot.Role!=null && seenRooms.Add(slot.Role+":"+slot.Floor+":"+slot.Cell))
                    roles.Add(slot.Role+" F"+(slot.Floor+1));
            string coverage="";
            if(m.TallInteriors)
            {
                int occupied=0;foreach(int n in floors)if(n>0)occupied++;
                var decor=new List<string>();foreach(int f in m.DecorativeFloors)decor.Add("F"+(f+1));
                coverage=" | Storage floors "+occupied+"/"+m.EligibleFloors+" | Decor-only: "+(decor.Count==0?"none":string.Join(",",decor.ToArray()));
            }
            bool blacksite=m.Slots.Exists(s=>s.Role==BlacksiteManager.RoomRole);
            if(blacksite)coverage+=" | Blacksite loot target cap "+RaidLootSettingsManager.Get().BlacksiteMaxContainersPerBase;
            if(m.GroundExpanded)coverage+=" | Ground room expansion on | Per-floor room cap "+m.RoomPerFloorLimit+
                " | Eligible terminal rooms "+m.EligibleTerminalRooms+" | Valid room samples "+m.ValidRoomSamples;
            if(m.DenseInteriors)
                coverage+=" | Density storage requested "+m.RequestedContainers+" | Physical cap "+m.PhysicalContainerLimit+" | Eligible slots "+m.EligibleSlots+
                    " | Furnished "+m.FurnishedRooms+"/"+m.RoomLimit+" | Decor-only rooms: "+(m.DecorativeRooms.Count==0?"none":string.Join(",",m.DecorativeRooms.ToArray()))+
                    (blacksite?"":" | Loot target cap "+RaidLootSettingsManager.Get().MaxContainersPerBase);
            else if(m.SkyScaled)
                coverage+=" | Sky storage requested "+m.RequestedContainers+" | Physical cap "+m.PhysicalContainerLimit+
                    " | Eligible slots "+m.EligibleSlots+" | Loot target cap "+RaidLootSettingsManager.Get().MaxContainersPerBase;
            return "Storage: "+m.Slots.Count+" | Types: "+ids.Count+" | "+string.Join(", ",counts.ToArray())+" | Rooms: "+(roles.Count==0?"none":string.Join(", ",roles.ToArray()))+coverage;
        }
    }
}
