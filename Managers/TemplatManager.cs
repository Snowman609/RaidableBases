using System;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using RaidableBases.Models;

namespace RaidableBases.Managers
{
    public static class TemplateManager
    {
        private static string GetPath(string name)
        {
            if (string.IsNullOrWhiteSpace(name) ||
                !Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]{1,64}\z"))
            {
                throw new ArgumentException(
                    "Use 1-64 letters, numbers, underscores or hyphens.");
            }

            return Path.Combine(
                RaidableBasesPlugin.Instance.TemplatesDirectory,
                name.ToLowerInvariant() + ".json");
        }

        public static void Save(BaseTemplate template)
        {
            if (template.Pieces.Count == 0)
            {
                throw new InvalidOperationException(
                    "No building pieces were detected.");
            }

            string path = GetPath(template.Name);

            string json = JsonConvert.SerializeObject(
                template, Formatting.Indented);

            using (FileStream stream = new FileStream(
                path, FileMode.CreateNew))
            using (StreamWriter writer = new StreamWriter(stream))
            {
                writer.Write(json);
            }
        }

        public static BaseTemplate Load(string name)
        {
            string path = GetPath(name);

            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    "Template does not exist: " + name);
            }

            string json = File.ReadAllText(path);

            BaseTemplate template =
                JsonConvert.DeserializeObject<BaseTemplate>(json);

            if (template == null ||
                template.Pieces == null ||
                template.FormatVersion != 1)
            {
                throw new InvalidDataException(
                    "Invalid or unsupported template.");
            }

            return template;
        }

        public static string[] List()
        {
            string[] files = Directory.GetFiles(
                RaidableBasesPlugin.Instance.TemplatesDirectory,
                "*.json");

            for (int i = 0; i < files.Length; i++)
            {
                files[i] = Path.GetFileNameWithoutExtension(
                    files[i]);
            }

            Array.Sort(files);

            return files;
        }
    }
}

