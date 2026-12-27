using System;
using System.Collections.Generic;

namespace RaidableBases.Managers
{
    // Pure deterministic grid planner. Does not reference Unity or the world.
    internal static class ProceduralLayout
    {
        internal const int MinCells = 1;
        internal const int MaxCells = 12; // ground layouts retain their existing maximum
        internal const int UnderwaterSpecializedMaxCells = 16;
        internal const int SkyMaxCells = 25; // 5x5 supported square footprint
        internal const int MaxSpan = 5;
        internal const int Grid = 11;
        internal static readonly int[] Dx = { 0, 1, 0, -1 };
        internal static readonly int[] Dz = { 1, 0, -1, 0 };

        internal sealed class Plan
        {
            public bool[,] Cells = new bool[Grid, Grid];
            public int Count;
            public int MinX, MaxX, MinZ, MaxZ;
            public int DoorX, DoorZ, DoorSide;
            public List<int> LootCells = new List<int>();
            public int Seed;
            public ProceduralArchetypes.Profile Archetype;
            public int Contains(int x, int z)
            {
                return x >= 0 && z >= 0 && x < Grid && z < Grid && Cells[x, z] ? 1 : 0;
            }
        }

        // Explicit PRNG makes seeds reproducible even if .NET Random changes.
        private sealed class Rng
        {
            private uint state;
            public Rng(int seed)
            {
                state = unchecked((uint)seed) ^ 0x9E3779B9u;
                if (state == 0) state = 1;
            }
            public int Next(int count)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (int)(state % (uint)count);
            }
        }

        internal static Plan Generate(int count, int seed)
        {
            return Generate(count, seed, ProceduralArchetypes.Legacy);
        }

