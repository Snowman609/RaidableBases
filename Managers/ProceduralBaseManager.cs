using System;
using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Calibration converts actual captured game transforms into a local square grid.
    // No hardcoded game item IDs, foundation size, or prefab pivot assumptions beyond
    // the explicit geometric validation performed below.
    internal static class ProceduralBaseManager
    {
        internal const string CalibrationName = "proc_calibration";
        internal const string GeneratedName = "procedural-wooden";

        internal sealed class Prototype
        {
            public BasePiece Piece;
            public Vector3 Offset;
            public Quaternion Rotation;
        }

        internal sealed class Palette
        {
            public float Spacing;
            public Prototype Floor, Roof, Doorway, Door, Storage, Ladder, Hatch;
            public float StoryHeight;
            public Prototype[] Walls = new Prototype[4];
            public Prototype[] Pillars = new Prototype[4];
            public int DoorSide;
            public bool HasPillars;
        }

        private sealed class Sample
        {
            public BasePiece Piece;
            public Vector3 Position;
            public Quaternion Rotation;
            public ItemAsset Asset;
        }

        internal static bool IsCalibration(string name)
        {
            return ProceduralArchetypes.IsCalibration(name);
        }

        // Use the loaded asset's build category, not an incomplete hardcoded ID
        // list. Generic categories can include non-furniture assets; the server
        // operator must check physical clearance and native interactions.
        // ItemStorageAsset and doors are classified separately before this check.
        private static readonly HashSet<string> InteriorFurnitureKinds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BARRICADE", "BED", "LIBRARY", "MANNEQUIN",
                "CLOCK", "STEREO", "SIGN", "SIGN_WALL", "NOTE",
                "TORCH", "SPOT", "OVEN", "CAMPFIRE", "BARREL_RAIN",
                "FREEFORM", "BARRICADE_WALL"
            };

        private static bool IsInteriorFurniture(ItemBarricadeAsset asset)
        {
            return asset != null && !(asset is ItemStorageAsset) &&
                InteriorFurnitureKinds.Contains(asset.build.ToString());
        }

        internal static Palette ReadCalibration()
        {
            return ReadCalibration(ProceduralArchetypes.Legacy);
        }

        internal static Palette ReadCalibration(ProceduralArchetypes.Profile profile, bool vertical = false, string storageTemplate = null, List<Prototype> roomProps = null, List<Prototype> extraRoomStorage = null, bool storageVariant = false)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            bool swimVertical=vertical && profile.IsUnderwater;
            bool multiStorage = extraRoomStorage != null;
            if (storageVariant && (!multiStorage || vertical || roomProps!=null))
                throw Invalid("Invalid dedicated storage sample context.");
            if (multiStorage && (vertical || (roomProps == null && !storageVariant)))
                throw Invalid("Multiple storage is only allowed in a dedicated storage or compatible multi-storage room sample.");
            BaseTemplate source = TemplateManager.Load(storageTemplate ?? (profile.Calibration + (vertical ? "_vertical" : "")));
            if (source == null || source.Pieces == null || (vertical ? (source.Pieces.Count != 16 && (!swimVertical || source.Pieces.Count != 15)) : source.Pieces.Count < 9 || source.Pieces.Count > (multiStorage ? (storageVariant ? 20 : 23) : roomProps == null ? 13 : 16)))
                throw Invalid(vertical ? (swimVertical ?
                    "Underwater vertical sample needs 15 pieces: ordinary 13-piece room with hole roof, snapped hatch and one upper pillar. An old 16-piece sample with ladder also works." :
                    "Vertical sample needs 16 pieces: ordinary 13-piece room with hole roof, plus ladder, snapped hatch and one upper pillar.") :
                    multiStorage ? (storageVariant ?
                    "Storage room sample: 13-20 pieces with four pillars and 1-8 containers (legacy single-container sample may omit pillars)." :
                    "Multi-storage room sample: 13-23 pieces, four pillars, 1-8 storage containers, up to 3 furniture props.") :
                    "Expected exactly 2 floors, 1 roof, 4 wall pieces, 1 door, 1 storage, optionally 4 pillars.");
            List<Sample> floors = new List<Sample>();
            List<Sample> roofs = new List<Sample>();
            List<Sample> walls = new List<Sample>();
            List<Sample> pillars = new List<Sample>();
            List<Sample> doors = new List<Sample>();
            List<Sample> storages = new List<Sample>();
            List<Sample> ladders = new List<Sample>();
            List<Sample> hatches = new List<Sample>();
            List<Sample> props = new List<Sample>();

            foreach (BasePiece piece in source.Pieces)
            {
                if (piece == null) throw Invalid("Null piece.");
                Guid guid;
                if (!Guid.TryParse(piece.AssetGuid, out guid))
                    throw Invalid("Invalid saved asset GUID.");
                ItemAsset asset = Assets.find(guid) as ItemAsset;
                if (asset == null || asset.id != piece.ItemId)
                    throw Invalid("Missing or changed item " + piece.ItemId + ".");
                Vector3 p = new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                Quaternion q = new Quaternion(piece.RotationX,piece.RotationY,piece.RotationZ,piece.RotationW);
                float norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
                if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z) || p.magnitude > 100 ||
                    !Finite(norm) || norm < .9f || norm > 1.1f)
                    throw Invalid("Invalid captured transform.");
                Sample item = new Sample { Piece=piece, Position=p, Rotation=q, Asset=asset };

                if (piece.IsBarricade)
                {
                    ItemBarricadeAsset barricade = asset as ItemBarricadeAsset;
                    if (barricade == null) throw Invalid("Invalid barricade asset.");
                    if (asset is ItemSentryAsset) throw Invalid("Sentry belongs in a dedicated active defense sample, not storage.");
                    if (asset is ItemStorageAsset) storages.Add(item);
                    else if (string.Equals(barricade.build.ToString(), "DOOR", StringComparison.OrdinalIgnoreCase))
                        doors.Add(item);
                    else if (vertical && string.Equals(barricade.build.ToString(), "LADDER", StringComparison.OrdinalIgnoreCase)) ladders.Add(item);
                    else if (vertical && string.Equals(barricade.build.ToString(), "HATCH", StringComparison.OrdinalIgnoreCase)) hatches.Add(item);
                    else if (!vertical && roomProps != null && IsInteriorFurniture(barricade))
                        props.Add(item);
                    else throw Invalid("Unexpected barricade " + piece.ItemId + " (build type " +
                        barricade.build.ToString() + ")" +
                        (vertical ? (swimVertical ? ". Use one door, crate and hatch; ladder optional." : ". Use one door, crate, ladder and hatch.") :
                        roomProps != null ? ". Unsupported interior furniture category. Use one door, one storage and up to three compatible props." :
                        ". Use one ordinary door and one crate."));
                }
                else
                {
                    ItemStructureAsset structure = asset as ItemStructureAsset;
                    if (structure == null) throw Invalid("Invalid structure asset.");
                    string kind = structure.construct.ToString().ToUpperInvariant();
                    if (kind == "FLOOR") floors.Add(item);
                    else if (kind == "ROOF") roofs.Add(item);
                    else if (kind == "WALL") walls.Add(item);
                    else if (kind == "PILLAR") pillars.Add(item);
                    else throw Invalid("Unexpected structure type " + kind + ". Use square pieces only.");
                }
            }
            bool fourPillars=roomProps!=null || (storageVariant && storages.Count>1);
            if (floors.Count != 2 || roofs.Count != 1 || walls.Count != 4 ||
                doors.Count != 1 || (multiStorage ? storages.Count < 1 || storages.Count > 8 : storages.Count != 1) ||
                (vertical ? pillars.Count != 5 || (swimVertical ? ladders.Count > 1 : ladders.Count != 1) || hatches.Count != 1 : fourPillars ? pillars.Count != 4 : pillars.Count != 0 && pillars.Count != 4))
                throw Invalid("Wrong piece counts: floors "+floors.Count+"/2, roofs "+roofs.Count+"/1, walls "+walls.Count+"/4, pillars "+pillars.Count+
                    (vertical?"/5":fourPillars?"/4":"/0 or 4")+", doors "+doors.Count+"/1, storage "+storages.Count+(multiStorage?"/1-8":"/1")+
                    ", ladder "+ladders.Count+(vertical?(swimVertical?"/0 or 1":"/1"):"/0")+", hatch "+hatches.Count+(vertical?"/1":"/0")+", furniture "+props.Count+".");
            if (floors[0].Piece.ItemId != floors[1].Piece.ItemId)
                throw Invalid("Use two identical square foundations.");
            if (Mathf.Abs(floors[0].Position.y - floors[1].Position.y) > .1f)
                throw Invalid("Foundations must be snapped together on the same level.");

            // The roof identifies the completed cell; the other foundation is
            // only the scale reference. Their center-to-center vector defines X.
            Sample floor = Horizontal( roofs[0].Position - floors[0].Position) <
                Horizontal(roofs[0].Position - floors[1].Position) ? floors[0] : floors[1];
            Sample other = ReferenceEquals(floor,floors[0]) ? floors[1] : floors[0];
            Vector3 delta = other.Position - floor.Position;
            delta.y = 0f;
            float spacing = delta.magnitude;
            if (!Finite(spacing) || spacing < 1.98f || spacing > 6.02f)
                throw Invalid("Measured floor spacing must be 2-6m. Snap the second foundation to a side.");
            Vector3 axisX = delta / spacing;
            Vector3 axisZ = Quaternion.Euler(0,-90,0) * axisX;
            Quaternion basis = Quaternion.LookRotation(axisZ,Vector3.up);
            Quaternion inverse = Quaternion.Inverse(basis);
            // Use floor storage as the main slot when available. Keep the
            // measured relative positions of every rack and locker.
            if (multiStorage)
            {
                int index = storages.FindIndex(x => !IsWallStorage(x));
                if (index > 0)
                {
                    Sample primary = storages[index];
                    storages.RemoveAt(index);
                    storages.Insert(0,primary);
                }
            }
            Palette palette = new Palette { Spacing=spacing, Floor=Make(floor,floor,inverse),
                Roof=Make(roofs[0],floor,inverse), Door=Make(doors[0],floor,inverse),
                Storage=Make(storages[0],floor,inverse), HasPillars=pillars.Count>=4 };

            if (Horizontal(palette.Roof.Offset) > .35f ||
                palette.Roof.Offset.y < 1.5f || palette.Roof.Offset.y > 6f)
                throw Invalid("Roof must be centered directly above the completed foundation.");
            if (!multiStorage)
                ValidateFloorStorage(palette.Storage,spacing);

            if (roomProps != null)
            {
                if (props.Count > 3)
                    throw Invalid("Interior sample supports at most three extra furniture pieces.");
                foreach (Sample prop in props)
                {
                    Prototype furniture = Make(prop,floor,inverse);
                    Vector3 offset = furniture.Offset;
                    if (Mathf.Abs(offset.x) >= spacing*.45f || Mathf.Abs(offset.z) >= spacing*.45f ||
                        offset.y < -.35f || offset.y > palette.Roof.Offset.y-.15f)
                        throw Invalid("Furniture pivot must be inside the completed room.");
                    roomProps.Add(furniture);
                }
            }

            // Doorframe is a WALL construct in vanilla Unturned. Identify it by
            // the unique fourth wall ID, not by assuming a distinct construct enum.
            List<Sample> solids = new List<Sample>();
            Sample frame = null;
            foreach (Sample w in walls)
            {
                int matches = 0;
                foreach (Sample test in walls)
                    if (test.Piece.ItemId == w.Piece.ItemId) matches++;
                if (matches == 3) solids.Add(w);
                else if (matches == 1 && frame == null) frame = w;
                else throw Invalid("Use 3 identical solid walls and 1 different doorway frame.");
            }
            if (solids.Count != 3 || frame == null)
                throw Invalid("Doorway frame must be the unique wall item.");
            palette.Doorway = Make(frame,floor,inverse);
            palette.DoorSide = Side(palette.Doorway.Offset,spacing);
            if (Side(palette.Door.Offset,spacing) != palette.DoorSide ||
                Horizontal(palette.Door.Offset - palette.Doorway.Offset) > .5f)
                throw Invalid("Door needs to be snapped into the doorway frame.");

            if (multiStorage)
            {
                for (int i=0;i<storages.Count;i++)
                {
                    Prototype storage = i==0?palette.Storage:Make(storages[i],floor,inverse);
                    if (IsWallStorage(storages[i]) && !(storageVariant && storages.Count==1))
                        ValidateWallStorage(storage,palette);
                    else
                        ValidateFloorStorage(storage,spacing);
                    if(i>0)
                    {
                        // Manifest matching uses a 0.30m radius; two storage
                        // pivots must be separated by more than twice that.
                        if((storage.Offset-palette.Storage.Offset).sqrMagnitude<=.36f ||
                            extraRoomStorage.Exists(otherStorage=>(storage.Offset-otherStorage.Offset).sqrMagnitude<=.36f))
                            throw Invalid("Storage cluster pivots must be more than 0.60 m apart.");
                        extraRoomStorage.Add(storage);
                    }
                }
            }

            foreach (Sample wall in solids)
            {
                Prototype proto = Make(wall,floor,inverse);
                int side = Side(proto.Offset,spacing);
                if (side == palette.DoorSide || palette.Walls[side] != null)
                    throw Invalid("Each room side needs exactly one wall or doorway.");
                palette.Walls[side] = proto;
            }
            // Fill the fourth solid prototype by rotating a measured solid wall.
            int sourceSide = (palette.DoorSide + 1) % 4;
            if (palette.Walls[sourceSide] == null) throw Invalid("Missing solid wall side.");
            palette.Walls[palette.DoorSide] = Rotate(palette.Walls[sourceSide], (palette.DoorSide-sourceSide)*90f);

            Sample upper = null;
            if (vertical)
            {
                pillars.Sort((a,b) => a.Position.y.CompareTo(b.Position.y));
                upper = pillars[4];
                pillars.RemoveAt(4);
                if (pillars[3].Position.y - pillars[0].Position.y > .15f)
                    throw Invalid("Four lower pillars must be at the same height.");
            }
            foreach (Sample pillar in pillars)
            {
                Prototype proto = Make(pillar,floor,inverse);
                float half = spacing/2f;
                if (Mathf.Abs(Mathf.Abs(proto.Offset.x)-half) > .4f ||
                    Mathf.Abs(Mathf.Abs(proto.Offset.z)-half) > .4f)
                    throw Invalid("Pillars must be snapped to all four completed-room corners.");
                int corner = (proto.Offset.x > 0 ? 1 : 0) + (proto.Offset.z > 0 ? 2 : 0);
                if (palette.Pillars[corner] != null) throw Invalid("Duplicate pillar corner.");
                palette.Pillars[corner] = proto;
            }
            if (vertical)
            {
                Prototype top = Make(upper,floor,inverse);
                int corner = (top.Offset.x > 0 ? 1 : 0) + (top.Offset.z > 0 ? 2 : 0);
                Prototype lower = palette.Pillars[corner];
                palette.StoryHeight = top.Offset.y - lower.Offset.y;
                if (Horizontal(top.Offset-lower.Offset) > .15f ||
                    top.Piece.ItemId != lower.Piece.ItemId ||
                    palette.StoryHeight < 1.5f || palette.StoryHeight > 6f ||
                    Mathf.Abs(palette.StoryHeight-palette.Roof.Offset.y) > .4f)
                    throw Invalid("Snap the upper pillar directly above an identical lower pillar.");
                // The opening roof and hatch keep their calibrated transforms.
                // Underwater uses a clear swimming shaft. A legacy sample may
                // include one ladder, but it is deliberately never captured.
                // The operator must physically test access through the hatch.
                palette.Hatch = Make(hatches[0],floor,inverse);
                Vector3 hatch = palette.Hatch.Offset;
                float limit = spacing*.5f + .35f;
                if (Mathf.Abs(hatch.x) > limit || Mathf.Abs(hatch.z) > limit ||
                    Mathf.Abs(hatch.y-palette.Roof.Offset.y) > 1f)
                    throw Invalid(swimVertical?"Snap the hatch into the hole roof over the swimming shaft.":"Snap the hatch into the hole roof above the ladder.");
                if(!swimVertical)
                {
                    palette.Ladder = Make(ladders[0],floor,inverse);
                    Vector3 ladder = palette.Ladder.Offset;
                    if (Mathf.Abs(ladder.x) > limit || Mathf.Abs(ladder.z) > limit ||
                        ladder.y < -.5f || ladder.y > palette.StoryHeight+.5f)
                        throw Invalid("Place the ladder inside the room, aligned under the hole roof.");
                    if (Horizontal(ladder-hatch) > spacing*.5f+.35f)
                        throw Invalid("Ladder and hatch are too far apart. Align them at the roof opening.");
                }
            }
            return palette;
        }

        private static bool IsWallStorage(Sample sample)
        {
            var asset = sample.Asset as ItemBarricadeAsset;
            return asset != null && string.Equals(asset.build.ToString(),"STORAGE_WALL",StringComparison.OrdinalIgnoreCase);
        }

        private static void ValidateFloorStorage(Prototype storage,float spacing)
        {
            if (Mathf.Abs(storage.Offset.x) >= spacing*.45f ||
                Mathf.Abs(storage.Offset.z) >= spacing*.45f ||
                Mathf.Abs(storage.Offset.y) > 2f)
                throw Invalid("Storage "+storage.Piece.ItemId+" must be inside the completed room on its floor.");
        }

        private static void ValidateWallStorage(Prototype storage,Palette palette)
        {
            Vector3 o=storage.Offset;
            float x=Mathf.Abs(o.x), z=Mathf.Abs(o.z), half=palette.Spacing*.5f;
            float normal=Mathf.Max(x,z), tangent=Mathf.Min(x,z);
            // Vanilla wall racks have inset pivots; reserve corner clearance
            // and accept measured wall-mounted height, not a floor-crate height.
            if (normal<half-.65f || normal>half+.15f || tangent>half-.15f ||
                o.y<.15f || o.y>palette.Roof.Offset.y-.15f)
                throw Invalid("Wall storage "+storage.Piece.ItemId+" must be mounted inside a solid room wall, below the roof.");
            int side=x>z?(o.x>0?1:3):(o.z>0?0:2);
            if (side==palette.DoorSide)
                throw Invalid("Wall storage "+storage.Piece.ItemId+" must not be mounted on the doorway side.");
        }

        private static int Side(Vector3 offset, float spacing)
        {
            float a = Mathf.Abs(offset.x), b = Mathf.Abs(offset.z);
            float normal = Mathf.Max(a,b), tangent = Mathf.Min(a,b);
            if (Mathf.Abs(normal-spacing/2f) > .45f || tangent > .45f)
                throw Invalid("Walls/door must be snapped to centered room edges. Check pivots in saved template.");
            if (a > b) return offset.x > 0 ? 1 : 3;
            return offset.z > 0 ? 0 : 2;
        }

        private static Prototype Make(Sample sample, Sample floor, Quaternion inverse)
        {
            return new Prototype { Piece=sample.Piece,
                Offset=inverse*(sample.Position-floor.Position),
                Rotation=inverse*sample.Rotation };
        }

        internal static Prototype Rotate(Prototype prototype,float angle)
        {
            Quaternion q=Quaternion.Euler(0,angle,0);
            return new Prototype { Piece=prototype.Piece, Offset=q*prototype.Offset,
                Rotation=q*prototype.Rotation };
        }

        internal static BaseTemplate Build(Palette p, ProceduralLayout.Plan plan)
        {
            if(plan.Archetype!=null && plan.Archetype.IsBlacksite)
                throw Invalid("Blacksite requires a three-story archspawn.");
            if(plan.Archetype!=null && plan.Archetype.IsSkybase)
                throw Invalid("Skybase requires the arch command family.");
            if(plan.Archetype!=null && plan.Archetype.IsUnderwater)
                throw Invalid("Underwater base requires the arch command family.");
            if (plan.Count > 1 && !p.HasPillars)
                throw Invalid("Multi-cell layouts require 4 corner pillars in the calibration room.");
            BaseTemplate result = new BaseTemplate { Name=(plan.Archetype ?? ProceduralArchetypes.Legacy).TemplateName, Pieces=new List<BasePiece>() };
            float centerX=(plan.MinX+plan.MaxX)/2f, centerZ=(plan.MinZ+plan.MaxZ)/2f;
            HashSet<int> vertices = new HashSet<int>();
            List<BasePiece> supports = new List<BasePiece>();
            List<BasePiece> perimeter = new List<BasePiece>();
            List<BasePiece> roofs = new List<BasePiece>();
            List<BasePiece> barricades = new List<BasePiece>();

            for (int x=plan.MinX; x<=plan.MaxX; x++)
            for (int z=plan.MinZ; z<=plan.MaxZ; z++)
            {
                if (plan.Contains(x,z)==0) continue;
                Vector3 at = new Vector3((x-centerX)*p.Spacing,0,(z-centerZ)*p.Spacing);
                result.Pieces.Add(Copy(p.Floor,at));
                roofs.Add(Copy(p.Roof,at));
                if (p.HasPillars)
                {
                    for (int c=0;c<4;c++)
                    {
                        int vx=x*2+((c&1)==0?-1:1);
                        int vz=z*2+((c&2)==0?-1:1);
                        int key=(vx+2)*32+(vz+2);
                        if (vertices.Add(key)) supports.Add(Copy(p.Pillars[c],at));
                    }
                }
                for (int s=0;s<4;s++)
                {
                    if (plan.Contains(x+ProceduralLayout.Dx[s],z+ProceduralLayout.Dz[s])!=0) continue;
                    if (x==plan.DoorX && z==plan.DoorZ && s==plan.DoorSide)
                    {
                        float angle=(s-p.DoorSide)*90f;
                        perimeter.Add(Copy(Rotate(p.Doorway,angle),at));
                        barricades.Add(Copy(Rotate(p.Door,angle),at));
                    }
                    else perimeter.Add(Copy(p.Walls[s],at));
                }

            }

            // Existing spawner iterates structure list then barricades. Explicit
            // floor -> support -> wall -> roof order avoids unsupported roofs.
            result.Pieces.AddRange(supports);
            result.Pieces.AddRange(perimeter);
            result.Pieces.AddRange(roofs);
            result.Pieces.AddRange(barricades);
            ActiveDefenseManager.Apply(result,p,plan,null,0);
            ProceduralStorageManager.Add(result,p,plan,null);
            PerimeterDefenseManager.Apply(result,p,plan,null);

            if (result.Pieces.Count > 200) throw Invalid("Generated piece limit exceeded.");
            return result;
        }

        internal static BasePiece Copy(Prototype p, Vector3 cell)
        {
            Vector3 position=cell+p.Offset;
            Quaternion rotation=p.Rotation;
            return new BasePiece { ItemId=p.Piece.ItemId, AssetGuid=p.Piece.AssetGuid,
                IsBarricade=p.Piece.IsBarricade, PositionX=position.x, PositionY=position.y,
                PositionZ=position.z, RotationX=rotation.x, RotationY=rotation.y,
                RotationZ=rotation.z, RotationW=rotation.w };
        }

        private static float Horizontal(Vector3 p) { return Mathf.Sqrt(p.x*p.x+p.z*p.z); }
        private static bool Finite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        private static Exception Invalid(string message)
        {
            return new InvalidOperationException("Calibration: " + message);
        }
    }
}
