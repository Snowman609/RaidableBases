using System;
using System.Collections.Generic;
using System.Globalization;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using RaidableBases.Managers;
using RaidableBases.Models;
using UnityEngine;

namespace RaidableBases.Commands
{
    public class CommandRB : IRocketCommand
    {
        public AllowedCaller AllowedCaller =>
            AllowedCaller.Player;

        public string Name => "rb";

        public string Help =>
            "RaidableBases administration commands.";

        public string Syntax =>
       "/rb <help|version|scan|save|list|info|preview|spawn|randompreview|random|reloadsettings|events|eventweights|eventsreload|eventnow|eventcancel|zombiecheck|defensecheck|activecheck|roomcheck|storagecheck|lootreload|lootpreview|lootweights|discoveryreload|archetypes|proccheck|towercheck|archcheck|archplan|archpreview|archspawn|archrandompreview|archrandom|towerplan|towerpreview|towerspawn|towerrandompreview|towerrandom|procplan|procpreview|procspawn|procrandompreview|procrandom|active|status|powercheck|pvecheck|remove|removeall|tp|cleanup|debug|recover|checkpoint>";

        public List<string> Aliases => new List<string>
        {
            "raidablebases"
        };

        public List<string> Permissions => new List<string>
        {
            "raidablebases.admin"
        };

