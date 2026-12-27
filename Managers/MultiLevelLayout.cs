using System;
using System.Collections.Generic;

namespace RaidableBases.Managers
{
    // All edges are canonical: each shared wall is emitted only once.
    internal sealed class MultiLevelLayout
    {
        private const int G = ProceduralLayout.Grid;
        internal const int MaxStories = 10;
        internal const int ExtendedTowerMinStories = 7;
        internal const int DefaultPieceLimit = 500;
        // Absolute ceiling shared by site validation and random-site search.
        internal const int MaxPieceLimit = 2500;
        // Snapshot the configured budget during Build; all generation stages share it.
        public int PieceLimit = DefaultPieceLimit;
        // Snapshot at build time; 0 leaves earlier behavior intact.
        public int TallInteriorLimit;
        internal const int ImprovedLayoutMinStories = 4;
        // A full rooftop is a mode, not a fixed rampart count.
        // Ground: up to 12 core + 4 honeycomb cells, perimeter <= 34.
        // Mega skybases retain the full modes across the larger footprint;
        // numeric commands and ground event limits remain 0-34.
        internal const int FullRamparts = -2;
        internal const int RampartLimit = 34;
        internal const int FullTriangles = -2;
        internal const int TriangleLimit = 34;
        public ProceduralLayout.Plan Core, Footprint;
        public int Stories, Entrance, Shaft = -1, ExtraDoors;
        public int BlacksiteVaultCell=-1;
        public HashSet<int> Buffers = new HashSet<int>();
        public HashSet<int> Doors = new HashSet<int>();
        public HashSet<int> Walls = new HashSet<int>();
        public List<int> Loot = new List<int>();
        public int Setback, TriangleCount, RampartCount;
        public bool StackTriangles;
        public bool SkyRoofAccess, SkyRoofAccessExplicit, SkyAllowRampartRemoval;
        public int SkyLandingPadSize;
        public string SkyLandingPadReport="Disabled";
        public readonly HashSet<int> SkyLandingPad=new HashSet<int>();
        public int SkyPadTrimmedRamparts;
        public List<HashSet<int>> Levels;
        public List<int> TriangleEdges = new List<int>();
        public List<int> RampartEdges = new List<int>();
        private List<HashSet<int>> floorDoors, floorWalls;
        public int StairA=-1,StairB=-1,StairSide;
        public string VerticalAccessReport="Ladder plan (stairs resolved during build)";
        public bool UsesStairs { get { return StairA>=0; } }
        public bool IsAccessCell(int k)
        {return UsesStairs?k==StairA || k==StairB:Shaft>=0 && k==Shaft/4;}
        private bool StairEdge(int edge)
        {return UsesStairs && edge==Shared(StairA,StairSide);}
        public bool TryFindStairBay(int minimum,out int a,out int side)
        {
            a=-1;side=-1;
            if(Stories<2 || Core.Count<minimum)return false;
            var cells=new HashSet<int>();
            int top=Stories-1;
            for(int x=Core.MinX;x<=Core.MaxX;x++)for(int z=Core.MinZ;z<=Core.MaxZ;z++)
                if(Core.Contains(x,z)!=0 && ContainsAt(top,Key(x,z)))cells.Add(Key(x,z));
            // At least one ordinary core cell must survive beside the two-cell bay.
            if(cells.Count<3)return false;
            var edges=new List<int>();var preferred=new List<int>();
            foreach(int k in Sorted(cells))for(int s=0;s<4;s++)
            {
                int n=Adj(k,s);
                if(!cells.Contains(n) || k==Entrance/4 || n==Entrance/4 || Edge(k,s)!=Shared(k,s))continue;
                bool supported=true;
                for(int f=0;f<Stories;f++)
                    if(!ContainsAt(f,k) || !ContainsAt(f,n)){supported=false;break;}
                if(!supported)continue;
                int edge=Edge(k,s);edges.Add(edge);
                if(k==Shaft/4 || n==Shaft/4)preferred.Add(edge);
            }
            if(preferred.Count>0)edges=preferred;
            if(edges.Count==0)return false;
            int pick=edges[new Random(Core.Seed ^ 0x3257A9).Next(edges.Count)];
            a=pick/4;side=pick%4;
            return true;
        }
        public void ReserveStairBay(int a,int side)
        {
            StairA=a;StairSide=side;StairB=Adj(a,side);
            Loot.RemoveAll(k=>IsAccessCell(k) || !ContainsAt(Stories-1,k));
            if(Loot.Count==0)
                for(int x=Core.MinX;x<=Core.MaxX && Loot.Count==0;x++)
                for(int z=Core.MinZ;z<=Core.MaxZ && Loot.Count==0;z++)
                {
                    int k=Key(x,z);
                    if(Core.Contains(x,z)!=0 && ContainsAt(Stories-1,k) && !IsAccessCell(k))Loot.Add(k);
                }
        }

