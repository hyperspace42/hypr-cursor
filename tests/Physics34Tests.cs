using System;

namespace Hypr
{
    internal static class Physics34Tests
    {
        static void Check(bool ok,string why)
        {
            if(!ok)throw new InvalidOperationException(why);
        }

        static void Clicks(int hz)
        {
            var model=new Interactions();
            model.Reset(new XY(),1,0);
            var s=new Settings();
            double now=0,dt=1.0/hz,pressure=0;
            Func<int,int,double> click=(hold,period)=>{
                pressure=0;
                double peak=0;
                for(int i=0;i<Math.Round(period*.001*hz);i++)
                {
                    var f=new Input{kind="dot",left=i*dt*1000<hold,taps=i==0?1:0};
                    model.Step(f,s,now+=dt*1000,dt,1);
                    pressure=Math.Max(pressure,model.motion.springValues.press);
                    peak=Math.Max(peak,model.motion.springValues.pop);
                }
                return peak;
            };
            double first=click(65,180),full=pressure;
            for(int i=0;i<3;i++)click(65,180);
            double quick=click(65,760);
            Check(quick>.45*first && quick<.85*first && pressure<.88*full,"Click cadence lost");
            Check(Math.Abs(click(65,180)-first)<.01,"Pause did not restore click weight");
            Check(Math.Abs(click(380,550)-first)<.02,"Hold inherited tap attenuation");
        }

        static void Follow(int hz,string kind)
        {
            var m=new Motion();
            m.Reset(0,0);
            var s=new Settings{diskOn=false,otherDeform=150};
            string shape=kind;
            if(kind=="volume"){m.volume.active=true;m.volume.inner=m.volume.outer=1;shape="dot";}
            if(kind=="ctrlDrag"){m.actions.duplicate=1;shape="dot";}
            if(kind=="save"){m.actions.gesture=EditGesture.Save;shape="dot";s.stretch=0;}
            if(kind=="caps"){m.cues.label="A";m.cues.badge=1;shape="dot";}
            if(kind=="language"){m.cues.label="RU";m.cues.badge=m.cues.spread=1;shape="dot";}
            if(kind=="navigation"){m.cues.direction=1;m.cues.side=1;m.cues.roll=1;shape="dot";}
            double dt=1.0/hz,now=0,x=0;
            Action<double> frame=v=>m.Tick(s,shape,x+=v*dt,0,true,0,0,0,now+=dt*1000,dt);
            for(int i=0;i<hz;i++)frame(900);
            var spring=m.springValues;
            Check(m.point.x==x && spring.lagX<-.8 && spring.lagY==0,"Missing secondary motion on "+kind);
            var renderer=new Renderer();
            if(kind=="save")m.actions.start=now-84;
            if(kind=="paste")m.b.started=now-210;
            var moving=Tests.Raster(renderer,m,s,now);
            Check(moving[(40*80+22)*4+3]==0,"Trail outgrew the badge on "+kind);
            double lag=spring.lagX,badgeLag=spring.badgeX;
            spring.lagX=spring.badgeX=0;
            var still=Tests.Raster(renderer,m,s,now);
            spring.lagX=lag;
            spring.badgeX=badgeLag;
            int change=0;
            for(int i=0;i<80*80;i++)
            {
                int alpha=Math.Abs(moving[4*i+3]-still[4*i+3]);
                if(Math.Abs(i%80-39.5)<6 && Math.Abs(i/80-39.5)<6)
                    Check(alpha==0,"Follower pulled the hotspot on "+kind);
                change+=alpha;
            }
            Check(change>1000,"Missing visible follower on "+kind);
            if(kind=="language")
            {
                int first=Array.FindIndex(moving,pixel=>pixel!=0);
                int rest=Array.FindIndex(still,pixel=>pixel!=0);
                Check(first>=0 && rest-first>=6*4,"Language badge lag too small at actual size");
            }
            frame(-900);
            Check(spring.lagX<0,"Follower teleported on reversal");
            if(m.cues.label!=null)Check(spring.badgeX<spring.lagX,"Badge lost its extra inertia");
            for(int i=0;i<hz;i++)frame(0);
            Check(spring.lagX==0,"Follower did not settle");
            s.followDelay=25;
            for(int i=0;i<hz/5;i++)frame(180);
            double shortLag=spring.lagX;
            s.followDelay=130;
            for(int i=0;i<hz/5;i++)frame(180);
            Check(spring.lagX<shortLag && shortLag<0,"Follow delay did not increase the offset on "+kind);
            s.followDelay=0;frame(900);
            Check(spring.lagX==0 && spring.badgeX==0 && m.point.x==x,"Zero follow delay on "+kind);
            s.followDelay=65;s.otherDeform=0;frame(900);
            Check(spring.lagX==0,"Disabled deformation");
            s.otherDeform=150;s.reduced=true;frame(900);
            Check(spring.lagX==0,"Reduced motion");
        }

        internal static void Modifier(string tool)
        {
            var m=new Motion();
            var s=new Settings{followDelay=85};
            m.Reset(0,0);
            int frame=0;
            Action<string> step=k=>m.Tick(s,k,++frame*2,0,false,0,0,0,frame*1000d/240,1d/240);
            for(int i=0;i<180;i++)step(tool);
            double lag=m.springValues.lagX;
            Check(lag<-.2 && m.point.x==frame*2,"Modifier missing follow delay on "+tool);
            step(tool.StartsWith("ae",StringComparison.Ordinal)?"aeHand":"prNo");
            Check(Math.Abs(m.springValues.lagX-lag)<.05,"Outgoing modifier lost momentum on "+tool);
            s.followDelay=0;
            step(tool);
            Check(m.springValues.lagX==0,"Modifier ignored disabled delay on "+tool);
        }

        internal static void Run()
        {
            foreach(int hz in new[]{60,144,240})
            {
                Clicks(hz);
                foreach(string kind in new[]{"aeLayerMove","prCursorID-5","ctrlDrag","caps","language","navigation","volume","save","paste"})
                    Follow(hz,kind);
            }
        }
    }
}
