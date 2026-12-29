using System;

namespace Hypr
{
    internal static class DragTransitionTests
    {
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