        public bool ImprovedVertical { get { return Stories>=ImprovedLayoutMinStories; } }
        private HashSet<int> DoorsAt(int floor) { return floorDoors==null?Doors:floorDoors[floor]; }
        private HashSet<int> WallsAt(int floor) { return floorWalls==null?Walls:floorWalls[floor]; }
        // Every traversable transition from the protected two-cell bay to
        // an ordinary room must be a door. Keep existing solid walls and
        // keep the A/B shared edge open for the actual flight/landing.
        public bool IsStairBoundary(int floor,int edge)
        {
            if(!UsesStairs)return false;
            int a=edge/4,b=Adj(a,edge%4);
            return ContainsAt(floor,a) && ContainsAt(floor,b) &&
                (IsAccessCell(a)!=IsAccessCell(b));
        }
        public bool HasDoorAt(int floor,int edge)
        {
            if(StairEdge(edge))return false;
            return DoorsAt(floor).Contains(edge) ||
                (IsStairBoundary(floor,edge) && !WallsAt(floor).Contains(edge));
        }
        public bool HasWallAt(int floor,int edge) { return !StairEdge(edge) && WallsAt(floor).Contains(edge); }
        public int DoorCountAt(int floor)
        {
            int count=0;
            for(int x=Footprint.MinX;x<=Footprint.MaxX;x++)for(int z=Footprint.MinZ;z<=Footprint.MaxZ;z++)
            {
                int k=Key(x,z);
                if(!ContainsAt(floor,k))continue;
                for(int s=0;s<4;s++)
                {
                    int edge=Edge(k,s);
                    if(edge==Shared(k,s) && ContainsAt(floor,Adj(k,s)) && HasDoorAt(floor,edge))count++;
                }
            }
            return count;
        }
        public int StairDoorCountAt(int floor)
        {
            if(!UsesStairs)return 0;
            int count=0;
            foreach(int k in new[]{StairA,StairB})for(int s=0;s<4;s++)
            {
                int edge=Shared(k,s);
                if(IsStairBoundary(floor,edge) && HasDoorAt(floor,edge))count++;
            }
            return count;
        }
        public string StairDoorsPerFloor
        {
            get {var counts=new List<string>();for(int f=0;f<Stories;f++)counts.Add(StairDoorCountAt(f).ToString());return string.Join("/",counts.ToArray());}
        }
        public string DoorsPerFloor
        {
            get {var counts=new List<string>();for(int f=0;f<Stories;f++)counts.Add(DoorCountAt(f).ToString());return string.Join("/",counts.ToArray());}
        }
        public bool Rooftop { get { return RampartEdges.Count>0 || SkyRoofAccess; } }
        public bool ContainsAt(int floor,int k)
        {
            return Levels==null ? Footprint.Contains(k/G,k%G)!=0 : Levels[floor].Contains(k);
        }