        internal static Plan Generate(int count, int seed, ProceduralArchetypes.Profile profile)
        {
            if (profile == null || !profile.Allows(count))
                throw new ArgumentException("Invalid cell count for archetype. Use /rb archetypes.");
            int maxCells=profile.IsSpecializedUnderwater?UnderwaterSpecializedMaxCells:(profile.IsSkybase?SkyMaxCells:MaxCells);
            if (count < MinCells || count > maxCells)
                throw new ArgumentException("Cells must be 1-"+maxCells+".");
            Rng rng = new Rng(seed);
            Plan plan = new Plan { Count = 1, Seed = seed, Archetype = profile, MinX = 5, MaxX = 5, MinZ = 5, MaxZ = 5 };
            plan.Cells[5, 5] = true;
            if (profile.IsSkybase && count==SkyMaxCells)
            {
                // A full-size 25-cell request is exactly a centered 5x5
                // square. Guarantee a supported 3x3 interior roof area
                // with room for a separate perimeter shaft. Entrance and
                // interior partitions still vary by seed.
                plan.MinX=plan.MinZ=3;plan.MaxX=plan.MaxZ=7;
                for(int x=3;x<=7;x++)for(int z=3;z<=7;z++)plan.Cells[x,z]=true;
                plan.Count=SkyMaxCells;
            }
            else if (profile.Style == ProceduralArchetypes.Shape.Warehouse && count > 1)
                BuildWarehouse(plan, count, rng);
            else if (count>1)
                BuildPattern(plan,count,rng,profile);
            while (plan.Count < count)
            {
                List<int> candidates = new List<int>();
                List<int> weights = new List<int>();
                for (int x = 0; x < Grid; x++)
                for (int z = 0; z < Grid; z++)
                {
                    if (plan.Cells[x, z]) continue;
                    if (Math.Max(x, plan.MaxX) - Math.Min(x, plan.MinX) >= profile.Span ||
                        Math.Max(z, plan.MaxZ) - Math.Min(z, plan.MinZ) >= profile.Span) continue;
                    int neighbors = 0;
                    for (int s = 0; s < 4; s++)
                        if (plan.Contains(x + Dx[s], z + Dz[s]) != 0) neighbors++;
                    if (neighbors == 0) continue;
                    plan.Cells[x, z] = true;
                    bool hole = HasHole(plan);
                    plan.Cells[x, z] = false;
                    if (!hole)
                    {
                        candidates.Add(x * Grid + z);
                        int width = Math.Max(x,plan.MaxX)-Math.Min(x,plan.MinX)+1;
                        int depth = Math.Max(z,plan.MaxZ)-Math.Min(z,plan.MinZ)+1;
                        int voids = width*depth-(plan.Count+1);
                        int weight = 1;
                        if (profile.Style == ProceduralArchetypes.Shape.Compact)
                            weight = Math.Max(1, 8 + 4*neighbors - 2*voids);
                        else if (profile.Style == ProceduralArchetypes.Shape.Dense)
                            weight = Math.Max(1, 18 + 12*neighbors - 9*voids);
                        else if (profile.Style == ProceduralArchetypes.Shape.Sprawling)
                            weight = 2 + 6*(4-neighbors) + 2*voids;
                        weights.Add(weight);
                    }
                }
                if (candidates.Count == 0) throw new InvalidOperationException("Layout cannot grow without holes.");
                // Legacy preserves the exact original random choice and seeds.
                int index = profile.Style == ProceduralArchetypes.Shape.Legacy
                    ? rng.Next(candidates.Count) : WeightedIndex(weights,rng);
                int key = candidates[index];
                int cx = key / Grid, cz = key % Grid;
                plan.Cells[cx, cz] = true;
                plan.Count++;
                plan.MinX = Math.Min(plan.MinX, cx);
                plan.MaxX = Math.Max(plan.MaxX, cx);
                plan.MinZ = Math.Min(plan.MinZ, cz);
                plan.MaxZ = Math.Max(plan.MaxZ, cz);
            }

            List<int> exterior = new List<int>();
            for (int x = plan.MinX; x <= plan.MaxX; x++)
            for (int z = plan.MinZ; z <= plan.MaxZ; z++)
            {
                if (!plan.Cells[x,z]) continue;
                for (int s = 0; s < 4; s++)
                    if (plan.Contains(x + Dx[s], z + Dz[s]) == 0)
                        exterior.Add((x * Grid + z) * 4 + s);
            }
            if(profile.IsSpecializedUnderwater && count>1)
            {
                // Prefer a peripheral end/corner, not the middle of the corridor.
                var ends=new List<int>();int best=5;
                foreach(int edge in exterior)
                {
                    int k=edge/4,degree=0;
                    for(int side=0;side<4;side++)
                        degree+=plan.Contains(k/Grid+Dx[side],k%Grid+Dz[side]);
                    if(degree>best)continue;
                    if(degree<best){best=degree;ends.Clear();}
                    ends.Add(edge);
                }
                if(ends.Count>0)exterior=ends;
            }
            int door = exterior[rng.Next(exterior.Count)];
            plan.DoorSide = door % 4;
            int doorCell = door / 4;
            plan.DoorX = doorCell / Grid;
            plan.DoorZ = doorCell % Grid;

            // BFS from entrance: put storage in the farthest reachable cell(s).
            int[,] distance = new int[Grid, Grid];
            for (int x = 0; x < Grid; x++)
            for (int z = 0; z < Grid; z++) distance[x,z] = -1;
            Queue<int> work = new Queue<int>();
            work.Enqueue(doorCell);
            distance[plan.DoorX,plan.DoorZ] = 0;
            List<int> reachable = new List<int>();
            while (work.Count > 0)
            {
                int key = work.Dequeue();
                reachable.Add(key);
                int x = key / Grid, z = key % Grid;
                for (int s = 0; s < 4; s++)
                {
                    int nx = x + Dx[s], nz = z + Dz[s];
                    if (plan.Contains(nx,nz) == 0 || distance[nx,nz] >= 0) continue;
                    distance[nx,nz] = distance[x,z] + 1;
                    work.Enqueue(nx * Grid + nz);
                }
            }
            if (reachable.Count != count) throw new InvalidOperationException("Disconnected layout.");
            reachable.Sort((a,b) =>
            {
                int compare = distance[b/Grid,b%Grid].CompareTo(distance[a/Grid,a%Grid]);
                return compare != 0 ? compare : a.CompareTo(b);
            });
            int storageCount = Math.Min(count,profile.StorageCount(count));
            for (int i = 0; i < storageCount; i++) plan.LootCells.Add(reachable[i]);
            return plan;
        }

