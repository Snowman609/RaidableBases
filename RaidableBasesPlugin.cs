using RaidableBases.Managers;
using Rocket.Core.Logging;
using Rocket.Core.Plugins;
using System.IO;
using RaidableBases.Managers;

namespace RaidableBases
{
    public class RaidableBasesPlugin : RocketPlugin
    {
        public static RaidableBasesPlugin Instance { get; private set; }

        public string TemplatesDirectory { get; private set; }

        protected override void Load()
        {
            Instance = this;

            TemplatesDirectory = Path.Combine(
                Directory, "Templates");

            System.IO.Directory.CreateDirectory(
                TemplatesDirectory);

            Logger.Log("================================");
            Logger.Log("RaidableBases v0.2.0");
            Logger.Log("Plugin successfully loaded!");
            Logger.Log("Template directory initialized!");
            Logger.Log("================================");
            RaidEventManager.Start();
        }

        protected override void Unload()
        {
            RaidEventManager.Stop();
            Instance = null;

            Logger.Log("RaidableBases successfully unloaded!");
        }
        private void Update()
        {
            RaidEventManager.Tick();
        }
    }
}