        // Remove only exposed cells while preserving connectivity through
        // the existing doors/open edges and a continuous ladder shaft.
        public void ConfigureAdvanced(int setback,int triangles,int ramparts,bool stackTriangles=false)
        {
            if(setback<0 || setback>4 ||
                (triangles!=FullTriangles && (triangles<0 || triangles>TriangleLimit)) ||
                (ramparts!=FullRamparts && (ramparts<0 || ramparts>RampartLimit)))
                throw new ArgumentException("Setback must be 0-4; triangles and ramparts 0-34 or full.");
            Setback=setback;
            StackTriangles=stackTriangles;
            var ground=new HashSet<int>();
            for(int x=Footprint.MinX;x<=Footprint.MaxX;x++)for(int z=Footprint.MinZ;z<=Footprint.MaxZ;z++)
                if(Footprint.Contains(x,z)!=0)ground.Add(Key(x,z));
            if((ramparts!=0 || SkyRoofAccess) && Shaft<0)
            {
                var choices=new List<int>();
                foreach(int k in Sorted(ground))for(int s=0;s<4;s++)
                    if(!ground.Contains(Adj(k,s)) && Edge(k,s)!=Entrance)choices.Add(Edge(k,s));
                Shaft=choices[Pick(choices.Count)];
            }
            Levels=new List<HashSet<int>>{ground};
            for(int floor=1;floor<Stories;floor++)
            {
                var next=new HashSet<int>(Levels[floor-1]);
                for(int i=0;i<setback;i++)
                {
                    var choices=new List<int>();
                    foreach(int k in Sorted(next))
                    {
                        if(k==Shaft/4 || next.Count<=1)continue;
                        bool exterior=false;
                        for(int s=0;s<4;s++)if(!next.Contains(Adj(k,s)))exterior=true;
                        if(!exterior)continue;
                        next.Remove(k);
                        bool valid=ImprovedVertical?TallFloorValid(next):Connected(next,Shaft/4);
                        // Reserve a non-shaft core room when feasible.
                        bool loot=false;
                        int remainingCore=0;
                        foreach(int c in next)if(!Buffers.Contains(c))
                        {remainingCore++;if(c!=Shaft/4)loot=true;}
                        // Extended towers must not taper into a narrow one-room
                        // shaft. Retain up to four core cells throughout. Smaller
                        // archetypes keep all their original core cells.
                        if(Stories>=ExtendedTowerMinStories && remainingCore<Math.Min(4,Core.Count))valid=false;
                        next.Add(k);
                        if(valid && (loot || Core.Count==1))choices.Add(k);
                    }
                    if(choices.Count==0)break;
                    if(ImprovedVertical)
                    {
                        // Shed defensive buffers before shrinking usable core rooms.
                        var buffers=choices.FindAll(k=>Buffers.Contains(k));
                        if(buffers.Count>0)choices=buffers;
                    }
                    next.Remove(choices[Pick(choices.Count)]);
                }
                Levels.Add(next);
            }
            if(triangles==FullTriangles || triangles>4)
                DenseTriangles(ground,triangles);
            else
            {
                var triangleCandidates=new List<int>();
                foreach(int k in Sorted(ground))for(int s=0;s<4;s++)
                {
                    int e=Edge(k,s),n=Adj(k,s);
                    if(e==Entrance || ground.Contains(n))continue;
                    // Only isolated protrusions: reject squares beside outward
                    // target, except the square edge the triangle attaches to.
                    bool clear=true;
                    for(int dx=-1;dx<=1;dx++)for(int dz=-1;dz<=1;dz++)
                    {
                        int test=Key(n/G+dx,n%G+dz);
                        if(test!=k && ground.Contains(test))
                        {
                            // Adjacent squares along the anchor's row are safe
                            // only if they do not project into the outward row.
                            int tx=test/G-k/G,tz=test%G-k%G;
                            if(tx*ProceduralLayout.Dx[s]+tz*ProceduralLayout.Dz[s]>0)clear=false;
                        }
                    }
                    if(clear)triangleCandidates.Add(e);
                }
                while(TriangleEdges.Count<triangles && triangleCandidates.Count>0)
                {
                    int e=triangleCandidates[Pick(triangleCandidates.Count)], n=Adj(e/4,e%4);
                    TriangleEdges.Add(e);
                    triangleCandidates.RemoveAll(other=>{
                        int a=Adj(other/4,other%4);
                        return Math.Abs(a/G-n/G)<=1 && Math.Abs(a%G-n%G)<=1;
                    });
                }
            }
            TriangleCount=TriangleEdges.Count;
            var top=Levels[Stories-1];
            var roofChoices=new List<int>();
            foreach(int k in Sorted(top))for(int s=0;s<4;s++)
                if(!top.Contains(Adj(k,s)))roofChoices.Add(Edge(k,s));
            if(ramparts==FullRamparts)
            {
                // The final top-floor cell set is authoritative, including
                // setbacks and square honeycomb. Never place on shared edges.
                RampartEdges.AddRange(roofChoices);
            }
            else
            {
                // Preserve the existing seeded partial-selection behavior.
                while(RampartEdges.Count<ramparts && roofChoices.Count>0)
                {
                    int index=Pick(roofChoices.Count);RampartEdges.Add(roofChoices[index]);roofChoices.RemoveAt(index);
                }
            }
            if(SkyLandingPadSize>0)
            {
                ReserveSkyLandingPad(top);
                // A skipped deck must not force a rooftop hatch/calibration
                // when neither roof access nor parapets were requested.
                if(SkyLandingPad.Count==0 && !SkyRoofAccessExplicit && RampartEdges.Count==0)
                {
                    SkyRoofAccess=false;
                    if(Stories==1)Shaft=-1;
                }
            }
            RampartCount=RampartEdges.Count;
            if(ImprovedVertical)BuildUpperPartitions();
        }

