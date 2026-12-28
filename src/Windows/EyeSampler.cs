using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Hypr
{
    internal sealed class EyeSampler : IDisposable
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr window,out uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc,int x,int y);

        const uint Exclude=0x11;
        // Earlier versions treat exclusion as a black rectangle in captured output.
        internal static readonly bool Supported=Environment.OSVersion.Version>=new Version(10,0,19041);
        internal static bool ExcludeLayer(IntPtr h,bool enabled)
        {
            return Supported && SetWindowDisplayAffinity(h,enabled?Exclude:0);
        }
        readonly object gate=new object();
        IntPtr layer;
        bool excluded,busy,click,keep;
        int generation,rgb=-1;
        double last,next;
        XY previous;

        internal int Sample(IntPtr overlay,XY point,double now,bool urgent=false,bool hideCapture=false)
        {
            if (overlay!=layer)
            {
                Reset();
                layer=overlay;
                excluded=layer!=IntPtr.Zero && ExcludeLayer(layer,true);
            }
            keep=hideCapture;
            if (!excluded) return -1;
            lock (gate)
            {
                if (urgent) { click=true; generation++; }
                bool moved=point.x!=previous.x || point.y!=previous.y;
                if (!busy && (click || now>=next || (moved && now-last>=12)))
                {
                    // Keep the click sample stable while AE dismisses the tool.
                    last=now; next=now+(click?120:40); previous=point;
                    busy=Queue(overlay,point,generation);
                    click=false;
                }
                return rgb;
            }
        }

        // A screen read can wait for a whole refresh. Never block cursor presentation.
        bool Queue(IntPtr overlay,XY p,int id)
        {
            return ThreadPool.QueueUserWorkItem(delegate {
                lock (gate) if (generation!=id) { busy=false; return; }
                int pixel=-1;
                uint flags;
                if (GetWindowDisplayAffinity(overlay,out flags) && flags==Exclude)
                {
                    IntPtr dc=GetDC(IntPtr.Zero);
                    if (dc!=IntPtr.Zero)
                    {
                        try { pixel=GetPixel(dc,p.x,p.y); }
                        finally { ReleaseDC(IntPtr.Zero,dc); }
                    }
                }
                lock (gate)
                {
                    if (generation==id)
                        rgb=pixel==-1?-1:((pixel&255)<<16)|(pixel&0xff00)|((pixel>>16)&255);
                    busy=false;
                }
            });
        }

        internal void Reset()
        {
            if (layer==IntPtr.Zero) return;
            lock (gate) { generation++; rgb=-1; click=false; next=0; }
            if (excluded && !keep) ExcludeLayer(layer,false);
            excluded=false;
            layer=IntPtr.Zero;
        }

        public void Dispose() { Reset(); }
    }
}