        public void Execute(
            IRocketPlayer caller, string[] command)
        {
            UnturnedPlayer player =
                caller as UnturnedPlayer;

            if (player == null)
                return;

            string action = command.Length == 0
                ? "help"
                : command[0].ToLowerInvariant();

            try
            {
                bool usesRegistry = action == "archspawn" || action == "archrandom" || action == "archrandompreview" || action == "towerspawn" || action == "towerrandom" || action == "towerrandompreview" || action == "procspawn" || action == "procrandom" ||
                    action == "procrandompreview" || action == "spawn" || action == "random" ||
                    action == "randompreview" || action == "active" ||
                    action == "status" || action == "powercheck" || action == "tp" || action == "remove" ||
                    action == "removeall" || action == "cleanup" || action == "debug" ||
                    action == "recover" || action == "checkpoint";
                if (usesRegistry)
                    ActiveBasePersistence.EnsureLoaded();

                // Persist any completed cleanup, including after a manual raid.
                if (action == "active" || action == "status" || action == "tp")
                {
                    if (ActiveBaseManager.Cleanup() > 0)
                        ActiveBasePersistence.Save();
                }

                switch (action)
                {
                    case "help":

                        UnturnedChat.Say(caller,
                            "===== RaidableBases =====",
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "/rb help - Show commands");

                        UnturnedChat.Say(caller,
                            "/rb version - Show version");

                        UnturnedChat.Say(caller,
                            "/rb scan <radius> - Scan buildings");

                        UnturnedChat.Say(caller,
                            "/rb save <name> <radius> - Save base");

                        UnturnedChat.Say(caller,
                            "/rb list - List saved templates");

                        UnturnedChat.Say(caller,
                            "/rb info <name> - Template information");
                        UnturnedChat.Say(caller,
                        "/rb spawn <name> [yaw] [lift] - Spawn on validated terrain");
                        UnturnedChat.Say(caller,
                            "/rb preview <name> [yaw] [lift] - Check site without spawning");

                        UnturnedChat.Say(caller,
                            "/rb random <name> [yaw] [lift] - Spawn at a random safe site");
                        UnturnedChat.Say(caller,
                            "/rb randompreview <name> [yaw] [lift] - Search without spawning");
                        UnturnedChat.Say(caller,
                            "/rb reloadsettings - Create or reload RaidSettings.xml");

                        UnturnedChat.Say(caller, "/rb events - Scheduler status");
                        UnturnedChat.Say(caller, "/rb eventweights - Archetype weights and session spawn statistics");
                        UnturnedChat.Say(caller, "/rb eventsreload - Reload RaidEvents.xml");
                        UnturnedChat.Say(caller, "/rb eventnow - Attempt a scheduled raid now");
                        UnturnedChat.Say(caller, "/rb eventcancel - Cancel pending site retries");
                        UnturnedChat.Say(caller, "/rb zombiecheck - Inspect map zombie clearance");
                        UnturnedChat.Say(caller, "/rb defensecheck <type> <wire|spikes|sandbags|barrier|fence|gate> - Validate perimeter sample");
                        UnturnedChat.Say(caller, "RaidSettings: PerimeterFullRing=true places a complete exterior ring.");
                        UnturnedChat.Say(caller, "/rb activecheck <type> <sentry|roofsentry|generator|industrial|claim> - Validate active defense sample");
                        UnturnedChat.Say(caller, "GroundRoomExpansionEnabled: larger ground bases use independent room caps in RaidSettings.xml; preview shows furnished count.");
                        UnturnedChat.Say(caller, "/rb roomcheck <type> <bedroom|armory|treasure|supply|workshop|lounge|decoy> - Validate interior sample");
                        UnturnedChat.Say(caller, "/rb storagecheck <type> - Check calibrated storage variants");
                        UnturnedChat.Say(caller, "/rb lootreload - Create/reload RaidLoot.xml");
                        UnturnedChat.Say(caller, "/rb lootweights <type|template> - Show loot weights, mixed tiers, fill, racks, minimum, diversity, capacity and quality rules (blacksite shows dedicated pool and caps)");
                        UnturnedChat.Say(caller, "/rb lootpreview <template> - Show loot table probabilities");
                        UnturnedChat.Say(caller, "/rb discoveryreload - Reload public raid discovery");
                        UnturnedChat.Say(caller, "/raids [page <number>|nearest|info <id>] - Player raid discovery with nearest map location");
                        UnturnedChat.Say(caller, "/rb archcheck <type> <triangle|rampart|stairs|stairdoor|skyhatch> - Validate new sample");
                        UnturnedChat.Say(caller, "Triangles: 0-34, full, stacked:N, or fullstack. Ramparts: 0-34 or full.");
                        UnturnedChat.Say(caller, "Tower stories: 1-"+MultiLevelLayout.MaxStories+" | Piece budget: "+RaidSettingsManager.Get().TowerPieceLimit+" / "+MultiLevelLayout.MaxPieceLimit+" max.");
                        UnturnedChat.Say(caller, "Special auto raids: SkybaseEventsEnabled / UnderwaterEventsEnabled in RaidEvents.xml; /rb eventweights.");
                        UnturnedChat.Say(caller, "Blacksite: /rb archrandom blacksite 9 3 2 6 0 0 0 [seed]; rare automatic settings in RaidEvents.xml. Underwater vault includes five loaded spare drums.");
                        UnturnedChat.Say(caller, "Underwater claims: UnderwaterClaimEnabled; /rb activecheck underwater claim. SpecialRaidRewardsEnabled in RaidLoot.xml.");
                        UnturnedChat.Say(caller, "Skybase defenses: enable ActiveDefensesEnabled and SkybaseActiveDefensesEnabled; /rb activecheck skybase <role>.");
                        UnturnedChat.Say(caller, "Underwater: enable UnderwaterBaseEnabled; specialized types also need UnderwaterSpecializedEnabled. Use archpreview/archspawn or archrandom; setback/triangles/ramparts 0.");
                        UnturnedChat.Say(caller, "Underwater vertical: 15 pieces (old 16 accepted), locked hatch, no ladder generated.");
                        UnturnedChat.Say(caller, "Specialized: underwater-bunker, underwater-lab, underwater-vault, underwater-compound, underwater-fortress (share underwater calibration).");
                        UnturnedChat.Say(caller, "Skybase: up to "+RaidSettingsManager.Get().SkybaseMaxCells+" core cells; core + square honeycomb <= 25 (5x5).");
                        UnturnedChat.Say(caller, "/rb archplan <type> <cells> <stories> <square> <doors> <setback> <triangles> <ramparts> [seed]");
                        UnturnedChat.Say(caller, "/rb archpreview|archspawn|archrandompreview|archrandom <type> <cells> <stories> <square> <doors> <setback> <triangles> <ramparts> [seed] [yaw]");
                        UnturnedChat.Say(caller, "/rb towercheck <type> - Validate vertical sample");
                        UnturnedChat.Say(caller, "/rb towerplan <type> <cells> <stories> <honeycomb> <doors> [seed]");
                        UnturnedChat.Say(caller, "/rb towerpreview|towerspawn|towerrandompreview|towerrandom <type> <cells> <stories> <honeycomb> <doors> [seed] [yaw]");
                        UnturnedChat.Say(caller, "/rb archetypes - List procedural base types");
                        UnturnedChat.Say(caller, "/rb proccheck [type] - Validate material calibration");
                        UnturnedChat.Say(caller, "/rb procplan [type] <cells> [seed] - Show generated floor plan");
                        UnturnedChat.Say(caller, "/rb procpreview [type] <cells> [seed] [yaw] - Preview generated base");
                        UnturnedChat.Say(caller, "/rb procspawn [type] <cells> [seed] [yaw] - Spawn generated base");
                        UnturnedChat.Say(caller, "/rb procrandompreview [type] <cells> [seed] [yaw] - Find random site");
                        UnturnedChat.Say(caller, "/rb procrandom [type] <cells> [seed] [yaw] - Spawn generated base randomly");

                        UnturnedChat.Say(caller,
    "/rb active - List active raid bases");

                        UnturnedChat.Say(caller,
                            "/rb status <id> - View raid base status");
                        UnturnedChat.Say(caller,"/rb pvecheck [id] - Native PvE mode, damage-hook, charge cleanup and scoped raid sentry diagnostics");
                        UnturnedChat.Say(caller,"/rb powercheck <id> - Read-only native power; new spawns initialize in stages");
                        UnturnedChat.Say(caller,
    "/rb remove <id> - Remove a raid base");

                        UnturnedChat.Say(caller,
                            "/rb removeall confirm - Remove all raid bases");

                        UnturnedChat.Say(caller,
                            "/rb tp <id> - Teleport near a raid base");

                        UnturnedChat.Say(caller,
                            "/rb cleanup - Clear destroyed base records");

                        UnturnedChat.Say(caller,
                            "/rb debug <id> - Diagnose tracking");

                        UnturnedChat.Say(caller,
                            "/rb recover <id> confirm - Approve recovered base removal");
                        UnturnedChat.Say(caller, "/rb recover <id> partial - Preview verified survivors");
                        UnturnedChat.Say(caller, "/rb recover <id> partial confirm - Remove verified survivors only");
                        UnturnedChat.Say(caller,
                            "/rb checkpoint - Save active registry");


                        break;

                    case "version":

                        UnturnedChat.Say(caller,
                            "RaidableBases v1.0.1",
                            Color.green);

                        break;

                    case "scan":

                        float scanRadius = ReadRadius(
                            command, 1);

                        int structures;
                        int barricades;

                        BaseScanner.Scan(
                            player.Position,
                            scanRadius,
                            out structures,
                            out barricades);

                        UnturnedChat.Say(caller,
                            "===== RaidableBases Scanner =====",
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "Scan radius: " + scanRadius + " meters",
                            Color.white);

                        UnturnedChat.Say(caller,
                            "Structures detected: " + structures,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Barricades detected: " + barricades,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Total building pieces: " +
                            (structures + barricades),
                            Color.cyan);

                        break;

                    case "save":

                        if (command.Length < 2)
                        {
                            UnturnedChat.Say(caller,
                                "Usage: /rb save <name> <radius>",
                                Color.red);

                            return;
                        }

                        float saveRadius = ReadRadius(
                            command, 2);

                        BaseTemplate template =
                            BaseScanner.Capture(
                                command[1],
                                player.Position,
                                saveRadius);

                        TemplateManager.Save(template);

                        UnturnedChat.Say(caller,
                            "Base saved successfully!",
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Template: " + template.Name,
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "Pieces saved: " +
                            template.Pieces.Count,
                            Color.cyan);

                        break;
                    case "archetypes":
                        UnturnedChat.Say(caller, "===== Procedural Archetypes =====", Color.yellow);
                        foreach (ProceduralArchetypes.Profile archetype in ProceduralArchetypes.All)
                        {
                            UnturnedChat.Say(caller, archetype.Id + " | " + archetype.MinCells + "-" +
                                archetype.MaxCells + " cells"+
                                (archetype.IsSkybase?" (configured "+RaidSettingsManager.Get().SkybaseMaxCells+")":archetype.IsBlacksite?" (fixed 9 cells)":archetype.IsUnderwater?" (configured "+(archetype.IsSpecializedUnderwater?RaidSettingsManager.Get().UnderwaterSpecializedMaxCells:RaidSettingsManager.Get().UnderwaterMaxCells)+")":"")+" | Loot: " + archetype.LootTable +
                                " | Storage cap: " + archetype.StorageCap, Color.cyan);
                            UnturnedChat.Say(caller, "Calibration: " + archetype.Calibration+(archetype.IsSkybase?" | Dedicated aerial placement; optional automatic events":archetype.IsUnderwater?" | Submerged seabed placement; optional automatic events":""));
                        }
                        UnturnedChat.Say(caller, "Use /rb procplan <type> <cells> [seed]. One-cell tests allowed.");
                        break;
                    case "proccheck":
                        if (command.Length > 2)
                        {
                            UnturnedChat.Say(caller, "Usage: /rb proccheck [type]", Color.red);
                            return;
                        }
                        ProceduralArchetypes.Profile checkProfile = command.Length == 2
                            ? ProceduralArchetypes.Find(command[1]) : ProceduralArchetypes.Legacy;
                        ProceduralBaseManager.Palette palette = ProceduralBaseManager.ReadCalibration(checkProfile);
                        if(checkProfile.IsBlacksite)BlacksiteManager.ValidatePalette(palette);
                        if(checkProfile.IsUnderwater && (!palette.HasPillars || !MultiLevelBaseManager.IsLockedDoor(palette.Door)))
                            throw new InvalidOperationException("Underwater calibration requires four pillars and a verified locked door.");
                        UnturnedChat.Say(caller, checkProfile.DisplayName + " calibration passed | Tile: " +
                            palette.Spacing.ToString("0.000", CultureInfo.InvariantCulture) +
                            " m | Pillars: " + (palette.HasPillars ? "yes" : "no"), Color.green);
                        UnturnedChat.Say(caller, checkProfile.IsBlacksite?"Test /rb archrandompreview blacksite 9 3 2 6 0 0 0 84621.":checkProfile.IsSkybase?"Test /rb archpreview skybase 1 1 0 0 0 0 0 12345.":checkProfile.IsUnderwater?"Test /rb archpreview "+checkProfile.Id+" 1 1 0 0 0 0 0 12345.":"Test /rb procpreview " + checkProfile.Id + " 1 12345.", Color.cyan);
                        break;
                    case "towercheck":
                        if (command.Length != 2) throw new ArgumentException("Usage: /rb towercheck <type>");
                        var towerProfile = ProceduralArchetypes.Find(command[1]);
                        var verticalPalette = MultiLevelBaseManager.Vertical(towerProfile, ProceduralBaseManager.ReadCalibration(towerProfile));
                        UnturnedChat.Say(caller, "Vertical calibration passed | Story height: " +
                            verticalPalette.StoryHeight.ToString("0.000", CultureInfo.InvariantCulture) +
                            (towerProfile.IsUnderwater?" m | Locked hatch captured. Swim shaft (no ladder). Physically verify access!":
                            " m | Ladder + hatch captured. Physically verify access!"), Color.green);
                        break;
                    case "archcheck":
                        if(command.Length!=3)throw new ArgumentException("Usage: /rb archcheck <type> <triangle|rampart|stairs|stairdoor|skyhatch>");
                        var archProfile=ProceduralArchetypes.Find(command[1]);
                        var archPalette=ProceduralBaseManager.ReadCalibration(archProfile);
                        if(command[2].Equals("triangle",StringComparison.OrdinalIgnoreCase))
                            AdvancedGeometryManager.ReadTriangle(archProfile,archPalette);
                        else if(command[2].Equals("rampart",StringComparison.OrdinalIgnoreCase))
                            AdvancedGeometryManager.ReadRampart(archProfile,archPalette);
                        else if(command[2].Equals("stairs",StringComparison.OrdinalIgnoreCase))
                        {
                            var stairVertical=MultiLevelBaseManager.Vertical(archProfile,archPalette);
                            MultiLevelBaseManager.ReadStairs(archProfile,archPalette,stairVertical);
                        }
                        else if(command[2].Equals("skyhatch",StringComparison.OrdinalIgnoreCase))
                        {
                            if(!archProfile.IsSkybase)throw new ArgumentException("skyhatch check is for skybase only.");
                            var skyVertical=MultiLevelBaseManager.Vertical(archProfile,archPalette);
                            if(!MultiLevelBaseManager.IsLockedHatch(skyVertical.Hatch))
                                throw new InvalidOperationException("Skybase vertical sample needs a verified locked hatch.");
                            UnturnedChat.Say(caller,"Skybase locked hatch ID: "+skyVertical.Hatch.Piece.ItemId,Color.cyan);
                        }
                        else if(command[2].Equals("stairdoor",StringComparison.OrdinalIgnoreCase))
                        {
                            var doorPalette=MultiLevelBaseManager.ReadStairDoor(archProfile,archPalette);
                            UnturnedChat.Say(caller,"Stairwell locked door ID: "+doorPalette.Door.Piece.ItemId,Color.cyan);
                        }
                        else throw new ArgumentException("Use triangle, rampart, stairs, stairdoor or skyhatch.");
                        UnturnedChat.Say(caller,"Advanced sample validated. Physically test fit!",Color.green);
                        break;
                    case "archplan":
                        if(command.Length<9 || command.Length>10)throw new ArgumentException("Usage: /rb archplan <type> <cells> <stories> <square> <doors> <setback> <triangles> <ramparts> [seed]");
                        ShowTower(caller,ParseTower(command,true));
                        break;
                    case "towerplan":
                        if (command.Length < 6 || command.Length > 7) throw new ArgumentException("Usage: /rb towerplan <type> <cells> <stories> <honeycomb> <doors> [seed]");
                        ShowTower(caller, ParseTower(command));
                        break;
                    case "procplan":
                        if (command.Length < 2)
                        {
                            UnturnedChat.Say(caller, "Usage: /rb procplan [type] <cells> [seed]", Color.red);
                            return;
                        }
                        int planOffset = ProcOffset(command);
                        if (command.Length < planOffset + 1 || command.Length > planOffset + 2)
                        {
                            UnturnedChat.Say(caller, "Usage: /rb procplan [type] <cells> [seed]", Color.red);
                            return;
                        }
                        ShowPlan(caller, ParsePlan(command, planOffset));
                        break;
                    case "discoveryreload":
                        RaidDiscoverySettings discoveryConfig = RaidDiscoverySettingsManager.Reload();
                        UnturnedChat.Say(caller, "RaidDiscovery.xml loaded. Enabled: " + discoveryConfig.Enabled, Color.green);
                        break;
                    case "defensecheck":
                        if(command.Length!=3)throw new ArgumentException("Usage: /rb defensecheck <type> <wire|spikes|sandbags|barrier|fence|gate>");
                        UnturnedChat.Say(caller,PerimeterDefenseManager.Check(ProceduralArchetypes.Find(command[1]),command[2]),Color.green);
                        break;
                    case "activecheck":
                        if(command.Length!=3)throw new ArgumentException("Usage: /rb activecheck <type> <sentry|roofsentry|generator|industrial|claim>");
                        UnturnedChat.Say(caller,ActiveDefenseManager.Check(ProceduralArchetypes.Find(command[1]),command[2]),Color.green);
                        break;
                    case "roomcheck":
                        if(command.Length!=3)throw new ArgumentException("Usage: /rb roomcheck <type> <bedroom|armory|treasure|supply|workshop|lounge|decoy>");
                        UnturnedChat.Say(caller,ProceduralInteriorManager.Check(ProceduralArchetypes.Find(command[1]),command[2]),Color.green);
                        break;
                    case "storagecheck":
                        if(command.Length!=2)throw new ArgumentException("Usage: /rb storagecheck <type>");
                        UnturnedChat.Say(caller,ProceduralStorageManager.Check(ProceduralArchetypes.Find(command[1])),Color.cyan);
                        break;
                    case "lootreload":
                        RaidLootSettings lootConfig = RaidLootSettingsManager.Reload();
                        UnturnedChat.Say(caller, "RaidLoot.xml loaded. Enabled: " + lootConfig.Enabled, Color.green);
                        break;
                    case "lootweights":
                    case "lootpreview":
                        if (command.Length != 2)
                        {
                            UnturnedChat.Say(caller, "Usage: /rb "+action+" <type|template>", Color.red);
                            return;
                        }
                        string lootName=command[1];
                        if(action=="lootweights")
                        {
                            // Short archetype IDs are only special for lootweights;
                            // lootpreview retains exact saved-template lookup.
                            if(string.Equals(lootName,ProceduralArchetypes.Legacy.Id,StringComparison.OrdinalIgnoreCase))
                                lootName=ProceduralArchetypes.Legacy.TemplateName;
                            else foreach(var profile in ProceduralArchetypes.All)
                                if(string.Equals(lootName,profile.Id,StringComparison.OrdinalIgnoreCase))
                                {lootName=profile.TemplateName;break;}
                        }
                        if(!ProceduralArchetypes.IsGeneratedName(lootName))
                            lootName=TemplateManager.Load(lootName).Name;
                        foreach(string row in RaidLootManager.DescribeWeights(lootName))
                            UnturnedChat.Say(caller,row,Color.cyan);
                        break;
                    case "events":
                        UnturnedChat.Say(caller, RaidEventManager.Status(), Color.cyan);
                        break;
                    case "eventweights":
                        foreach(string row in RaidEventManager.WeightStatus())
                            UnturnedChat.Say(caller,row,Color.cyan);
                        break;
                    case "eventsreload":
                        RaidEventManager.Reload();
                        UnturnedChat.Say(caller, RaidEventManager.Status(), Color.green);
                        break;
                    case "eventnow":
                        UnturnedChat.Say(caller, RaidEventManager.SpawnNow(), Color.cyan);
                        break;
                    case "zombiecheck":
                        UnturnedChat.Say(caller,ZombieSiteClearance.DescribeAt(player.Player.transform.position,RaidSettingsManager.Get()),Color.cyan);
                        break;
                    case "eventcancel":
                        UnturnedChat.Say(caller, RaidEventManager.CancelRetry(), Color.cyan);
                        break;
                    case "reloadsettings":
                        RaidSettingsManager.Reload();
                        UnturnedChat.Say(caller, "RaidSettings.xml loaded successfully.", Color.green);
                        break;
                    case "archpreview":
                    case "archspawn":
                    case "archrandompreview":
                    case "archrandom":
                    case "towerpreview":
                    case "towerspawn":
                    case "towerrandompreview":
                    case "towerrandom":
                    case "procpreview":
                    case "procspawn":
                    case "procrandompreview":
                    case "procrandom":
                    case "randompreview":
                    case "random":
                    case "preview":
                    case "spawn":

                        bool isArch=action.StartsWith("arch",StringComparison.Ordinal);
                        bool isTower = isArch || action.StartsWith("tower", StringComparison.Ordinal);
                        bool isProcedural = isTower || action.StartsWith("proc", StringComparison.Ordinal);
                        int procOffset = isProcedural && !isTower && command.Length >= 2 ? ProcOffset(command) : 1;
                        if (command.Length < (isArch ? 9 : isTower ? 6 : isProcedural ? procOffset + 1 : 2) ||
                            command.Length > (isArch ? 11 : isTower ? 8 : isProcedural ? procOffset + 3 : 4))
                        {
                            UnturnedChat.Say(caller, "Usage: /rb " + action +
                                (isArch ? " <type> <cells> <stories> <square> <doors> <setback> <triangles> <ramparts> [seed] [yaw]" : isTower ? " <type> <cells> <stories> <honeycomb> <doors> [seed] [yaw]" : isProcedural ? " [type] <cells> [seed] [yaw]" : " <name> [yaw] [lift]"), Color.red);
                            return;
                        }

                        bool randomSite = action == "random" || action == "randompreview" ||
                            action == "procrandom" || action == "procrandompreview" || action == "towerrandom" || action == "towerrandompreview" || action=="archrandom" || action=="archrandompreview";
                        bool previewOnly = action == "preview" || action == "randompreview" ||
                            action == "procpreview" || action == "procrandompreview" || action == "towerpreview" || action == "towerrandompreview" || action=="archpreview" || action=="archrandompreview";
                        RaidSettings settings = RaidSettingsManager.Get();
                        float yaw = 0f;
                        int yawIndex = isArch ? 10 : isTower ? 7 : isProcedural ? procOffset + 2 : 2;
                        bool hasYaw = command.Length > yawIndex;
                        if (hasYaw && (!float.TryParse(command[yawIndex], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out yaw) || float.IsNaN(yaw) || float.IsInfinity(yaw)))
                        {
                            UnturnedChat.Say(caller, "Invalid rotation.", Color.red);
                            return;
                        }

                        yaw = yaw % 360f;
                        float lift = settings.DefaultFloorLift;
                        if (!isProcedural && command.Length > 3 &&
                            (!float.TryParse(command[3], NumberStyles.Float,
                                CultureInfo.InvariantCulture, out lift) ||
                            float.IsNaN(lift) || float.IsInfinity(lift) ||
                            lift < 0f || lift > TerrainManager.MaxLift))
                        {
                            UnturnedChat.Say(caller, "Floor lift must be 0 to 1.5 meters.", Color.red);
                            return;
                        }

                        ProceduralLayout.Plan generatedPlan = null;
                        BaseTemplate spawnTemplate;
                        MultiLevelLayout tower = null;
                        bool skybase=false,underwater=false;
                        if (isTower)
                        {
                            tower = ParseTower(command,isArch);
                            generatedPlan = tower.Core;
                            skybase=generatedPlan.Archetype.IsSkybase;
                            underwater=generatedPlan.Archetype.IsUnderwater;
                            if(underwater && !isArch)
                                throw new InvalidOperationException("Underwater requires the arch command family.");
                            if(skybase && !isArch)
                                throw new InvalidOperationException("Skybase requires the arch command family.");
                            spawnTemplate = MultiLevelBaseManager.Build(tower);
                            ShowTower(caller,tower);
                            UnturnedChat.Say(caller, "Generated pieces: " + spawnTemplate.Pieces.Count + "/" + tower.PieceLimit, Color.cyan);
                            UnturnedChat.Say(caller, ProceduralStorageManager.Describe(spawnTemplate), Color.cyan);
                            UnturnedChat.Say(caller, PerimeterDefenseManager.Describe(spawnTemplate), Color.cyan);
                            UnturnedChat.Say(caller, ActiveDefenseManager.Describe(spawnTemplate,false), Color.cyan);
                            if(!string.IsNullOrEmpty(ActiveDefenseManager.DescribeInterior(spawnTemplate)))
                                UnturnedChat.Say(caller,ActiveDefenseManager.DescribeInterior(spawnTemplate),Color.cyan);
                        }
                        else if (isProcedural)
                        {
                            generatedPlan = ParsePlan(command,procOffset);
                            if(generatedPlan.Archetype.IsUnderwater)throw new InvalidOperationException("Underwater requires /rb archpreview or /rb archspawn.");
                            ProceduralBaseManager.Palette generatedPalette =
                                ProceduralBaseManager.ReadCalibration(generatedPlan.Archetype);
                            spawnTemplate = ProceduralBaseManager.Build(generatedPalette, generatedPlan);
                            ShowPlan(caller, generatedPlan);
                            UnturnedChat.Say(caller, "Generated pieces: " + spawnTemplate.Pieces.Count, Color.cyan);
                            UnturnedChat.Say(caller, ProceduralStorageManager.Describe(spawnTemplate), Color.cyan);
                            UnturnedChat.Say(caller, PerimeterDefenseManager.Describe(spawnTemplate), Color.cyan);
                            UnturnedChat.Say(caller, ActiveDefenseManager.Describe(spawnTemplate,false), Color.cyan);
                            if(!string.IsNullOrEmpty(ActiveDefenseManager.DescribeInterior(spawnTemplate)))
                                UnturnedChat.Say(caller,ActiveDefenseManager.DescribeInterior(spawnTemplate),Color.cyan);
                        }
                        else
                        {
                            spawnTemplate = TemplateManager.Load(command[1]);
                            if(ProceduralArchetypes.IsBlacksiteName(spawnTemplate.Name))
                                throw new InvalidOperationException("Blacksite requires procedural archspawn or archrandom.");
                            if(ProceduralArchetypes.IsSkybaseName(spawnTemplate.Name))
                                throw new InvalidOperationException("Skybase requires dedicated procedural aerial placement.");
                            if(ProceduralArchetypes.IsUnderwaterName(spawnTemplate.Name))
                                throw new InvalidOperationException("Underwater requires dedicated procedural seabed placement.");
                        }

                        TerrainManager.Placement site;
                        if (randomSite)
                        {
                            RandomSiteManager.SearchResult search = RandomSiteManager.Find(
                                spawnTemplate, hasYaw ? (float?)yaw : null, lift, settings,
                                allowSpecial:isArch && (skybase || underwater),landingPad:skybase && tower.SkyLandingPad.Count>0);
                            UnturnedChat.Say(caller, "===== Random Raid Search =====", Color.yellow);
                            UnturnedChat.Say(caller,search.Diagnostics,Color.cyan);
                            Rocket.Core.Logging.Logger.Log("RaidableBases site search: "+search.Diagnostics);
                            if (search.Site == null)
                            {
                                UnturnedChat.Say(caller, search.Reason, Color.red);
                                return;
                            }
                            site = search.Site;
                            yaw = search.Yaw;
                        }
                        else
                        {
                            Vector3 forward = player.Player.transform.forward;
                            forward.y = 0f;
                            if (forward.sqrMagnitude < 0.001f)
                            {
                                UnturnedChat.Say(caller, "Face a valid horizontal direction.", Color.red);
                                return;
                            }
                            forward.Normalize();
                            float distance=ManualSpawnDistance(spawnTemplate,forward,yaw);
                            Vector3 candidate = player.Position + forward * distance;
                            UnturnedChat.Say(caller, "Manual spawn center: "+
                                distance.ToString("0.0",CultureInfo.InvariantCulture)+" m ahead.",Color.cyan);
                            site = skybase?SkySiteManager.Evaluate(spawnTemplate,candidate,yaw,lift,settings,tower.SkyLandingPad.Count>0):
                                underwater?UnderwaterSiteManager.Evaluate(spawnTemplate,candidate,yaw,lift,settings):
                                TerrainManager.Evaluate(spawnTemplate, candidate, yaw, lift, settings);
                            string defenseReason;
                            if(!skybase && !underwater && site.Allowed && !PerimeterDefenseManager.CheckGround(spawnTemplate,site,yaw,settings,out defenseReason))
                            {
                                site.Allowed=false;
                                site.Reason=defenseReason;
                            }
                        }

                        UnturnedChat.Say(caller, "===== Raid Site Check =====", Color.yellow);
                        UnturnedChat.Say(caller, site.Reason,
                            site.Allowed ? Color.green : Color.red);
                        if (!site.Allowed)
                            return;

                        UnturnedChat.Say(caller, "Footprint: " +
                            site.Width.ToString("0.0", CultureInfo.InvariantCulture) + " x " +
                            site.Depth.ToString("0.0", CultureInfo.InvariantCulture) + " m");
                        UnturnedChat.Say(caller, (skybase?"Terrain reference spread (informational): ":underwater?"Seabed spread: ":"Ground spread: ") +
                            (site.HighestGround - site.LowestGround).ToString("0.00", CultureInfo.InvariantCulture) +
                            " m | Slope: " + site.MaxSlope.ToString("0.0", CultureInfo.InvariantCulture) +
                            " deg | Samples: " + site.Samples);
                        UnturnedChat.Say(caller, "Origin: " +
                            site.Origin.ToString("F2") + " | Lift: " +
                            lift.ToString("0.00", CultureInfo.InvariantCulture) + " m");

                        if(skybase)UnturnedChat.Say(caller,"Skybase elevation: "+site.SkyElevation.ToString("0.0",CultureInfo.InvariantCulture)+
                            " m above terrain reference | Air clearance Y "+site.ClearanceBottom.ToString("0.0",CultureInfo.InvariantCulture)+
                            " to "+site.ClearanceTop.ToString("0.0",CultureInfo.InvariantCulture)+" | dedicated site validation",Color.cyan);
                        if(underwater)UnturnedChat.Say(caller,"Underwater volume Y "+site.ClearanceBottom.ToString("0.0",CultureInfo.InvariantCulture)+
                            " to "+site.ClearanceTop.ToString("0.0",CultureInfo.InvariantCulture)+" | Additional sampled roof cover "+
                            (generatedPlan.Archetype.IsSpecializedUnderwater?Mathf.Max(settings.UnderwaterMinRoofCover,settings.UnderwaterSpecializedMinRoofCover):settings.UnderwaterMinRoofCover).ToString("0.0",CultureInfo.InvariantCulture)+"m | dedicated site validation",Color.cyan);
                        UnturnedChat.Say(caller, "Yaw: " + yaw.ToString("0.0", CultureInfo.InvariantCulture) + " degrees");

                        if(site.AdaptiveTerrain)
                            UnturnedChat.Say(caller,"Adaptive terrain | Core "+(site.HighestGround-site.LowestGround).ToString("0.00",CultureInfo.InvariantCulture)+
                                "m | Full footprint "+(site.FullHighestGround-site.FullLowestGround).ToString("0.00",CultureInfo.InvariantCulture)+"m",Color.cyan);
                        if(!previewOnly && generatedPlan!=null && generatedPlan.Archetype.IsBlacksite)
                            BlacksiteManager.RequireLoot(false);
                        if (previewOnly)
                        {
                            UnturnedChat.Say(caller, "Preview only: no base spawned or registry saved. Site not reserved.", Color.green);
                            break;
                        }

                        Vector3 spawnOrigin = site.Origin;
                       

                        int failedPieces;

                        ActiveBase activeBase;

                        // Check that the registry is writable before placement.
                        ActiveBasePersistence.Save();
                        int spawnedPieces = BaseSpawner.Spawn(
                            spawnTemplate,
                            spawnOrigin,
                            yaw,
                            out failedPieces,
                            out activeBase);

                        if (activeBase != null && generatedPlan != null)
                        {
                            activeBase.GenerationSeed = generatedPlan.Seed;
                            activeBase.GeneratedCells = generatedPlan.Count;
                            Rocket.Core.Logging.Logger.Log("RaidableBases generated #" + activeBase.Id +
                                " seed " + generatedPlan.Seed + " cells " + generatedPlan.Count +
                                (tower == null ? "" : " stories " + tower.Stories + " honeycomb " + tower.Buffers.Count + " extra doors/floor " + tower.ExtraDoors));
                        }
                        ActiveBasePersistence.Save();

                        UnturnedChat.Say(caller,
                            "===== RaidableBases Spawner =====",
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "Template: " + spawnTemplate.Name);

                        UnturnedChat.Say(caller,
                            "Pieces spawned: " + spawnedPieces,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Failed pieces: " + failedPieces,
                            failedPieces == 0 ? Color.green : Color.red);

                        UnturnedChat.Say(caller,
                            "Rotation: " + yaw + " degrees",
                            Color.cyan);

                        if (activeBase == null)
                        {
                            UnturnedChat.Say(caller, "No active raid record returned; inspect spawn results.", Color.red);
                            break;
                        }

                        UnturnedChat.Say(caller,
    "Active Base ID: " + activeBase.Id,
    Color.yellow);

                        UnturnedChat.Say(caller,
                            "Tracked pieces: " + activeBase.Pieces.Count
                            + "/" + spawnedPieces,
                            ActiveBaseManager.IsFullyTracked(activeBase)
                                ? Color.green : Color.red);

                        if (spawnedPieces > 0 && failedPieces == 0 &&
                            ActiveBaseManager.IsFullyTracked(activeBase))
                        {
                            UnturnedChat.Say(caller,ActiveDefenseManager.InitializeNewBase(activeBase,spawnTemplate),Color.cyan);
                            UnturnedChat.Say(caller, RaidLootManager.PopulateNewBase(activeBase,spawnTemplate,site), Color.cyan);
                        }

                        if (!ActiveBaseManager.IsFullyTracked(activeBase))
                            UnturnedChat.Say(caller,
                                "Warning: some placements could not be verified.",
                                Color.yellow);

                        break;
                    case "active":

                        List<ActiveBase> activeList =
                            ActiveBaseManager.GetAll();

                        UnturnedChat.Say(caller,
                            "===== Active Raid Bases =====",
                            Color.yellow);

                        if (activeList.Count == 0)
                        {
                            UnturnedChat.Say(caller,
                                "No active raid bases.");

                            break;
                        }

                        foreach (ActiveBase raidBase in activeList)
                        {
                            int remaining =
                                ActiveBaseManager.CountRemaining(raidBase);

                            UnturnedChat.Say(caller,
                                "#" + raidBase.Id +
                                " | " + raidBase.TemplateName +
                                (raidBase.IsAutomaticEvent ? " | EVENT" : "") +
                                " | Pieces: " + remaining +
                                "/" + raidBase.Pieces.Count +
                                (!ActiveBaseManager.IsFullyTracked(raidBase)
                                    ? " | INCOMPLETE TRACKING" : "") +
                                (raidBase.RecoveryBlocked ? " | BLOCKED" :
                                    raidBase.RestoredFromDisk && !raidBase.RecoveryApproved
                                        ? " | REVIEW REQUIRED" : ""),
                                remaining == 0 ? Color.yellow : Color.green);
                        }

                        UnturnedChat.Say(caller,
                            "Total active records: " + activeList.Count,
                            Color.cyan);

                        break;

                    case "pvecheck":
                        {
                            if(command.Length>2)throw new ArgumentException("Usage: /rb pvecheck [id]");
                            int pveId=0;
                            if(command.Length==2 && (!int.TryParse(command[1],out pveId) || pveId<=0))
                                throw new ArgumentException("Usage: /rb pvecheck [id]");
                            foreach(string line in PveCompatibilityManager.Describe(pveId))
                            {
                                UnturnedChat.Say(caller,line,Color.cyan);
                                Rocket.Core.Logging.Logger.Log("RaidableBases "+line);
                            }
                            break;
                        }
                    case "powercheck":
                        {
                            int powerId;
                            if(command.Length!=2 || !int.TryParse(command[1],out powerId))
                                throw new ArgumentException("Usage: /rb powercheck <id>");
                            var powerBase=ActiveBaseManager.Get(powerId);
                            if(powerBase==null)throw new InvalidOperationException("Active base not found.");
                            foreach(string line in ActiveDefenseManager.PowerCheck(powerBase))
                            {
                                UnturnedChat.Say(caller,line,Color.cyan);
                                Rocket.Core.Logging.Logger.Log("RaidableBases "+line);
                            }
                            break;
                        }
                    case "status":

                        int baseId;

                        if (command.Length < 2 ||
                            !int.TryParse(command[1], out baseId))
                        {
                            UnturnedChat.Say(caller,
                                "Usage: /rb status <id>",
                                Color.red);

                            return;
                        }

                        ActiveBase selectedBase =
                            ActiveBaseManager.Get(baseId);

                        if (selectedBase == null)
                        {
                            UnturnedChat.Say(caller,
                                "Active base not found.",
                                Color.red);

                            return;
                        }

                        int alive =
                            ActiveBaseManager.CountRemaining(selectedBase);

                        int destroyed =
                            selectedBase.Pieces.Count - alive;

                        UnturnedChat.Say(caller,
                            "===== Raid Base Status =====",
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "Base ID: " + selectedBase.Id);

                        UnturnedChat.Say(caller,
                            "Template: " + selectedBase.TemplateName +
                            (selectedBase.IsAutomaticEvent ? " | EVENT" : " | MANUAL"));
                        if (selectedBase.GeneratedCells > 0)
                            UnturnedChat.Say(caller, "Generator seed: " + selectedBase.GenerationSeed +
                                " | Cells: " + selectedBase.GeneratedCells, Color.cyan);
                        UnturnedChat.Say(caller, selectedBase.LootAttempted
                            ? "Original loot: " + selectedBase.LootTableName + " | " +
                                selectedBase.LootItemsInserted + " inserted | " +
                                (selectedBase.LootCompleted ? "finished" : "incomplete; no refill")
                            : "Loot: not generated.");

                        UnturnedChat.Say(caller,
                            "Remaining tracked pieces: " + alive,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Destroyed or missing pieces: " + destroyed,
                            Color.red);

                        UnturnedChat.Say(caller,
                            "Originally tracked: " +
                            selectedBase.Pieces.Count +
                            "/" + selectedBase.ExpectedPieces,
                            Color.cyan);

                        UnturnedChat.Say(caller,
                            "Failed placements: " +
                            selectedBase.FailedPieces);

                        if (selectedBase.RestoredFromDisk)
                            UnturnedChat.Say(caller,
                                selectedBase.RecoveryBlocked ? "Recovery blocked: identity mismatch." :
                                selectedBase.RecoveryApproved ? "Recovered and approved." :
                                "Recovered: review before /rb recover " + baseId + " confirm",
                                Color.yellow);

                        if (!ActiveBaseManager.IsFullyTracked(selectedBase))
                        {
                            UnturnedChat.Say(caller,
                                "Warning: Base tracking is incomplete.",
                                Color.yellow);
                        }

                        break;
                    case "remove":
                        {
                            int removeId;

                            if (command.Length < 2 ||
                                !int.TryParse(command[1], out removeId))
                            {
                                UnturnedChat.Say(caller,
                                    "Usage: /rb remove <id>",
                                    Color.red);

                                return;
                            }

                            ActiveBase removeBase =
                                ActiveBaseManager.Get(removeId);

                            if (removeBase == null)
                            {
                                UnturnedChat.Say(caller,
                                    "Active base not found.",
                                    Color.red);

                                return;
                            }

                            if (removeBase.RecoveryBlocked)
                            {
                                UnturnedChat.Say(caller, "Recovery blocked: identity conflict.", Color.red);
                                return;
                            }
                            if (removeBase.RestoredFromDisk && !removeBase.RecoveryApproved)
                            {
                                UnturnedChat.Say(caller, "Review and approve with /rb recover " +
                                    removeId + " confirm first.", Color.yellow);
                                return;
                            }
                            ActiveBasePersistence.Save();
                            RemovalResult result = ActiveBaseManager.Remove(removeId);
                            ActiveBasePersistence.Save();

                            UnturnedChat.Say(caller,
                                "===== Raid Base Removal =====",
                                Color.yellow);

                            UnturnedChat.Say(caller, "Base ID: " + removeId);
                            ReportRemoval(caller, result);

                            if (ActiveBaseManager.Get(removeId) == null)
                                UnturnedChat.Say(caller,
                                    "Base record cleared.", Color.green);
                            else
                                UnturnedChat.Say(caller,
                                    "Record retained; check /rb active or /rb debug " +
                                    removeId + ".", Color.yellow);

                            break;
                        }

                    case "removeall":
                        {
                            if (command.Length != 2 ||
                                command[1].ToLower() != "confirm")
                            {
                                UnturnedChat.Say(caller,
                                    "WARNING: This removes all tracked raid bases!",
                                    Color.red);

                                UnturnedChat.Say(caller,
                                    "Use /rb removeall confirm to proceed.",
                                    Color.yellow);

                                return;
                            }

                            ActiveBasePersistence.Save();
                            RemovalResult totalResult =
                                ActiveBaseManager.RemoveAll();
                            ActiveBaseManager.Cleanup();
                            ActiveBasePersistence.Save();

                            UnturnedChat.Say(caller,
                                "===== Raid Base Removal =====",
                                Color.yellow);

                            ReportRemoval(caller, totalResult);

                            UnturnedChat.Say(caller,
                                "Remaining base records: " +
                                ActiveBaseManager.GetAll().Count,
                                Color.cyan);

                            break;
                        }

                    case "tp":
                        {
                            int teleportId;

                            if (command.Length < 2 ||
                                !int.TryParse(command[1], out teleportId))
                            {
                                UnturnedChat.Say(caller,
                                    "Usage: /rb tp <id>",
                                    Color.red);

                                return;
                            }

                            ActiveBase teleportBase =
                                ActiveBaseManager.Get(teleportId);

                            if (teleportBase == null)
                            {
                                UnturnedChat.Say(caller,
                                    "Active base not found.",
                                    Color.red);

                                return;
                            }

                            Vector3 destination;
                            float facing;
                            if (!TerrainManager.TryFindTeleport(teleportBase, out destination, out facing))
                            {
                                UnturnedChat.Say(caller,
                                    "No verified terrain landing spot found; teleport cancelled.", Color.red);
                                return;
                            }

                            player.Teleport(destination, facing);

                            UnturnedChat.Say(caller,
                                "Teleport requested near raid base #" +
                                teleportId,
                                Color.green);

                            break;
                        }

                    case "cleanup":
                        {
                            int cleanedBases =
                                ActiveBaseManager.Cleanup();
                            ActiveBasePersistence.Save();

                            UnturnedChat.Say(caller,
                                "Destroyed base records cleared: " +
                                cleanedBases,
                                Color.green);

                            break;
                        }




                    case "checkpoint":
                    {
                        ActiveBaseManager.Cleanup();
                        ActiveBasePersistence.Save();
                        UnturnedChat.Say(caller, "Active raid registry saved.", Color.green);
                        break;
                    }

                    case "recover":
                    {
                        int recoverId;
                        if (command.Length < 3 || command.Length > 4 || !int.TryParse(command[1], out recoverId))
                        {
                            UnturnedChat.Say(caller, "Usage: /rb recover <id> confirm|partial [confirm]", Color.red);
                            return;
                        }
                        ActiveBase recovered = ActiveBaseManager.Get(recoverId);
                        if (string.Equals(command[2], "partial", StringComparison.OrdinalIgnoreCase))
                        {
                            if (command.Length == 3)
                            {
                                UnturnedChat.Say(caller, ActiveBasePersistence.PreviewPartialRecovery(recovered), Color.cyan);
                                return;
                            }
                            if (!string.Equals(command[3], "confirm", StringComparison.OrdinalIgnoreCase))
                            {
                                UnturnedChat.Say(caller, "Usage: /rb recover <id> partial confirm", Color.red);
                                return;
                            }
                            foreach (string line in ActiveBasePersistence.RemoveVerifiedRecoveryPieces(recovered))
                                UnturnedChat.Say(caller, line, Color.yellow);
                            return;
                        }
                        if (command.Length != 3 || !string.Equals(command[2], "confirm", StringComparison.OrdinalIgnoreCase))
                        {
                            UnturnedChat.Say(caller, "Usage: /rb recover <id> confirm|partial [confirm]", Color.red);
                            return;
                        }
                        string recoveryReport;
                        bool rechecked = ActiveBasePersistence.RecheckRecovered(recovered, out recoveryReport);
                        UnturnedChat.Say(caller, recoveryReport, rechecked ? Color.cyan : Color.red);
                        if (!rechecked)
                        {
                            UnturnedChat.Say(caller, "Recovery not approved; check server console for details.", Color.red);
                            return;
                        }
                        if (ActiveBaseManager.CountRemaining(recovered) == 0)
                        {
                            UnturnedChat.Say(caller, "No surviving pieces; use /rb cleanup to clear the verified empty record.", Color.yellow);
                            return;
                        }
                        recovered.RecoveryApproved = true;
                        UnturnedChat.Say(caller,
                            "Recovered base approved for removal this session.", Color.green);
                        break;
                    }

                    case "debug":
                    {
                        int debugId;
                        if (command.Length != 2 ||
                            !int.TryParse(command[1], out debugId))
                        {
                            UnturnedChat.Say(caller,
                                "Usage: /rb debug <id>", Color.red);
                            return;
                        }

                        ActiveBase debugBase = ActiveBaseManager.Get(debugId);
                        if (debugBase == null)
                        {
                            UnturnedChat.Say(caller,
                                "Active base not found.", Color.yellow);
                            return;
                        }

                        string report = ActiveBaseManager.Debug(debugBase);
                        Rocket.Core.Logging.Logger.Log(
                            "RaidableBases debug #" + debugId + ": " + report);

                        foreach (string field in report.Split('|'))
                            UnturnedChat.Say(caller, field.Trim());

                        break;
                    }

                    case "list":

                        string[] templates =
                            TemplateManager.List();

                        UnturnedChat.Say(caller,
                            "===== Saved Base Templates =====",
                            Color.yellow);

                        if (templates.Length == 0)
                        {
                            UnturnedChat.Say(caller,
                                "No templates saved yet.");

                            return;
                        }

                        foreach (string name in templates)
                        {
                            UnturnedChat.Say(caller,
                                "- " + name, Color.green);
                        }

                        UnturnedChat.Say(caller,
                            "Total templates: " +
                            templates.Length,
                            Color.cyan);

                        break;

                    case "info":

                        if (command.Length < 2)
                        {
                            UnturnedChat.Say(caller,
                                "Usage: /rb info <name>",
                                Color.red);

                            return;
                        }

                        BaseTemplate saved =
                            TemplateManager.Load(command[1]);

                        int structureCount = 0;
                        int barricadeCount = 0;

                        foreach (BasePiece piece in saved.Pieces)
                        {
                            if (piece.IsBarricade)
                                barricadeCount++;
                            else
                                structureCount++;
                        }

                        UnturnedChat.Say(caller,
                            "===== Template Information =====",
                            Color.yellow);

                        UnturnedChat.Say(caller,
                            "Name: " + saved.Name);

                        UnturnedChat.Say(caller,
                            "Structures: " + structureCount,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Barricades: " + barricadeCount,
                            Color.green);

                        UnturnedChat.Say(caller,
                            "Total pieces: " + saved.Pieces.Count,
                            Color.cyan);

                        break;

                    default:

                        UnturnedChat.Say(caller,
                            "Unknown command. Use /rb help.",
                            Color.red);

                        break;
                }
            }
            catch (Exception ex)
            {
                UnturnedChat.Say(caller,
                    "RaidableBases error: " + ex.Message,
                    Color.red);

                Rocket.Core.Logging.Logger.LogError(
                    ex.ToString());
            }
        }

