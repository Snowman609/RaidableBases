using System;
using System.Collections.Generic;
using System.Globalization;
using Rocket.API;
using Rocket.Unturned.Chat;
using Rocket.Unturned.Player;
using RaidableBases.Managers;
using UnityEngine;

namespace RaidableBases.Commands
{
    public sealed class CommandRaids : IRocketCommand
    {
        public AllowedCaller AllowedCaller => AllowedCaller.Player;
        public string Name => "raids";
        public string Help => "Discover active public raid events, directions and nearest map locations.";
        public string Syntax => "/raids [page <number>|nearest|info <id>]";
        public List<string> Aliases => new List<string>();
        public List<string> Permissions => new List<string> { "raidablebases.raids" };

        public void Execute(IRocketPlayer caller, string[] command)
        {
            UnturnedPlayer player = caller as UnturnedPlayer;
            if (player == null) return;
            string action = command.Length == 0 ? "page" : command[0].ToLowerInvariant();
            int number = 1;
            bool valid = (command.Length == 0) ||
                (action == "nearest" && command.Length == 1) ||
                ((action == "page" || action == "info") && command.Length == 2 &&
                    int.TryParse(command[1], NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                    number > 0);
            if (!valid)
            {
                UnturnedChat.Say(caller, "Usage: " + Syntax, Color.yellow);
                return;
            }

            try
            {
                RaidDiscoverySettings settings = RaidDiscoverySettingsManager.Get();
                if (!settings.Enabled)
                {
                    UnturnedChat.Say(caller, "Public raid discovery is disabled.", Color.yellow);
                    return;
                }
                int wait;
                if (!RaidDiscoveryManager.CanQuery(caller.Id, settings.CommandCooldownSeconds, out wait))
                {
                    UnturnedChat.Say(caller, "Try /raids again in " + wait + "s.", Color.yellow);
                    return;
                }
                RaidDiscoveryManager.Results result = RaidDiscoveryManager.Get(
                    player.Position, player.Player.transform.forward, settings);
                if (result.Raids.Count == 0)
                {
                    UnturnedChat.Say(caller, result.Partial ? "No raids found in this partial search. Try again shortly." :
                        "No public raid bases are currently available.", Color.yellow);
                    return;
                }

                if (action == "nearest" || action == "info")
                {
                    RaidDiscoveryManager.RaidInfo selected = action == "nearest" ? result.Raids[0] :
                        result.Raids.Find(r => r.Base.Id == number);
                    if (selected == null)
                    {
                        UnturnedChat.Say(caller, "Raid not available for public discovery.", Color.yellow);
                        return;
                    }
                    UnturnedChat.Say(caller, "===== Raid #" + selected.Base.Id + " =====", Color.yellow);
                    SayEntry(caller, selected, settings);
                    UnturnedChat.Say(caller, "Navigation: " + selected.Relative +
                        " | Re-run /raids info " + selected.Base.Id + " while moving.", Color.cyan);
                    if (settings.ShowWorldCoordinates)
                        UnturnedChat.Say(caller, "World X: " + selected.Base.Origin.x.ToString("0", CultureInfo.InvariantCulture) +
                            " | Z: " + selected.Base.Origin.z.ToString("0", CultureInfo.InvariantCulture));
                }
                else
                {
                    int pages = (result.Raids.Count + settings.PageSize - 1) / settings.PageSize;
                    if (number > pages)
                    {
                        UnturnedChat.Say(caller, "Available pages: 1-" + pages, Color.yellow);
                        return;
                    }
                    UnturnedChat.Say(caller, "===== Public Raids " + number + "/" + pages + " =====", Color.yellow);
                    int start = (number - 1) * settings.PageSize;
                    int end = Math.Min(start + settings.PageSize, result.Raids.Count);
                    for (int i = start; i < end; i++)
                        SayEntry(caller, result.Raids[i], settings);
                    UnturnedChat.Say(caller, "/raids nearest | /raids info <id> | /raids page <n>", Color.cyan);
                }
                if (result.Partial)
                    UnturnedChat.Say(caller, "Partial results: some raid identities were not checked this refresh.", Color.yellow);
            }
            catch (Exception)
            {
                // No server paths, stack traces, or registry errors to public players.
                UnturnedChat.Say(caller, "Raid discovery is temporarily unavailable. Try again later.", Color.red);
            }
        }

        private static void SayEntry(IRocketPlayer caller, RaidDiscoveryManager.RaidInfo raid,
            RaidDiscoverySettings settings)
        {
            string line = "#" + raid.Base.Id + " " + RaidDiscoveryManager.SafeText(raid.Base.TemplateName, 32) +
                " | " + RaidDiscoveryManager.DistanceLabel(raid.Distance) + " " + raid.Bearing;
            if (settings.ShowLootTier)
                line += " | Loot: " + RaidDiscoveryManager.Tier(raid.Base);
            if (settings.ShowExpiration)
                line += " | " + RaidEventManager.DiscoveryExpiry(raid.Base);
            UnturnedChat.Say(caller, line, Color.white);
            if (settings.ShowNearestLocation)
            {
                string landmark=RaidLandmarkManager.Describe(raid.Base.Origin);
                if (!string.IsNullOrEmpty(landmark))
                    UnturnedChat.Say(caller, "#"+raid.Base.Id+" Location: "+landmark, Color.cyan);
            }
        }
    }
}