        // Reserve an actual square of supported, solid roof cells. Never
        // use the hatch tile, and never delete a requested rampart unless
        // the operator explicitly enables that override. Prefer interior
        // decks (fewest exposed edges), even with partial/no parapets.
        private void ReserveSkyLandingPad(HashSet<int> top)
        {
            if(!Core.Archetype.IsSkybase || !SkyRoofAccess || Shaft<0 ||
                (SkyLandingPadSize!=2 && SkyLandingPadSize!=3))
                throw new InvalidOperationException("Invalid sky landing pad configuration.");
            int size=SkyLandingPadSize;
            var candidates=new List<List<int>>();
            int best=int.MaxValue,bestExposure=int.MaxValue;
            bool geometricFit=false;
            foreach(int origin in Sorted(top))
            {
                int x=origin/G,z=origin%G;
                if(x+size>G || z+size>G)continue;
                var cells=new List<int>();
                for(int dx=0;dx<size;dx++)for(int dz=0;dz<size;dz++)
                    cells.Add(Key(x+dx,z+dz));
                if(cells.Exists(k=>!top.Contains(k) || k==Shaft/4))continue;
                geometricFit=true;
                int trimmed=RampartEdges.FindAll(e=>cells.Contains(e/4)).Count;
                if(!SkyAllowRampartRemoval && trimmed>0)continue;
                int exposure=0;
                foreach(int k in cells)for(int side=0;side<4;side++)
                    if(!top.Contains(Adj(k,side)))exposure++;
                if(trimmed>best || (trimmed==best && exposure>bestExposure))continue;
                if(trimmed<best || exposure<bestExposure)
                {candidates.Clear();best=trimmed;bestExposure=exposure;}
                candidates.Add(cells);
            }
            SkyLandingPad.Clear();
            SkyPadTrimmedRamparts=0;
            if(candidates.Count==0)
            {
                // No partial deck. Keep the complete pre-selected parapet.
                // An impossible optional landing deck is not a failed base.
                SkyLandingPadReport=geometricFit?
                    "Skipped: deck would remove requested ramparts. Ramparts preserved.":
                    "Skipped: no supported "+size+"x"+size+" roof square outside the hatch. Ramparts preserved.";
                return;
            }
            foreach(int k in candidates[Pick(candidates.Count)])SkyLandingPad.Add(k);
            if(SkyAllowRampartRemoval)
                SkyPadTrimmedRamparts=RampartEdges.RemoveAll(e=>SkyLandingPad.Contains(e/4));
            SkyLandingPadReport=SkyPadTrimmedRamparts==0?
                "Placed: all requested ramparts preserved.":
                "Placed: "+SkyPadTrimmedRamparts+" ramparts cleared by explicit override.";
        }

        // Upper floors can use different partitions, but core rooms must
        // still be connected geometrically and each buffer must attach to core.
        private bool TallFloorValid(HashSet<int> cells)
        {
            int shaft=Shaft/4;
            if(Shaft<0 || !cells.Contains(shaft))return false;
            var core=new HashSet<int>();
            foreach(int k in cells)if(!Buffers.Contains(k))core.Add(k);
            if(core.Count==0)return false;
            var ordered=Sorted(core);
            int start=core.Contains(shaft)?shaft:ordered[0];
            var visited=new HashSet<int>{start};
            var queue=new Queue<int>();queue.Enqueue(start);
            while(queue.Count>0)
            {
                int k=queue.Dequeue();
                for(int s=0;s<4;s++)
                {
                    int n=Adj(k,s);
                    if(core.Contains(n) && visited.Add(n))queue.Enqueue(n);
                }
            }
            if(visited.Count!=core.Count)return false;
            foreach(int k in cells)if(Buffers.Contains(k))
            {
                bool attached=false;
                for(int s=0;s<4;s++)if(core.Contains(Adj(k,s)))attached=true;
                if(!attached)return false;
            }
            return true;
        }

