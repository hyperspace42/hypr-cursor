using System;

namespace Hypr
{
    internal static class MotionTests
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException(detail);
        }

        internal static void Run()
        {
            foreach(int hz in new[]{60,144,240})
            {
                Zoom(hz);
                var s=new Settings { diskOn=false };
                var m=new Motion();
                double dt=1.0/hz,now=0,x=0;
                Action<string,int,double> run=(kind,ms,speed)=>{
                    for(int i=0;i<Math.Round(ms*.001*hz);i++)
                    {
                        x+=speed*dt;
                        m.Tick(s,kind,x,0,false,Math.PI/2,0,0,now+=dt*1000,dt);
                        Check(m.point.x==x && m.point.y==0,"Hotspot drift");
                        Check(m.b.value.ink>=0 && m.b.value.ink<=1,"Hover color overshoot");
                    }
                };
                run("text",80,0);
                double resting=m.b.value.bar;
                run("dot",500,1200);
                run("text",80,1200);
                Check(m.b.value.bar>1.3*resting,"Fast pass had no effect");
                run("text",900,0);
                run("resize",75,0);
                Pose p=m.b.value;
                Check(p.bar>0 && p.axis>0 && m.b.fold==0,"Caret folded before resizing");
                run("text",34,0);
                Check(p.bar>0 && p.axis>0 && m.b.fold==0,"Interrupted split lost its shape");
                run("resize",900,0);
                run("move",70,0);
                Check(p.axis>0 && p.cross>0 && m.b.fold==0,"Resize failed to split into four");
                run("resize",70,0);
                Check(p.axis>0 && p.cross>0 && m.b.fold==0,"Move failed to return to a pair");
                run("link",550,1050);
                run("link",700,0);
                Check(p.ink==1,"Hover color did not settle");
                foreach(string kind in new[]{"working","busy"})
                {
                    run(kind,600,900);
                    Check(p.tail>.99 && x-m.trail[2].x>12 && m.springValues.lagX<-.6,"Missing loading smear or lag");
                    run(kind,17,-900);
                    Check(m.springValues.lagX<0,"Satellite jumped on reversal");
                    run(kind,220,-900);
                    Check(m.springValues.lagX>.6,"Satellite did not follow");
                    run(kind,800,0);
                    Check(m.springValues.lagX==0 && m.trail[2].x==x,"Loading motion did not settle");
                }
                s.otherDeform=0;
                run("working",300,900);
                Check(m.springValues.lagX==0 && x-m.trail[2].x>12,"Independent stretch controls");
                s.reduced=true;
                run("busy",20,-900);
                Check(m.trail[2].x==x && m.springValues.lagX==0 && p.background==0,"Reduced motion");
            }
        }

        static void Zoom(int hz)
        {
            double dt=1.0/hz,now=0;
            var s=new Settings { diskOn=false };
            foreach(string app in new[]{"ae","pr"})
            foreach(string direction in new[]{"ZoomIn","ZoomOut"})
            {
                var m=new Motion();
                string axis=app=="ae"?"scrollY":"scrollX",zoom=app+direction;
                Action<string,int> run=(kind,ms)=>{
                    for(int i=0;i<Math.Round(ms*.001*hz);i++)
                    {
                        m.Tick(s,kind,0,0,false,0,axis=="scrollX"?1:0,axis=="scrollY"?-1:0,now+=dt*1000,dt);
                        var p=m.b.value;
                        if(p.reaction>0 && p.reaction<1)
                            Check(m.b.fold==0 && Math.Abs(p.scrollX)+Math.Abs(p.scrollY)>0,"Zoom folded through a dot");
                    }
                };
                run(axis,400);
                run(zoom,80);
                double middle=m.b.value.reaction;
                Check(middle>.35 && middle<.65,"Zoom lost its start");
                run(axis,40);
                Check(m.b.value.reaction<middle && m.b.value.reaction>0,"Zoom did not reverse in place");
                run(zoom,200);
                Check(m.b.value.reaction==1 && m.b.value.scrollX==0 && m.b.value.scrollY==0,"Zoom kept the old wheel");
                run(axis,240);
                Check(m.b.value.reaction==0 && Math.Abs(m.b.value.scrollX)+Math.Abs(m.b.value.scrollY)>.95,"Zoom release lost scroll");
            }
        }
    }
}
