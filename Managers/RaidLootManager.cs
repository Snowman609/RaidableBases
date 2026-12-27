using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Called on Unity's main thread, only from successful fresh-spawn paths.
    internal static class RaidLootManager
    {
        private sealed class Target
        {
            public ActiveBasePiece Piece;
            public InteractableStorage Storage;
            public ProceduralStorageManager.Slot Slot;
            public RaidLootTable Table;
            public bool Decoy, RifleRack, MixLocked, Minimum, QuantityBalanced, SpecialReward;
            public int Desired, Planned, FillBand, ItemCap, QuantityMinimum, UniversalMinimum;
            public PackingGrid Packing;
        }

        // Read-only probability preview; never rolls a loot tier, changes
        // loot statistics, or mutates existing bases.
        internal static List<string> DescribeWeights(string template)
        {
            var settings=RaidLootSettingsManager.Get();
            if(ProceduralArchetypes.IsBlacksiteName(template) || string.Equals(template,"blacksite",StringComparison.OrdinalIgnoreCase))
            {
                var dedicated=BlacksiteManager.EliteTable(settings);
                return new List<string>{
                    template+" | Loot "+(settings.Enabled?"enabled":"disabled")+" | Dedicated Blacksite-only tier: "+dedicated.Name+" (100%)",
                    "Pool entries: "+dedicated.Entries.Count+" | Cap/container: "+dedicated.MaxItemsPerContainer+" | Cap/base: "+settings.BlacksiteMaxItemsPerBase+" | Containers: "+settings.BlacksiteMaxContainersPerBase,
                    "Manual: "+(settings.ApplyToManualSpawns?"on":"off")+" | Automatic: "+(settings.ApplyToAutomaticEvents?"on":"off"),
                    "Ordinary lockers: full targets, no decoys or lower-tier mixing; racks gun-only | native fit and diversity apply",
                    "Exclusive vault: Shadowstalker Mk. II (1441) + five loaded spare drums (1443), reserved before ordinary loot."
                };
            }
            string source;
            var pool=settings.LootOptions(template,out source);
            int total=0;
            foreach(var option in pool)total+=option.Weight;
            var rows=new List<string>();
            rows.Add(template+" | Loot "+(settings.Enabled?"enabled":"disabled")+
                " | "+source+" | Cap/base: "+settings.MaxItemsPerBase);
            rows.Add("Manual: "+(settings.ApplyToManualSpawns?"on":"off")+
                " | Automatic: "+(settings.ApplyToAutomaticEvents?"on":"off"));
            if(settings.MixedContainerLootEnabled)
                rows.Add("Mixed tiers E/M/H/Elite "+settings.MixedLootEasyWeight+"/"+settings.MixedLootMediumWeight+
                    "/"+settings.MixedLootHardWeight+"/"+settings.MixedLootEliteWeight+" | ceiling by container, one reward retained");
            if(settings.SpecialRaidRewardsEnabled)rows.Add("Special raid caps: sky "+settings.SkybaseLootBudgetPercent+
                "%, underwater "+settings.UnderwaterLootBudgetPercent+"%, fortress "+settings.UnderwaterFortressLootBudgetPercent+"% | max 2000 / base, 60 / ordinary container");
            rows.Add("Rifle racks: gun-only | Cap/rack: "+settings.RifleRackMaxItems);
            rows.Add("Minimum fill: racks "+(settings.GuaranteeRifleRackGun?"on":"off")+
                " | Ordinary "+(settings.GuaranteeNonDecoyLoot?"on":"off")+" | Rack priority "+(settings.PrioritizeRifleRacks?"on":"off"));
            rows.Add("Random decoys: procedural "+settings.ProceduralDecoyChancePercent+"% | Saved "+settings.SavedContainerDecoyChancePercent+
                "% | Racks "+(settings.RifleRackRandomDecoyEnabled?"allowed":"protected")+" | Fallback attempts "+settings.LootFallbackMaxAttempts);
            if(settings.VariableContainerLootEnabled)
                rows.Add("Variable fill: sparse "+settings.SparseLootWeight+" ("+settings.SparseLootMinPercent+"-"+settings.SparseLootMaxPercent+
                    "%), half "+settings.HalfLootWeight+" ("+settings.HalfLootMinPercent+"-"+settings.HalfLootMaxPercent+
                    "%), full "+settings.FullLootWeight+" ("+settings.FullLootMinPercent+"-"+settings.FullLootMaxPercent+"%) | relative weights");
            if(settings.LootQuantityBalancingEnabled)
                rows.Add("Quantity minimum E/M/H/Elite "+settings.EasyLootMinimumItems+"/"+settings.MediumLootMinimumItems+
                    "/"+settings.HardLootMinimumItems+"/"+settings.EliteLootMinimumItems+" | Extra passes "+settings.LootExtraRollPasses+
                    " | Partial fallback "+(settings.LootPartialFallbackEnabled?"on":"off")+" | Top-up chance floor "+settings.LootTopUpMinChancePercent+"%");
            rows.Add("Universal ordinary minimum: "+settings.MinimumItemsPerContainer+" | Low-chance fallback "+(settings.MinimumItemsAllowLowChanceFallback?"on":"off")+" | respects budget, capacity, decoys and table caps");
            rows.Add("Base diversity: "+(settings.LootDiversityEnabled?"on":"off")+
                " | Repeat common/gun/rare "+settings.LootRepeatCommonPercent+"/"+settings.LootRepeatWeaponPercent+"/"+settings.LootRepeatRarePercent+
                "% | Rare chance threshold "+settings.LootRareChanceThreshold+"% | Elite-only ID cap "+settings.LootEliteOnlyItemCap);
            rows.Add("Capacity-aware packing "+(settings.LootCapacityAwareEnabled?"on":"off")+
                " | Physical target clamp "+(settings.LootCapacityClampTargets?"on":"off"));
            rows.Add("Item quality: "+(settings.RandomizeItemQuality?"randomized":"native ADMIN")+
                " | Global "+settings.MinimumItemQuality+"-"+settings.MaximumItemQuality+"% | Full bonus "+settings.FullQualityChancePercent+"%");
            if(settings.RandomizeItemQuality)
            {
                foreach(string name in StandardTiers)
                {
                    int lo,hi;settings.TierQualityRange(name,out lo,out hi);
                    rows.Add("Quality "+name+": "+lo+"-"+hi+"%");
                }
                foreach(var rule in settings.ItemQualityCategoryRules)
                    rows.Add("Quality "+rule.Category+" override: "+rule.MinimumItemQuality+"-"+rule.MaximumItemQuality+"%");
            }
            foreach(var option in pool)
            {
                var table=settings.FindTable(option.Table);
                double chance=total>0?option.Weight*100.0/total:0.0;
                rows.Add(option.Table+" | Weight "+option.Weight+" | "+
                    chance.ToString("0.00",CultureInfo.InvariantCulture)+"% | Cap/container: "+table.MaxItemsPerContainer+" | Pool entries: "+table.Entries.Count);
            }
            return rows;
        }

        // Native categories, not item IDs/name heuristics. Some items do not
        // display quality even if their underlying Item has a quality byte.
        private static string QualityCategory(ItemAsset asset)
        {
            switch(asset.type.ToString().ToLowerInvariant())
            {
                case "gun":case "melee":return "weapon";
                case "food":case "water":return "food";
                case "hat":case "pants":case "shirt":case "mask":case "backpack":
                case "vest":case "glasses":return "clothing";
                case "tool":case "fuel":case "fisher":case "refill":return "tool";
                case "medical":return "medical";
                case "supply":return "material";
                case "sight":case "tactical":case "grip":case "barrel":case "optic":return "attachment";
                case "magazine":return "ammo";
                default:return "other";
            }
        }

        // Separate RNG from native/loot selection rolls so quality does not
        // alter which entries are picked. Preserve the ADMIN amount and state
        // (including default weapon attachments/ammo) and change quality only.
        private sealed class QualityRoller
        {
            private readonly RaidLootSettings settings;
            private readonly System.Random random;
            private readonly Dictionary<ushort,string> categories;
            private int count,pristine,min=100,max=0,sum;
            internal QualityRoller(RaidLootSettings settings,Dictionary<ushort,string> categories,int raidId)
            {
                this.settings=settings;this.categories=categories;
                random=new System.Random(unchecked(Environment.TickCount*397 ^ raidId));
            }
            internal Item Create(RaidLootEntry entry,RaidLootTable table)
            {
                Item item=new Item(entry.ItemId,EItemOrigin.ADMIN);
                if(!settings.RandomizeItemQuality)return item;
                int low,high,full;
                settings.ItemQualityRange(table.Name,categories[entry.ItemId],out low,out high,out full);
                int quality=low==high?low:
                    (full>0 && random.Next(100)<full?100:random.Next(low,high+1));
                if(quality==item.quality)return item;
                // Native explicit-quality constructor retains the original state
                // and amount. No changes to ammo or attachments.
                return new Item(item.id,item.amount,(byte)quality,item.state);
            }
            internal void Record(Item item)
            {
                if(!settings.RandomizeItemQuality)return;
                int quality=item.quality;
                count++;sum+=quality;min=Math.Min(min,quality);max=Math.Max(max,quality);
                if(quality==100)pristine++;
            }
            internal string Summary()
            {
                if(!settings.RandomizeItemQuality)return " | Quality: native ADMIN";
                if(count==0)return " | Quality: no inserted items";
                return " | Quality "+min+"-"+max+"% (avg "+(sum/(double)count).ToString("0.0",CultureInfo.InvariantCulture)+
                    "%; "+pristine+"/"+count+" pristine)";
            }
        }

        private static readonly string[] StandardTiers={"easy","medium","hard","elite"};
        private static int TierRank(RaidLootTable table)
        {
            if(string.Equals(table.Name,BlacksiteManager.EliteTableName,StringComparison.OrdinalIgnoreCase))return 3;
            return Array.FindIndex(StandardTiers,x=>string.Equals(x,table.Name,StringComparison.OrdinalIgnoreCase));
        }
        private static RaidLootTable RollTier(RaidLootSettings settings,int ceiling)
        {
            if(ceiling<0)return null;
            int[] weights={settings.MixedLootEasyWeight,settings.MixedLootMediumWeight,
                settings.MixedLootHardWeight,settings.MixedLootEliteWeight};
            var options=new List<RaidLootWeight>();int total=0;
            for(int i=0;i<=ceiling && i<StandardTiers.Length;i++)
            {
                if(weights[i]<=0 || settings.FindTable(StandardTiers[i])==null)continue;
                options.Add(new RaidLootWeight{Table=StandardTiers[i],Weight=weights[i]});
                total+=weights[i];
            }
            if(total==0)return null;
            var pick=RaidLootSettings.PickWeight(options,options.Count==1?0:UnityEngine.Random.Range(0,total));
            return settings.FindTable(pick.Table);
        }
        private static bool Mixable(Target t)
        {return !t.Decoy && !t.RifleRack && !t.MixLocked && TierRank(t.Table)>=0;}
        private static void MixContainerTiers(List<Target> targets,RaidLootSettings settings)
        {
            // Retain one best ordinary container, typically a top-floor one.
            // Respect per-floor ceilings, administrator overrides and jackpots.
            Target best=null;
            foreach(var t in targets)
                if(Mixable(t) && (best==null || TierRank(t.Table)>TierRank(best.Table)))best=t;
            foreach(var t in targets)
                if(t!=best && Mixable(t))t.Table=RollTier(settings,TierRank(t.Table))??t.Table;

            // If the random rolls left all ordinary standard containers on a
            // single higher tier, reserve a lower-tier one when possible.
            // Never replace the protected reward or an explicit fixed table.
            int same=-1;bool mixed=false;
            foreach(var t in targets)
            {
                if(t.Decoy || t.RifleRack)continue;
                int rank=TierRank(t.Table);if(rank<0)continue;
                if(same<0)same=rank;
                else if(rank!=same){mixed=true;break;}
            }
            if(mixed || same<=0)return;
            foreach(var t in targets)
            {
                if(t==best || !Mixable(t))continue;
                var lower=RollTier(settings,TierRank(t.Table)-1);
                if(lower!=null){t.Table=lower;break;}
            }
        }

        // Roll per-container targets before inserting anything. Relative
        // weights control selection, percentages are of that table's item cap,
        // not the native inventory grid's occupied slots.
        private static int PlanVariableLoot(List<Target> targets,RaidLootSettings settings,int[] bands,int itemBudget)
        {
            var eligible=new List<Target>();
            int requested=0;
            int weight=settings.SparseLootWeight+settings.HalfLootWeight+settings.FullLootWeight;
            foreach(var target in targets)
            {
                if(target.Decoy || target.ItemCap<=0)continue;
                int roll=settings.VariableContainerLootEnabled?UnityEngine.Random.Range(0,weight):0;
                int min,max,band;
                if(roll<settings.SparseLootWeight)
                {min=settings.SparseLootMinPercent;max=settings.SparseLootMaxPercent;band=0;}
                else if(roll<settings.SparseLootWeight+settings.HalfLootWeight)
                {min=settings.HalfLootMinPercent;max=settings.HalfLootMaxPercent;band=1;}
                else
                {min=settings.FullLootMinPercent;max=settings.FullLootMaxPercent;band=2;}
                int percent=settings.VariableContainerLootEnabled?UnityEngine.Random.Range(min,max+1):100;
                if(target.SpecialReward){band=2;percent=100;}
                target.FillBand=band;
                target.Desired=Math.Min(target.ItemCap,(target.ItemCap*percent+99)/100);
                target.Desired=Math.Max(target.Desired,target.QuantityMinimum);
                bands[band]++;
                requested+=target.Desired;eligible.Add(target);
            }
            // Stable priority for reserved first items when only some targets
            // opt in to minimum-fill and the budget cannot cover everyone.
            var minimumFirst=eligible.FindAll(t=>t.Minimum);
            minimumFirst.AddRange(eligible.FindAll(t=>!t.Minimum));
            eligible=minimumFirst;
            int budget=Math.Min(itemBudget,requested);
            // Reserve one item per eligible container where affordable. The
            // protected treasure/top container is already ordered first.
            int first=Math.Min(budget,eligible.Count);
            for(int i=0;i<first;i++)eligible[i].Planned=1;
            int extra=budget-first;
            // First spread the configured minimum targets fairly across
            // containers, after first-item coverage. Never exceed the budget.
            if(settings.LootQuantityBalancingEnabled || settings.MinimumItemsPerContainer>0 || eligible.Exists(t=>t.SpecialReward))
            {
                for(int level=2;level<=60 && extra>0;level++)
                    foreach(var t in eligible)
                        if(extra>0 && t.QuantityMinimum>=level && t.Planned<level)
                        {t.Planned++;extra--;}
            }
            int totalExtra=0;
            foreach(var t in eligible)totalExtra+=t.Desired-t.Planned;
            if(extra==0 || totalExtra<=0)return budget;
            // Distribute the remaining budget proportionally to rolled counts
            // using largest remainders, without flattening full/sparse targets.
            // Bounds: 80 targets, 60 items per target, at most 2000/base.
            var remainders=new int[eligible.Count];
            int used=0;
            for(int i=0;i<eligible.Count;i++)
            {
                int numerator=extra*(eligible[i].Desired-eligible[i].Planned);
                int q=numerator/totalExtra;
                eligible[i].Planned+=q;used+=q;remainders[i]=numerator%totalExtra;
            }
            for(int left=extra-used;left>0;left--)
            {
                int best=-1;
                for(int i=0;i<eligible.Count;i++)
                    if(eligible[i].Planned<eligible[i].Desired && remainders[i]>=0 &&
                        (best<0 || remainders[i]>remainders[best]))best=i;
                if(best<0)break;
                eligible[best].Planned++;remainders[best]=-1;
            }
            return budget;
        }

        private sealed class BaseDiversity
        {
            private readonly RaidLootSettings settings;
            private readonly HashSet<ushort> guns,eliteOnly=new HashSet<ushort>();
            private readonly Dictionary<ushort,int> counts=new Dictionary<ushort,int>();
            private readonly HashSet<ushort> currentContainer=new HashSet<ushort>();
            internal int Repeats,Unique,CrossContainerIds;
            internal void BeginContainer(){currentContainer.Clear();}
            internal BaseDiversity(RaidLootSettings settings,HashSet<ushort> guns)
            {
                this.settings=settings;this.guns=guns;
                var elite=settings.FindTable("elite");
                if(elite!=null)
                {
                    foreach(var e in elite.Entries)if(e.ChancePercent>0)eliteOnly.Add(e.ItemId);
                    foreach(var t in settings.Tables)
                        if(t!=elite)foreach(var e in t.Entries)if(e.ChancePercent>0)eliteOnly.Remove(e.ItemId);
                }
            }
            internal int Count(ushort id)
            {int n;return counts.TryGetValue(id,out n)?n:0;}
            internal bool Allowed(ushort id)
            {return settings.LootEliteOnlyItemCap==0 || !eliteOnly.Contains(id) || Count(id)<settings.LootEliteOnlyItemCap;}
            private int RepeatPercent(RaidLootEntry e)
            {
                if(eliteOnly.Contains(e.ItemId) || e.ChancePercent<=settings.LootRareChanceThreshold)return settings.LootRepeatRarePercent;
                return guns.Contains(e.ItemId)?settings.LootRepeatWeaponPercent:settings.LootRepeatCommonPercent;
            }
            internal bool Rare(RaidLootEntry e)
            {return eliteOnly.Contains(e.ItemId) || e.ChancePercent<=settings.LootRareChanceThreshold;}
            internal float Chance(RaidLootEntry e)
            {
                if(!settings.LootDiversityEnabled)return e.ChancePercent;
                // Bounded soft penalty; no positive-chance item becomes forbidden.
                return (float)(e.ChancePercent*Math.Pow(RepeatPercent(e)/100.0,Math.Min(Count(e.ItemId),8)));
            }
            internal double FallbackPriority(RaidLootEntry e)
            {return settings.LootDiversityEnabled?Math.Pow(RepeatPercent(e)/100.0,Math.Min(Count(e.ItemId),8)):1.0;}
            internal void Record(ushort id)
            {int n=Count(id);if(n==0)Unique++;else Repeats++;if(currentContainer.Add(id) && n>0)CrossContainerIds++;counts[id]=n+1;}
        }

        private static Target ProtectedTarget(List<Target> targets)
        {
            Target best=null;
            foreach(var t in targets)
            {
                if(t.Slot!=null && t.Slot.Role==BlacksiteManager.RoomRole && !t.RifleRack)return t;
                if(best==null || (best.RifleRack && !t.RifleRack) ||
                    (best.RifleRack==t.RifleRack && t.Slot!=null && best.Slot!=null &&
                     ((t.Slot.Role=="treasure" && best.Slot.Role!="treasure") ||
                      ((t.Slot.Role=="treasure")==(best.Slot.Role=="treasure") && t.Slot.Floor>best.Slot.Floor))))
                    best=t;
            }
            return best;
        }
        private static void PrioritizeRacks(List<Target> source,List<Target> selected)
        {
            if(selected.Count==0)return;
            var keep=ProtectedTarget(source);
            if(!selected.Contains(keep))
            {
                // One ordinary protected reward can displace one rack or
                // ordinary target; the remaining slots favor racks.
                int replace=selected.FindLastIndex(t=>!t.RifleRack);
                if(replace<0)replace=selected.Count-1;
                selected[replace]=keep;
            }
            var chosen=new HashSet<Target>(selected);
            foreach(var rack in source)
            {
                if(!rack.RifleRack || chosen.Contains(rack))continue;
                int replace=selected.FindLastIndex(t=>t!=keep && !t.RifleRack);
                if(replace<0)break;
                chosen.Remove(selected[replace]);selected[replace]=rack;chosen.Add(rack);
            }
            // Keep one ordinary reward first, then racks, then remaining
            // containers in their existing (possibly floor-balanced) order.
            var ordered=new List<Target>{keep};
            ordered.AddRange(selected.FindAll(t=>t!=keep && t.RifleRack));
            ordered.AddRange(selected.FindAll(t=>t!=keep && !t.RifleRack));
            selected.Clear();selected.AddRange(ordered);
        }

        private struct Footprint
        {
            public int W,H;
            public Footprint(int w,int h){W=w;H=h;}
            public int Area {get{return W*H;}}
        }

        // Read-only occupancy probe. No placement coordinates are ever
        // supplied to the game; tryAddItem remains the authority.
        private sealed class PackingGrid
        {
            private static readonly MemberInfo WidthMember=FindNumber(typeof(Items),"width","Width","getWidth","GetWidth","_width");
            private static readonly MemberInfo HeightMember=FindNumber(typeof(Items),"height","Height","getHeight","GetHeight","_height");
            private static readonly MemberInfo XMember=FindNumber(typeof(ItemJar),"x","X");
            private static readonly MemberInfo YMember=FindNumber(typeof(ItemJar),"y","Y");
            private static readonly MemberInfo RotMember=FindNumber(typeof(ItemJar),"rot","Rot","rotation","Rotation");
            private readonly Items items;
            private readonly int width,height;
            private readonly bool[,] cells;
            private readonly int[,] prefix;
            private readonly Dictionary<int,bool> fitCache=new Dictionary<int,bool>();
            public int Free {get;private set;}
            public int Slots {get{return width*height;}}
            private PackingGrid(Items source,int w,int h)
            {
                items=source;width=w;height=h;cells=new bool[w,h];prefix=new int[w+1,h+1];Free=w*h;
            }
            private static bool Numeric(Type t)
            {return t==typeof(byte) || t==typeof(sbyte) || t==typeof(short) || t==typeof(ushort) || t==typeof(int);}
            private static MemberInfo FindNumber(Type type,params string[] names)
            {
                const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
                foreach(string name in names)
                {
                    try
                    {
                        var prop=type.GetProperty(name,flags);
                        if(prop!=null && prop.CanRead && prop.GetIndexParameters().Length==0 && Numeric(prop.PropertyType))return prop;
                        var field=type.GetField(name,flags);
                        if(field!=null && Numeric(field.FieldType))return field;
                        var method=type.GetMethod(name,flags,null,Type.EmptyTypes,null);
                        if(method!=null && Numeric(method.ReturnType))return method;
                    }
                    catch(Exception){/* Try the next exact member name. */}
                }
                return null;
            }
            private static int Read(MemberInfo member,object instance)
            {
                if(member is PropertyInfo)return Convert.ToInt32(((PropertyInfo)member).GetValue(instance,null));
                if(member is FieldInfo)return Convert.ToInt32(((FieldInfo)member).GetValue(instance));
                if(member is MethodInfo)return Convert.ToInt32(((MethodInfo)member).Invoke(instance,null));
                throw new InvalidOperationException("Inventory geometry member unavailable.");
            }
            public static PackingGrid TryCreate(Items source)
            {
                try
                {
                    // Require all metadata before trusting any prediction.
                    if(source==null || source.getItemCount()!=0 || WidthMember==null || HeightMember==null ||
                        XMember==null || YMember==null || RotMember==null)return null;
                    int w=Read(WidthMember,source),h=Read(HeightMember,source);
                    // Bound memory/work on unusual modded inventories.
                    if(w<=0 || h<=0 || w>64 || h>64)return null;
                    return new PackingGrid(source,w,h);
                }
                catch(Exception){return null;}
            }
            public bool Refresh(Dictionary<ushort,Footprint> footprints)
            {
                try
                {
                    if(Read(WidthMember,items)!=width || Read(HeightMember,items)!=height)return false;
                    Array.Clear(cells,0,cells.Length);Array.Clear(prefix,0,prefix.Length);
                    fitCache.Clear();Free=Slots;
                    for(int i=0;i<items.getItemCount();i++)
                    {
                        var jar=items.getItem((byte)i);
                        Footprint f;
                        if(jar==null || jar.item==null || !footprints.TryGetValue(jar.item.id,out f) || f.W<=0 || f.H<=0)return false;
                        int x=Read(XMember,jar),y=Read(YMember,jar),r=Read(RotMember,jar);
                        if(r<0 || r>3)return false;
                        int w=(r&1)==0?f.W:f.H,h=(r&1)==0?f.H:f.W;
                        if(x<0 || y<0 || x+w>width || y+h>height)return false;
                        for(int dx=x;dx<x+w;dx++)
                            for(int dy=y;dy<y+h;dy++)
                            {
                                if(cells[dx,dy])return false;
                                cells[dx,dy]=true;Free--;
                            }
                    }
                    // Integral occupancy grid: rectangle queries are O(1).
                    for(int x=1;x<=width;x++)
                        for(int y=1;y<=height;y++)
                            prefix[x,y]=(cells[x-1,y-1]?1:0)+prefix[x-1,y]+prefix[x,y-1]-prefix[x-1,y-1];
                    return true;
                }
                catch(Exception){return false;}
            }
            private bool FitsOrientation(int w,int h)
            {
                if(w>width || h>height)return false;
                for(int x=0;x<=width-w;x++)
                    for(int y=0;y<=height-h;y++)
                        if(prefix[x+w,y+h]-prefix[x,y+h]-prefix[x+w,y]+prefix[x,y]==0)return true;
                return false;
            }
            public bool CanFit(Footprint f)
            {
                // Unusual/missing dimensions: do not incorrectly block.
                if(f.W<=0 || f.H<=0)return true;
                if(f.Area>Free)return false;
                int key=Math.Min(f.W,f.H)*256+Math.Max(f.W,f.H);
                bool fit;
                if(fitCache.TryGetValue(key,out fit))return fit;
                fit=FitsOrientation(f.W,f.H) || (f.W!=f.H && FitsOrientation(f.H,f.W));
                fitCache[key]=fit;
                return fit;
            }
        }

        private static bool CanFit(Target target,ushort id,Dictionary<ushort,Footprint> footprints)
        {
            return target.Packing==null || target.Packing.CanFit(footprints[id]);
        }
        private static bool AnyFit(Target target,List<RaidLootEntry> entries,Dictionary<ushort,Footprint> footprints)
        {
            if(target.Packing==null)return true;
            foreach(var e in entries)
                if(e.ChancePercent>0 && CanFit(target,e.ItemId,footprints))return true;
            return false;
        }
        private static void RefreshPacking(Target target,Dictionary<ushort,Footprint> footprints,ref int lost)
        {
            if(target.Packing!=null && !target.Packing.Refresh(footprints))
            {target.Packing=null;lost++;}
        }

        internal static string PopulateNewBase(ActiveBase active, BaseTemplate template = null, TerrainManager.Placement site = null)
        {
            if (active == null || active.RestoredFromDisk || active.RecoveryBlocked ||
                active.LootAttempted || active.FailedPieces != 0 ||
                !ReferenceEquals(ActiveBaseManager.Get(active.Id), active) ||
                !ActiveBaseManager.IsFullyTracked(active))
                return "Loot skipped: not a verified new base.";

            var manifest=ProceduralStorageManager.Get(template);
            bool blacksite=manifest!=null && ProceduralArchetypes.IsBlacksiteName(active.TemplateName);
            RaidLootSettings settings;
            RaidLootTable table;
            try
            {
                settings = RaidLootSettingsManager.Get();
                if (!settings.Enabled || (active.IsAutomaticEvent ? !settings.ApplyToAutomaticEvents :
                    !settings.ApplyToManualSpawns))
                    return "Loot disabled for this spawn.";
                table = blacksite?BlacksiteManager.EliteTable(settings):settings.Select(active.TemplateName,total=>UnityEngine.Random.Range(0,total));
                // Validate the entire selected table before mutating any container.
                foreach (RaidLootEntry entry in table.Entries)
                    if (!BlacksiteManager.ReservedItem(entry.ItemId) && !(Assets.find(EAssetType.ITEM, entry.ItemId) is ItemAsset))
                        throw new InvalidOperationException("Unknown loot item ID " + entry.ItemId);
            }
            catch (Exception ex)
            {
                Rocket.Core.Logging.Logger.LogError("RaidableBases loot skipped: " + ex);
                return "Loot skipped: " + ex.Message;
            }

            bool wetReward=!blacksite && settings.SpecialRaidRewardsEnabled && manifest!=null && ProceduralArchetypes.IsUnderwaterName(active.TemplateName);
            bool skyReward=settings.SpecialRaidRewardsEnabled && manifest!=null && ProceduralArchetypes.IsSkybaseName(active.TemplateName);
            bool rare=wetReward && settings.UnderwaterRareVariantChancePercent>0 &&
                UnityEngine.Random.Range(0,100)<settings.UnderwaterRareVariantChancePercent;
            bool deep=wetReward && settings.UnderwaterDeepRewardBonusPercent>0 &&
                TerrainManager.ConfirmRewardCover(site,settings.UnderwaterDeepRewardCoverMeters);
            int rewardPercent=skyReward?settings.SkybaseLootBudgetPercent:wetReward?
                (string.Equals(active.TemplateName,"procedural-underwater-fortress",StringComparison.OrdinalIgnoreCase)?
                    settings.UnderwaterFortressLootBudgetPercent:settings.UnderwaterLootBudgetPercent):100;
            if(rare)rewardPercent+=settings.UnderwaterRareVariantBonusPercent;
            if(deep)rewardPercent+=settings.UnderwaterDeepRewardBonusPercent;
            int itemBudget=blacksite?settings.BlacksiteMaxItemsPerBase:Math.Min(2000,(settings.MaxItemsPerBase*rewardPercent+99)/100);
            string rewardLabel="none",divingLabel="none";
            var rifleRackIds=settings.RifleRackIds();
            List<Target> targets = new List<Target>();
            int dedicatedDecoys=0,dedicatedRackDecoys=0;
            HashSet<InteractableStorage> seen = new HashSet<InteractableStorage>();
            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (!piece.IsBarricade || piece.Barricade == null ||
                    !(piece.Barricade.asset is ItemStorageAsset) || piece.Barricade.asset is ItemSentryAsset || piece.Model == null ||
                    !ActiveBaseManager.IsAlive(piece) || piece.Fingerprint == null ||
                    !ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                    continue;
                // Only inspect the exact tracked root, never a radius or a nearby container.
                InteractableStorage storage = piece.Model.GetComponent<InteractableStorage>();
                if (storage == null || storage.items == null ||
                    storage.items.getItemCount() != 0 || !seen.Add(storage))
                    continue;
                var slot=ProceduralStorageManager.Find(manifest,active,piece);
                if(manifest!=null && slot==null)continue;
                if(!blacksite && slot!=null && slot.Role=="decoy"){dedicatedDecoys++;if(rifleRackIds.Contains(piece.ItemId))dedicatedRackDecoys++;continue;}
                targets.Add(new Target { Piece = piece, Storage = storage, Slot=slot, Table=table, RifleRack=rifleRackIds.Contains(piece.ItemId) });
            }

            Shuffle(targets);
            int limit=Math.Min(blacksite?settings.BlacksiteMaxContainersPerBase:settings.MaxContainersPerBase,targets.Count);
            int verifiedStorage=targets.Count;
            int verifiedRacks=targets.FindAll(t=>t.RifleRack).Count;
            var allTargets=new List<Target>(targets);
            if(targets.Count>limit)
            {
                if(manifest!=null && manifest.SkyScaled)targets=SelectSkyLootTargets(targets,limit);
                else if(manifest!=null && manifest.DenseInteriors)targets=SelectSkyLootTargets(targets,limit);
                else targets.RemoveRange(limit,targets.Count-limit);
            }
            if(settings.PrioritizeRifleRacks)PrioritizeRacks(allTargets,targets);
            Target vaultTarget=blacksite?allTargets.Find(t=>t.Slot!=null && t.Slot.Role==BlacksiteManager.RoomRole && !t.RifleRack):null;
            if(blacksite && (vaultTarget==null || limit<1))return "Blacksite loot skipped: exclusive vault was not verified.";
            if(vaultTarget!=null)
            {
                if(!targets.Contains(vaultTarget)){targets.RemoveAt(targets.Count-1);targets.Add(vaultTarget);}
                targets.Remove(vaultTarget);targets.Insert(0,vaultTarget);
            }
            int selectedRacks=targets.FindAll(t=>t.RifleRack).Count;
            int decoys=0, jackpots=0;
            if(blacksite)
            {
                // Every verified non-vault storage uses the dedicated pool,
                // including normally empty decoy-role containers.
                foreach(var target in targets)
                {
                    target.Table=table;target.MixLocked=true;target.Decoy=false;
                    target.SpecialReward=!target.RifleRack;
                }
            }
            else if(manifest!=null)
            {
                // Protect a treasure container, or the topmost verified container, from decoy rolls.
                Target guaranteed=ProtectedTarget(targets);
                foreach(var target in targets)
                {
                    target.Table=settings.ForStorage(table,target.Piece.ItemId,target.Slot.Floor,manifest.Stories,target.Slot.Role);
                    // Optional ordinary RaidLoot tables matching the new room name.
                    // Explicit storage-item rules still take precedence.
                    string role=target.Slot.Role;
                    if((role=="supply" || role=="workshop" || role=="lounge") &&
                        !settings.StorageLootRules.Exists(rule=>rule.StorageItemId==target.Piece.ItemId))
                        target.Table=settings.FindTable(role)??target.Table;
                    target.MixLocked=settings.FixedStorageTable(target.Piece.ItemId,role);
                    target.Decoy=target!=guaranteed && (!target.RifleRack || settings.RifleRackRandomDecoyEnabled) &&
                        UnityEngine.Random.Range(0,100)<settings.ProceduralDecoyChancePercent;
                    if(target.Decoy)decoys++;
                }
                if(guaranteed!=null && guaranteed!=vaultTarget && UnityEngine.Random.Range(0,100)<settings.ProceduralJackpotChancePercent)
                {
                    guaranteed.Table=settings.FindTable(settings.ProceduralJackpotTable);
                    guaranteed.MixLocked=true;
                    jackpots=1;
                }
                if(guaranteed!=null)
                {
                    targets.Remove(guaranteed);
                    targets.Insert(0,guaranteed);
                }
            }
            else if(settings.MixedContainerLootEnabled)
            {
                // Saved templates also honor explicit storage IDs in mixed mode.
                foreach(var target in targets)
                {
                    var rule=settings.StorageLootRules.Find(x=>x.StorageItemId==target.Piece.ItemId);
                    if(rule!=null){target.Table=settings.FindTable(rule.Table);target.MixLocked=true;}
                }
            }
            if(manifest==null && settings.SavedContainerDecoyChancePercent>0)
            {
                var guaranteed=ProtectedTarget(targets);
                foreach(var target in targets)
                {
                    target.Decoy=target!=guaranteed && (!target.RifleRack || settings.RifleRackRandomDecoyEnabled) &&
                        UnityEngine.Random.Range(0,100)<settings.SavedContainerDecoyChancePercent;
                    if(target.Decoy)decoys++;
                }
            }
            if(wetReward)
            {
                // Reward only the protected ordinary target and at most one
                // additional cache. Explicit storage rules and decoys stay intact.
                var prize=ProtectedTarget(targets.FindAll(t=>t!=vaultTarget && !t.RifleRack && !t.Decoy && !t.MixLocked));
                if(prize!=null &&
                    UnityEngine.Random.Range(0,100)<settings.UnderwaterRewardChancePercent)
                {
                    string profile=active.TemplateName.Substring("procedural-".Length).ToLowerInvariant();
                    if(profile=="underwater")profile="underwater-bunker";
                    var specialty=settings.FindTable(profile+"-reward");
                    if(UnityEngine.Random.Range(0,100)<settings.UnderwaterJackpotChancePercent)
                        specialty=settings.FindTable("underwater-jackpot")??specialty;
                    if(specialty!=null)
                    {
                        prize.Table=specialty;prize.MixLocked=true;prize.SpecialReward=true;
                        targets.Remove(prize);targets.Insert(0,prize);
                        rewardLabel=specialty.Name;
                    }
                }
                if(UnityEngine.Random.Range(0,100)<settings.UnderwaterDivingCacheChancePercent)
                {
                    var cacheTable=settings.FindTable("underwater-diving");
                    var cache=targets.Find(t=>t!=vaultTarget && !t.SpecialReward && !t.Decoy && !t.RifleRack && !t.MixLocked && t.Slot.Role=="supply")
                        ??targets.Find(t=>t!=vaultTarget && !t.SpecialReward && !t.Decoy && !t.RifleRack && !t.MixLocked && t.Slot.Role!="treasure");
                    if(cacheTable!=null && cache!=null)
                    {cache.Table=cacheTable;cache.MixLocked=true;divingLabel=cacheTable.Name;}
                }
            }
            if(vaultTarget!=null)
            {
                vaultTarget.Table=BlacksiteManager.ExclusiveTable();vaultTarget.Decoy=false;
                vaultTarget.MixLocked=true;vaultTarget.SpecialReward=true;
                targets.Remove(vaultTarget);targets.Insert(0,vaultTarget);
            }
            if(settings.MixedContainerLootEnabled)MixContainerTiers(targets,settings);
            // Strip reserved IDs from every ordinary resolved table, including
            // user overrides, racks, underwater rewards and jackpot tables.
            foreach(var target in targets)
                if(target!=vaultTarget)target.Table=BlacksiteManager.OrdinaryTable(target.Table);

            // Validate every selected table before touching any storage.
            var gunIds=new HashSet<ushort>();
            var itemAreas=new Dictionary<ushort,int>();
            var qualityCategories=new Dictionary<ushort,string>();
            var footprints=new Dictionary<ushort,Footprint>();
            var excludedRackGuns=settings.RackExcludedGunIds();
            try
            {
                var checkedTables=new HashSet<RaidLootTable>();
                foreach(var target in targets)
                {
                    if(target.Decoy || !checkedTables.Add(target.Table))continue;
                    foreach(var entry in target.Table.Entries)
                    {
                        var asset=Assets.find(EAssetType.ITEM,entry.ItemId) as ItemAsset;
                        if(asset==null)throw new InvalidOperationException("Unknown loot item ID "+entry.ItemId+" in "+target.Table.Name);
                        if(asset is ItemGunAsset && !excludedRackGuns.Contains(entry.ItemId))gunIds.Add(entry.ItemId);
                        qualityCategories[entry.ItemId]=QualityCategory(asset);
                        itemAreas[entry.ItemId]=Math.Max(1,(int)asset.size_x*(int)asset.size_y);
                        footprints[entry.ItemId]=new Footprint(asset.size_x,asset.size_y);
                    }
                }
            }
            catch(Exception ex)
            {
                Rocket.Core.Logging.Logger.LogError("RaidableBases loot skipped: "+ex);
                return "Loot skipped: "+ex.Message;
            }

            var diversity=new BaseDiversity(settings,gunIds);
            var qualityRoller=new QualityRoller(settings,qualityCategories,active.Id);
            int universalClamped=0;
            int racks=0,emptyRacks=0,racksFilled=0,noPool=0;
            var tierCounts=new int[5];
            int packingFallback=0,packingLost=0,capacityTrimmed=0,capacityEmpty=0,fitSkips=0,capacityStops=0,precheckedRejects=0;
            foreach(var target in targets)
            {
                target.ItemCap=target.RifleRack?target.Table.MaxItemsPerContainer:
                    Math.Min(60,(target.Table.MaxItemsPerContainer*rewardPercent+99)/100);
                if(target==vaultTarget)target.ItemCap=BlacksiteManager.RewardItemCount;
                if(target.Decoy)continue;
                if(target.RifleRack)
                {
                    racks++;
                    target.ItemCap=Math.Min(target.ItemCap,settings.RifleRackMaxItems);
                    if(!target.Table.Entries.Exists(e=>e.ChancePercent>0 && gunIds.Contains(e.ItemId)))
                    {target.ItemCap=0;emptyRacks++;continue;}
                }
                if(!target.RifleRack && !target.Table.Entries.Exists(e=>e.ChancePercent>0))
                {target.ItemCap=0;noPool++;continue;}
                if(settings.LootCapacityAwareEnabled)
                {
                    target.Packing=PackingGrid.TryCreate(target.Storage.items);
                    if(target.Packing==null)packingFallback++;
                    else
                    {
                        // The minimum fitting positive-chance footprint gives
                        // only a conservative upper bound on item count.
                        int smallest=int.MaxValue;
                        bool unknown=false;
                        foreach(var entry in target.Table.Entries)
                        {
                            if(entry.ChancePercent<=0 || (target.RifleRack && !gunIds.Contains(entry.ItemId)))continue;
                            var f=footprints[entry.ItemId];
                            if(f.W<=0 || f.H<=0){unknown=true;continue;}
                            if(target.Packing.CanFit(f))smallest=Math.Min(smallest,f.Area);
                        }
                        if(!unknown && smallest==int.MaxValue)
                        {target.ItemCap=0;capacityEmpty++;continue;}
                        if(settings.LootCapacityClampTargets && !unknown && smallest<int.MaxValue)
                        {
                            int newCap=Math.Min(target.ItemCap,target.Packing.Slots/smallest);
                            if(newCap<target.ItemCap){target.ItemCap=newCap;capacityTrimmed++;}
                        }
                    }
                }
                target.Minimum=target.RifleRack?(blacksite || settings.GuaranteeRifleRackGun):(target.SpecialReward || settings.GuaranteeNonDecoyLoot);
                int rank=TierRank(target.Table);
                if((blacksite || settings.LootQuantityBalancingEnabled) && !target.RifleRack && rank>=0)
                {
                    target.QuantityBalanced=true;
                    int[] minimums={settings.EasyLootMinimumItems,settings.MediumLootMinimumItems,
                        settings.HardLootMinimumItems,settings.EliteLootMinimumItems};
                    target.QuantityMinimum=Math.Min(target.ItemCap,minimums[rank]);
                }
                if(!target.RifleRack && settings.MinimumItemsPerContainer>0)
                {
                    target.UniversalMinimum=Math.Min(target.ItemCap,settings.MinimumItemsPerContainer);
                    if(target.UniversalMinimum<settings.MinimumItemsPerContainer)universalClamped++;
                    target.QuantityMinimum=Math.Max(target.QuantityMinimum,target.UniversalMinimum);
                    target.Minimum=true;
                }
                if(target.SpecialReward)target.QuantityMinimum=Math.Max(target.QuantityMinimum,Math.Min(4,target.ItemCap));
                tierCounts[rank<0?4:rank]++;
            }
            var bands=new int[3];
            bool plannedAllocation=settings.VariableContainerLootEnabled || settings.LootQuantityBalancingEnabled || settings.MinimumItemsPerContainer>0 || wetReward || blacksite;
            int planned;
            if(vaultTarget!=null)
            {
                // Reserve all SIX exclusive items before ordinary first-item coverage.
                // The bundle is fixed, not affected by random fill, rarity or diversity.
                int count=BlacksiteManager.RewardItemCount;
                if(itemBudget<count || vaultTarget.ItemCap<count)
                    return "Blacksite loot skipped: insufficient budget or locker capacity for weapon and five spare drums.";
                vaultTarget.Desired=count;vaultTarget.Planned=count;vaultTarget.FillBand=2;
                bands[2]++;
                planned=count+PlanVariableLoot(targets.FindAll(t=>t!=vaultTarget),settings,bands,itemBudget-count);
            }
            else planned=plannedAllocation?PlanVariableLoot(targets,settings,bands,itemBudget):0;
            // Persist the no-retry marker before inserting even a single item.
            // A crash may leave incomplete loot, but it will not trigger a refill.
            active.LootAttempted = true;
            active.LootTableName = table.Name;
            active.LootItemsInserted = 0;
            active.LootCompleted = false;
            ActiveBasePersistence.Save();

            bool vaultVerified=false;
            int filled = 0;
            int rejected = 0;
            int unused=0,fullReached=0,fallbackFilled=0,fallbackAttempts=0,budgetEmpty=0,invalidEmpty=0,unfilled=0;
            int extraItems=0,partialItems=0,partialAttempts=0,minimumMet=0,minimumTargets=0;
            int universalTargets=0,universalMet=0,universalItems=0,universalAttempts=0;
            var tierItemTotals=new int[5];
            var tierAllocatedTotals=new int[5];
            string issue = null;
            try
            {
                int remaining=targets.Count-decoys-emptyRacks-noPool-capacityEmpty;
                int minimumRemaining=targets.FindAll(t=>t.Minimum).Count;
                for (int i = 0; i < limit; i++)
                {
                    Target target = targets[i];
                    if(target.Decoy || target.ItemCap<=0)continue;
                    int share=plannedAllocation?Math.Min(target.Desired,target.Planned+unused):
                        manifest==null ? target.ItemCap :
                        Math.Min(target.ItemCap,(itemBudget-active.LootItemsInserted+remaining-1)/remaining);
                    remaining--;
                    if(target.Minimum)minimumRemaining--;
                    // For legacy allocation reserve a first item for later
                    // guaranteed targets; variable mode already apportions it.
                    int available=itemBudget-active.LootItemsInserted;
                    if(!plannedAllocation)
                    {
                        int reserved=Math.Min(minimumRemaining,Math.Max(0,available-(target.Minimum?1:0)));
                        share=Math.Min(share,available-reserved);
                    }
                    share=Math.Max(0,Math.Min(share,available));
                    if (!ActiveBaseManager.IsAlive(target.Piece) ||
                        !ActiveBasePersistence.Matches(target.Piece, target.Piece.Fingerprint) ||
                        target.Storage == null || target.Storage.items == null ||
                        target.Storage.items.getItemCount() != 0)
                    {
                        if(plannedAllocation)unused+=target.Planned;
                        invalidEmpty++;continue;
                    }
                    if(target.QuantityMinimum>0)minimumTargets++;
                    if(target.UniversalMinimum>0)universalTargets++;
                    int targetRank=TierRank(target.Table);
                    if(!target.RifleRack)tierAllocatedTotals[targetRank<0?4:targetRank]+=share;
                    if(share<=0){budgetEmpty++;continue;}

                    diversity.BeginContainer();
                    if(target==vaultTarget)
                    {
                        if(share!=BlacksiteManager.RewardItemCount)
                            throw new InvalidOperationException("Exclusive Blacksite reward budget unavailable.");
                        // Construct all six before touching storage. Ordered gun
                        // then five spare drums, with no random rolls or fallback.
                        var rewardItems=new List<Item>();
                        foreach(var entry in target.Table.Entries)
                        for(int copy=0;copy<entry.MinCopies;copy++)
                        {
                            Item item=qualityRoller.Create(entry,target.Table);
                            if(item.id==BlacksiteManager.AmmoId && item.amount==0)
                                throw new InvalidOperationException("Blacksite spare drum is empty.");
                            rewardItems.Add(item);
                        }
                        if(rewardItems.Count!=BlacksiteManager.RewardItemCount)
                            throw new InvalidOperationException("Blacksite exclusive reward count does not match its reserved budget.");
                        foreach(var item in rewardItems)
                        {
                            int before=target.Storage.items.getItemCount();
                            target.Storage.items.tryAddItem(item);
                            if(target.Storage.items.getItemCount()!=before+1)
                            {
                                rejected++;
                                throw new InvalidOperationException("Native locker rejected exclusive Blacksite weapon or a spare drum; inspect raid.");
                            }
                            active.LootItemsInserted++;qualityRoller.Record(item);diversity.Record(item.id);
                            RefreshPacking(target,footprints,ref packingLost);
                        }
                        filled++;tierItemTotals[targetRank<0?4:targetRank]+=rewardItems.Count;
                        if(target.QuantityMinimum>0 && rewardItems.Count>=target.QuantityMinimum)minimumMet++;
                        if(target.UniversalMinimum>0 && rewardItems.Count>=target.UniversalMinimum)universalMet++;
                        if(settings.VariableContainerLootEnabled)fullReached++;
                        continue;
                    }
                    List<RaidLootEntry> entries = new List<RaidLootEntry>(target.Table.Entries);
                    if(target.RifleRack)entries.RemoveAll(e=>!gunIds.Contains(e.ItemId));
                    Shuffle(entries);
                    int insertedHere = 0;
                    var rejectedIds=new HashSet<ushort>();
                    var passedRoll=new HashSet<ushort>();
                    var copiesInserted=new Dictionary<ushort,int>();
                    int rescueAttempts=0;
                    // Reserve small, common items first for the universal floor.
                    // Same resolved table only, never turn zero/rare chance into a forced reward.
                    if(target.UniversalMinimum>0)
                    {
                        int floor=Math.Min(share,target.UniversalMinimum);
                        var common=entries.FindAll(e=>e.ChancePercent>=settings.LootTopUpMinChancePercent && !diversity.Rare(e));
                        while(insertedHere<floor && rescueAttempts<settings.LootFallbackMaxAttempts)
                        {
                            int start=insertedHere;
                            Shuffle(common);
                            common.Sort((a,b)=>{
                                int fit=itemAreas[a.ItemId].CompareTo(itemAreas[b.ItemId]);
                                if(fit!=0)return fit;
                                return diversity.FallbackPriority(b).CompareTo(diversity.FallbackPriority(a));
                            });
                            foreach(var entry in common)
                            {
                                if(insertedHere>=floor || active.LootItemsInserted>=itemBudget ||
                                    rescueAttempts>=settings.LootFallbackMaxAttempts)break;
                                int used;copiesInserted.TryGetValue(entry.ItemId,out used);
                                if(used>=entry.MaxCopies || rejectedIds.Contains(entry.ItemId) || !diversity.Allowed(entry.ItemId))continue;
                                if(!CanFit(target,entry.ItemId,footprints)){fitSkips++;continue;}
                                rescueAttempts++;universalAttempts++;
                                int before=target.Storage.items.getItemCount();
                                Item item=qualityRoller.Create(entry,target.Table);
                                target.Storage.items.tryAddItem(item);
                                int after=target.Storage.items.getItemCount();
                                if(after==before+1)
                                {
                                    qualityRoller.Record(item);
                                    copiesInserted[entry.ItemId]=used+1;
                                    insertedHere++;active.LootItemsInserted++;universalItems++;diversity.Record(entry.ItemId);
                                    RefreshPacking(target,footprints,ref packingLost);
                                }
                                else if(after==before)
                                {
                                    rejected++;rejectedIds.Add(entry.ItemId);
                                    if(target.Packing!=null && footprints[entry.ItemId].W>0 && footprints[entry.ItemId].H>0)precheckedRejects++;
                                    RefreshPacking(target,footprints,ref packingLost);
                                }
                                else throw new InvalidOperationException("Unexpected storage count change.");
                            }
                            if(insertedHere==start)break;
                        }
                    }
                    int passes=target.QuantityBalanced?settings.LootExtraRollPasses:0;
                    for(int pass=0;pass<=passes && insertedHere<share;pass++)
                    {
                        if(!AnyFit(target,entries,footprints))break;
                        if(pass>0)
                        {
                            // Stop extra rolls if no still-unrolled common
                            // candidate can fit. The fallback pass has its
                            // own eligibility rules and remains independent.
                            if(!entries.Exists(e=>e.ChancePercent>=settings.LootTopUpMinChancePercent &&
                                !passedRoll.Contains(e.ItemId) && !rejectedIds.Contains(e.ItemId) &&
                                CanFit(target,e.ItemId,footprints)))break;
                            Shuffle(entries);
                        }
                        foreach (RaidLootEntry entry in entries)
                        {
                            if (insertedHere >= share ||
                                active.LootItemsInserted >= itemBudget)
                                break;
                            // Defense in depth: never put non-gun loot into a rack.
                            if(target.RifleRack && !gunIds.Contains(entry.ItemId))continue;
                            if(passedRoll.Contains(entry.ItemId) || rejectedIds.Contains(entry.ItemId))continue;
                            if(!diversity.Allowed(entry.ItemId))continue;
                            if(pass>0 && entry.ChancePercent<settings.LootTopUpMinChancePercent)continue;
                            if(entry.ChancePercent>0 && !CanFit(target,entry.ItemId,footprints)){fitSkips++;continue;}
                            float chance=diversity.Chance(entry);
                            if (chance <= 0f || (chance < 100f &&
                                UnityEngine.Random.Range(0f, 100f) >= chance))
                                continue;
                            passedRoll.Add(entry.ItemId);
                            int used;copiesInserted.TryGetValue(entry.ItemId,out used);
                            int copies = Math.Min(entry.MaxCopies-used,UnityEngine.Random.Range(entry.MinCopies, entry.MaxCopies + 1));
                            for (int j = 0; j < copies && insertedHere < share &&
                                active.LootItemsInserted < itemBudget; j++)
                            {
                                if(!diversity.Allowed(entry.ItemId))break;
                                if(!CanFit(target,entry.ItemId,footprints)){fitSkips++;break;}
                                // One new game item per copy. Standard ADMIN item amount/state,
                                // not a stack count; native storage decides if there is room.
                                int before = target.Storage.items.getItemCount();
                                Item item=qualityRoller.Create(entry,target.Table);
                                target.Storage.items.tryAddItem(item);
                                int after = target.Storage.items.getItemCount();
                                if (after == before + 1)
                                {
                                    qualityRoller.Record(item);
                                    insertedHere++;
                                    active.LootItemsInserted++;
                                    int previous;copiesInserted.TryGetValue(entry.ItemId,out previous);
                                    copiesInserted[entry.ItemId]=previous+1;diversity.Record(entry.ItemId);
                                    if(pass>0)extraItems++;
                                    RefreshPacking(target,footprints,ref packingLost);
                                }
                                else if (after == before)
                                {
                                    rejected++;rejectedIds.Add(entry.ItemId);
                                    if(target.Packing!=null && footprints[entry.ItemId].W>0 && footprints[entry.ItemId].H>0)precheckedRejects++;
                                    RefreshPacking(target,footprints,ref packingLost);
                                    break; // Try other (possibly smaller) items; never drop overflow.
                                }
                                else
                                    throw new InvalidOperationException("Unexpected storage count change.");
                            }
                        }
                    }
                    // Only rescue an empty, guaranteed target. Same table,
                    // positive chance only, one copy (minimum-fill override).
                    // A native rejection on an empty inventory cannot be
                    // repaired by repeating the identical candidate.
                    if(insertedHere==0 && target.Minimum && active.LootItemsInserted < itemBudget && AnyFit(target,entries,footprints))
                    {
                        var fallback=entries.FindAll(e=>e.ChancePercent>0 && !rejectedIds.Contains(e.ItemId) &&
                            (!target.RifleRack || gunIds.Contains(e.ItemId)));
                        fallback.Sort((a,b)=>{int c=diversity.FallbackPriority(b).CompareTo(diversity.FallbackPriority(a));return c!=0?c:itemAreas[a.ItemId].CompareTo(itemAreas[b.ItemId]);});
                        foreach(var entry in fallback)
                        {
                            if(rescueAttempts>=settings.LootFallbackMaxAttempts)break;
                            if(!diversity.Allowed(entry.ItemId))continue;
                            if(!CanFit(target,entry.ItemId,footprints)){fitSkips++;continue;}
                            rescueAttempts++;fallbackAttempts++;
                            int before=target.Storage.items.getItemCount();
                            Item item=qualityRoller.Create(entry,target.Table);
                            target.Storage.items.tryAddItem(item);
                            int after=target.Storage.items.getItemCount();
                            if(after==before+1)
                            {
                                qualityRoller.Record(item);
                                insertedHere++;active.LootItemsInserted++;fallbackFilled++;
                                copiesInserted[entry.ItemId]=1;diversity.Record(entry.ItemId);RefreshPacking(target,footprints,ref packingLost);break;
                            }
                            if(after!=before)throw new InvalidOperationException("Unexpected storage count change.");
                            rejected++;rejectedIds.Add(entry.ItemId);
                            if(target.Packing!=null && footprints[entry.ItemId].W>0 && footprints[entry.ItemId].H>0)precheckedRejects++;
                            RefreshPacking(target,footprints,ref packingLost);
                        }
                    }
                    // Common-item top-up, same table only. Can bypass chance
                    // for one extra copy per candidate, never MaxCopies.
                    // Native failures are not retried; shared rescue bound.
                    if(target.QuantityBalanced && settings.LootPartialFallbackEnabled && insertedHere<share && AnyFit(target,entries,footprints))
                    {
                        var partial=entries.FindAll(e=>e.ChancePercent>=settings.LootTopUpMinChancePercent &&
                            !rejectedIds.Contains(e.ItemId));
                        partial.Sort((a,b)=>{int c=diversity.FallbackPriority(b).CompareTo(diversity.FallbackPriority(a));return c!=0?c:itemAreas[a.ItemId].CompareTo(itemAreas[b.ItemId]);});
                        foreach(var entry in partial)
                        {
                            if(insertedHere>=share || active.LootItemsInserted>=itemBudget ||
                                rescueAttempts>=settings.LootFallbackMaxAttempts)break;
                            int used;copiesInserted.TryGetValue(entry.ItemId,out used);
                            if(used>=entry.MaxCopies || !diversity.Allowed(entry.ItemId))continue;
                            if(!CanFit(target,entry.ItemId,footprints)){fitSkips++;continue;}
                            rescueAttempts++;partialAttempts++;
                            int before=target.Storage.items.getItemCount();
                            Item item=qualityRoller.Create(entry,target.Table);
                            target.Storage.items.tryAddItem(item);
                            int after=target.Storage.items.getItemCount();
                            if(after==before+1)
                            {
                                qualityRoller.Record(item);
                                copiesInserted[entry.ItemId]=used+1;
                                insertedHere++;active.LootItemsInserted++;partialItems++;diversity.Record(entry.ItemId);RefreshPacking(target,footprints,ref packingLost);
                            }
                            else if(after==before){
                                rejected++;rejectedIds.Add(entry.ItemId);
                                if(target.Packing!=null && footprints[entry.ItemId].W>0 && footprints[entry.ItemId].H>0)precheckedRejects++;
                                RefreshPacking(target,footprints,ref packingLost);
                            }
                            else throw new InvalidOperationException("Unexpected storage count change.");
                        }
                    }
                    // Opt-in stronger floor for unusually small or low-chance
                    // custom pools: after ordinary rolls, use any remaining
                    // positive-chance fitting item, common first. Explicitly
                    // trades rarity for the configured minimum, never raises tier.
                    if(settings.MinimumItemsAllowLowChanceFallback && insertedHere<Math.Min(share,target.UniversalMinimum))
                    {
                        int floor=Math.Min(share,target.UniversalMinimum);
                        var candidates=entries.FindAll(e=>e.ChancePercent>0);
                        while(insertedHere<floor && rescueAttempts<settings.LootFallbackMaxAttempts)
                        {
                            int start=insertedHere;
                            Shuffle(candidates);
                            candidates.Sort((a,b)=>{
                                int chance=b.ChancePercent.CompareTo(a.ChancePercent);
                                if(chance!=0)return chance;
                                int priority=diversity.FallbackPriority(b).CompareTo(diversity.FallbackPriority(a));
                                return priority!=0?priority:itemAreas[a.ItemId].CompareTo(itemAreas[b.ItemId]);
                            });
                            foreach(var entry in candidates)
                            {
                                if(insertedHere>=floor || active.LootItemsInserted>=itemBudget ||
                                    rescueAttempts>=settings.LootFallbackMaxAttempts)break;
                                int used;copiesInserted.TryGetValue(entry.ItemId,out used);
                                if(used>=entry.MaxCopies || rejectedIds.Contains(entry.ItemId) || !diversity.Allowed(entry.ItemId))continue;
                                if(!CanFit(target,entry.ItemId,footprints)){fitSkips++;continue;}
                                rescueAttempts++;universalAttempts++;
                                int before=target.Storage.items.getItemCount();
                                Item item=qualityRoller.Create(entry,target.Table);
                                target.Storage.items.tryAddItem(item);
                                int after=target.Storage.items.getItemCount();
                                if(after==before+1)
                                {
                                    qualityRoller.Record(item);
                                    copiesInserted[entry.ItemId]=used+1;
                                    insertedHere++;active.LootItemsInserted++;universalItems++;diversity.Record(entry.ItemId);
                                    RefreshPacking(target,footprints,ref packingLost);
                                }
                                else if(after==before)
                                {
                                    rejected++;rejectedIds.Add(entry.ItemId);
                                    if(target.Packing!=null && footprints[entry.ItemId].W>0 && footprints[entry.ItemId].H>0)precheckedRejects++;
                                    RefreshPacking(target,footprints,ref packingLost);
                                }
                                else throw new InvalidOperationException("Unexpected storage count change.");
                            }
                            if(insertedHere==start)break;
                        }
                    }
                    if(insertedHere<share && !AnyFit(target,entries,footprints))capacityStops++;
                    if(!target.RifleRack)tierItemTotals[targetRank<0?4:targetRank]+=insertedHere;
                    if(target.QuantityMinimum>0 && insertedHere>=target.QuantityMinimum)minimumMet++;
                    if(target.UniversalMinimum>0 && insertedHere>=target.UniversalMinimum)universalMet++;
                    if(plannedAllocation)
                    {
                        // Reuse only unspent planned budget, in later containers.
                        // Never exceed the rolled target or revisit old storage.
                        unused+=target.Planned-insertedHere;
                        if(settings.VariableContainerLootEnabled && target.FillBand==2 && insertedHere==target.Desired)fullReached++;
                    }
                    if (insertedHere > 0){filled++;if(target.RifleRack)racksFilled++;}
                    else unfilled++;
                }
                if(vaultTarget!=null && ActiveBaseManager.IsAlive(vaultTarget.Piece) && vaultTarget.Storage!=null &&
                    vaultTarget.Storage.items!=null &&
                    ActiveBasePersistence.Matches(vaultTarget.Piece,vaultTarget.Piece.Fingerprint) &&
                    vaultTarget.Storage.items.getItemCount()==BlacksiteManager.RewardItemCount)
                {
                    int guns=0,drums=0;
                    for(int i=0;i<BlacksiteManager.RewardItemCount;i++)
                    {
                        var jar=vaultTarget.Storage.items.getItem((byte)i);
                        if(jar==null || jar.item==null)continue;
                        if(jar.item.id==BlacksiteManager.WeaponId)guns++;
                        if(jar.item.id==BlacksiteManager.AmmoId && jar.item.amount>0)drums++;
                    }
                    vaultVerified=guns==1 && drums==BlacksiteManager.SpareDrumCount;
                }
                if(blacksite && !vaultVerified)throw new InvalidOperationException("Exclusive Blacksite weapon and five loaded spare drums were not verified; inspect the tracked raid.");
                active.LootCompleted = true;
            }
            catch (Exception ex)
            {
                issue = ex.Message;
                Rocket.Core.Logging.Logger.LogError("RaidableBases loot stopped for #" + active.Id + ": " + ex);
            }
            finally
            {
                // Never retry a partial fill. The marker was already persisted.
                ActiveBasePersistence.Save();
            }

            return "Loot " + table.Name + ": " + active.LootItemsInserted +
                " inserted, " + filled + " containers filled, " + rejected +
                " native inventory rejects" + (targets.Count == 0 ? " | No empty verified storage found." : ".") +
                (" | Decoys: "+(decoys+dedicatedDecoys)+" (dedicated "+dedicatedDecoys+") | Jackpot rolls: "+jackpots) +
                (" | Loot targets "+limit+"/"+verifiedStorage+" verified containers; "+(verifiedStorage-limit)+" outside population cap") +
                (settings.VariableContainerLootEnabled?" | Fill plans S/H/F "+bands[0]+"/"+bands[1]+"/"+bands[2]+
                    " | Planned cap "+planned+" | Full targets reached "+fullReached+"/"+bands[2]:"")+
                (settings.MixedContainerLootEnabled?" | Tier targets E/M/H/Elite/Other "+tierCounts[0]+"/"+tierCounts[1]+"/"+tierCounts[2]+"/"+tierCounts[3]+"/"+tierCounts[4]:"")+
                (verifiedRacks+dedicatedRackDecoys>0?" | Gun racks "+racksFilled+"/"+racks+" filled ("+emptyRacks+
                    " no eligible guns; "+(verifiedRacks-selectedRacks)+" outside cap; "+(selectedRacks-racks+dedicatedRackDecoys)+" decoys)":"")+
                (settings.LootQuantityBalancingEnabled?" | Quantity minimums "+minimumMet+"/"+minimumTargets+
                    " | Extra-roll items "+extraItems+" | Partial top-up "+partialItems+"/"+partialAttempts+
                    " | Ordinary items E/M/H/Elite/Other "+string.Join("/",tierItemTotals)+
                    " | Allocated "+string.Join("/",tierAllocatedTotals):"")+
                (settings.MinimumItemsPerContainer>0?" | Universal minimum "+universalMet+"/"+universalTargets+
                    " (clamped "+universalClamped+") | Minimum-fill items "+universalItems+"/"+universalAttempts:"")+
                (settings.LootDiversityEnabled || settings.LootEliteOnlyItemCap>0?" | Diversity unique "+diversity.Unique+" | Repeated copies "+diversity.Repeats+" | Cross-container repeat IDs "+diversity.CrossContainerIds:"")+
                (settings.LootCapacityAwareEnabled?" | Packing skips "+fitSkips+" | Capacity stops "+capacityStops+
                    " | Caps trimmed "+capacityTrimmed+" | No-fit targets "+capacityEmpty+
                    " | Grid unavailable/lost "+packingFallback+"/"+packingLost+" | Rejects after fit "+precheckedRejects:"")+
                " | Fallback filled "+fallbackFilled+" ("+fallbackAttempts+" attempts) | Empty: "+budgetEmpty+
                " budget, "+(noPool+emptyRacks)+" no eligible pool, "+capacityEmpty+" no physical fit, "+unfilled+" chance/fit/attempt limit, "+invalidEmpty+" invalid"+
                (wetReward || skyReward?" | Special reward budget "+rewardPercent+"% (cap "+itemBudget+")"+
                    (wetReward?" | Deep cover "+(deep?"verified":"no bonus")+" | Rare variant "+(rare?"yes":"no")+
                     " | Reward "+rewardLabel+" | Diving cache "+divingLabel:""):"")+
                (blacksite?" | Blacksite elite lockers: "+table.Name+" | Dedicated budget "+itemBudget+" | Blacksite exclusive vault: "+(vaultVerified?"Shadowstalker Mk. II + 5 loaded spare drums verified":"REWARD NOT VERIFIED; inspect raid"):"")+
                qualityRoller.Summary()+
                (issue == null ? "" : " | Stopped: " + issue);
        }

        private static List<Target> SelectSkyLootTargets(List<Target> source,int limit)
        {
            var selected=new List<Target>();
            if(limit<=0 || source.Count==0)return selected;
            Target guaranteed=null;
            foreach(var t in source)
                if(guaranteed==null ||
                    (t.Slot.Role=="treasure" && guaranteed.Slot.Role!="treasure") ||
                    ((t.Slot.Role=="treasure")==(guaranteed.Slot.Role=="treasure") &&
                     t.Slot.Floor>guaranteed.Slot.Floor))guaranteed=t;
            selected.Add(guaranteed);
            var chosen=new HashSet<Target>{guaranteed};
            var floorCounts=new Dictionary<int,int>{{guaranteed.Slot.Floor,1}};
            while(selected.Count<limit)
            {
                Target best=null;
                int bestCount=int.MaxValue,bestGap=-1;
                foreach(var t in source)
                {
                    if(chosen.Contains(t))continue;
                    int count;floorCounts.TryGetValue(t.Slot.Floor,out count);
                    int gap=int.MaxValue;
                    foreach(int floor in floorCounts.Keys)
                        gap=Math.Min(gap,Math.Abs(floor-t.Slot.Floor));
                    // Cover unrepresented stories first, then spread remaining
                    // targets. Existing shuffled order breaks exact ties.
                    if(count<bestCount || (count==bestCount && gap>bestGap))
                    {best=t;bestCount=count;bestGap=gap;}
                }
                if(best==null)break;
                chosen.Add(best);selected.Add(best);
                floorCounts[best.Slot.Floor]=bestCount+1;
            }
            return selected;
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                T value = list[i];
                list[i] = list[j];
                list[j] = value;
            }
        }
    }
}
