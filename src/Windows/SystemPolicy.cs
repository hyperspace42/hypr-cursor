using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Hypr
{
    // Cache the process and sample power and fullscreen signals independently of the frame rate.
    internal sealed class SystemPolicy
    {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [StructLayout(LayoutKind.Sequential)] struct Clip { public int l,t,r,b; }
        [DllImport("user32.dll")] static extern bool GetClipCursor(out Clip clip);
        IntPtr root,focus;
        double nextGame,nextPower;
        string exe;
        internal string Executable { get { return exe; } }
        Settings last;
        internal Settings Active {get;private set;}
        bool excluded,game,onBattery;

        internal static string ProgramName(IntPtr window)
        {
            int pid;
            if(window!=IntPtr.Zero && GetWindowThreadProcessId(window,out pid)!=0)
                try { using(var p=Process.GetProcessById(pid))return p.ProcessName+".exe"; }
                catch(ArgumentException) { }
                catch(InvalidOperationException) { }
                catch(System.ComponentModel.Win32Exception) { }
            return "";
        }
        internal static bool Matches(string[] list,string name)
        {
            foreach(string item in list)if(string.Equals(item,name,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        internal static bool SnippingHost(string name)
        {
            return string.Equals(name,"SnippingTool.exe",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name,"ScreenClippingHost.exe",StringComparison.OrdinalIgnoreCase);
        }
        internal bool Snipping { get { return SnippingHost(exe) && Layer.Fullscreen(root); } }

        static bool Game(IntPtr window,string name)
        {
            if(name.Length<=4 || SnippingHost(name) || !Layer.Fullscreen(window) || BrowserInput.Supported(name.Substring(0,name.Length-4)) ||
                name.Equals("explorer.exe",StringComparison.OrdinalIgnoreCase) ||
                name.Equals("AfterFX.exe",StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Adobe Premiere Pro.exe",StringComparison.OrdinalIgnoreCase))return false;
            int state;
            if(SHQueryUserNotificationState(out state)==0 && state==3)return true;
            Clip clip;
            if(!GetClipCursor(out clip))return false;
            var box=Rectangle.FromLTRB(clip.l,clip.t,clip.r,clip.b);
            return box!=SystemInformation.VirtualScreen && Screen.FromHandle(window).Bounds.Contains(box);
        }
        internal bool Pause(Settings s,IntPtr window,IntPtr foreground,double now)
        {
            if(window!=root || s!=last || focus!=foreground)
            {
                if(window!=root || exe==null)exe=ProgramName(window);
                root=window; focus=foreground; last=s;
                excluded=Matches(s.excluded,exe);
                Active=excluded?s:Presets.ForApp(s,exe);
                nextGame=0;
            }
            if(excluded)return true;
            if(!s.gamePause || focus!=window || window==IntPtr.Zero)return false;
            if(now>=nextGame)
            {
                game=Game(window,exe);
                nextGame=now+350;
            }
            return game;
        }
        internal bool Saving(Settings s,double now)
        {
            if(!s.batterySaver)return false;
            if(now>=nextPower)
            {
                onBattery=SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline;
                nextPower=now+3000;
            }
            return onBattery;
        }
        internal static int Rate(int normal,bool saving,bool quiet)
        {
            return saving?Math.Min(normal,quiet?30:90):normal;
        }
    }
}
