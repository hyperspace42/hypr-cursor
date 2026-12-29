using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace Hypr
{
    internal static class Installer
    {
        static string Folder(string exe,string id)
        {
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Startup.Name,"Updates");
            // File.Replace needs a single volume, including portable installs on a second drive.
            if(!String.Equals(Path.GetPathRoot(root),Path.GetPathRoot(exe),StringComparison.OrdinalIgnoreCase))
                root=Path.GetDirectoryName(exe);
            return Path.Combine(root,"hypr-"+id);
        }
        static Process Start(string path,string args)
        {
            return Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)});
        }
        internal static void Prepare(Release release,byte[] data,string language)
        {
            string id=Guid.NewGuid().ToString("N"),exe=Application.ExecutablePath;
            string folder=Folder(exe,id),helper=Path.Combine(folder,"apply.exe"),next=Path.Combine(folder,"next.exe");
            Directory.CreateDirectory(folder);
            try
            {
                using(var output=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    output.Write(data,0,data.Length);
                release.VerifyFile(next);
                File.Copy(exe,helper);
                // The helper takes a handle to this process before it permits shutdown.
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,id))
                using(var me=Process.GetCurrentProcess())
                using(var payload=new MemoryStream(data,false))
                using(var process=Start(helper,"--apply-release "+me.Id+" "+id+" "+Release.Hash(payload)+" "+language))
                    if(!ready.WaitOne(8000) || process.HasExited)throw new IOException();
            }
            catch
            {
                Clean(folder);
                throw;
            }
        }
        static void Clean(string folder)
        {
            try
            {
                File.Delete(Path.Combine(folder,"next.exe"));
                File.Delete(Path.Combine(folder,"apply.exe"));
                Directory.Delete(folder);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }
        internal static void AfterRestart(string id)
        {
            Guid token;
            if(!Guid.TryParseExact(id,"N",out token))return;
            EventWaitHandle ready;
            if(!EventWaitHandle.TryOpenExisting(id+"-started",out ready))return;
            using(ready)ready.Set();
            string folder=Folder(Application.ExecutablePath,id);
            ThreadPool.QueueUserWorkItem(_=>{Thread.Sleep(2500);Clean(folder);});
        }
        static void Replace(string next,string exe,string backup)
        {
            // The recovery process also runs from this EXE and exits just after its parent.
            for(int i=0;;i++)
            {
                try { File.Replace(next,exe,backup); return; }
                catch(IOException) { if(i>=30 || !File.Exists(next))throw; }
                catch(UnauthorizedAccessException) { if(i>=30)throw; }
                Thread.Sleep(100);
            }
        }
        internal static bool WritableFolder(string exe)
        {
            // Modify permission on an existing EXE does not imply permission to create its replacement.
            string probe=Path.Combine(Path.GetDirectoryName(exe),Path.GetRandomFileName());
            try
            {
                using(new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))return true;
            }
            catch(UnauthorizedAccessException) { return false; }
        }
        static bool SameFile(string a,string b)
        {
            if(!File.Exists(b))return false;
            using(var left=File.OpenRead(a))
            using(var right=File.OpenRead(b))return Release.Hash(left)==Release.Hash(right);
        }
        internal static void Swap(string next,string exe,string backup,string digest,Action launch,bool useShell=false)
        {
            // Replacement requires releasing the staged file. Verify the destination and hold it through startup.
            Action verifyAndLaunch=()=>{
                using(var installed=File.OpenRead(exe))
                {
                    if(Release.Hash(installed)!=digest)throw new InvalidDataException();
                    launch();
                }
            };
            if(useShell)
            {
                // Ask Explorer to handle a protected destination. Keep the existing file in place until consent.
                File.Copy(exe,backup);
                try
                {
                    FileSystem.CopyFile(next,exe,UIOption.AllDialogs,UICancelOption.ThrowException);
                    verifyAndLaunch();
                }
                catch
                {
                    if(!SameFile(backup,exe))
                        FileSystem.CopyFile(backup,exe,UIOption.AllDialogs,UICancelOption.ThrowException);
                    throw;
                }
                return;
            }
            try { Replace(next,exe,backup); }
            catch
            {
                if(!File.Exists(exe) && File.Exists(backup))File.Move(backup,exe);
                throw;
            }
            try { verifyAndLaunch(); }
            catch
            {
                Replace(backup,exe,null);
                throw;
            }
        }
        internal static int Finish(string[] args)
        {
            int pid; Guid token;
            if(args.Length!=5 || !int.TryParse(args[1],out pid) || !Guid.TryParseExact(args[2],"N",out token))return 1;
            string id=args[2],exe,folder,next,backup;
            bool useShell;
            try
            {
                using(var parent=Process.GetProcessById(pid))
                using(var ready=EventWaitHandle.OpenExisting(id))
                {
                    exe=parent.MainModule.FileName;
                    folder=Folder(exe,id);
                    if(!String.Equals(Path.Combine(folder,"apply.exe"),Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return 1;
                    next=Path.Combine(folder,"next.exe");
                    backup=Path.Combine(folder,"previous.exe");
                    useShell=!WritableFolder(exe);
                    using(var original=File.OpenRead(exe))
                    using(var helper=File.OpenRead(Application.ExecutablePath))
                    using(var staged=File.OpenRead(next))
                        if(Release.Hash(original)!=Release.Hash(helper) || Release.Hash(staged)!=args[3])return 1;
                    ready.Set();
                    if(!parent.WaitForExit(30000))return 1;
                }
            }
            catch { return 1; }
            try
            {
                using(var started=new EventWaitHandle(false,EventResetMode.ManualReset,id+"-started"))
                {
                    // ReplaceFile needs exclusive access even when the reader allows deletion.
                    using(var staged=File.OpenRead(next))
                        if(Release.Hash(staged)!=args[3])throw new InvalidDataException();
                    Swap(next,exe,backup,args[3],()=>{
                        using(var child=Start(exe,"--updated "+id))
                        {
                            // Never replace a slow but live process that may already own the pointer.
                            while(!started.WaitOne(250))if(child.HasExited)throw new IOException();
                        }
                    },useShell);
                }
                try { File.Delete(backup); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                return 0;
            }
            catch
            {
                try { if(SameFile(Application.ExecutablePath,exe))using(Start(exe,"")){} } catch(IOException) {} catch(UnauthorizedAccessException) {}
                catch(System.ComponentModel.Win32Exception) {}
                var message=args[4]=="ru"?"Не удалось завершить обновление. Скачай ZIP со страницы релизов и распакуй его в доступную для записи папку.":
                    "Could not finish the update. Download the ZIP from GitHub Releases and extract it to a writable folder.";
                MessageBox.Show(message,Startup.Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }
    }
}