        // Keep the usual 20m placement for small builds. Larger templates
        // need enough space that the caller stays behind the same rotated
        // axis-aligned padded box TerrainManager uses for collision checks.
        private static float ManualSpawnDistance(BaseTemplate template,Vector3 forward,float yaw)
        {
            const float minimum=20f;
            const float padding=3f; // TerrainManager horizontal clearance padding
            const float callerClearance=6f;
            if(template==null || template.Pieces==null || template.Pieces.Count==0)return minimum;
            var rotation=Quaternion.Euler(0f,yaw,0f);
            float minX=float.MaxValue,minZ=float.MaxValue,maxX=float.MinValue,maxZ=float.MinValue;
            foreach(var piece in template.Pieces)
            {
                // TerrainManager still handles invalid templates; never
                // derive a remote candidate from malformed offsets.
                if(piece==null)return minimum;
                var offset=new Vector3(piece.PositionX,piece.PositionY,piece.PositionZ);
                if(float.IsNaN(offset.x)||float.IsNaN(offset.y)||float.IsNaN(offset.z)||
                    float.IsInfinity(offset.x)||float.IsInfinity(offset.y)||float.IsInfinity(offset.z)||
                    offset.magnitude>100f)return minimum;
                Vector3 at=rotation*offset;
                minX=Mathf.Min(minX,at.x);maxX=Mathf.Max(maxX,at.x);
                minZ=Mathf.Min(minZ,at.z);maxZ=Mathf.Max(maxZ,at.z);
            }
            // Closest projected corner of the clearance AABB. Its
            // projection must be at least callerClearance ahead of us.
            float nearX=forward.x>=0f?minX-padding:maxX+padding;
            float nearZ=forward.z>=0f?minZ-padding:maxZ+padding;
            float near=nearX*forward.x+nearZ*forward.z;
            return Mathf.Max(minimum,callerClearance-near);
        }

