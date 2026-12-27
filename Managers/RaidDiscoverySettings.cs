using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace RaidableBases.Managers
{
    public sealed class RaidDiscoverySettings
    {
        public bool Enabled = true;
        public bool IncludeManualRaids = false;
        public bool ShowWorldCoordinates = true;
        public bool ShowNearestLocation = true;
        public bool ShowLootTier = true;
        public bool ShowExpiration = true;
        public int PageSize = 5;
        public int CommandCooldownSeconds = 3;
        public int RefreshSeconds = 3;

        internal void Validate()
        {
            if (PageSize < 1 || PageSize > 10 ||
                CommandCooldownSeconds < 1 || CommandCooldownSeconds > 60 ||
                RefreshSeconds < 2 || RefreshSeconds > 15)
                throw new InvalidDataException("RaidDiscovery.xml: PageSize 1-10, CommandCooldownSeconds 1-60, RefreshSeconds 2-15.");
        }
    }

    internal static class RaidDiscoverySettingsManager
    {
        private static RaidDiscoverySettings current;
        private static string loadedPath;
        private static bool failed;

        internal static RaidDiscoverySettings Get()
        {
            if (loadedPath != SettingsPath() || !File.Exists(SettingsPath())) return Reload();
            if (failed) throw new InvalidDataException("Discovery settings invalid. Ask an administrator to reload.");
            return current ?? Reload();
        }

        internal static RaidDiscoverySettings Reload()
        {
            string path = SettingsPath();
            loadedPath = path;
            current = null;
            try
            {
                RaidDiscoverySettings next=RaidXmlRecovery.Load(path,()=>new RaidDiscoverySettings(),x=>x.Validate(),65536);
                current = next;
                failed = false;
                RaidDiscoveryManager.Invalidate();
                return next;
            }
            catch
            {
                failed = true;
                RaidDiscoveryManager.Invalidate();
                throw;
            }
        }

        private static string SettingsPath()
        {
            return Path.GetFullPath(Path.Combine(
                RaidableBasesPlugin.Instance.TemplatesDirectory, "..", "RaidDiscovery.xml"));
        }
    }
}