        // Independently seeded per-floor topology. Ground retains its original
        // partition; every upper core spanning tree stays reachable from shaft.
        // Buffers are sealed from one another and have exactly one core door.
        private void BuildUpperPartitions()
        {
            floorDoors=new List<HashSet<int>>{Doors};
            floorWalls=new List<HashSet<int>>{Walls};
            for(int floor=1;floor<Stories;floor++)
            {
                var cells=new HashSet<int>();
                for(int x=Footprint.MinX;x<=Footprint.MaxX;x++)
                for(int z=Footprint.MinZ;z<=Footprint.MaxZ;z++)
                    if(ContainsAt(floor,Key(x,z)))cells.Add(Key(x,z));
                if(!TallFloorValid(cells))
                    throw new InvalidOperationException("Upper floor lost core/shaft connectivity.");
                var doors=new HashSet<int>();
                var walls=new HashSet<int>();
                var coreEdges=new List<int>();
                var random=new Random(unchecked(Core.Seed ^ (floor*0x1B873593)));
                foreach(int k in Sorted(cells))
                {
                    var links=new List<int>();
                    for(int s=0;s<4;s++)
                    {
                        int n=Adj(k,s);
                        if(!cells.Contains(n))continue;
                        int edge=Shared(k,s);
                        if(Buffers.Contains(k))
                        {
                            walls.Add(edge);
                            if(!Buffers.Contains(n))links.Add(edge);
                        }
                        else if(!Buffers.Contains(n) && edge==Edge(k,s))
                            coreEdges.Add(edge);
                    }
                    if(Buffers.Contains(k))doors.Add(links[random.Next(links.Count)]);
                }
                if(ExtraDoors>0)
                {
                    int[] parent=new int[G*G];
                    for(int i=0;i<parent.Length;i++)parent[i]=i;
                    var tree=new List<int>();
                    while(coreEdges.Count>0)
                    {
                        int i=random.Next(coreEdges.Count),edge=coreEdges[i];coreEdges.RemoveAt(i);
                        int a=edge/4,b=Adj(a,edge%4);
                        while(parent[a]!=a)a=parent[a];
                        while(parent[b]!=b)b=parent[b];
                        if(a==b)walls.Add(edge);else {parent[b]=a;tree.Add(edge);}
                    }
                    int count=Math.Min(ExtraDoors,tree.Count);
                    for(int i=0;i<count;i++)
                    {
                        int j=random.Next(tree.Count);doors.Add(tree[j]);tree.RemoveAt(j);
                    }
                }
                walls.ExceptWith(doors);
                floorDoors.Add(doors);floorWalls.Add(walls);
            }
            // Legacy (non-advanced) loot must not keep a hint on a floor
            // that has been set back. Retain surviving hints or a top core room.
            int top=Stories-1;
            Loot.RemoveAll(k=>!ContainsAt(top,k) || k==Shaft/4 || Buffers.Contains(k));
            if(Loot.Count==0)
                for(int x=Core.MinX;x<=Core.MaxX && Loot.Count==0;x++)
                for(int z=Core.MinZ;z<=Core.MaxZ && Loot.Count==0;z++)
                {
                    int k=Key(x,z);
                    if(Core.Contains(x,z)!=0 && ContainsAt(top,k) && k!=Shaft/4)Loot.Add(k);
                }
        }

        private int ChooseTallShaft(List<int> exterior)
        {
            // Prefer accessible exterior core cells away from the entrance;
            // the original exterior candidate list is a safe fallback.
            var preferred=new List<int>();int best=-1;
            foreach(int edge in exterior)
            {
                int k=edge/4;
                if(Buffers.Contains(k) || k==Entrance/4)continue;
                int degree=0;
                for(int s=0;s<4;s++)
                {
                    int n=Adj(k,s);
                    if(Core.Contains(n/G,n%G)!=0)degree++;
                }
                if(degree<best)continue;
                if(degree>best){preferred.Clear();best=degree;}
                preferred.Add(edge);
            }
            return preferred.Count>0?preferred[Pick(preferred.Count)]:exterior[Pick(exterior.Count)];
        }

        // Grid-space collision model. A cell has width 20; the conservative
        // triangle envelope extends to 31 from the anchor center (maximum
        // calibrated tip reach 1.55 widths) with extra tip lateral clearance.
        // Shared edges/corners may touch but positive-area overlaps are rejected.
        // This is a planning envelope, not a Unity collider/prefab fit test.
        private struct GridPoint
        {
            public int X,Z;
            public GridPoint(int x,int z){X=x;Z=z;}
        }

        private static GridPoint[] SquareEnvelope(int x,int z)
        {
            int cx=x*20,cz=z*20;
            return new GridPoint[]{new GridPoint(cx-10,cz-10),new GridPoint(cx+10,cz-10),
                new GridPoint(cx+10,cz+10),new GridPoint(cx-10,cz+10)};
        }