        private static MultiLevelLayout ParseTower(string[] command,bool advanced=false)
        {
            var profile = ProceduralArchetypes.Find(command[1]);
            int cells, stories, honey, doors, seed;
            if (!int.TryParse(command[2], out cells) || !profile.Allows(cells) ||
                !int.TryParse(command[3], out stories) || !int.TryParse(command[4], out honey) ||
                !int.TryParse(command[5], out doors))
                throw new ArgumentException("Invalid tower parameters. See /rb archetypes for cell limits.");
            int seedIndex=advanced?9:6;
            if (command.Length > seedIndex)
            {
                if (!int.TryParse(command[seedIndex], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                    throw new ArgumentException("Seed must be a signed 32-bit integer.");
            }
            else seed = UnityEngine.Random.Range(1, int.MaxValue);
            if(profile.IsSpecializedUnderwater)
                doors=UnderwaterSiteManager.Bulkheads(profile,cells,doors,RaidSettingsManager.Get());
            var result=MultiLevelLayout.Generate(ProceduralLayout.Generate(cells,seed,profile),stories,honey,doors);
            if(advanced)
            {
                int setback,triangles,ramparts;
                bool stackTriangles;
                if(!int.TryParse(command[6],out setback) || !TryParseTriangles(command[7],out triangles,out stackTriangles) || !TryParseRamparts(command[8],out ramparts))
                    throw new ArgumentException("Invalid architecture parameters. Triangles: 0-34, full, stacked:N or fullstack; ramparts: 0-34 or full.");
                if(profile.IsUnderwater && (setback!=0 || triangles!=0 || ramparts!=0))
                    throw new ArgumentException("Underwater beta: setback, triangles and ramparts must be 0.");
                if(profile.IsSkybase)
                {
                    var skySettings=RaidSettingsManager.Get();
                    SkySiteManager.ValidateLayout(result,skySettings);
                    result.SkyLandingPadSize=skySettings.SkybaseLandingPadSize;
                    result.SkyRoofAccessExplicit=skySettings.SkybaseRoofAccess;
                    result.SkyAllowRampartRemoval=skySettings.SkybaseHelipadAllowRampartRemoval;
                    result.SkyRoofAccess=skySettings.SkybaseRoofAccess || result.SkyLandingPadSize>0 || ramparts!=0;
                }
                result.ConfigureAdvanced(setback,triangles,ramparts,stackTriangles);
            }
            if(profile.IsUnderwater)
            {
                if(!advanced)throw new InvalidOperationException("Underwater needs the arch command family.");
                UnderwaterSiteManager.ValidateLayout(result,RaidSettingsManager.Get());
            }
            return result;
        }

        private static bool TryParseTriangles(string input,out int value,out bool stacked)
        {
            stacked=false;
            if(string.Equals(input,"fullstack",StringComparison.OrdinalIgnoreCase))
            {
                stacked=true;
                value=MultiLevelLayout.FullTriangles;
                return true;
            }
            const string prefix="stacked:";
            if(input.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            {
                stacked=true;
                input=input.Substring(prefix.Length);
            }
            if(string.Equals(input,"full",StringComparison.OrdinalIgnoreCase))
            {
                value=MultiLevelLayout.FullTriangles;
                return true;
            }
            return int.TryParse(input,out value) &&
                (value==MultiLevelLayout.FullTriangles || (value>=0 && value<=MultiLevelLayout.TriangleLimit));
        }

        private static bool TryParseRamparts(string input,out int value)
        {
            if(string.Equals(input,"full",StringComparison.OrdinalIgnoreCase))
            {
                value=MultiLevelLayout.FullRamparts;
                return true;
            }
            return int.TryParse(input,out value) &&
                (value==MultiLevelLayout.FullRamparts || (value>=0 && value<=MultiLevelLayout.RampartLimit));
        }

        private static void ShowTower(IRocketPlayer caller, MultiLevelLayout tower)
        {
            var f=tower.Footprint;
            UnturnedChat.Say(caller, "===== Tower & Defenses =====", Color.yellow);
            UnturnedChat.Say(caller, tower.Core.Archetype.Id + " | Seed " + tower.Core.Seed +
                " | Stories " + tower.Stories + " | Core " + tower.Core.Count + " | Honeycomb " + tower.Buffers.Count, Color.cyan);
            UnturnedChat.Say(caller, ((tower.ImprovedVertical||tower.UsesStairs)?"Internal doors by floor: "+tower.DoorsPerFloor:
                "Internal doors/story: "+tower.Doors.Count) + " (extra core door cap: " + tower.ExtraDoors +
                ") | Legacy loot hints: " + tower.Loot.Count);
            if(tower.ImprovedVertical)UnturnedChat.Say(caller,"Adaptive upper-floor partitions.",Color.cyan);
            if(tower.Stories>=MultiLevelLayout.ExtendedTowerMinStories)
                UnturnedChat.Say(caller,"Extended tower: setback core minimum "+Math.Min(4,tower.Core.Count)+".",Color.cyan);
            UnturnedChat.Say(caller,"Vertical access: "+tower.VerticalAccessReport,Color.cyan);
            if(tower.Levels!=null)
            {
                UnturnedChat.Say(caller,tower.Architecture,Color.cyan);
                if(tower.Core.Archetype.IsSkybase && tower.SkyLandingPad.Count>0)
                    UnturnedChat.Say(caller,"Clear landing deck: "+tower.SkyLandingPadSize+"x"+tower.SkyLandingPadSize+
                        " roof tiles | Ramparts cleared: "+tower.SkyPadTrimmedRamparts+" | P marks deck tiles on top story.",Color.cyan);
                if(tower.Core.Archetype.IsSkybase && tower.SkyLandingPadSize>0)
                    UnturnedChat.Say(caller,"Helipad: "+tower.SkyLandingPadReport,
                        tower.SkyLandingPad.Count>0?Color.green:Color.yellow);
                for(int level=0;level<tower.Stories;level++)
                {
                    UnturnedChat.Say(caller,"Floor "+(level+1)+" (# cell, S access bay):");
                    for(int z=f.MaxZ;z>=f.MinZ;z--)
                    {
                        string floorRow="";
                        for(int x=f.MinX;x<=f.MaxX;x++)
                        {
                            int k=MultiLevelLayout.Key(x,z);
                            floorRow+=!tower.ContainsAt(level,k)?". ":tower.IsAccessCell(k)?"S ":((level==tower.Stories-1 && tower.SkyLandingPad.Contains(k))?"P ":"# ");
                        }
                        UnturnedChat.Say(caller,floorRow.TrimEnd());
                    }
                }
                return;
            }
            for (int z=f.MaxZ;z>=f.MinZ;z--)
            {
                string row="";
                for (int x=f.MinX;x<=f.MaxX;x++)
                {
                    int k=MultiLevelLayout.Key(x,z);
                    row += f.Contains(x,z)==0 ? ". " : tower.IsAccessCell(k) ? "S " :
                        k==tower.Entrance/4 ? "E " : tower.Buffers.Contains(k) ? "H " : tower.Loot.Contains(k) ? "L " : "# ";
                }
                UnturnedChat.Say(caller,row.TrimEnd(),Color.white);
            }
            UnturnedChat.Say(caller,"E entrance (ground) | S vertical access bay | H honeycomb | L legacy loot hint | # core");
            if(tower.Loot.Count==0) UnturnedChat.Say(caller,"No legacy top loot cell; build preview reports actual storage.",Color.yellow);
        }

        private static int ProcOffset(string[] command)
        {
            int legacyCount;
            return int.TryParse(command[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out legacyCount)
                ? 1 : 2;
        }

        private static ProceduralLayout.Plan ParsePlan(string[] command, int offset)
        {
            ProceduralArchetypes.Profile profile = offset == 1 ? ProceduralArchetypes.Legacy :
                ProceduralArchetypes.Find(command[1]);
            int cells;
            if (!int.TryParse(command[offset], NumberStyles.None, CultureInfo.InvariantCulture, out cells) ||
                !profile.Allows(cells))
                throw new ArgumentException(profile.Id + " needs " + profile.MinCells + "-" +
                    profile.MaxCells + " cells (1 allowed for a calibration test).");
            int seed;
            if (command.Length > offset + 1)
            {
                if (!int.TryParse(command[offset+1], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
                    throw new ArgumentException("Seed must be a signed 32-bit integer.");
            }
            else seed = UnityEngine.Random.Range(1, int.MaxValue);
            return ProceduralLayout.Generate(cells, seed, profile);
        }

        private static void ShowPlan(IRocketPlayer caller, ProceduralLayout.Plan plan)
        {
            UnturnedChat.Say(caller, "===== Generated Plan =====", Color.yellow);
            UnturnedChat.Say(caller, (plan.Archetype ?? ProceduralArchetypes.Legacy).DisplayName +
                " | Seed: " + plan.Seed + " | Cells: " + plan.Count + " | Legacy loot hints: " + plan.LootCells.Count, Color.cyan);
            foreach (string row in ProceduralLayout.Rows(plan))
                UnturnedChat.Say(caller, row, Color.white);
            string[] sides = { "N", "E", "S", "W" };
            UnturnedChat.Say(caller, "# floor | D door cell | L legacy loot hint | B both | . empty");
            UnturnedChat.Say(caller, "Door faces " + sides[plan.DoorSide] + " in local layout (before yaw).");
        }

        private static void ReportRemoval(IRocketPlayer caller, RemovalResult result)
        {
            UnturnedChat.Say(caller, "Removal requests: " + result.Requested);
            UnturnedChat.Say(caller,
                "Confirmed removed: " + result.Confirmed, Color.green);
            UnturnedChat.Say(caller,
                "Awaiting verification: " + result.Unconfirmed,
                result.Unconfirmed == 0 ? Color.green : Color.yellow);
            UnturnedChat.Say(caller,
                "Removal call errors: " + result.Failed,
                result.Failed == 0 ? Color.green : Color.red);
            if (result.SkippedBases > 0)
                UnturnedChat.Say(caller,
                    "Recovered/blocked bases skipped: " + result.SkippedBases, Color.yellow);
        }

        private static float ReadRadius(
            string[] command, int index)
        {
            float radius = 15f;

            if (command.Length > index)
            {
                if (!float.TryParse(
                    command[index],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out radius))
                {
                    throw new ArgumentException(
                        "Invalid radius.");
                }
            }

            if (float.IsNaN(radius) ||
                float.IsInfinity(radius) ||
                radius < 1f || radius > 100f)
            {
                throw new ArgumentException(
                    "Radius must be between 1 and 100 meters.");
            }

            return radius;
        }
    }
}