        private static int WeightedIndex(List<int> weights, Rng rng)
        {
            int total=0;
            foreach (int weight in weights) total+=weight;
            int roll=rng.Next(total);
            for (int i=0;i<weights.Count;i++)
            {
                roll-=weights[i];
                if (roll<0) return i;
            }
            throw new InvalidOperationException("Invalid layout weights.");
        }

        // Ordered connected cells, x*10+z, within a 5x5 local pad.
        // Two growth variants per new style; seed selects variant, rotation
        // and reflection. Every allowed prefix is connected and hole-free.
        // Original profiles return before consuming any extra PRNG draws.
        private static int[][] Patterns(ProceduralArchetypes.Shape style)
        {
            switch(style)
            {
                case ProceduralArchetypes.Shape.Watchtower:
                    return new[] {new[]{11,21,22,12,13,23},new[]{11,12,13,22,21,23}};
                case ProceduralArchetypes.Shape.Longhouse:
                    return new[] {new[]{0,10,20,30,40,41,31,21,11,1},new[]{0,10,20,30,31,21,11,1,40,41}};
                case ProceduralArchetypes.Shape.Blacksite:
                    return new[] {new[]{11,10,12,1,21,0,2,20,22}};
                case ProceduralArchetypes.Shape.Fortress:
                    return new[] {new[]{0,10,20,30,40,1,41,2,42,3,43,4},new[]{10,20,30,11,31,12,32,13,33,0,40,14}};
                case ProceduralArchetypes.Shape.Safehouse:
                    return new[] {new[]{0,10,20,1,2,3,11,21},new[]{0,1,2,10,20,30,31,21}};
                case ProceduralArchetypes.Shape.Checkpoint:
                    return new[] {new[]{20,21,22,23,13,33,3,43,10},new[]{21,22,23,13,33,20,3,43,30}};
                case ProceduralArchetypes.Shape.Outpost:
                    return new[] {new[]{22,12,32,21,23,11,33,13,31},new[]{22,12,32,21,23,2,42,20,24}};
                case ProceduralArchetypes.Shape.SubBunker:
                    return new[] {new[]{11,12,21,22,10,20,13,23},new[]{11,21,12,22,31,32,20,30}};
                case ProceduralArchetypes.Shape.SubLab:
                    return new[] {new[]{20,21,22,23,24,12,32,10,34,14},new[]{20,21,22,23,24,11,33,10,13,34}};
                case ProceduralArchetypes.Shape.SubVault:
                    return new[] {new[]{0,10,20,30,40,41,42,32},new[]{0,1,2,3,4,14,24,23}};
                case ProceduralArchetypes.Shape.SubCompound:
                    return new[] {new[]{20,21,22,23,24,10,0,1,34,44,43,33},new[]{2,12,22,32,42,1,0,10,43,44,34,33}};
                case ProceduralArchetypes.Shape.SubFortress:
                    return new[] {new[]{11,12,21,22,10,20,31,32,13,23,33,30,0,1,2,3},new[]{0,10,20,30,1,11,21,31,2,12,22,32,3,13,23,33}};
                default: return null;
            }
        }

        private static void BuildPattern(Plan plan,int count,Rng rng,ProceduralArchetypes.Profile profile)
        {
            int[][] choices=Patterns(profile.Style);
            if(choices==null)return;
            int[] pattern=choices[rng.Next(choices.Length)];
            if(count>pattern.Length)throw new InvalidOperationException("Archetype pattern too small.");
            int rotation=rng.Next(4);
            bool mirror=rng.Next(2)==1;
            plan.Cells=new bool[Grid,Grid];
            plan.Count=0;
            plan.MinX=Grid;plan.MinZ=Grid;plan.MaxX=0;plan.MaxZ=0;
            for(int i=0;i<count;i++)
            {
                int x=pattern[i]/10-2,z=pattern[i]%10-2;
                if(mirror)x=-x;
                for(int r=0;r<rotation;r++){int previous=x;x=-z;z=previous;}
                x+=5;z+=5;
                if(plan.Contains(x,z)!=0)throw new InvalidOperationException("Archetype pattern repeated a cell.");
                plan.Cells[x,z]=true;
                plan.Count++;
                plan.MinX=Math.Min(plan.MinX,x);plan.MinZ=Math.Min(plan.MinZ,z);
                plan.MaxX=Math.Max(plan.MaxX,x);plan.MaxZ=Math.Max(plan.MaxZ,z);
            }
            if(plan.Count!=count || plan.MaxX-plan.MinX>=profile.Span ||
                plan.MaxZ-plan.MinZ>=profile.Span || HasHole(plan))
                throw new InvalidOperationException("Archetype pattern invalid.");
            // Existing exterior entrance selection and BFS verify connectivity
            // and assign loot hints after this returns.
        }

