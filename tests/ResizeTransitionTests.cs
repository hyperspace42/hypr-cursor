using System;

namespace Hypr
{
    internal static class ResizeTransitionTests
    {
        internal static unsafe void Run()
        {
            var m = new Motion();
            var s = new Settings { reduced=true, diskOn=false, size=6, gap=5 };
            var renderer = new Renderer();
            const int n = 64;
            byte[] pixels = new byte[n*n*4];
            m.Reset(0,0);
            m.Tick(s,"resize",0,0,false,0,0,0,0,.01);
            s.reduced=false;
            double quarter = Math.PI/4, previous=0;
            for(int i=1;i<=110;i++)
            {
                // Reverse mid-turn, then cross the -45°/90° seam with the button held.
                double target=i<9 ? -quarter : i<24 ? 0 : i<52 ? -quarter : Math.PI/2;
                m.Tick(s,"resize",i*6,i*2,i>=24 && i<72,target,0,0,i*10,.01);
                double angle=m.b.value.angle;
                if(Math.Abs(angle-previous)>.14 || angle>.12 || angle < -Math.PI/2-.12 ||
                   i==8 && angle>-.35 || i==22 && angle<-.24 || i==110 && Math.Abs(angle+Math.PI/2)>.001)
                    throw new InvalidOperationException("Resize arc missed its target or took the long way round");
                previous=angle;
                if(i%4!=0)continue;
                Array.Clear(pixels,0,pixels.Length);
                fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,n,n,n*4,2,m,s,i*10);
                int alpha=0;
                for(int p=3;p<pixels.Length;p+=4)
                {
                    if(Math.Abs(pixels[p]-pixels[pixels.Length+2-p])>1)
                        throw new InvalidOperationException("Resize beads shifted off center");
                    alpha+=pixels[p];
                }
                if(Math.Abs(alpha/255.0-2*Math.PI*s.size*s.size)>4)
                    throw new InvalidOperationException("Resize bead diameter changed");
            }
            s.reduced=true;
            m.Tick(s,"resize",0,0,false,0,0,0,1110,.01);
            if(Math.Abs(Math.Sin(m.b.value.angle))>.001 || m.b.velocity.angle!=0)
                throw new InvalidOperationException("Reduced motion left the resize pair turning");
        }
    }
}
