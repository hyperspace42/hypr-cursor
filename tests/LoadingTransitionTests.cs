using System;

namespace Hypr
{
    internal static class LoadingTransitionTests
    {
        internal static unsafe void Run()
        {
            var s=new Settings {diskOn=false, size=8, spring=100, reduced=true};
            var model=new Motion();
            var renderer=new Renderer();
            const int n=96;
            var frame=new byte[n*n*4];
            model.Tick(s,"busy",0,0,false,0,0,0,0,.01);
            s.reduced=false;
            for(int ms=10;ms<=900;ms+=10)
            {
                string state=ms>100 && ms<=200 ? "busy" : "working";
                double before=model.b.value.background;
                model.Tick(s,state,0,0,false,0,0,0,ms,.01);
                double work=model.b.value.background;
                if(work<0 || work>1 || Math.Abs(work-before)>.09 || model.b.value.reaction!=1)
                    throw new InvalidOperationException("Loading transition jumped or folded");
                if(ms%40!=0)continue;
                Array.Clear(frame,0,frame.Length);
                fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,3,model,s,ms);
                // Track the actual accent centroid through both reversals.
                double x=0,y=0;
                for(int i=0;i<n*n;i++)
                {
                    int weight=frame[i*4+2]-frame[i*4];
                    x+=(i%n+.5-n/2)*weight;
                    y+=(i/n+.5-n/2)*weight;
                }
                double phase=ms*.00465;
                if(x*Math.Sin(phase)-y*Math.Cos(phase)<=.998*Math.Sqrt(x*x+y*y))
                    throw new InvalidOperationException("Loading satellite lost its orbit");
            }
            model.Tick(s,"dot",0,0,false,0,0,0,910,.01);
            if(model.b.value.background!=1)throw new InvalidOperationException("Background center drifted on exit");
            s.reduced=true;
            model.Tick(s,"busy",0,0,false,0,0,0,920,.01);
            if(model.b.value.background!=0)throw new InvalidOperationException("Reduced motion delayed the switch");
        }
    }
}
