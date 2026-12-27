using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace RaidableBases.Managers
{
    // Main-thread only. Only the four plugin settings files are managed.
    // Backups are the exact validated XML bytes, not regenerated defaults.
    internal static class RaidXmlRecovery
    {
        private static bool initialized;
        private static readonly Dictionary<string,string> errors=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        internal static void Reset()
        {
            initialized=false;
            errors.Clear();
        }

        internal static string PathFor(string name)
        {
            return Path.GetFullPath(Path.Combine(RaidableBasesPlugin.Instance.TemplatesDirectory,"..",name));
        }

        // True when the live events file was missing and has been recreated.
        // A previously faulted scheduler must NOT automatically resume.
        internal static bool Poll()
        {
            bool first=!initialized;
            initialized=true;
            Check("RaidSettings.xml",first,()=>RaidSettingsManager.Reload());
            Check("RaidLoot.xml",first,()=>RaidLootSettingsManager.Reload());
            Check("RaidDiscovery.xml",first,()=>RaidDiscoverySettingsManager.Reload());
            return Check("RaidEvents.xml",first,()=>RaidEventSettings.Load());
        }

        private static bool Check(string name,bool first,Action reload)
        {
            try
            {
                string path=PathFor(name);
                bool missing=!File.Exists(path);
                if(first || missing)
                    reload();
                if(File.Exists(path))errors.Remove(name);
                return missing && File.Exists(path);
            }
            catch(Exception ex)
            {
                string prior;
                if(!errors.TryGetValue(name,out prior) || prior!=ex.Message)
                    Rocket.Core.Logging.Logger.LogError("RaidableBases XML recovery ("+name+"): "+ex.Message);
                errors[name]=ex.Message;
                return false;
            }
        }

        internal static T Load<T>(string path,Func<T> defaults,Action<T> validate,int maxChars) where T:class
        {
            string backup=path+".lastgood";
            var serializer=new XmlSerializer(typeof(T));
            byte[] bytes;
            T settings;
            if(File.Exists(path))
            {
                // Existing malformed XML is never overwritten. Preserve the
                // previous backup until a new configuration fully validates.
                bytes=ReadBounded(path,maxChars);
                settings=Parse(bytes,serializer,validate,maxChars,path);
                SaveBackup(backup,bytes,maxChars);
                return settings;
            }
            if(File.Exists(backup))
            {
                bytes=ReadBounded(backup,maxChars);
                settings=Parse(bytes,serializer,validate,maxChars,backup);
                // Never overwrite a file created by an editor while recovering.
                WriteAtomic(path,bytes,false);
                Rocket.Core.Logging.Logger.Log("RaidableBases restored "+Path.GetFileName(path)+" from validated .lastgood backup.");
                return settings;
            }
            settings=defaults();
            validate(settings);
            using(var stream=new MemoryStream())
            {
                serializer.Serialize(stream,settings);
                bytes=stream.ToArray();
            }
            // Persist the valid default in backup first so it can be recovered
            // after an interruption before the live file is created.
            SaveBackup(backup,bytes,maxChars);
            WriteAtomic(path,bytes,false);
            Rocket.Core.Logging.Logger.Log("RaidableBases created default "+Path.GetFileName(path)+" (no previous backup).");
            return settings;
        }

        private static T Parse<T>(byte[] bytes,XmlSerializer serializer,Action<T> validate,int maxChars,string path) where T:class
        {
            T value;
            using(var stream=new MemoryStream(bytes,false))
            using(var reader=XmlReader.Create(stream,new XmlReaderSettings {
                DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=maxChars
            }))
            {
                value=(T)serializer.Deserialize(reader);
                while(reader.Read()) { } // validate the entire XML document
            }
            if(value==null)throw new InvalidDataException(Path.GetFileName(path)+" is empty.");
            validate(value);
            return value;
        }

        // Allow common Unicode encodings; XmlReader separately limits characters.
        private static byte[] ReadBounded(string path,int maxChars)
        {
            long limit=(long)maxChars*4+4096;
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(file.Length>limit)throw new InvalidDataException(Path.GetFileName(path)+" exceeds XML size limit.");
                using(var result=new MemoryStream())
                {
                    byte[] buffer=new byte[8192];
                    int n;
                    while((n=file.Read(buffer,0,buffer.Length))>0)
                    {
                        if(result.Length+n>limit)throw new InvalidDataException(Path.GetFileName(path)+" exceeds XML size limit.");
                        result.Write(buffer,0,n);
                    }
                    return result.ToArray();
                }
            }
        }

        private static void SaveBackup(string path,byte[] bytes,int maxChars)
        {
            if(File.Exists(path))
            {
                // If an old backup exceeds the limit, the validated live
                // bytes can still replace it; never load an oversized backup.
                if(new FileInfo(path).Length<=(long)maxChars*4+4096)
                {
                    byte[] old=ReadBounded(path,maxChars);
                    if(old.Length==bytes.Length)
                    {
                        bool same=true;
                        for(int i=0;i<old.Length;i++)if(old[i]!=bytes[i]){same=false;break;}
                        if(same)return;
                    }
                }
            }
            WriteAtomic(path,bytes,true);
        }

        private static void WriteAtomic(string path,byte[] bytes,bool replace)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+".tmp."+Guid.NewGuid().ToString("N");
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {file.Write(bytes,0,bytes.Length);file.Flush(true);}
                if(replace && File.Exists(path))
                    File.Replace(temp,path,null);
                else
                    File.Move(temp,path);
            }
            finally
            {
                if(File.Exists(temp))File.Delete(temp);
            }
        }
    }
}
