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
            for(int ms=5;ms<=900;ms+=5)
            {
                string state=ms>100 && ms<=200 ? "busy" : "working";
                double before=model.b.value.background;
                model.Tick(s,state,0,0,false,0,0,0,ms,.005);
                double work=model.b.value.background;
                if(work<0 || work>1 || Math.Abs(work-before)>.05 || model.b.value.reaction!=1)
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
            if(model.b.value.background!=0 || model.b.value.orbitShift!=0)throw new InvalidOperationException("Reduced motion delayed the switch");
            foreach(int hz in new[]{60,144,240})
            {
                CheckOrbit(hz);
                foreach(string kind in new[]{"busy","working"})CheckLanding(kind,hz);
            }
            CheckReload();
        }

        static void CheckOrbit(int hz)
        {
            var s=new Settings { reduced=true };
            var m=new Motion();
            double dt=1.0/hz;
            m.Tick(s,"busy",0,0,false,0,0,0,0,dt);
            s.reduced=false;
            int frame=0;
            foreach(string kind in new[]{"working","busy"})
            {
                double rebound=0;
                for(int i=0;i<hz;i++)
                {
                    m.Tick(s,kind,0,0,false,0,0,0,++frame*dt*1000,dt);
                    double offset=m.b.value.orbitShift-m.b.goal.background;
                    rebound=Math.Max(rebound,kind=="working"?offset:-offset);
                }
                if(rebound<.05 || rebound>.2 || m.b.value.orbitShift!=m.b.goal.background)
                    throw new InvalidOperationException("Loading orbit failed to rebound and settle");
            }
        }

        static void CheckLanding(string kind,int hz)
        {
            var s=new Settings { reduced=true };
            var m=new Motion();
            double dt=1.0/hz;
            m.Tick(s,kind,0,0,false,0,0,0,0,dt);
            s.reduced=false;
            for(int i=1;i<=hz/2;i++)
            {
                double previous=m.b.value.reaction;
                m.Tick(s,"dot",0,0,false,0,0,0,i*dt*1000,dt);
                double t=m.b.value.reaction;
                if(t>previous || t<0 || i==hz/6 && (t<.2 || t>.3))
                    throw new InvalidOperationException("Loading satellite failed to gather smoothly");
            }
            if(m.b.value.reaction!=0 || m.b.velocity.reaction!=0)
                throw new InvalidOperationException("Loading satellite failed to settle");
        }

        static unsafe void CheckReload()
        {
            var s=new Settings { diskOn=false };
            var m=new Motion();
            var renderer=new Renderer();
            var f=new Input { browser=true, web=WebAction.Load };
            var web=m.web;
            web.Step(f,s,0,false,false);
            f.web=WebAction.Complete;
            web.Step(f,s,350,false,false);
            double mid,sweep,orbit,width;
            Renderer.LoadArc(500,350,out mid,out sweep,out orbit,out width,web);
            if(orbit!=2.12 || sweep<=0)
                throw new InvalidOperationException("The shrinking arc must stay on the original orbit");
            Renderer.LoadArc(600,350,out mid,out sweep,out orbit,out width,web);
            if(sweep!=0 || orbit<=0 || orbit>=2.12)
                throw new InvalidOperationException("The remaining bead must travel into the dot");

            const int n=96;
            var before=new byte[n*n*4];
            var after=new byte[before.Length];
            fixed(byte* ptr=before)renderer.Draw((IntPtr)ptr,n,n,n*4,3,m,s,500);
            f.web=WebAction.Load;
            web.Step(f,s,500,false,false);
            fixed(byte* ptr=after)renderer.Draw((IntPtr)ptr,n,n,n*4,3,m,s,500);
            for(int i=0;i<before.Length;i++)
                if(before[i]!=after[i])throw new InvalidOperationException("Reload jumped during the merge");
            f.web=WebAction.None;
            f.wheel=120;
            if(web.Step(f,s,510,false,false))
                throw new InvalidOperationException("Load ignored a wheel interruption");
        }
    }
}