        private static GridPoint[] TriangleEnvelope(int edge)
        {
            int k=edge/4,s=edge%4;
            int cx=k/G*20,cz=k%G*20;
            int dx=ProceduralLayout.Dx[s],dz=ProceduralLayout.Dz[s];
            int tx=-dz,tz=dx;
            return new GridPoint[]{
                new GridPoint(cx+dx*10+tx*10,cz+dz*10+tz*10),
                new GridPoint(cx+dx*10-tx*10,cz+dz*10-tz*10),
                new GridPoint(cx+dx*31-tx*4,cz+dz*31-tz*4),
                new GridPoint(cx+dx*31+tx*4,cz+dz*31+tz*4)};
        }

        private static bool Separated(GridPoint[] a,GridPoint[] b)
        {
            for(int i=0;i<a.Length;i++)
            {
                var u=a[i];var v=a[(i+1)%a.Length];
                int nx=-(v.Z-u.Z),nz=v.X-u.X;
                int amin=int.MaxValue,amax=int.MinValue,bmin=int.MaxValue,bmax=int.MinValue;
                foreach(var p in a){int d=p.X*nx+p.Z*nz;amin=Math.Min(amin,d);amax=Math.Max(amax,d);}
                foreach(var p in b){int d=p.X*nx+p.Z*nz;bmin=Math.Min(bmin,d);bmax=Math.Max(bmax,d);}
                if(amax<=bmin || bmax<=amin)return true;
            }
            return false;
        }

        private static bool Overlaps(GridPoint[] a,GridPoint[] b)
        {return !Separated(a,b) && !Separated(b,a);}

        private void DenseTriangles(HashSet<int> ground,int requested)
        {
            var obstacles=new List<GridPoint[]>();
            foreach(int k in Sorted(ground))obstacles.Add(SquareEnvelope(k/G,k%G));
            // Keep the approach immediately outside the entrance clear,
            // including the next empty square along the doorway direction.
            int entry=Entrance/4,side=Entrance%4;
            int ex=entry/G,ez=entry%G;
            for(int i=1;i<=2;i++)
            {
                int x=ex+i*ProceduralLayout.Dx[side],z=ez+i*ProceduralLayout.Dz[side];
                if(x>=0 && x<G && z>=0 && z<G && ground.Contains(Key(x,z)))break;
                obstacles.Add(SquareEnvelope(x,z));
            }
            var candidates=new List<int>();
            foreach(int k in Sorted(ground))for(int s=0;s<4;s++)
                if(Edge(k,s)!=Entrance && !ground.Contains(Adj(k,s)))candidates.Add(Edge(k,s));
            // In full mode use stable edge order; numeric dense requests
            // remain seed-randomized. Every accepted envelope becomes an
            // obstacle, including at concave corners/near opposing edges.
            int limit=requested==FullTriangles?
                (Core.Archetype.IsSkybase?candidates.Count:TriangleLimit):requested;
            while(candidates.Count>0 && TriangleEdges.Count<limit)
            {
                int index=requested==FullTriangles?0:Pick(candidates.Count);
                int edge=candidates[index];candidates.RemoveAt(index);
                var envelope=TriangleEnvelope(edge);
                if(obstacles.Exists(other=>Overlaps(other,envelope)))continue;
                TriangleEdges.Add(edge);
                obstacles.Add(envelope);
            }
        }

        private static List<int> Sorted(HashSet<int> set)
        {var list=new List<int>(set);list.Sort();return list;}

        private bool Connected(HashSet<int> cells,int start)
        {
            if(!cells.Contains(start))return false;
            var visited=new HashSet<int>{start};var q=new Queue<int>();q.Enqueue(start);
            while(q.Count>0)
            {
                int k=q.Dequeue();
                for(int s=0;s<4;s++)
                {
                    int n=Adj(k,s);
                    if(cells.Contains(n) && !Walls.Contains(Shared(k,s)) && visited.Add(n))q.Enqueue(n);
                }
            }
            return visited.Count==cells.Count;
        }

        // Upper triangles reuse exactly the ground-floor footprint.
        // A setback ends the column; never start a triangle in midair.
        public List<int> TriangleEdgesAt(int floor)
        {
            var result=new List<int>();
            if(floor<0 || floor>=Stories || (floor>0 && !StackTriangles))return result;
            foreach(int edge in TriangleEdges)
            {
                bool supported=true;
                for(int story=0;story<=floor;story++)
                    if(!ContainsAt(story,edge/4)){supported=false;break;}
                if(supported)result.Add(edge);
            }
            return result;
        }

