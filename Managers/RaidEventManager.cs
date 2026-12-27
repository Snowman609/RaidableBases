using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Rocket.Unturned.Chat;
using SDG.Unturned;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // All methods must be called on Unity's main thread.
    // No background timers, coroutines or duplicate scheduled callbacks.
    public static class RaidEventManager
    {
        private static readonly Stopwatch clock = new Stopwatch();
        private static RaidEventSettings settings;
        private static bool running;
        private static bool faulted;
        private static bool recoveredEvents;
        private static long nextPoll;
        private static long nextSpawn;
        private static bool retryPending, retryProcedural;
        private static int siteFailures;
        private static string retryMap;
        private static string lastResult = "Not started.";

        public static void Start()
        {
            if (running) return;
            clock.Restart();
            running = true;
            settings = null;
            faulted = false;
            recoveredEvents=false;
            RaidXmlRecovery.Reset();
            nextPoll = 0;
            nextSpawn = 0;
            ClearRetry();
            lastResult = "Waiting for world.";
            PveCompatibilityManager.Start();
        }

        public static void Stop()
        {
            PveCompatibilityManager.Stop();
            running = false;
            clock.Stop();
            ClearRetry();
            settings = null;
            lastResult = "Scheduler stopped.";
        }

        private static bool WorldReady()
        {
            return Level.isLoaded && !string.IsNullOrEmpty(Provider.map) &&
                StructureManager.regions != null && BarricadeManager.regions != null &&
                StructureManager.regions.Length > 0 && BarricadeManager.regions.Length > 0;
        }

        // Call from the plugin's Update(). Only polls every 10 seconds.
        public static void Tick()
        {
            if (!running || clock.ElapsedMilliseconds < nextPoll)
                return;
            nextPoll = clock.ElapsedMilliseconds + 10000;
            // File recovery is independent of event enable/fault/world state.
            if(RaidXmlRecovery.Poll())recoveredEvents=true;
            PveCompatibilityManager.Poll();
            if(faulted)return;
            if(!WorldReady())
            {
                if(retryPending && settings!=null)
                {
                    ScheduleNext();
                    lastResult="Site retry cancelled: world unavailable.";
                }
                return;
            }
            try
            {
                if (settings == null || recoveredEvents || !System.IO.File.Exists(RaidXmlRecovery.PathFor("RaidEvents.xml"))) Reload();
                if (!settings.Enabled) return;
                CancelRetryIfMapChanged();
                ActiveBasePersistence.EnsureLoaded();

                // Retire verified completed bases and save the registry.
                if (ActiveBaseManager.Cleanup() > 0)
                    ActiveBasePersistence.Save();

                // Expire at most one eligible event per poll.
                ExpireOne();

                if (clock.ElapsedMilliseconds >= nextSpawn)
                    RunSpawn();
            }
            catch (Exception ex)
            {
                Fault(ex);
            }
        }

        public static void Reload()
        {
            if (!running)
                throw new InvalidOperationException("Scheduler not started. Check plugin Start/Update hooks.");
            try
            {
                RaidEventSettings next = RaidEventSettings.Load();
                settings = next;
                recoveredEvents=false;
                faulted = false;
                nextPoll = clock.ElapsedMilliseconds;
                ScheduleNext();
                lastResult = settings.Enabled ? "Enabled; waiting for next interval." : "Disabled in RaidEvents.xml.";
            }
            catch (Exception ex)
            {
                Fault(ex);
                throw;
            }
        }

        private static void ClearRetry()
        {
            retryPending=false;
            retryProcedural=false;
            siteFailures=0;
            retryMap=null;
        }

        private static void ScheduleNext()
        {
            ClearRetry();
            nextSpawn = clock.ElapsedMilliseconds + settings.SpawnIntervalMinutes * 60000L;
        }

        private static void CancelRetryIfMapChanged()
        {
            if(retryPending && !string.Equals(retryMap,Provider.map,StringComparison.OrdinalIgnoreCase))
            {
                ScheduleNext();
                lastResult="Site retry cancelled: map changed.";
            }
        }

        private static void ScheduleSiteRetry(bool procedural)
        {
            if(!settings.SiteRetryEnabled)
            {
                ScheduleNext();
                return;
            }
            // Initial failure is #1; N retries permit N further attempts.
            if(siteFailures<int.MaxValue)siteFailures++;
            if(settings.MaxSiteRetries>0 && siteFailures>settings.MaxSiteRetries)
            {
                lastResult+=" | Site retry limit reached; normal interval resumed.";
                ScheduleNext();
                return;
            }
            int delay=settings.SiteRetryDelaySeconds;
            int steps=(siteFailures-1)/5;
            while(steps>0 && delay<settings.SiteRetryMaxDelaySeconds)
            {
                delay=Math.Min(delay*2,settings.SiteRetryMaxDelaySeconds);
                steps--;
            }
            retryPending=true;
            retryProcedural=procedural;
            retryMap=Provider.map;
            long now=clock.ElapsedMilliseconds;
            nextSpawn=now+delay*1000L;
            nextPoll=now+10000L;
            lastResult="Site retry #"+siteFailures+" scheduled in "+delay+"s | "+lastResult;
        }

        public static string CancelRetry()
        {
            if(!running || faulted || settings==null || !retryPending)
                return "No pending site retry to cancel.";
            ScheduleNext();
            lastResult="Site retry cancelled by admin; normal interval resumed.";
            return lastResult;
        }

        private static void Fault(Exception ex)
        {
            faulted = true;
            ClearRetry();
            lastResult = "Paused after error: " + ex.Message;
            Rocket.Core.Logging.Logger.LogError("RaidableBases events paused: " + ex);
        }

        public static string Status()
        {
            if (!running) return "Scheduler stopped; check plugin hooks.";
            if (faulted) return lastResult + " | Fix and /rb eventsreload.";
            if (settings == null) return "Waiting for world/settings.";
            if (!settings.Enabled) return "Events disabled. Edit RaidEvents.xml and /rb eventsreload.";
            long seconds = Math.Max(0, (nextSpawn - clock.ElapsedMilliseconds + 999) / 1000);
            string schedule=retryPending
                ?"Site retry #"+siteFailures+" pending | Next retry in "+seconds+"s"
                :"Next attempt in "+seconds+"s";
            return "Events enabled | "+schedule+" | Cap: " +
                settings.MaxActiveBases + " | Procedural: " + settings.ProceduralChancePercent + "% | Last: " + lastResult;
        }

        internal static List<string> WeightStatus()
        {
            if(settings==null)return new List<string>{"No live event settings. Run /rb eventsreload."};
            var rows=ProceduralEventGenerator.Describe(settings);
            if(faulted)rows.Insert(0,"Scheduler paused; showing last loaded settings.");
            return rows;
        }

        // Read the live scheduler state; this never reloads config or expires a base.
        internal static string DiscoveryExpiry(ActiveBase active)
        {
            if (!active.IsAutomaticEvent) return "No auto expiry";
            if (!running || faulted || settings == null || !settings.Enabled)
                return "Expiry paused";
            if (settings.LifetimeMinutes == 0) return "No auto expiry";
            if (active.RestoredFromDisk && !active.RecoveryApproved)
                return "Expiry awaiting review";
            if (active.SpawnedAt == default(DateTime)) return "Expiry unknown";
            double minutes = settings.LifetimeMinutes -
                (DateTime.UtcNow - active.SpawnedAt.ToUniversalTime()).TotalMinutes;
            if (minutes <= 0) return "Expiry due (clearance)";
            return "Expiry in ~" + Math.Ceiling(minutes).ToString("0", CultureInfo.InvariantCulture) + "m";
        }

        // An explicit admin test attempt, still subject to every event guard.
        public static string SpawnNow()
        {
            if (!running || faulted || !WorldReady())
                return "Scheduler unavailable or paused. Check /rb events.";
            try
            {
                if (settings == null || recoveredEvents || !System.IO.File.Exists(RaidXmlRecovery.PathFor("RaidEvents.xml"))) Reload();
                if (!settings.Enabled) return "Events are disabled. Enable and reload first.";
                CancelRetryIfMapChanged();
                // Repeated admin calls cannot bypass the pending retry cooldown.
                if(retryPending && clock.ElapsedMilliseconds<nextSpawn)return Status();
                ActiveBasePersistence.EnsureLoaded();
                if (ActiveBaseManager.Cleanup() > 0)
                    ActiveBasePersistence.Save();
                RunSpawn();
                return lastResult;
            }
            catch (Exception ex)
            {
                Fault(ex);
                return lastResult;
            }
        }

        private static void RunSpawn()
        {
            // One bounded attempt per call; no catch-up bursts.
            // Every terminal outcome schedules the full interval. Site exhaustion
            // alone schedules another bounded attempt on a later poll.
            if (ActiveBaseManager.GetAll().Count >= settings.MaxActiveBases)
            {
                lastResult = "Skipped: active raid cap reached.";
                ScheduleNext();
                return;
            }

            int online = 0;
            foreach (SteamPlayer client in Provider.clients)
                if (client != null && client.player != null) online++;
            if (online < settings.MinOnlinePlayers)
            {
                lastResult = "Skipped: not enough online players.";
                ScheduleNext();
                return;
            }

            // Roll source once per event cycle, before any world placement. No silent switching
            // to saved templates when a procedural roll fails, or vice versa.
            ProceduralEventGenerator.Candidate generated = null;
            BaseTemplate template;
            string name;
            bool useProcedural = retryPending ? retryProcedural : UnityEngine.Random.Range(0, 100) < settings.ProceduralChancePercent;
            // Rare chance is independent of normal saved/procedural weights.
            // No failed-site retry ever gets another rare roll.
            bool blacksiteDrawn=false;
            if(!retryPending && settings.RareBlacksiteEnabled && settings.RareBlacksiteChancePerTenThousand>0)
            {
                bool alreadyActive=false;
                foreach(var a in ActiveBaseManager.GetAll())
                    if(ProceduralArchetypes.IsBlacksiteName(a.TemplateName)){alreadyActive=true;break;}
                if(!alreadyActive && UnityEngine.Random.Range(0,10000)<settings.RareBlacksiteChancePerTenThousand)
                {
                    blacksiteDrawn=true;
                    string rareReason;
                    generated=ProceduralEventGenerator.TryBlacksite(out rareReason);
                    if(generated==null)Rocket.Core.Logging.Logger.Log("Blacksite draw skipped: "+rareReason+" | normal event source retained.");
                }
            }
            // Blacksite retains its independent first roll. Remaining fresh
            // cycles get one disjoint sky/water roll; caps never redistribute odds.
            if(generated==null && !blacksiteDrawn && !retryPending && (settings.SkybaseEventsEnabled || settings.UnderwaterEventsEnabled))
            {
                int skyCount=0,wetCount=0;
                foreach(var a in ActiveBaseManager.GetAll())
                {
                    if(ProceduralArchetypes.IsSkybaseName(a.TemplateName))skyCount++;
                    if(ProceduralArchetypes.IsUnderwaterName(a.TemplateName) && !ProceduralArchetypes.IsBlacksiteName(a.TemplateName))wetCount++;
                }
                int skyChance=settings.SkybaseEventsEnabled?settings.SkybaseEventChancePerTenThousand:0;
                int wetChance=settings.UnderwaterEventsEnabled?settings.UnderwaterEventChancePerTenThousand:0;
                int roll=UnityEngine.Random.Range(0,10000);
                bool selectSky=roll<skyChance && skyCount<settings.SkybaseEventMaxActive;
                bool selectWet=roll>=skyChance && roll<skyChance+wetChance && wetCount<settings.UnderwaterEventMaxActive;
                if(selectSky || selectWet)
                {
                    string specialReason;
                    generated=ProceduralEventGenerator.TrySpecial(settings,RaidSettingsManager.Get(),selectSky,out specialReason);
                    if(generated==null)Rocket.Core.Logging.Logger.Log("Special raid draw skipped: "+specialReason+" | normal event source retained.");
                }
            }
            if(generated!=null)
            {
                template=generated.Template;name=template.Name;
                Rocket.Core.Logging.Logger.Log("RaidableBases rare event candidate: "+generated.Description);
            }
            else if (useProcedural)
            {
                string reason;
                generated = ProceduralEventGenerator.TryBuild(settings, out reason);
                if (generated == null)
                {
                    lastResult = "Skipped procedural event: " + reason;
                    ScheduleNext();
                    Rocket.Core.Logging.Logger.Log("RaidableBases event: " + lastResult);
                    return;
                }
                template = generated.Template;
                name = template.Name;
                Rocket.Core.Logging.Logger.Log("RaidableBases procedural event candidate: " + generated.Description);
            }
            else
            {
                List<string> eligible = EligibleTemplates();
                if (eligible.Count == 0)
                {
                    lastResult = "Skipped: no eligible saved templates.";
                    ScheduleNext();
                    return;
                }
                name = eligible[UnityEngine.Random.Range(0, eligible.Count)];
                template = TemplateManager.Load(name);
            }
            RaidSettings terrain = RaidSettingsManager.Get();
            bool compactEnabled=settings.ProceduralFallbackOnSiteFailure && ProceduralEventGenerator.CanCompact(settings,generated) &&
                terrain.MaxSearchAttempts>=2;
            bool compactUsed=false;
            // Opt-in reserves part of the existing search budget for ONE
            // smaller layout, never a second independent full search.
            var siteClock=Stopwatch.StartNew();
            RandomSiteManager.SearchResult search = RandomSiteManager.Find(template,null,terrain.DefaultFloorLift,terrain,
                compactEnabled?(int?)(terrain.MaxTerrainProbes*2/3):null,
                compactEnabled?(int?)Math.Max(1,terrain.MaxSearchAttempts*2/3):null,
                compactEnabled?(int?)Math.Max(1,terrain.SearchBudgetMilliseconds*2/3):null,
                allowSpecial:generated!=null && (generated.Plan.Archetype.IsSkybase || generated.Plan.Archetype.IsUnderwater),
                landingPad:generated!=null && generated.LandingPad);
            Rocket.Core.Logging.Logger.Log("RaidableBases event site search: "+search.Diagnostics);
            bool retryableSiteFailure=search.RetryableSiteFailure;
            string compactNote="";
            bool firstRecorded=false;
            // Only actual placement rejection invokes the fallback; invalid
            // assets, bad settings and unavailable world remain real errors.
            if(search.Site==null && compactEnabled && search.RetryableSiteFailure && search.Rejections.Count>0 &&
                siteClock.ElapsedMilliseconds<terrain.SearchBudgetMilliseconds)
            {
                ProceduralEventGenerator.RecordSiteReject(generated,search.Reason);
                firstRecorded=true;
                int probesLeft=terrain.MaxTerrainProbes-search.Probes,checksLeft=terrain.MaxSearchAttempts-search.Attempts;
                if(probesLeft>0 && checksLeft>0)
                {
                    string compactReason;
                    var compact=ProceduralEventGenerator.TryCompact(settings,generated,out compactReason);
                    int timeLeft=terrain.SearchBudgetMilliseconds-(int)Math.Min(int.MaxValue,siteClock.ElapsedMilliseconds);
                    if(compact!=null && timeLeft>0)
                    {
                        Rocket.Core.Logging.Logger.Log("RaidableBases compact site fallback: "+compact.Description);
                        var retry=RandomSiteManager.Find(compact.Template,null,terrain.DefaultFloorLift,terrain,probesLeft,checksLeft,timeLeft);
                        Rocket.Core.Logging.Logger.Log("RaidableBases compact site search: "+retry.Diagnostics);
                        if(retry.Site!=null)
                        {
                            generated=compact;template=compact.Template;name=template.Name;search=retry;compactUsed=true;
                        }
                        else
                        {
                            // A compact attempt can run out of its leftover
                            // time before sampling. Do not lose the original
                            // genuine site failure just because of that.
                            retryableSiteFailure=retryableSiteFailure &&
                                (retry.RetryableSiteFailure || (retry.Probes==0 && retry.Reason.StartsWith("Search time budget reached.",StringComparison.Ordinal)));
                            ProceduralEventGenerator.RecordSiteReject(compact,retry.Reason);
                            compactNote=" | Compact retry: "+retry.Reason+" | "+retry.Diagnostics;
                        }
                    }
                    else compactNote=" | Compact retry skipped: "+(compact==null?compactReason:"search budget reached during build");
                }
            }
            if (search.Site == null)
            {
                if(!firstRecorded)ProceduralEventGenerator.RecordSiteReject(generated,search.Reason);
                lastResult = "Skipped: " + name + " - " + search.Reason + " | " + search.Diagnostics+compactNote;
                if(retryableSiteFailure)ScheduleSiteRetry(useProcedural);
                else ScheduleNext();
                Rocket.Core.Logging.Logger.Log("RaidableBases event: " + lastResult);
                return;
            }

            ActiveBasePersistence.Save();
            int failed;
            ActiveBase active = null;
            int spawned;
            try
            {
                spawned = BaseSpawner.Spawn(template, search.Site.Origin, search.Yaw,
                    out failed, out active);
            }
            finally
            {
                // If a spawn throws after creating a record, retain it and pause
                // rather than allowing the next event to repeat unsafe placement.
                if (active != null)
                {
                    active.IsAutomaticEvent = true;
                    if (generated != null)
                    {
                        active.GenerationSeed = generated.Plan.Seed;
                        active.GeneratedCells = generated.Plan.Count;
                    }
                }
                ActiveBasePersistence.Save();
            }

            if (active == null || spawned <= 0 || failed != 0 ||
                !ActiveBaseManager.IsFullyTracked(active))
                throw new InvalidOperationException("Event spawn incomplete. Inspect /rb active before resuming.");

            ProceduralEventGenerator.RecordSpawn(generated);
            string defenseReport=ActiveDefenseManager.InitializeNewBase(active,template);
            string lootReport = RaidLootManager.PopulateNewBase(active,template,search.Site);
            if(ProceduralArchetypes.IsBlacksiteName(name) && !active.LootCompleted)
                throw new InvalidOperationException("Blacksite not announced: reward population failed. "+lootReport+" | Inspect/remove the tracked raid before resuming.");
            lastResult = "Spawned event #" + active.Id + " (" + name + "). " + lootReport + " | " + defenseReport+(compactUsed?" | Compact site fallback":"");
            if (generated != null)
                lastResult += " | " + generated.Description;
            if(retryPending)lastResult+=" | Succeeded on site retry #"+siteFailures;
            Rocket.Core.Logging.Logger.Log("RaidableBases: " + lastResult);
            if(ProceduralArchetypes.IsBlacksiteName(name))
                Announce("RARE RAID: Classified Blacksite #"+active.Id+" appeared at X "+active.Origin.x.ToString("0",CultureInfo.InvariantCulture)+", Z "+active.Origin.z.ToString("0",CultureInfo.InvariantCulture)+"!");
            else if(ProceduralArchetypes.IsSkybaseName(name) || ProceduralArchetypes.IsUnderwaterName(name))
                Announce("SPECIAL RAID #"+active.Id+" ("+name+") appeared at X "+active.Origin.x.ToString("0",CultureInfo.InvariantCulture)+
                    ", Y "+active.Origin.y.ToString("0",CultureInfo.InvariantCulture)+", Z "+active.Origin.z.ToString("0",CultureInfo.InvariantCulture)+"!");
            else Announce("Raid event #" + active.Id + " (" + name + ") appeared at X " +
                active.Origin.x.ToString("0", CultureInfo.InvariantCulture) + ", Z " +
                active.Origin.z.ToString("0", CultureInfo.InvariantCulture) + "!");
            // Interval starts after the actual attempt so slow saves cannot cause a burst.
            ScheduleNext();
        }

        private static List<string> EligibleTemplates()
        {
            HashSet<string> allow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in settings.TemplateNames.Split(','))
                if (!string.IsNullOrWhiteSpace(name)) allow.Add(name.Trim());
            bool all = string.IsNullOrWhiteSpace(settings.TemplateNames);
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in TemplateManager.List())
            {
                if (!string.IsNullOrWhiteSpace(name) && !ProceduralBaseManager.IsCalibration(name) &&
                    !ProceduralArchetypes.IsSkybaseName(name) && !ProceduralArchetypes.IsUnderwaterName(name) &&
                    !ProceduralArchetypes.IsBlacksiteName(name) &&
                    (all || allow.Contains(name)) && seen.Add(name))
                    result.Add(name);
            }
            return result;
        }

        private static void ExpireOne()
        {
            if (settings.LifetimeMinutes == 0) return;
            DateTime now = DateTime.UtcNow;
            foreach (ActiveBase active in ActiveBaseManager.GetAll())
            {
                // Manual and pre-upgrade bases are never automatically deleted.
                if (!active.IsAutomaticEvent || active.SpawnedAt == default(DateTime) ||
                    (now - active.SpawnedAt.ToUniversalTime()).TotalMinutes < settings.LifetimeMinutes)
                    continue;
                if (!ActiveBaseManager.IsFullyTracked(active) || active.RecoveryBlocked ||
                    (active.RestoredFromDisk && !active.RecoveryApproved))
                    continue;
                if (!ClearOfPlayers(active))
                    continue;

                // Recheck identity even for this-session bases. No radius deletion.
                foreach (ActiveBasePiece piece in active.Pieces)
                {
                    if (ActiveBaseManager.IsAlive(piece) &&
                        !ActiveBasePersistence.Matches(piece, piece.Fingerprint))
                        throw new InvalidOperationException("Expiry identity mismatch at #" + active.Id);
                }
                ActiveBasePersistence.Save();
                RemovalResult removal = ActiveBaseManager.Remove(active.Id);
                ActiveBasePersistence.Save();
                if (removal.Failed > 0 || removal.SkippedBases > 0)
                    throw new InvalidOperationException("Expiry removal could not be verified for #" + active.Id);
                if (ActiveBaseManager.Get(active.Id) == null)
                {
                    lastResult = "Expired raid #" + active.Id + ".";
                    Announce("Raid event #" + active.Id + " has expired.");
                }
                else
                    lastResult = "Expiry awaiting verification for #" + active.Id + ".";
                return;
            }
        }

        private static bool ClearOfPlayers(ActiveBase active)
        {
            float radius = 5f;
            foreach (ActiveBasePiece piece in active.Pieces)
            {
                if (piece.Fingerprint == null) return false;
                float dx = piece.Fingerprint.X - active.Origin.x;
                float dz = piece.Fingerprint.Z - active.Origin.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (float.IsNaN(distance) || float.IsInfinity(distance)) return false;
                radius = Mathf.Max(radius, distance + 5f);
                if (ActiveBaseManager.IsAlive(piece) && piece.Model != null)
                {
                    Vector3 delta = piece.Model.position - active.Origin;
                    distance = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
                    if (float.IsNaN(distance) || float.IsInfinity(distance)) return false;
                    radius = Mathf.Max(radius, distance + 5f);
                }
            }
            float minimum = radius + settings.ExpiryPlayerClearance;
            foreach (SteamPlayer client in Provider.clients)
            {
                if (client == null || client.player == null) continue;
                Vector3 delta = client.player.transform.position - active.Origin;
                float distance = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
                if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < minimum)
                    return false;
            }
            return true;
        }

        private static void Announce(string message)
        {
            if (settings.AnnounceEvents)
                UnturnedChat.Say(message, Color.yellow);
        }
    }
}
