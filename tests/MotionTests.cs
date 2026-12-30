using System;

namespace Hypr
{
    internal static class MotionTests
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException(detail);
        }

        static int AccentPixels(byte[] pixels)
        {
            int count=0;
            for(int j=0;j<pixels.Length;j+=4)
                if(pixels[j+2]-pixels[j]>76)count++;
            return count;
        }

        static void SaveAndMove(int hz)
        {
            double dt=1.0/hz;
            var renderer=new Renderer();
            var model=new Interactions();
            var s=new Settings{diskOn=false};
            model.Reset(new XY(),1,0);
            var f=new Input{kind="dot",gesture=EditGesture.Save};
            model.Step(f,s,0,dt,1);
            var motion=model.motion;
            int center=4*(40*80+40),bead=4*(24*80+50);
            int previousArea=0;
            f.gesture=EditGesture.None;
            for(int i=1;i<=hz;i++)
            {
                double ms=i*1000*dt;
                model.Step(f,s,ms,dt,1);
                if(i==Math.Round(.13*hz))
                {
                    var pixels=Tests.Raster(renderer,motion,s,ms);
                    Check(pixels[center+3]==255 && pixels[bead+2]>180,"separate save bead and fixed hotspot");
                    Check(AccentPixels(pixels)>=60,"save bead keeps a visible accent core inside its outline");
                }
                if(ms>=260 && ms<=360)
                {
                    var pixels=Tests.Raster(renderer,motion,s,ms);
                    if(i==Math.Round(.315*hz))
                        Check(pixels[center+2]>150 && pixels[bead+3]==0,"absorb save bead");
                    int area=0;
                    for(int j=3;j<pixels.Length;j+=4)area+=pixels[j];
                    Check(previousArea==0 || Math.Abs(area-previousArea)<.06*previousArea,"continuous save landing at "+ms);
                    previousArea=area;
                }
            }
            Check(Tests.Raster(renderer,motion,s,1000)[center+2]==22,"original dot after save");
            for(int i=0;i<3*hz;i++)
            {
                f.left=i>=hz && i<2*hz;
                f.taps=i==hz?1:0;
                // A title bar reports a dot before pickup and immediately after release.
                f.kind=i==hz+1?"move":"dot";
                if(f.left)f.p.x++;
                model.Step(f,s,1000+i*1000*dt,dt,1);
                double heft=motion.springValues.heft;
                Check(motion.point.x==f.p.x && motion.point.y==0,"window stays anchored");
                if(i==hz+(int)(.06*hz))Check(heft<-.3 && motion.b.value.cross>4,"compress on pickup");
                if(i==2*hz+(int)(.055*hz))
                {
                    var pixels=Tests.Raster(renderer,motion,s);
                    Check(model.kind=="dot" && pixels[4*(20*80+40)+3]>220 && pixels[4*(59*80+40)+3]>220 &&
                        pixels[4*(40*80+25)+3]>220 && pixels[4*(40*80+54)+3]>220,"four beads rebound before gathering");
                    Check(pixels[4*(14*80+40)+3]<32 && pixels[4*(65*80+40)+3]<32,"limit vertical grip travel");
                }
                if(i==2*hz+hz/3)Check(motion.b.value.cross==0,"gather back into a dot");
                if(i==2*hz-1 || i==3*hz-1)Check(heft==0,"settled window");
            }
            f.kind="move";f.left=true;f.taps=1;s.weightOn=false;
            model.Step(f,s,4000,dt,1);
            Check(model.kind=="hold" && motion.springValues.heft==0,"window weight off preserves hold");
            s.weightOn=true;f.left=false;f.taps=0;f.kind="resize";
            model.Step(f,s,4017,dt,1);
            Check(model.kind=="resize" && motion.b.goal.axis>0 && motion.springValues.heft==0,"resize takes over immediately");
            s.reduced=true;f.left=true;f.taps=1;f.kind="move";
            model.Step(f,s,4034,dt,1);
            f.left=false;f.taps=0;f.kind="dot";
            model.Step(f,s,4051,dt,1);
            Check(motion.b.value.cross==0 && motion.springValues.heft==0,"reduced motion skips window bounce");
        }

        static void BlockedTextDrag(int hz)
        {
            double dt=1.0/hz;
            var renderer=new Renderer();
            var model=new Interactions();
            var s=new Settings {diskOn=false,reduced=true};
            var f=new Input {kind="text",left=true};
            model.Reset(f.p,1,0);
            model.Step(f,s,0,dt,1);
            s.reduced=false;
            int previous=0;
            bool returning=false,leaving=false;
            for(int i=1;i<=2*hz;i++)
            {
                bool blocked=i>hz/4 && i<hz || i>hz*11/10 && i<hz*13/10;
                f.kind=blocked?"forbidden":"text";
                f.left=i<hz*13/10;
                model.Step(f,s,i*dt*1000,dt,1);
                var frame=Tests.Raster(renderer,model.motion,s);
                int height=0,width=0;
                for(int n=0;n<80;n++)
                {
                    if(frame[4*(80*n+40)+3]>127)height++;
                    if(frame[4*(80*40+n)+3]>127)width++;
                }
                Check(height>18 && (previous==0 || Math.Abs(height-previous)<=6),"no dot or jump on a blocked text drag");
                previous=height;
                double ban=model.motion.actions.ban;
                if(ban>.025 && ban<.25 && height>width+5)
                {
                    if(blocked)leaving=true;
                    else returning=true;
                }
            }
            Check(leaving && returning && model.motion.actions.ban==0,"caret is visible in both directions before the ring closes");
        }

        static void TextSelection(int hz)
        {
            double dt=1.0/hz;
            var renderer=new Renderer();
            var model=new Interactions();
            var s=new Settings {diskOn=false,reduced=true};
            var f=new Input {kind="text"};
            model.Reset(f.p,1,0);
            model.Step(f,s,0,dt,1);
            var motion=model.motion;
            var rest=Tests.Raster(renderer,motion,s);
            int top=4*(21*80+40)+3;
            var still=new Interactions();
            var stationary=new Input {kind="text"};
            still.Reset(stationary.p,1,0);
            still.Step(stationary,s,0,dt,1);
            s.reduced=false;
            for(int i=1;i<=2*hz;i++)
            {
                f.taps=i==1?1:0;
                f.left=i<=hz;
                if(i<3*hz/2)f.p.x+=i<hz/2?2:-2;
                stationary.taps=f.taps;
                stationary.left=f.left;
                still.Step(stationary,s,i*dt*1000,dt,1);
                model.Step(f,s,i*dt*1000,dt,1);
                Check(model.kind=="text" && motion.point.x==f.p.x,"selection hotspot and shape");
                if(i==hz/4 || i==hz)
                {
                    var held=Tests.Raster(renderer,motion,s);
                    Check(rest[top]>240 && held[top]<100,"caret stays compressed while held");
                }
                if(i==hz/10 || i==hz*2/5 || i==hz*7/10 || i==hz+hz/10 || i==hz+hz/3)
                {
                    var moving=Tests.Raster(renderer,motion,s);
                    var fixedPoint=Tests.Raster(renderer,still.motion,s);
                    for(int j=0;j<moving.Length;j++)Check(moving[j]==fixedPoint[j],"movement never bends the caret");
                }
                if(i==hz+(int)(.1*hz))Check(motion.springValues.press-.68*motion.springValues.pop<-.06,"caret release springs back");
            }
            var final=Tests.Raster(renderer,motion,s);
            for(int i=0;i<rest.Length;i++)Check(rest[i]==final[i],"caret fully settles");
            s.reduced=true; f.left=true;f.taps=1;
            model.Step(f,s,2010,dt,1);
            final=Tests.Raster(renderer,motion,s);
            for(int i=0;i<rest.Length;i++)Check(rest[i]==final[i],"reduced motion keeps the caret steady");
        }

        static void DragAndDye(int hz)
        {
            double dt=1.0/hz,previous=0;
            var s=new Settings {diskOn=false};
            foreach(double speed in new[]{50,540,1600})
            {
                var drag=new Motion();
                for(int i=0;i<=hz;i++)drag.Tick(s,"dot",speed*i*dt,0,true,0,0,0,i*dt*1000,dt);
                drag.dragX=1;
                drag.Release(s,1000);
                drag.dragX=0;
                drag.Tick(s,"dot",speed,0,false,0,0,0,1000+1000*dt,dt);
                Check(drag.springValues.recoil>previous && drag.point.x==speed,"throw scales with speed");
                previous=drag.springValues.recoil;
            }
            var renderer=new Renderer();
            var m=new Motion();
            for(int i=-hz;i<=hz/14;i++)m.Tick(s,"scrollY",0,0,false,0,0,i<=0?1:-1,(hz+i)*dt*1000,dt);
            var lag=Tests.Raster(renderer,m,s);
            s.followDelay=0;
            var direct=Tests.Raster(renderer,m,s);
            int change=0;
            for(int i=0;i<lag.Length;i+=4)
            {
                Check(lag[i+3]==direct[i+3],"dye moved the wheel silhouette");
                change+=Math.Abs(lag[i]-direct[i]);
            }
            Check(change>100,"dye did not lag the reversal");
        }

        static void WheelLanding(int hz)
        {
            double dt=1.0/hz;
            var renderer=new Renderer();
            foreach(bool horizontal in new[]{false,true})
            foreach(int sign in new[]{-1,1})
            {
                var s=new Settings {diskOn=false,reduced=true};
                var m=new Motion();
                m.Tick(s,horizontal?"scrollX":"scrollY",0,0,false,0,horizontal?sign:0,horizontal?0:sign,0,dt);
                s.reduced=false;
                var p=m.b.value;
                bool wide=false,returning=false;
                for(int i=1;i<=hz;i++)
                {
                    m.Tick(s,"dot",0,0,false,0,0,0,i*dt*1000,dt);
                    Check(sign*(p.scrollX+p.scrollY)>=0,"wheel exit reversed the accent");
                    double cross=horizontal?-p.wheelSquash:p.wheelSquash;
                    if(cross>.15)wide=true;
                    if(wide && cross<-.02)returning=true;
                    if(i==Math.Round(.15*hz)){
                        var frame=Tests.Raster(renderer,m,s);
                        int center=4*(40*80+40)+3;
                        Check(frame[center]==255 && frame[center+4*8*(horizontal?80:1)]>170,
                            "wheel landing widens across the axis without moving the hotspot");
                    }
                }
                Check(wide && returning && p.wheelSquash==0 && p.scrollX==0 && p.scrollY==0,"wheel settles after rebound");
                s.reduced=true;
                m.Tick(s,"scrollY",0,0,false,0,0,sign,1000,dt);
                s.reduced=false;
                for(int i=1;i<=hz/10;i++)m.Tick(s,"dot",0,0,false,0,0,0,1000+i*dt*1000,dt);
                double peak=p.wheelSquash;
                m.Tick(s,horizontal?"scrollX":"scrollY",0,0,false,0,horizontal?sign:0,horizontal?0:-sign,1100+dt*1000,dt);
                Check(peak>.15 && Math.Abs(p.wheelSquash-peak)<.08 && m.b.fold==0,"resume a wheel gesture mid-rebound");
                s.reduced=true;
                m.Tick(s,"dot",0,0,false,0,0,0,1150,dt);
                Check(p.wheelSquash==0 && p.scrollX==0 && p.scrollY==0,"reduced motion stops the landing");
            }
        }

        static double Peak(int hz,double speed,double bounce)
        {
            double dt=1.0/hz,peak=0;
            var m=new Motion();
            var s=new Settings {spring=bounce};
            for(int i=0;i<hz;i++)
            {
                bool pair=i>=hz/2;
                m.Tick(s,pair?"resize":"dot",i*speed*dt,0,false,0,0,0,i*dt*1000,dt);
                if(pair)peak=Math.Max(peak,m.b.value.axis/m.b.goal.axis);
            }
            return peak;
        }

        static void Fluid(int hz)
        {
            double medium=Peak(hz,520,45),slow=Peak(hz,0,45),fast=Peak(hz,1450,45);
            Check(medium>slow && slow>fast && fast>=.99 && Peak(hz,520,0)<=1.0001,
                "adaptive rebound at "+hz+" Hz "+medium+" / "+slow+" / "+fast);
            var s=new Settings {diskOn=false};
            var r=new Renderer();
            foreach(var pair in new[]{"text:typing","text:resize","text:aeResizeHorizontal","hold:link",
                "resize:text","resize:slider","move:resize","slider:link","prSlip:prRazor","aeTrim:aeHandPointSlider",
                "prSlip:prSlide","prSlide:prSlip","aeResizeHorizontal:aeHandPointSlider","aeResizeHorizontal:aeTextEdit",
                "aeHandPointSlider:text"})
            {
                var ids=pair.Split(':');
                var m=new Motion();
                double dt=1.0/hz,t=0,v=ids[0]=="text"?0:700;
                for(int i=0;i<hz;i++)
                {
                    t+=dt;
                    bool starting=ids[0]=="prSlide" && t<.77 || ids[0]=="aeHandPointSlider" && t<.9;
                    m.Tick(s,starting?"dot":ids[0],v*t,0,t>.77,0,0,0,t*1000,dt,true);
                }
                byte[] before=Tests.Raster(r,m,s,t*1000);
                for(int ms=1;ms<=12;ms++)
                {
                    m.Tick(s,ids[1],v*(t+.001*ms),0,true,0,0,0,t*1000+ms,.001);
                    byte[] after=Tests.Raster(r,m,s,t*1000+ms);
                    double change=0,total=0;
                    for(int i=0;i<before.Length;i++)
                    {
                        change+=Math.Abs(before[i]-after[i]);total+=before[i];
                    }
                    Check(total>0 && change<.12*total,"held handoff "+pair+" at "+hz+" Hz, ms "+ms+" "+change/total);
                    before=after;
                }
                m.Tick(s,ids[0],v*t,0,false,0,0,0,t*1000+51,.039);
                if(pair=="text:resize")Check(m.b.cadence>.75,"fast retarget damping");
            }
        }

        internal static void Run()
        {
            foreach(int hz in new[]{60,144,240})
            {
                Fluid(hz);
                SaveAndMove(hz);
                DragAndDye(hz);
                WheelLanding(hz);
                TextSelection(hz);
                BlockedTextDrag(hz);
                TypingWheel(hz);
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
                    Check(AccentPixels(Tests.Raster(new Renderer(),m,s,now))>=40,"visible loading satellite for "+kind);
                }
                s.otherDeform=0;
                run("working",300,900);
                Check(m.springValues.lagX==0 && x-m.trail[2].x>12,"Independent stretch controls");
                s.reduced=true;
                run("busy",20,-900);
                Check(m.trail[2].x==x && m.springValues.lagX==0 && p.background==0,"Reduced motion");
            }
        }

        static void TypingWheel(int hz)
        {
            double dt=1.0/hz;
            for(int style=0;style<3;style++)
            foreach(int x in new[]{-1,0,1})
            {
                var m=new Motion();
                var s=new Settings { diskOn=false,typingChoice=style,duration=400 };
                int y=x==0?-1:0;
                double now=0;
                bool first=true;
                foreach(string kind in new[]{"typing",x==0?"scrollY":"scrollX","typing"})
                {
                    bool turns=false;
                    for(int i=0;i<hz;i++)
                    {
                        m.Tick(s,kind,0,0,false,0,x,y,now+=dt*1000,dt);
                        var p=m.b.value;
                        double travel=Math.Abs(p.scrollX)+Math.Abs(p.scrollY);
                        if(travel>.05 && p.typing>.05)
                        {
                            Check(m.b.fold==0 && p.typing+travel>.83 && Math.Abs(p.wheelSide)==1,"Typing lost a wheel endpoint");
                            turns=true;
                        }
                    }
                    if(!first)Check(turns,"Missing typing to wheel handoff");
                    first=false;
                }
            }
        }

        static void Zoom(int hz)
        {
            double dt=1.0/hz,now=0;
            var s=new Settings { diskOn=false };
            foreach(string app in new[]{"ae","pr"})
            foreach(string direction in new[]{"ZoomIn","ZoomOut","LensIn","LensOut"})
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
                if(hz<120)continue;
                run(zoom,36);
                var renderer=new Renderer();
                var before=Tests.Raster(renderer,m,s,now);
                m.Tick(s,app=="ae"?"aePick":"prRazor",0,0,false,0,0,0,now+=1,.001);
                var after=Tests.Raster(renderer,m,s,now);
                int change=0,area=0;
                for(int i=0;i<before.Length;i++){change+=Math.Abs(before[i]-after[i]);area+=before[i];}
                Check(area>0 && change<area*.15,"Interrupted wheel jumped on "+zoom);
            }
        }
    }
}