        public string Architecture
        {
            get
            {
                var counts=new List<string>();
                if(Levels!=null)foreach(var level in Levels)counts.Add(level.Count.ToString());
                var triangleCounts=new List<string>();
                if(StackTriangles)for(int floor=0;floor<Stories;floor++)
                    triangleCounts.Add(TriangleEdgesAt(floor).Count.ToString());
                return "Floor cells: "+(Levels==null?Footprint.Count+" x "+Stories:string.Join("/",counts.ToArray()))+
                    " | Triangles: "+(StackTriangles?string.Join("/",triangleCounts.ToArray())+" (per floor)":TriangleCount.ToString())+" | Ramparts: "+RampartCount+((ImprovedVertical||UsesStairs)?" | Doors/floor: "+DoorsPerFloor:"")+
                    (UsesStairs?" | Stairwell doors/floor: "+StairDoorsPerFloor:"");
            }
        }
        public static int Key(int x,int z) { return x*G+z; }
        public static int Adj(int k,int s) { return Key(k/G+ProceduralLayout.Dx[s],k%G+ProceduralLayout.Dz[s]); }
        public static int Edge(int k,int s) { return k*4+s; }
        public static int Shared(int k,int s) { return Math.Min(Edge(k,s),Edge(Adj(k,s),(s+2)%4)); }
        private uint state;
        private int Pick(int n) {
            state ^= state<<13; state ^= state>>17; state ^= state<<5;
            return (int)(state%(uint)n);
        }
        public static MultiLevelLayout Generate(ProceduralLayout.Plan core,int stories,int honey,int extras)
        {
            if (stories<1 || stories>MaxStories || honey<0 || honey>4 || extras<0 || extras>6)
                throw new ArgumentException("Stories 1-"+MaxStories+", honeycomb 0-4, extra doors 0-6.");
            if(core.Archetype.IsSkybase && core.Count+honey>ProceduralLayout.SkyMaxCells)
                throw new ArgumentException("Skybase core + square honeycomb cannot exceed 25 cells (5x5). Reduce square honeycomb; fullstack triangular honeycomb remains available.");
            var m = new MultiLevelLayout { Core=core, Stories=stories,
                state=unchecked((uint)core.Seed)^0xA19F3C7Du };
            if(m.state==0) m.state=1;
            if(core.Archetype.IsUnderwater)
                m.VerticalAccessReport=stories>1?"Swim shaft / locked underwater hatch (no ladder)":"No vertical access needed";
            var f = new ProceduralLayout.Plan { Cells=(bool[,])core.Cells.Clone(), Count=core.Count,
                MinX=core.MinX,MaxX=core.MaxX,MinZ=core.MinZ,MaxZ=core.MaxZ };
            m.Footprint=f;
            for(int i=0;i<honey;i++)
            {
                var candidates = new List<int>();
                for(int x=1;x<G-1;x++) for(int z=1;z<G-1;z++)
                {
                    if(f.Contains(x,z)!=0 || Math.Max(f.MaxX,x)-Math.Min(f.MinX,x)>=5 ||
                        Math.Max(f.MaxZ,z)-Math.Min(f.MinZ,z)>=5) continue;
                    bool adjacent=false;
                    for(int s=0;s<4;s++) if(core.Contains(x+ProceduralLayout.Dx[s],z+ProceduralLayout.Dz[s])!=0) adjacent=true;
                    if(!adjacent) continue;
                    f.Cells[x,z]=true; bool hole=ProceduralLayout.HasHole(f); f.Cells[x,z]=false;
                    if(!hole) candidates.Add(Key(x,z));
                }
                if(candidates.Count==0) throw new InvalidOperationException("Not enough honeycomb positions for this seed; reduce honeycomb or change seed.");
                int k=candidates[m.Pick(candidates.Count)], x2=k/G,z2=k%G;
                m.Buffers.Add(k);f.Cells[x2,z2]=true;f.Count++;
                f.MinX=Math.Min(f.MinX,x2); f.MaxX=Math.Max(f.MaxX,x2);
                f.MinZ=Math.Min(f.MinZ,z2); f.MaxZ=Math.Max(f.MaxZ,z2);
            }
            var exterior=new List<int>(); var bufferExterior=new List<int>();
            var coreEdges=new List<int>();
            for(int x=f.MinX;x<=f.MaxX;x++) for(int z=f.MinZ;z<=f.MaxZ;z++)
            {
                if(f.Contains(x,z)==0) continue;
                int k=Key(x,z);
                var links=new List<int>();
                for(int s=0;s<4;s++)
                {
                    int n=Adj(k,s);
                    if(f.Contains(n/G,n%G)==0)
                    {
                        exterior.Add(Edge(k,s)); if(m.Buffers.Contains(k)) bufferExterior.Add(Edge(k,s));
                    }
                    else if(m.Buffers.Contains(k))
                    {
                        m.Walls.Add(Shared(k,s));
                        if(!m.Buffers.Contains(n)) links.Add(Shared(k,s));
                    }
                    else if(!m.Buffers.Contains(n) && Edge(k,s)==Shared(k,s)) coreEdges.Add(Shared(k,s));
                }
                if(m.Buffers.Contains(k))
                {
                    int e=links[m.Pick(links.Count)]; m.Doors.Add(e);
                }
            }
            m.Walls.ExceptWith(m.Doors);
            m.Entrance=bufferExterior.Count>0 ? bufferExterior[m.Pick(bufferExterior.Count)] :
                Edge(Key(core.DoorX,core.DoorZ),core.DoorSide);
            if(stories>1)
            {
                exterior.Remove(m.Entrance);
                m.Shaft=(m.ImprovedVertical || core.Archetype.IsSpecializedUnderwater)?m.ChooseTallShaft(exterior):exterior[m.Pick(exterior.Count)];
            }
            // Reserve the center of the 3x3 rare core. The other eight
            // cells form a connected ring. Force one access edge into the
            // center, sealing the other three so it is not a through room.
            int vaultEdge=-1;
            if(core.Archetype.IsBlacksite)
            {
                if(core.Count!=9 || stories!=3 || honey<2 || extras!=6)
                    throw new ArgumentException("Blacksite requires 9 cells, 3 stories, at least 2 honeycomb and 6 extra doors.");
                int center=Key((core.MinX+core.MaxX)/2,(core.MinZ+core.MaxZ)/2);
                var links=new List<int>();
                for(int s=0;s<4;s++)
                {
                    int n=Adj(center,s);
                    if(core.Contains(n/G,n%G)==0)throw new InvalidOperationException("Blacksite interior vault has no surrounding core.");
                    int e=Shared(center,s);
                    if(!coreEdges.Contains(e))throw new InvalidOperationException("Blacksite vault edge unavailable.");
                    links.Add(e);coreEdges.Remove(e);
                }
                vaultEdge=links[m.Pick(links.Count)];
                foreach(int edge in links)if(edge!=vaultEdge)m.Walls.Add(edge);
                coreEdges.Add(vaultEdge);m.BlacksiteVaultCell=center;
            }
            // When extra doors are selected, close alternate core paths using a
            // spanning tree so the internal doors cannot all be bypassed.
            if(extras>0)
            {
                int[] parent=new int[G*G];for(int i=0;i<parent.Length;i++)parent[i]=i;
                var tree=new List<int>();
                while(coreEdges.Count>0)
                {
                    int index=m.Pick(coreEdges.Count), e=coreEdges[index];coreEdges.RemoveAt(index);
                    int a=e/4,b=Adj(a,e%4);
                    while(parent[a]!=a)a=parent[a];
                    while(parent[b]!=b)b=parent[b];
                    if(a==b)m.Walls.Add(e);else {parent[b]=a;tree.Add(e);}
                }
                m.ExtraDoors=Math.Min(extras,tree.Count);
                int placed=0;
                if(vaultEdge>=0)
                {
                    if(!tree.Remove(vaultEdge))throw new InvalidOperationException("Blacksite vault door lost from spanning tree.");
                    m.Doors.Add(vaultEdge);placed=1;
                }
                for(int i=placed;i<m.ExtraDoors;i++)
                {
                    int index=m.Pick(tree.Count);m.Doors.Add(tree[index]);tree.RemoveAt(index);
                }
            }
            foreach(int k in core.LootCells) if(m.Shaft<0 || k!=m.Shaft/4) m.Loot.Add(k);
            if(m.Loot.Count==0) for(int x=core.MinX;x<=core.MaxX && m.Loot.Count==0;x++)
                for(int z=core.MinZ;z<=core.MaxZ && m.Loot.Count==0;z++)
                    if(core.Contains(x,z)!=0 && Key(x,z)!=m.Shaft/4) m.Loot.Add(Key(x,z));
            if(m.ImprovedVertical)m.BuildUpperPartitions();
            return m;
        }
    }
}
