using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using SDG.Unturned;

namespace RaidableBases.Managers
{
    // Patch only the three PvE predicate call sites in the two native sentry
    // targeting methods. Never mutate the global game mode or shared item assets.
    internal static class PveRaidSentryManager
    {
        private const string PatchId="raidablebases.native-pve-raid-sentry";
        private static Harmony harmony;
        private static MethodInfo nativeGate, scan, alert;
        private static Func<InteractableSentry,bool> originalGate;
        private static bool requested, attempted, installed;
        private static long allowed;
        private static string status="not requested",failure="";
        private const BindingFlags NativeFlags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        internal static string Status { get { return status+" | Scoped gate passes "+allowed; } }

        internal static void Sync(bool enable)
        {
            requested=enable;
            if(!enable)
            {
                status=installed?"installed, disabled by settings/native mode":"disabled by settings/native mode";
                return;
            }
            if(installed){status="installed and enabled";return;}
            if(attempted){status=failure;return;} // One attempt per plugin load. No noisy retry loop.
            attempted=true;
            try
            {
                nativeGate=typeof(InteractableSentry).GetMethod("get_MeetsPvPRequirement",NativeFlags);
                scan=typeof(InteractableSentry).GetMethod("ScanForTargets",NativeFlags);
                alert=typeof(InteractableSentry).GetMethod("AlertDamagedBy",NativeFlags);
                // Exact IL hashes from the supplied server assembly for 3.26.3.17.
                // Changed engine methods require review before granting new permissions.
                RequireHash(nativeGate,"4d399563ff2ff20c8b11681d664181f6464b31c988b0c74ac9724bcbce57fc0f");
                RequireHash(scan,"c7da1e8cc2e1295780cffdb0dc8fb8cdf569b3680b67227b58f695ded2571280");
                RequireHash(alert,"c8b7bdf57f359d57422c49ec14f355638471505c49b54713d593fcaf8a090868");
                if(nativeGate.ReturnType!=typeof(bool) || nativeGate.GetParameters().Length!=0)
                    throw new InvalidOperationException("Unexpected native sentry predicate signature.");
                originalGate=(Func<InteractableSentry,bool>)Delegate.CreateDelegate(typeof(Func<InteractableSentry,bool>),nativeGate);
                harmony=new Harmony(PatchId);
                var transpiler=new HarmonyMethod(typeof(PveRaidSentryManager).GetMethod("ReplaceGate",BindingFlags.Static|BindingFlags.NonPublic));
                harmony.Patch(scan,transpiler:transpiler);
                harmony.Patch(alert,transpiler:transpiler);
                installed=true;
                status="installed and enabled";
                Rocket.Core.Logging.Logger.Log("RaidableBases: scoped native PvE sentry targeting patch installed.");
            }
            catch(Exception ex)
            {
                installed=false;
                failure=status="UNAVAILABLE: "+ex.GetType().Name+": "+ex.Message;
                RemovePatches();
                Rocket.Core.Logging.Logger.LogError("RaidableBases PvE sentry: "+status);
            }
        }

        private static void RequireHash(MethodInfo method,string expected)
        {
            if(method==null || method.IsStatic || method.GetMethodBody()==null)
                throw new InvalidOperationException("Unsupported native sentry method.");
            using(var sha=SHA256.Create())
            {
                string actual=BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-","").ToLowerInvariant();
                if(actual!=expected)throw new InvalidOperationException("Unreviewed native IL: "+method.Name+". PvE sentry bypass not installed.");
            }
        }

        private static IEnumerable<CodeInstruction> ReplaceGate(IEnumerable<CodeInstruction> instructions,MethodBase original)
        {
            // Materialize first and require the entire expected count before
            // changing anything. Keep existing labels and exception blocks.
            var result=instructions.ToList();
            int expected=original.Equals(scan)?2:original.Equals(alert)?1:0;
            var calls=result.Where(x=>(x.opcode==OpCodes.Call || x.opcode==OpCodes.Callvirt) && Equals(x.operand,nativeGate)).ToList();
            if(expected==0 || calls.Count!=expected)
                throw new InvalidOperationException("Native sentry predicate call sites changed: "+original.Name);
            var replacement=typeof(PveRaidSentryManager).GetMethod("OriginalOrVerifiedRaid",BindingFlags.Static|BindingFlags.NonPublic);
            foreach(var call in calls){call.opcode=OpCodes.Call;call.operand=replacement;}
            return result;
        }

        // Original native permission always wins. Our additional permission is
        // evaluated per instance, only while both settings are active on PvE.
        private static bool OriginalOrVerifiedRaid(InteractableSentry sentry)
        {
            if(originalGate(sentry))return true;
            if(!CanOverride(sentry))return false;
            allowed++;
            return true;
        }

        internal static bool CanOverride(InteractableSentry sentry)
        {
            if(!installed || !requested || Provider.isPvP || !Level.isLoaded || sentry==null)return false;
            try
            {
                return sentry.sentryMode==ESentryMode.HOSTILE &&
                    PveCompatibilityManager.IsVerifiedRaidBuildable(sentry.transform,true);
            }
            catch(Exception){return false;}
        }

        private static void RemovePatches()
        {
            if(harmony==null)return;
            // Remove only our transpilers; other mods' patches are untouched.
            foreach(var method in new[]{scan,alert})
            {
                if(method==null)continue;
                try{harmony.Unpatch(method,HarmonyPatchType.Transpiler,PatchId);}
                catch(Exception ex){Rocket.Core.Logging.Logger.LogError("RaidableBases PvE sentry unpatch: "+ex.Message);}
            }
            harmony=null;
            // Keep the original delegate valid even if a failed unpatch leaves
            // a wrapper running. installed=false makes it native-only.
        }

        internal static void Stop()
        {
            requested=false;installed=false;
            RemovePatches();
            attempted=false;allowed=0;status="not requested";failure="";
        }
    }
}