        private static void BuildWarehouse(Plan plan, int count, Rng rng)
        {
            // A rectangular hall with an optional partly filled final row.
            // Choose one of the feasible widths, orientation and row offset.
            List<int> widths=new List<int>();
            for (int w=2;w<=3;w++)
                if ((count+w-1)/w<=5) widths.Add(w);
            int width=widths[rng.Next(widths.Count)];
            int rows=(count+width-1)/width;
            bool transpose=rng.Next(2)==1;
            int remainder=count%width;
            int shift=remainder==0 ? 0 : rng.Next(width-remainder+1);
            plan.Cells=new bool[Grid,Grid];
            plan.Count=0; plan.MinX=Grid; plan.MinZ=Grid; plan.MaxX=0; plan.MaxZ=0;
            for (int row=0;row<rows;row++)
            {
                int first=row==rows-1 && remainder!=0 ? shift : 0;
                int end=row==rows-1 && remainder!=0 ? first+remainder : width;
                for (int col=first;col<end;col++)
                {
                    int x=3+(transpose?row:col),z=3+(transpose?col:row);
                    plan.Cells[x,z]=true;plan.Count++;
                    plan.MinX=Math.Min(plan.MinX,x);plan.MaxX=Math.Max(plan.MaxX,x);
                    plan.MinZ=Math.Min(plan.MinZ,z);plan.MaxZ=Math.Max(plan.MaxZ,z);
                }
            }
            if (plan.Count!=count || HasHole(plan))
                throw new InvalidOperationException("Warehouse layout invalid.");
        }

        internal static bool HasHole(Plan plan)
        {
            // The 11x11 grid starts at center, bounded to 5x5; its border is
            // always empty. Flood exterior empty cells and reject enclosed holes.
            bool[,] visited = new bool[Grid, Grid];
            Queue<int> queue = new Queue<int>();
            queue.Enqueue(0);
            visited[0,0] = true;
            while (queue.Count > 0)
            {
                int key = queue.Dequeue();
                int x = key / Grid, z = key % Grid;
                for (int s = 0; s < 4; s++)
                {
                    int nx = x + Dx[s], nz = z + Dz[s];
                    if (nx < 0 || nz < 0 || nx >= Grid || nz >= Grid ||
                        visited[nx,nz] || plan.Cells[nx,nz]) continue;
                    visited[nx,nz] = true;
                    queue.Enqueue(nx * Grid + nz);
                }
            }
            for (int x = 0; x < Grid; x++)
            for (int z = 0; z < Grid; z++)
                if (!plan.Cells[x,z] && !visited[x,z]) return true;
            return false;
        }

        internal static List<string> Rows(Plan plan)
        {
            List<string> rows = new List<string>();
            for (int z = plan.MaxZ; z >= plan.MinZ; z--)
            {
                string row = "";
                for (int x = plan.MinX; x <= plan.MaxX; x++)
                {
                    int key = x * Grid + z;
                    char symbol = !plan.Cells[x,z] ? '.' :
                        x == plan.DoorX && z == plan.DoorZ ?
                        (plan.LootCells.Contains(key) ? 'B' : 'D') :
                        plan.LootCells.Contains(key) ? 'L' : '#';
                    row += symbol + " ";
                }
                rows.Add(row.TrimEnd());
            }
            return rows;
        }
    }
}
