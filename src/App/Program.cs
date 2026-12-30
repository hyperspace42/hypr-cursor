using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.CompilerServices;
using System.Security.Principal;

[assembly: AssemblyTitle("hypr Cursor")]
[assembly: AssemblyDescription("Animated cursor for Windows")]
[assembly: AssemblyProduct("hypr Cursor")]
[assembly: AssemblyVersion("3.6.0.8")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Hypr
{
    internal static class Program
    {
        internal static byte[] Resource(string name)
        {
            using (Stream stream=typeof(Program).Assembly.GetManifestResourceStream(name))
            {
                if (stream==null) throw new FileNotFoundException(name);
                using (BinaryReader br=new BinaryReader(stream)) return br.ReadBytes((int)stream.Length);
            }
        }
        // Multiple load contexts can request Core independently. Both must see the same types.
        static readonly Lazy<Assembly> core=new Lazy<Assembly>(()=>Assembly.Load(Resource("Microsoft.Web.WebView2.Core.dll")));
        static readonly Lazy<Assembly> forms=new Lazy<Assembly>(()=>Assembly.Load(Resource("Microsoft.Web.WebView2.WinForms.dll")));
        static Assembly Find(object sender, ResolveEventArgs e)
        {
            string name=new AssemblyName(e.Name).Name;
            if (name=="Microsoft.Web.WebView2.Core") return core.Value;
            if (name=="Microsoft.Web.WebView2.WinForms") return forms.Value;
            return null;
        }
        internal static string Loader(string root)
        {
            string dir=Path.Combine(root,"WebView2-1.0.2903.40");
            Directory.CreateDirectory(dir);
            foreach (string name in new[]{"WebView2Loader.dll","LICENSE.txt","NOTICE.txt"})
            {
                string path=Path.Combine(dir,name);
                byte[] data=Resource(name);
                if (File.Exists(path) && new FileInfo(path).Length==data.Length && File.ReadAllBytes(path).SequenceEqual(data)) continue;
                File.WriteAllBytes(path+".tmp",data);
                if (File.Exists(path)) File.Replace(path+".tmp",path,null);
                else File.Move(path+".tmp",path);
            }
            return dir;
        }
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length>0 && args[0]=="--apply-release") return Installer.Finish(args);
            if (args.Length==3 && args[0]=="--guard")
            {
                try { Visibility.Guard(args[1],args[2]); return 0; }
                catch { return 1; }
            }
            AppDomain.CurrentDomain.AssemblyResolve+=Find;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length==2 && args[0]=="--self-test") return Tests.Run(Path.GetFullPath(args[1]));
            string update=args.Length==2 && args[0]=="--updated"?args[1]:null;
            try { return Start(args.Length>0 && args[0]=="--startup",update); }
            catch (Exception ex)
            {
                if(update!=null)return 1;
                MessageBox.Show(ex.Message,Startup.Name,MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Start(bool minimized,string update)
        {
            string id=@"Local\hypr.Cursor."+WindowsIdentity.GetCurrent().User.Value;
            bool first;
            using (var signal=new EventWaitHandle(false,EventResetMode.AutoReset,id,out first))
            {
                if (!first) { if (!minimized) signal.Set(); return 0; }
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Startup.Name);
                using (var app=new Desktop(new Preferences(dir),new Startup(Startup.Run,Application.ExecutablePath),false))
                {
                    var registration=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>app.RequestOpen(),null,-1,false);
                    try
                    {
                        if (!minimized || app.error!=null) app.Open();
                        if(update!=null)Installer.AfterRestart(update);
                        Application.Run(app);
                    }
                    finally { registration.Unregister(null); }
                }
            }
            return 0;
        }
    }
}
