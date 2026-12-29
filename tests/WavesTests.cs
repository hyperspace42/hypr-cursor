using System;

namespace Hypr
{
    internal static class WavesTests
    {
        static unsafe double Radius(Wave.Ripple w,Wave.Ripple[] group,double now,out int peak)
        {
            int width=(int)(76*w.scale);
            var pixels=new byte[width*width*4];
            fixed(byte* ptr=pixels)
                if(!Wave.Draw((IntPtr)ptr,width,width*4,w,group,now))
                    throw new InvalidOperationException("Click ripple ended early");
            double radius=0,ink=0;
            peak=0;
            for(int x=width/2;x<width;x++)
            {
                int alpha=pixels[(width/2*width+x)*4+3];
                peak=Math.Max(peak,alpha);
                radius+=(x+.5-width/2)*alpha;
                ink+=alpha;
            }
            if(ink==0)throw new InvalidOperationException("Empty click ripple");
            return radius/(ink*w.scale);
        }

        internal static void Run()
        {
            foreach(double scale in new[]{1,1.5,3})
            foreach(bool inward in new[]{false,true})
            foreach(bool reverse in new[]{false,true})
            {
                var first=new Wave.Ripple {diameter=8,color="#ff8040",scale=scale,inward=inward};
                var next=first.Snapshot(new XY((int)(4*scale),0));
                next.start=135;
                next.inward=inward!=reverse;
                var solo=new[]{first};
                var pair=new[]{first,next};
                int single,linked,freePeak;
                if(Radius(first,solo,135,out single)!=Radius(first,pair,135,out linked) || single!=linked)
                    throw new InvalidOperationException("A new click jumped the first ripple");
                double before=Radius(first,solo,230,out single);
                double after=Radius(first,pair,230,out linked);
                if((after-before)*(inward?-1:1)<.35 || linked>=single)
                    throw new InvalidOperationException("Nearby clicks should share motion and brightness");
                double free=Radius(next,new[]{next},230,out freePeak);
                double following=Radius(next,pair,230,out linked);
                if((following-free)*(inward?1:-1)<.25 || linked>=freePeak)
                    throw new InvalidOperationException("Trailing and opposing ripples lost their impulse");
                next.penBorder="#000000";
                if(Radius(first,pair,230,out linked)!=before || linked!=single)
                    throw new InvalidOperationException("Pen vertex affected a click ripple");
                next.penBorder=null;
                next.point.x=(int)(40*scale);
                if(Radius(first,pair,230,out linked)!=before || linked!=single)
                    throw new InvalidOperationException("Distant clicks should be independent");
            }
        }
    }
}
