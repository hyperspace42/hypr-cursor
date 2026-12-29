using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Web.Script.Serialization;

namespace Hypr
{
    internal static class UpdateTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok)throw new Exception("Updates: "+name);
        }
        static void Reject(Action action)
        {
            try { action(); }
            catch(InvalidDataException) { return; }
            throw new Exception("Updates: invalid release accepted");
        }
        internal static void Run(string root)
        {
            var json=new JavaScriptSerializer();
            string filename="hypr-Cursor-3.0.0-Windows-x64.zip";
            var asset=new Release.Asset {state="uploaded",name=filename,
                browser_download_url="https://github.com/hyperspace42/hypr-cursor/releases/download/v3.0.0/"+filename};
            var metadata=new Release.Metadata {tag_name="v3.0.0",draft=false,prerelease=false,assets=new[]{asset}};
            byte[] data;
            using(var archive=new MemoryStream())
            {
                using(var zip=new ZipArchive(archive,ZipArchiveMode.Create,true))
                {
                    using(var file=zip.CreateEntry("hypr Cursor.exe").Open())file.WriteByte(42);
                    zip.CreateEntry("../other");
                }
                data=archive.ToArray();
                archive.Position=0;
                asset.size=data.Length;
                asset.digest="sha256:"+Release.Hash(archive).ToLowerInvariant();
            }
            string payload=json.Serialize(metadata);
            var prior=new Version(2,6,0);
            var release=Release.Parse(payload,prior);
            Check(release.version==new Version(3,0,0) && release.Unpack(data)[0]==42,"select Windows x64 executable");
            Check(Release.Parse(payload,release.version)==null && Release.Parse(payload,new Version(3,0,1))==null,"no downgrade");
            Reject(()=>Release.Parse(payload.Replace("github.com","example.org"),prior));
            Reject(()=>Release.Parse(payload.Replace("v3.0.0","v3.0.0-rc"),prior));
            Reject(()=>Release.Parse(payload.Replace("sha256:","md5:"),prior));
            Reject(()=>Release.Parse(payload.Replace("false","true"),prior));
            Reject(()=>Release.Parse(payload.Replace("v3.0.0","v3.0.0.0"),prior));
            data[0]^=1;
            Reject(()=>release.Unpack(data));

            var dir=Directory.CreateDirectory(Path.Combine(root,"Update test "+Guid.NewGuid().ToString("N"))).FullName;
            string target=Path.Combine(dir,"installed"),next=Path.Combine(dir,"next"),backup=Path.Combine(dir,"backup");
            File.WriteAllText(target,"old");
            Check(Installer.WritableFolder(target),"verify write access");
            // DeleteOnClose can briefly leave a pending directory entry.
            Check(SpinWait.SpinUntil(()=>Directory.GetFiles(dir).Length==1,1000) && File.ReadAllText(target)=="old",
                "remove the write probe without moving the installed file");
            File.WriteAllText(next,"new");
            string digest;
            using(var file=File.OpenRead(next))digest=Release.Hash(file);
            using(var guard=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                ThreadPool.QueueUserWorkItem(_=>{Thread.Sleep(155);guard.Close();});
                Installer.Swap(next,target,backup,digest,()=>Check(File.ReadAllText(target)=="new","installed"));
            }
            Check(File.ReadAllText(backup)=="old","backup retained");
            File.Delete(backup);
            File.WriteAllText(next,"bad");
            Reject(()=>Installer.Swap(next,target,backup,digest,()=>{throw new Exception("Unverified file launched");}));
            Check(File.ReadAllText(target)=="new" && !File.Exists(backup),"restore if file changes before launch");
            File.WriteAllText(next,"bad");
            using(var file=File.OpenRead(next))digest=Release.Hash(file);
            Reject(()=>Installer.Swap(next,target,backup,digest,()=>{throw new InvalidDataException();}));
            Check(File.ReadAllText(target)=="new" && !File.Exists(backup),"restore on failed launch");
            File.Delete(target);Directory.Delete(dir);
        }
    }
}
