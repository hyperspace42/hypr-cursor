using System;
using System.Linq;

namespace Hypr
{
    internal static class DragTransitionTests
    {
        static unsafe void HeldStretch(Renderer renderer,string kind,int hz)
        {
            var motion=new Motion();
            var options=new Settings { diskOn=false, size=8 };
            motion.Reset(0,0);
            Func<int,byte[]> frame=deform=>{
                options.otherDeform=deform;
                var pixels=new byte[96*96*4];
                fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,96,96,384,2,motion,options,1000);
                return pixels;
            };
            for(int i=1;i<=hz;i++)
                motion.Tick(options,kind,360.0*i/hz,480.0*i/hz,true,0,0,0,1000.0*i/hz,1.0/hz);
            var still=frame(0);
            var normal=frame(100);
            var high=frame(150);
            if(still.SequenceEqual(normal) || normal.SequenceEqual(high))
                throw new InvalidOperationException("Held stretch range lost: "+kind+" at "+hz);
            motion.springValues.xy*=-1;
            if(!high.SequenceEqual(frame(150)))
                throw new InvalidOperationException("Diagonal drag tilted "+kind);
            for(int y=40;y<56;y++)
            for(int x=40;x<56;x++)
                if(still[(y*96+x)*4+3]!=high[(y*96+x)*4+3])
                    throw new InvalidOperationException("Drag moved the hotspot: "+kind);
            for(int i=1;i<=hz;i++)
                motion.Tick(options,kind,360,480,true,0,0,0,1000+1000.0*i/hz,1.0/hz);
            if(!frame(0).SequenceEqual(frame(150)))
                throw new InvalidOperationException("Held stretch did not settle: "+kind);
        }

        internal static unsafe void Run()
        {
            const int n=96;
            var renderer=new Renderer();
            var model=new Interactions();
            var frame=new byte[n*n*4];
            var options=new Settings { diskOn=false, size=8, prOn=false, reduced=true,
                color="#101010", accent="#ff4010", edge=1 };
            var input=new Input { kind="forbidden", left=true };
            model.Reset(input.p,1,0);
            model.Step(input,options,0,.005,1);
            options.reduced=false;
            double previous=0;
            bool detached=false;
            for(int ms=5;ms<=1500;ms+=5)
            {
                bool blocked=ms>115 && ms<=185 || ms>800;
                input.kind=blocked?"forbidden":"prCursorID-5";
                model.Step(input,options,ms,.005,1);
                Array.Clear(frame,0,frame.Length);
                fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,ms);
                double weight=0,center=0;
                for(int i=0;i<n*n;i++)
                {
                    int red=frame[i*4+2]-frame[i*4];
                    weight+=red;
                    center+=red*(i%n+i/n+1-n)*.5;
                }
                center/=Math.Max(1,weight);
                if(model.kind!=input.kind || frame[(n/2*n+n/2)*4+3]<250 || weight<3000 ||
                    Math.Abs(center-previous)>3)
                    throw new InvalidOperationException("Drag marker jumped or disappeared at "+ms);
                if(ms<115 && center>1)detached=true;
                if(ms==800 && center<18)throw new InvalidOperationException("Copy badge did not settle");
                previous=center;
            }
            if(!detached || Math.Abs(previous)>.1)
                throw new InvalidOperationException("No-drop slash did not leave and return to the center");

            foreach(int hz in new[]{60,144,240})
            {
                foreach(string kind in new[]{"aeLayerMove","prCursorID-5","aeSlip","prSlip"})
                    HeldStretch(renderer,kind,hz);
                model.Reset(input.p,1,0);
                double last=0;
                for(int i=1;i<=hz*3;i++)
                {
                    double time=i*1000.0/hz;
                    bool block=time>500 && time<=1050 || time>1650 && time<=1730 || time>1810 && time<=2150;
                    input.kind=block?"forbidden":"aeLayerMove";
                    model.Step(input,options,time,1.0/hz,1);
                    if(time<420)continue;
                    Array.Clear(frame,0,frame.Length);
                    fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,time);
                    double sum=0,moment=0;
                    for(int j=0;j<n*n;j++)
                    {
                        double red=frame[j*4+2]-frame[j*4];
                        sum+=red;moment+=red*(j%n+j/n+1-n)*.5;
                    }
                    double center=moment/Math.Max(1,sum);
                    if(sum<3000 || i*1000.0/hz>450 && Math.Abs(center-last)>680.0/hz ||
                        time>970 && time<1050 && Math.Abs(center)>.15 || time>2800 && center<19)
                        throw new InvalidOperationException("Layer reorder/no-drop discontinuity at "+time+" ms, "+hz+" Hz");
                    last=center;
                }
            }

            model.Reset(input.p,1,0);
            input.kind="prCursorID-5";
            for(int ms=5;ms<=400;ms+=5)
            {
                model.Step(input,options,ms,.005,1);
                if(ms!=70 && ms!=145 && ms!=400)continue;
                Array.Clear(frame,0,frame.Length);
                fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,ms);
                int left=n,right=0,top=n,bottom=0;
                for(int i=0;i<n*n;i++)
                {
                    if(frame[i*4+2]-frame[i*4]<48)continue;
                    left=Math.Min(left,i%n);right=Math.Max(right,i%n);
                    top=Math.Min(top,i/n);bottom=Math.Max(bottom,i/n);
                }
                if(left==n || ms==145 && right-left<=bottom-top || ms==400 && Math.Abs(right-left-bottom+top)>1)
                    throw new InvalidOperationException("Copy marker failed to peel, open or settle at "+ms);
            }
        }
    }
}
