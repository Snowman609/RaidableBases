using System;
using System.Reflection;
using System.Collections.Generic;
using SDG.Unturned;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    internal static class BlacksiteManager
    {
        internal const ushort WeaponId=1441;
        internal const ushort AmmoId=1443; // Shadowstalker Mk. II Drum
        internal const int SpareDrumCount=5;
        internal const int RewardItemCount=1+SpareDrumCount;
        internal const string EliteTableName="blacksite-elite";
        internal static RaidLootTable EliteTable(RaidLootSettings settings)
        {
            var table=OrdinaryTable(settings.FindTable(EliteTableName) ?? RaidLootSettings.Defaults().FindTable(EliteTableName));
            if(!table.Entries.Exists(e=>e.ChancePercent>0))
                throw new InvalidOperationException("Blacksite elite pool has no eligible entries.");
            return table;
        }
        internal const string RoomRole="blacksite-vault";
        internal static bool ReservedItem(ushort id){return id==WeaponId || id==AmmoId;}
        internal static RaidLootTable ExclusiveTable()
        {
            return new RaidLootTable{Name="blacksite-exclusive",MaxItemsPerContainer=RewardItemCount,
                Entries=new System.Collections.Generic.List<RaidLootEntry>{new RaidLootEntry(WeaponId,100,1,1),new RaidLootEntry(AmmoId,100,SpareDrumCount,SpareDrumCount)}};
        }
        internal static RaidLootTable OrdinaryTable(RaidLootTable source)
        {
            if(!source.Entries.Exists(e=>ReservedItem(e.ItemId)))return source;
            return new RaidLootTable{Name=source.Name,MaxItemsPerContainer=source.MaxItemsPerContainer,
                Entries=source.Entries.FindAll(e=>!ReservedItem(e.ItemId))};
        }
        internal static void RequireLoot(bool automatic)
        {
            var settings=RaidLootSettingsManager.Get();
            if(!settings.Enabled || !settings.AdvancedProceduralStorage ||
                (automatic?!settings.ApplyToAutomaticEvents:!settings.ApplyToManualSpawns))
                throw new InvalidOperationException("Blacksite needs enabled loot, advanced procedural storage and the relevant spawn loot switch.");
            if(settings.BlacksiteMaxItemsPerBase<RewardItemCount)
                throw new InvalidOperationException("Blacksite needs BlacksiteMaxItemsPerBase of at least 6 for its weapon and five spare drums.");
            foreach(var entry in EliteTable(settings).Entries)
                if(!(Assets.find(EAssetType.ITEM,entry.ItemId) is ItemAsset))
                    throw new InvalidOperationException("Unknown Blacksite loot item ID "+entry.ItemId);
        }
        internal static void ValidateLayout(MultiLevelLayout layout)
        {
            if(layout.Core.Count!=9 || layout.BlacksiteVaultCell<0 || layout.Stories!=3 ||
                layout.Buffers.Count<2 || layout.ExtraDoors<6 || layout.Setback!=0 ||
                layout.TriangleCount!=0 || layout.RampartCount!=0 || layout.Rooftop)
                throw new InvalidOperationException("Blacksite requires 9 cells, exactly 3 stories, 2-4 square honeycomb, 6 internal doors and no setbacks/triangles/ramparts.");
        }
        internal static void ValidatePalette(ProceduralBaseManager.Palette p)
        {
            if(!p.HasPillars || p.Floor.Piece.ItemId!=369 || p.Roof.Piece.ItemId!=373 ||
                p.Walls[0].Piece.ItemId!=371 || p.Doorway.Piece.ItemId!=370 || p.Pillars[0].Piece.ItemId!=374 ||
                !MultiLevelBaseManager.IsLockedDoor(p.Door) || (p.Door.Piece.ItemId!=378 && p.Door.Piece.ItemId!=286) ||
                p.Storage.Piece.ItemId!=328)
                throw new InvalidOperationException("Blacksite calibration requires vanilla metal shell (369/370/371/373/374), locked metal/vault door and locker 328.");
            var weapon=Assets.find(EAssetType.ITEM,WeaponId) as ItemGunAsset;
            var ammo=Assets.find(EAssetType.ITEM,AmmoId) as ItemMagazineAsset;
            var locker=Assets.find(EAssetType.ITEM,p.Storage.Piece.ItemId) as ItemStorageAsset;
            if(weapon==null || ammo==null || locker==null || weapon.size_x<=0 || weapon.size_y<=0 || ammo.size_x<=0 || ammo.size_y<=0)
                throw new InvalidOperationException("Blacksite exclusive gun, drum or locker asset unavailable.");
            int w=Dimension(locker,"storage_x"),h=Dimension(locker,"storage_y");
            if(w<=0 || h<=0 || !FitsRewardBundle(w,h,weapon.size_x,weapon.size_y,ammo.size_x,ammo.size_y))
                throw new InvalidOperationException("Blacksite locker capacity could not be verified for Shadowstalker Mk. II and five spare drums; check native asset dimensions.");
            if(new Item(AmmoId,EItemOrigin.ADMIN).amount==0)
                throw new InvalidOperationException("Blacksite native ammunition item is empty.");
        }
        // Bounded geometric preflight: one gun and five identical magazines.
        // Native insertion is authoritative; a proven packing is not a
        // guarantee that the engine's first-fit ordering finds that packing.
        private struct Placement
        {
            public ulong Mask;
            public int Y,H;
        }
        private static List<Placement> Placements(int w,int h,int rw,int rh)
        {
            var result=new List<Placement>();
            for(int turn=0;turn<(rw==rh?1:2);turn++)
            {
                int xSize=turn==0?rw:rh,ySize=turn==0?rh:rw;
                if(xSize>w || ySize>h)continue;
                ulong strip=xSize==64?ulong.MaxValue:(1UL<<xSize)-1UL;
                for(int y=0;y<=h-ySize;y++)for(int x=0;x<=w-xSize;x++)
                    result.Add(new Placement{Mask=strip<<x,Y=y,H=ySize});
            }
            return result;
        }
        private static bool Clear(ulong[] rows,Placement p)
        {
            for(int y=p.Y;y<p.Y+p.H;y++)if((rows[y]&p.Mask)!=0)return false;
            return true;
        }
        private static void Toggle(ulong[] rows,Placement p)
        {
            for(int y=p.Y;y<p.Y+p.H;y++)rows[y]^=p.Mask;
        }
        private static bool PackDrums(ulong[] rows,List<Placement> options,int start,int left,ref int work)
        {
            if(left==0)return true;
            for(int i=start;i<=options.Count-left && work>0;i++)
            {
                work--;
                var p=options[i];
                if(!Clear(rows,p))continue;
                Toggle(rows,p);
                bool packed=PackDrums(rows,options,i+1,left-1,ref work);
                Toggle(rows,p);
                if(packed)return true;
            }
            return false;
        }
        internal static bool FitsRewardBundle(int w,int h,int gunW,int gunH,int ammoW,int ammoH)
        {
            if(w<=0 || h<=0 || w>64 || h>64 || gunW<=0 || gunH<=0 || ammoW<=0 || ammoH<=0 ||
                gunW>64 || gunH>64 || ammoW>64 || ammoH>64 ||
                (long)gunW*gunH+(long)SpareDrumCount*ammoW*ammoH>(long)w*h)return false;
            var drums=Placements(w,h,ammoW,ammoH);
            if(drums.Count<SpareDrumCount)return false;
            var rows=new ulong[h];
            int work=200000;
            foreach(var gun in Placements(w,h,gunW,gunH))
            {
                if(work<=0)break;
                Toggle(rows,gun);
                bool packed=PackDrums(rows,drums,0,SpareDrumCount,ref work);
                Toggle(rows,gun);
                if(packed)return true;
            }
            return false;
        }
        private static int Dimension(ItemStorageAsset asset,string name)
        {
            try
            {
                var flags=BindingFlags.Public|BindingFlags.Instance|BindingFlags.IgnoreCase;
                var prop=asset.GetType().GetProperty(name,flags);
                if(prop!=null && prop.GetIndexParameters().Length==0)return Convert.ToInt32(prop.GetValue(asset,null));
                var field=asset.GetType().GetField(name,flags);
                return field==null?0:Convert.ToInt32(field.GetValue(asset));
            }
            catch(Exception){return 0;}
        }
    }
}
