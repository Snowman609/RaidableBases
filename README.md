# RaidableBases

**A free, advanced raiding event plugin for Unturned.**

RaidableBases brings a new endgame experience to Unturned by introducing procedurally generated, loot-filled bases for players to discover, attack and raid.

Designed with both PvE and PvP communities in mind, RaidableBases gives server owners extensive control over raid difficulty, rewards, defenses, generation and automatic events.
<img width="1920" height="1080" alt="image" src="https://github.com/user-attachments/assets/8409d453-b5d6-423c-967b-5d0b00ae2843" />

## Features

### Procedural Base Generation
- Randomized base layouts and room arrangements.
- Multiple unique base archetypes.
- Small hideouts, safehouses, towers and massive fortresses.
- Terrain-aware placement.
- Multi-story construction and honeycomb defenses.
- Support for custom saved base templates.

### Skybases
- Automatically generated aerial fortresses.
- Configurable minimum and maximum spawning heights.
- Challenging defenses and valuable rewards.

### Underwater Bases
- Specialized underwater construction.
- Unique underwater loot opportunities.
- Configurable generation and spawning conditions.

### Advanced Loot System
- Extensive customizable loot pools.
- Easy, medium, hard, elite and exclusive Blacksite loot.
- Mixed-tier loot distribution.
- Randomized container fullness.
- Configurable minimum item quantities.
- Randomized item durability.
- Gun-only rifle racks.
- Loot diversity and inventory capacity management.

### Active Base Defenses
- Powered sentries.
- Automatic sentry reloading with limited spare ammunition.
- Generator initialization and fuel management.
- Claim flags and perimeter defenses.
- Configurable defense difficulty.

### Automatic Raid Events
- Randomized scheduled raids.
- Configurable event frequency and lifetime.
- Automatic expired base cleanup.
- Maximum active raid limits.
- Player announcements.
- Raid persistence and restart recovery.

### PvE Compatibility
Optional PvE protection allows players to participate in raid events while helping protect ordinary player-owned structures.

Raid sentries can be configured to remain hostile on native PvE servers.

### Player Discovery
Players can locate active raid events using `/raids`, including information about nearby named map locations.

<img width="1920" height="1080" alt="image" src="https://github.com/user-attachments/assets/44d57417-d072-47b0-8ca6-8d57556bda1f" />


## Commands

| Command | Description |
|---|---|
| `/raids` | View available public raids |
| `/raids nearest` | Find the nearest raid |
| `/raids info <id>` | View raid information |
| `/rb help` | Access administrative commands |
| `/rb active` | View active raid records |
| `/rb version` | Check the installed plugin version |

A complete command reference is included in the downloadable README.

## Installation

1. Download the latest release from the [Releases](../../releases) section.
2. Install RaidableBases.dll into Rocket/Plugins.
3. Install the included Harmony dependency into Rocket/Libraries if a compatible version is not already installed.
4. Select your preferred configuration profile.
5. Install and validate the supplied procedural templates.
6. Configure permissions, test raid generation and enable automatic events

   https://www.youtube.com/watch?v=YkPK24wJbnM Also a video guide on youtube.

Detailed installation instructions are provided with every release.
<img width="1920" height="1080" alt="image" src="https://github.com/user-attachments/assets/fb4ef5cb-e1c7-47f7-b9d2-19e460ce2865" />


## Requirements

- Unturned Dedicated Server
- Compatible Rocket plugin loader
- Harmony 2.x — included with the release

No additional client-side Workshop mod is required when using vanilla assets.

## Configuration

RaidableBases includes extensively documented XML configuration files, two default configuration profiles and 111 procedural calibration templates.

Server owners can customize their raiding experience to suit their community.

## Support and Feedback

Found a bug, compatibility issue or have a feature suggestion?

Please report it through the [Issues](../../issues) section. Include your plugin version, map, server configuration and relevant screenshots or logs.

I am not sure if this works on curated maps but every base map works but
Pei has problems due to steep and uneven terrian.
Washington/Russia/Germany/yukon work very well and most bases spawn well on those maps.
there is also a buit in retry system that it trys again to spawn the base if a spawn fails in one place.

## Free for the Community

RaidableBases is my first ever unturned plugin and i hope you all enjoy it feel free to say what you want about the plugin i want your feedback to make my next plugins better.

I also have started making unturned mods i anly have one right now but im am planing on creating many more!

This is my workshop page https://steamcommunity.com/id/AdamSmasher123/myworkshopfiles/ if you want to check it out feel free to!

You can also leave comments on my steam profile if you would want to talk about the plugin that way.

Thank you for supporting my project!
