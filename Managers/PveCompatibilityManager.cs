using System;
using System.Collections.Generic;
using System.Reflection;
using SDG.Unturned;
using Steamworks;
using UnityEngine;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    // Native PvE guard. Must run on Unity main thread, never toggles Provider.isPvP.
    // Veto only: a previous cancellation or zero damage is never re-enabled.
    public static class PveCompatibilityManager
    {
        private static bool started, hooked, enabled, protectOutside, protectUnattributed, blockZombies;
        private static bool registryReady;
        private static string lastError="", registryError="";
        private static long barricadeHits, structureHits, raidPassed, raidAlreadyDenied, protectedOutside,
            zombieDenied, identityErrors, outsidePassed;
        private static long chargeCleanupPassed, chargeCleanupAlreadyDenied;
        private static int nextErrorLogFrame=-1;

        // Bound callbacks to the existing scheduler's plugin load/unload lifecycle.
        internal static void Start()
        {
            if(started)return;
            started=true;registryReady=false;lastError="";registryError="";nextErrorLogFrame=-1;
            barricadeHits=structureHits=raidPassed=raidAlreadyDenied=protectedOutside=zombieDenied=identityErrors=outsidePassed=0;
            chargeCleanupPassed=chargeCleanupAlreadyDenied=0;
            try
            {
                BarricadeManager.onDamageBarricadeRequested+=OnBarricade;
                try {StructureManager.onDamageStructureRequested+=OnStructure;}
                catch {BarricadeManager.onDamageBarricadeRequested-=OnBarricade;throw;}
                hooked=true;
                ApplySettings(RaidSettingsManager.Get());
            }
            catch(Exception ex)
            {
                lastError=ex.Message;
                Rocket.Core.Logging.Logger.LogError("RaidableBases PvE start: "+ex.Message);
            }
        }

        internal static void Stop()
        {
            if(hooked)
            {
                BarricadeManager.onDamageBarricadeRequested-=OnBarricade;
                StructureManager.onDamageStructureRequested-=OnStructure;
            }
            hooked=false;started=false;enabled=false;registryReady=false;
            PveRaidSentryManager.Stop();
        }

        internal static void ApplySettings(RaidSettings settings)
        {
            enabled=settings.PveCompatibilityEnabled;
            protectOutside=settings.PveProtectNonRaidBuildables;
            protectUnattributed=settings.PveProtectUnattributedBuildableDamage;
            blockZombies=settings.PveBlockZombieDamageToRaids;
            if(started && hooked)PveRaidSentryManager.Sync(enabled && settings.PveRaidSentryBypassEnabled && !Provider.isPvP);
        }

        // Runs independently of the automatic raid event enable/fault switches.
        internal static void Poll()
        {
            if(!started || !hooked)return;
            try
            {
                ApplySettings(RaidSettingsManager.Get());
                lastError="";
                if(!enabled || Provider.isPvP || !Level.isLoaded)return;
                ActiveBasePersistence.EnsureLoaded();
                registryReady=true;registryError="";
            }
            catch(Exception ex)
            {
                registryReady=false;registryError=ex.Message;
                if(UnityEngine.Time.frameCount>=nextErrorLogFrame)
                {
                    nextErrorLogFrame=UnityEngine.Time.frameCount+600;
                    Rocket.Core.Logging.Logger.LogError("RaidableBases PvE guard: "+ex.Message);
                }
            }
        }

        private static bool IsVerifiedPiece(ActiveBasePiece piece,Transform exactRoot,bool barricade)
        {
            if(piece==null || exactRoot==null || piece.Model==null || piece.Model!=exactRoot ||
                piece.IsBarricade!=barricade || !piece.WasVerifiedInRegion || piece.MissingOnRecovery ||
                piece.Fingerprint==null)return false;
            return ActiveBaseManager.IsAlive(piece) && ActiveBasePersistence.Matches(piece,piece.Fingerprint);
        }

        // Public integration point for compatible protection plugins.
        // Only exact, live, uniquely tracked pieces qualify. No owner-ID or radius shortcut.
        // This predicate does NOT authorize a native damage cancellation override.
        public static bool IsVerifiedRaidBuildable(Transform exactRoot,bool barricade)
        {
            if(!started || exactRoot==null || !Level.isLoaded)return false;
            try
            {
                ActiveBasePersistence.EnsureLoaded();
                registryReady=true;registryError="";
                int matches=0;
                foreach(var active in ActiveBaseManager.GetAll())
                {
                    if(active==null)continue;
                    foreach(var piece in active.Pieces)
                    {
                        if(piece==null || piece.Model!=exactRoot)continue;
                        if(++matches>1 || active.RecoveryBlocked || !ReferenceEquals(ActiveBaseManager.Get(active.Id),active) ||
                            !IsVerifiedPiece(piece,exactRoot,barricade))return false;
                    }
                }
                return matches==1;
            }
            catch(Exception ex)
            {
                identityErrors++;registryError=ex.Message;registryReady=false;
                return false;
            }
        }

        private static void OnBarricade(CSteamID instigator,Transform root,ref ushort pendingDamage,ref bool shouldAllow,EDamageOrigin origin)
        {
            // Native detonation damages the charge itself once with a distinct
            // origin. Exempt ONLY that exact charge from our protection veto.
            // Observe the same callbacks in PvP without changing native rules.
            if(started && hooked && origin==EDamageOrigin.Charge_Self_Destruct && IsExactCharge(root))
            {
                if(shouldAllow && pendingDamage>0)chargeCleanupPassed++;
                else chargeCleanupAlreadyDenied++;
                return; // Never alter another subscriber's veto or damage.
            }
            Handle(instigator,root,true,ref pendingDamage,ref shouldAllow,origin);
        }

        private static bool IsExactCharge(Transform root)
        {
            if(root==null)return false;
            try
            {
                var charge=root.GetComponent<InteractableCharge>();
                return charge!=null && charge.transform==root;
            }
            catch(Exception){return false;} // Unknown target: ordinary guard policy.
        }

        private static void OnStructure(CSteamID instigator,Transform root,ref ushort pendingDamage,ref bool shouldAllow,EDamageOrigin origin)
        {
            Handle(instigator,root,false,ref pendingDamage,ref shouldAllow,origin);
        }

        private static void Handle(CSteamID instigator,Transform root,bool barricade,ref ushort damage,ref bool allow,EDamageOrigin origin)
        {
            if(!started || !hooked || !enabled || Provider.isPvP || damage==0)return;
            if(barricade)barricadeHits++;else structureHits++;
            bool verified=IsVerifiedRaidBuildable(root,barricade);
            if(verified)
            {
                if(!allow){raidAlreadyDenied++;return;}
                if(blockZombies && origin.ToString().StartsWith("Zombie",StringComparison.OrdinalIgnoreCase))
                {allow=false;damage=0;zombieDenied++;return;}
                // Native checks and any other subscribers still have final say.
                raidPassed++;return;
            }
            // Guard any unattributed origin by default too: detached explosions
            // may not carry a live player. Opt out if environmental damage is desired.
            if(protectOutside && (protectUnattributed || instigator.m_SteamID!=0))
            {allow=false;damage=0;protectedOutside++;return;}
            outsidePassed++;
        }

        // Read the native asset property only, never mutate shared item assets.
        // Name spelling can differ between game versions.
        private static bool? ReadBypass(ItemSentryAsset asset)
        {
            if(asset==null)return null;
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.IgnoreCase;
            foreach(string name in new[]{"BypassesPvEMode","sentryBypassesPvE","Sentry_Bypasses_PvE","bypassesPvE","BypassesPvE"})
            {
                try
                {
                    var p=asset.GetType().GetProperty(name,flags);
                    if(p!=null && p.PropertyType==typeof(bool) && p.GetIndexParameters().Length==0)return (bool)p.GetValue(asset,null);
                    var f=asset.GetType().GetField(name,flags);
                    if(f!=null && f.FieldType==typeof(bool))return (bool)f.GetValue(asset);
                }
                catch(Exception){return null;}
            }
            return null;
        }

        internal static List<string> Describe(int id)
        {
            var rows=new List<string>();
            rows.Add("Native server mode: "+(Provider.isPvP?"PvP":"PvE")+" | Compatibility "+(enabled?"enabled":"disabled")+" | Hooks "+(hooked?"attached":"NOT attached"));
            rows.Add("Guard active: "+(started && hooked && enabled && !Provider.isPvP?"yes":"no")+" | Registry "+(registryReady?"verified":"not yet verified")+
                " | Protect non-raid "+(protectOutside?"on":"off")+" | Unattributed "+(protectUnattributed?"on":"off")+" | Zombie raid guard "+(blockZombies?"on":"off"));
            rows.Add("Session hits B/S "+barricadeHits+"/"+structureHits+" | Verified raid passed "+raidPassed+" | Already denied "+raidAlreadyDenied+
                " | Outside blocked "+protectedOutside+" | Zombie blocked "+zombieDenied+" | Outside passed "+outsidePassed+" | Identity errors "+identityErrors);
            if(lastError.Length>0)rows.Add("Hook/settings error: "+lastError);
            if(registryError.Length>0)rows.Add("Registry error: "+registryError);
            rows.Add("Passed = our guard did not veto; native checks and later plugins can still deny. Zero hits may mean damage blocked before the hook.");
            rows.Add("Charge self-cleanup passed "+chargeCleanupPassed+" | Already denied/zero "+chargeCleanupAlreadyDenied+" (observed in PvP and PvE; not proof of removal)");
            rows.Add("Native raid sentry patch: "+PveRaidSentryManager.Status);
            if(id==0)return rows;
            ActiveBasePersistence.EnsureLoaded();
            var active=ActiveBaseManager.Get(id);
            if(active==null)throw new InvalidOperationException("Active base not found.");
            int yes=0,no=0,unknown=0,unverified=0,scoped=0;
            foreach(var piece in active.Pieces)
            {
                if(piece==null || !piece.IsBarricade)continue;
                var asset=Assets.find(EAssetType.ITEM,piece.ItemId) as ItemSentryAsset;
                if(asset==null)continue;
                if(!IsVerifiedRaidBuildable(piece.Model,true)){unverified++;continue;}
                bool? bypass=ReadBypass(asset);
                if(bypass==false && PveRaidSentryManager.CanOverride(piece.Model.GetComponent<InteractableSentry>()))scoped++;
                if(bypass==true)yes++;else if(bypass==false)no++;else unknown++;
            }
            rows.Add("Raid #"+id+" | Sentry PvE bypass verified yes/no/unknown: "+yes+"/"+no+"/"+unknown+" | Unverified/missing "+unverified);
            rows.Add("Verified hostile sentries eligible for scoped PvE targeting: "+scoped+" | Native targeting, damage hooks and live behavior still apply.");
            return rows;
        }
    }
}
