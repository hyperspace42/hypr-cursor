using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Hypr
{
    // Sample just outside the halo. A screen read must never stall cursor presentation.
    internal sealed class BackgroundContrast
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc,int x,int y);
        volatile int luma=-1;
        volatile bool busy;
        bool dark;
        double next,last,shade=-1,level=-1;
        int previous=-1;
        string color;
        static int Read(XY p,int gap)
        {
            var dc=GetDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)return -1;
            try
            {
                int sum=0,count=0;
                for(int i=0;i<4;i++)
                {
                    int c=GetPixel(dc,p.x+(i==0?-gap:i==1?gap:0),p.y+(i==2?-gap:i==3?gap:0));
                    if(c==-1)continue;
                    sum+=((c&255)*54+((c>>8)&255)*183+((c>>16)&255)*19)>>8;
                    count++;
                }
                return count>0?sum/count:-1;
            }
            finally { ReleaseDC(IntPtr.Zero,dc); }
        }
        void Sample(XY point,int gap)
        {
            busy=true;
            if(!ThreadPool.QueueUserWorkItem(delegate{
                try { luma=Read(point,gap); }
                finally { busy=false; }
            }))busy=false;
        }
        internal string Update(XY point,Settings s,double now,double scale)
        {
            if(!busy && now>=next)
            {
                next=now+50;
                int gap=(int)Math.Ceiling(scale*(Math.Max(s.diskOn?s.diskSize/2:0,s.size*.7)+3));
                Sample(point,gap);
            }
            return Blend(luma,now);
        }
        internal string Blend(int value,double now)
        {
            if(value<0)return null;
            double dt=Math.Min(60,Math.Max(0,now-last));last=now;
            if(level<0) { level=value; dark=value>137; }
            level+=(value-level)*(1-Math.Exp(-dt/60));
            if(level<110)dark=false;
            if(level>157)dark=true;
            double target=dark?16:255;
            if(shade<0)shade=target;
            shade+=(target-shade)*(1-Math.Exp(-dt/46));
            int n=(int)Math.Round(shade);
            if(n!=previous){ previous=n; color="#"+(n*0x010101).ToString("x6"); }
            return color;
        }
    }
}
