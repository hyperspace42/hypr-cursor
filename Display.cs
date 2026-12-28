using System;
using System.Runtime.InteropServices;

namespace Hypr
{
    internal sealed class Display
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct MonitorInfo
        {
            public int size, left,top,right,bottom, workLeft,workTop,workRight,workBottom, flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string device;
        }
        [StructLayout(LayoutKind.Explicit,Size=220)]
        struct DisplayMode
        {
            [FieldOffset(68)] public ushort size;
            [FieldOffset(184)] public int frequency;
        }
        // Only the source and rational target refresh are needed from DISPLAYCONFIG_PATH_INFO.
        [StructLayout(LayoutKind.Explicit,Size=72)]
        struct DisplayPath
        {
            [FieldOffset(0)] public long adapter;
            [FieldOffset(8)] public uint source;
            [FieldOffset(48)] public uint numerator;
            [FieldOffset(52)] public uint denominator;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode,Pack=4)]
        struct SourceName
        {
            public int type,size;
            public long adapter;
            public uint source;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string device;
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(XY point,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string device,int mode,ref DisplayMode value);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(int flags,out uint paths,out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(int flags,ref uint paths,[Out] DisplayPath[] data,
            ref uint modes,[Out] byte[] buffer,IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceName request);

        internal IntPtr monitor;
        internal string device;
        internal double scale=1, refresh;
        internal int active=240, steady=120, quiet=60;
        double nextCheck;
        XY lastPoint;
        int lastMode;
        internal static IntPtr At(XY p) { return MonitorFromPoint(p,2); }
        internal static double Scale(IntPtr monitor,double fallback)
        {
            uint x,y;
            return monitor!=IntPtr.Zero && GetDpiForMonitor(monitor,0,out x,out y)==0 && x>=96 && x<=480 ? x/96.0 : fallback;
        }
        static double ExactRate(string device)
        {
            const int ActivePaths=2;
            uint count,modes;
            if (GetDisplayConfigBufferSizes(ActivePaths,out count,out modes)!=0 || count==0 || count>256 || modes==0 || modes>1024)
                return 0;
            var paths=new DisplayPath[count];
            // DISPLAYCONFIG_MODE_INFO is 64 bytes. QueryDisplayConfig can race with hotplug.
            if (QueryDisplayConfig(ActivePaths,ref count,paths,ref modes,new byte[64*modes],IntPtr.Zero)!=0) return 0;
            double best=0;
            for (int i=0;i<count;i++)
            {
                var path=paths[i];
                if (path.denominator==0) continue;
                var source=new SourceName {type=1,size=Marshal.SizeOf(typeof(SourceName)),adapter=path.adapter,source=path.source};
                if (DisplayConfigGetDeviceInfo(ref source)!=0 || !String.Equals(source.device,device,StringComparison.OrdinalIgnoreCase)) continue;
                double hz=(double)path.numerator/path.denominator;
                if (Valid(hz)) best=Math.Max(best,hz);
            }
            return best;
        }
        static bool Valid(double hz) { return hz>=20 && hz<=1000; }
        internal void SetRate(double exact,int mode,bool sameDevice)
        {
            refresh=Valid(exact)?exact : Valid(mode)?mode : sameDevice?refresh:0;
            int hz=refresh==0?120:(int)Math.Round(refresh);
            // Keep a whole number of samples per frame, even above 250 Hz.
            active=hz<=250?hz*Math.Max(2,(120+hz-1)/hz):hz;
            steady=hz*((100+hz-1)/hz);
            // Keep at least 60 checks per second for keyboard input and windows opening under a still pointer.
            quiet=steady/Math.Max(1,steady/60);
        }
        internal void Update(XY point,double now,bool changed)
        {
            if(!changed && now<nextCheck && point.x==lastPoint.x && point.y==lastPoint.y)return;
            lastPoint=point;
            IntPtr current=At(point);
            if (!changed && current==monitor && now<nextCheck) return;
            var info=new MonitorInfo {size=Marshal.SizeOf(typeof(MonitorInfo))};
            bool known=current!=IntPtr.Zero && GetMonitorInfo(current,ref info) && !String.IsNullOrEmpty(info.device);
            bool same=current==monitor && (!known || info.device==device);
            scale=Scale(current,same?scale:1);
            var mode=new DisplayMode {size=220};
            int hz=known && EnumDisplaySettings(info.device,-1,ref mode)?mode.frequency:0;
            if (changed || !same || hz!=lastMode || refresh==0)
            {
                SetRate(known?ExactRate(info.device):0,hz,same);
                lastMode=hz;
            }
            monitor=current;
            device=known?info.device:same?device:null;
            nextCheck=now+(known && refresh>0?2000:500);
        }
    }
}
