using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Hypr
{
    internal sealed class Release
    {
        const string Repo="hyperspace42/hypr-cursor";
        internal const string Page="https://github.com/"+Repo+"/releases/latest";
        const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
        const int PackageLimit=32*1024*1024, ExeLimit=48*1024*1024;
        internal static readonly Version Current=new Version(typeof(Release).Assembly.GetName().Version.ToString(3));
        internal readonly Version version;
        readonly string url, digest;
        readonly int size;

        public sealed class Asset
        {
            public string name {get;set;}
            public string browser_download_url {get;set;}
            public string digest {get;set;}
            public int size {get;set;}
            public string state {get;set;}
        }
        public sealed class Metadata
        {
            public string tag_name {get;set;}
            public bool? draft {get;set;}
            public bool? prerelease {get;set;}
            public Asset[] assets {get;set;}
        }

        Release(Version v,Asset asset)
        {
            version=v; size=asset.size; url=asset.browser_download_url; digest=asset.digest;
        }
        internal static Release Parse(string json,Version installed)
        {
            var data=new JavaScriptSerializer {RecursionLimit=14,MaxJsonLength=524288}.Deserialize<Metadata>(json);
            Version v;
            if(data==null || data.draft!=false || data.prerelease!=false || String.IsNullOrEmpty(data.tag_name) ||
                !Version.TryParse(data.tag_name.Substring(1),out v) || v.Build<0 || v.Revision!=-1 || data.tag_name!="v"+v)
                throw new InvalidDataException();
            if(v<=installed)return null;
            string name="hypr-Cursor-"+v+"-Windows-x64.zip";
            string target="https://github.com/"+Repo+"/releases/download/v"+v+"/"+name;
            foreach(var asset in data.assets??new Asset[0])
            {
                if(asset==null || asset.name!=name || asset.browser_download_url!=target || asset.state!="uploaded")continue;
                if(asset.size<=0 || asset.size>PackageLimit || asset.digest==null || asset.digest.Length!=71 ||
                    !asset.digest.StartsWith("sha256:",StringComparison.Ordinal))throw new InvalidDataException();
                for(int i=7;i<asset.digest.Length;i++)if(!Uri.IsHexDigit(asset.digest[i]))throw new InvalidDataException();
                return new Release(v,asset);
            }
            throw new InvalidDataException();
        }
        static byte[] Read(Stream input,int limit)
        {
            using(var output=new MemoryStream())
            {
                byte[] buffer=new byte[32768];
                int n;
                while((n=input.Read(buffer,0,buffer.Length))>0)
                {
                    if(output.Length+n>limit)throw new InvalidDataException();
                    output.Write(buffer,0,n);
                }
                return output.ToArray();
            }
        }
        static byte[] Get(string address,int limit)
        {
            var uri=new Uri(address);
            for(int i=0;i<4;i++)
            {
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent="hypr-Cursor/"+Current;
                request.Accept=address==Api?"application/vnd.github+json":"application/octet-stream";
                request.Timeout=request.ReadWriteTimeout=15000;
                request.AllowAutoRedirect=false;
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    if(response.StatusCode==HttpStatusCode.OK)
                    {
                        if(response.ContentLength>limit)throw new InvalidDataException();
                        using(var stream=response.GetResponseStream())return Read(stream,limit);
                    }
                    var location=response.Headers["Location"];
                    if(address==Api || (int)response.StatusCode<300 || (int)response.StatusCode>=400 ||
                        !Uri.TryCreate(uri,location,out uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
                        uri.UserInfo.Length!=0 || !(uri.Host=="github.com" || uri.Host=="release-assets.githubusercontent.com" ||
                        uri.Host=="objects.githubusercontent.com"))throw new InvalidDataException();
                }
            }
            throw new InvalidDataException();
        }
        internal static Release Latest()
        {
            return Parse(Encoding.UTF8.GetString(Get(Api,524288)),Current);
        }
        internal static string Hash(Stream stream)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        internal byte[] Download() { return Unpack(Get(url,size)); }
        internal byte[] Unpack(byte[] bytes)
        {
            if(bytes.Length!=size)throw new InvalidDataException();
            using(var stream=new MemoryStream(bytes,false))
            {
                if(!String.Equals("sha256:"+Hash(stream),digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                stream.Position=0;
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
                {
                    // Read one exact member into memory. Archive paths never become local paths.
                    var exe=zip.GetEntry("hypr Cursor.exe");
                    if(exe==null || exe.Length<1 || exe.Length>ExeLimit)throw new InvalidDataException();
                    using(var file=exe.Open())
                    {
                        var data=Read(file,ExeLimit);
                        if(data.LongLength!=exe.Length)throw new InvalidDataException();
                        return data;
                    }
                }
            }
        }
        internal void VerifyFile(string path)
        {
            var name=AssemblyName.GetAssemblyName(path);
            if(name.Name!="hypr Cursor" || name.ProcessorArchitecture!=ProcessorArchitecture.Amd64 ||
                name.Version.ToString(3)!=version.ToString())throw new InvalidDataException();
        }
    }
}
