using System;

namespace Hypr
{
    internal static class CueTests
    {
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Cursor cue: "+reason);
        }

        internal static void Run()
        {
            foreach(int rate in new[]{60,120,144,165,240,360})
            {
                var s=new Settings {diskOn=false};
                var model=new Interactions();
                model.Reset(new XY(),1,0);
                double now=0,dt=1.0/rate;
                Action<Input> step=input=>model.Step(input,s,now+=dt*1000,dt,1);
                var m=model.motion;
                var text=new Input {kind="text"};
                for(int i=0;i<rate;i++)step(text);
                step(new Input {kind="text",navigation=-1,language="RU",chars=4});
                Check(m.cues.roll==.93,"back must start on the opposite side");
                for(int i=0;i<rate/4;i++){
                    step(text);
                    if(i+1==(int)(rate*.04))Check(m.cues.side>.6 && m.cues.roll==.93,"pickup lost its pause");
                    if(i+1==(int)(rate*.20))Check(m.cues.roll<-.9 && m.cues.side>.95,"back");
                }
                Check(model.kind=="typing" && m.cues.label=="RU" && m.cues.spread>.95,"language interrupted typing");
                Check(m.cues.side>.55 && m.cues.side<.85,"late return");
                step(new Input {kind="text",navigation=1,language="EN"});
                Check(m.cues.roll<-.8 && m.cues.previous=="RU" && m.cues.badge>.8,"reverse jumped");
                for(int i=0;i<rate/4;i++){
                    step(text);
                    if(i+1==(int)(rate*.09))Check(m.cues.roll>0,"reverse paused");
                }
                Check(m.cues.roll>.9 && m.cues.previous==null && m.cues.label=="EN","forward");
                step(new Input {kind="text",caps=1});
                for(int i=0;i<rate/4;i++){
                    step(text);
                    if(i+1==(int)(rate*.09))Check(m.cues.side==0,"long hold after roll");
                }
                Check(m.cues.label=="A" && m.cues.spread<.04,"Caps on");
                step(new Input {kind="text",caps=-1});
                for(int i=0;i<rate/4;i++)step(text);
                Check(m.cues.label=="a","Caps off");
                for(int i=0;i<rate;i++)step(text);
                Check(!m.cues.active,"cue did not settle");
                var f=new Input {kind="dot",navigation=1,language="RU",caps=1};
                s.reduced=true;
                step(f);
                Check(!m.cues.active,"reduced motion");
                s.reduced=s.navigationOn=s.capsOn=s.languageOn=false;
                step(f);
                Check(!m.cues.active,"disabled settings");
                TextNavigation(rate);
                PageChange(rate);
            }
            Navigation();
            RasterCheck();
            EarlyCaret();
            EarlyPageTool();
        }

        static void EarlyPageTool()
        {
            var render=new Renderer();
            foreach(string tool in new[]{"aeHand","busy","resizeX"})
            for(int style=0;style<3;style++)
            {
                var s=new Settings {diskOn=false,shadowOn=false,typingChoice=style};
                var m=new Motion();
                m.Reset(0,0);
                for(int i=0;i<120;i++)m.Tick(s,"typing",0,0,false,0,0,0,i*1000d/120,1d/120);
                double now=1000;
                for(int i=0;i<5;i++,now+=1000d/120)
                {
                    m.cues.Step(new Input {navigation=i==0?-1:0},s,now,1d/120,false);
                    m.Tick(s,"text",0,0,false,0,0,0,now,1d/120);
                }
                var before=Tests.Raster(render,m,s,now);
                m.cues.Step(new Input(),s,now,.001,tool=="busy");
                m.Tick(s,tool,0,0,false,0,0,0,now,.001);
                double bar=m.b.value.bar;
                var after=Tests.Raster(render,m,s,now);
                Check(m.b.value.bar==bar,"rendering changed the live caret");
                int change=0,total=0;
                for(int i=3;i<before.Length;i+=4)
                {
                    total+=before[i];
                    change+=Math.Abs(after[i]-before[i]);
                }
                Check(change<total*.22,"new page replaced the moving typing beads");
            }
        }

        static void EarlyCaret()
        {
            var s=new Settings {diskOn=false,typingChoice=1};
            var m=new Motion();
            var render=new Renderer();
            m.Reset(0,0);
            for(int i=0;i<11;i++)m.Tick(s,"typing",0,0,false,0,0,0,i*1000d/120,1d/120);
            var before=Tests.Raster(render,m,s,92);
            m.Tick(s,"text",0,0,false,0,0,0,92,.001);
            var after=Tests.Raster(render,m,s,92);
            int change=0;
            for(int k=3;k<before.Length;k+=4)change+=Math.Abs(after[k]-before[k]);
            Check(change<8*4*255,"partial pulse changed size on the first frame of the caret");
        }

        static void PageChange(int hz)
        {
            double dt=1.0/hz;
            var renderer=new Renderer();
            foreach(int direction in new[]{-1,1})
            for(int style=0;style<3;style++)
            {
                var scene=new Interactions();
                var s=new Settings {diskOn=false,typingChoice=style,typingDelay=1200,typingStartDelay=style*35};
                scene.Reset(new XY(),1,0);
                double now=0;
                Action<Input> step=f=>scene.Step(f,s,now+=dt*1000,dt,1);
                step(new Input {kind="text",chars=4});
                for(int i=1;i<hz;i++)step(new Input {kind="text"});
                Check(scene.kind=="typing","typing did not arm");
                step(new Input {kind="text",navigation=direction});
                var m=scene.motion;
                Check(!scene.IsTyping(s,now) && scene.kind=="text" && m.cues.fromTyping>.95,"page did not consume typing");
                for(int i=1;i<=hz/2;i++)
                {
                    step(new Input {kind=i<hz/12?"text":"link",language=i==hz/6?"RU":null,
                        navigation=i==hz/5&&style==2?-direction:0});
                    Check(scene.kind!="typing" && !scene.IsTyping(s,now),"stale typing on the next page");
                    if(i!=(int)Math.Round(.122*hz))continue;
                    var px=Tests.Raster(renderer,m,s,now);
                    int top=0,bottom=0;
                    for(int y=0;y<30;y++)for(int x=18;x<62;x++)
                    {
                        top+=px[(80*y+x)*4+3];
                        bottom+=px[(80*(79-y)+x)*4+3];
                    }
                    Check(top>9000 && bottom>9000,"both beads must orbit the hotspot");
                }
                Check(scene.kind=="link" && m.cues.label=="RU" && m.b.value.typing==0 && m.handoff.path==null,"wrong landing");
                step(new Input {kind="text",chars=3});
                Check(scene.kind=="text","resume window leaked across a page change");
                step(new Input {kind="text",chars=1});
                Check((scene.kind=="typing")== (s.typingStartDelay==0),"new entry delay");
                for(int i=0;i<Math.Ceiling(s.typingStartDelay*.001*hz);i++)step(new Input {kind="text"});
                Check(scene.kind=="typing","new input was swallowed");
                step(new Input {kind="dot",navigation=direction});
                step(new Input {kind="dot",chars=2});
                step(new Input {kind="dot",navigation=-direction});
                step(new Input {kind="text",chars=2});
                for(int i=0;i<hz/5;i++)step(new Input {kind="text"});
                Check(scene.kind=="text","a half-typed word survived navigation");
            }
        }

        static void TextNavigation(int hz)
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false,shadowOn=false,size=8};
            foreach(int direction in new[]{-1,1})
            for(int style=-1;style<=2;style++)
            {
                var motion=new Motion();
                motion.Reset(0,0);
                s.typingChoice=Math.Max(style,0);
                string kind=style<0?"text":"typing";
                for(int i=-hz;i<=hz/2;i++)
                {
                    double now=1000+i*1000.0/hz;
                    if(i>=0)motion.cues.Step(new Input{navigation=i==0?direction:0},s,now,1.0/hz,false);
                    motion.Tick(s,kind,0,0,false,0,0,0,now,1.0/hz);
                    bool pickup=i==(int)Math.Round(.075*hz);
                    if(!pickup && i!=(int)Math.Round(.19*hz))continue;
                    var pixels=Tests.Raster(renderer,motion,s,now);
                    int balance=0;
                    for(int y=40;y<80;y++)
                    for(int x=0;x<30;x++)
                        balance+=pixels[(80*y+79-x)*4+3]-pixels[(80*y+x)*4+3];
                    Check(direction*balance*(pickup?-1:1)>2500,"wrong side of the text roll");
                    Check(pixels[(40*80+40)*4+3]==255,"text roll lost the center");
                }
                Check(!motion.cues.active && (style<0?motion.b.value.bar>0:motion.b.value.typing>.99),"text did not return");
                motion.cues.Step(new Input{navigation=direction},s,2000,.001,false);
                motion.cues.Step(new Input(),s,2150,.15,true);
                motion.Tick(s,"scrollY",0,0,false,0,0,1,2150,1.0/hz);
                Check(motion.b.value.bar==0 && motion.b.value.typing==0 && motion.handoff.path==null,
                    "wheel restored the hidden text during a roll");
            }
        }

        static void Navigation()
        {
            foreach(int bounce in new[]{0,45,100})
            foreach(int ms in new[]{100,203,260,300})
            foreach(int next in new[]{-1,1})
            {
                var s=new Settings{spring=bounce};
                var q=new CueMotion();
                q.Step(new Input{navigation=1},s,0,.001,false);
                q.Step(new Input(),s,ms-.5,.0005,false);
                var before=q;
                q.Step(new Input{navigation=next},s,ms,.0005,false);
                var join=q;
                q.Step(new Input(),s,ms+.5,.0005,false);
                Check(Math.Abs(before.side+q.side-2*join.side)<.002 &&
                      Math.Abs(before.roll+q.roll-2*join.roll)<.002,"repeat broke velocity");
                q.Step(new Input(),s,ms+200,.016,false);
                Check(q.side>.98 && next*q.roll>.9,"repeat missed its target");
            }
        }

        static unsafe void RasterCheck()
        {
            var s=new Settings {diskOn=false};
            var m=new Motion();
            m.Reset(0,0);
            m.Tick(s,"dot",0,0,false,0,0,0,0,.01);
            var renderer=new Renderer();
            const int n=144,center=4*(n/2*n+n/2);
            var pixels=new byte[4*n*n];
            fixed(byte* ptr=pixels)
            {
                renderer.Draw((IntPtr)ptr,n,n,n*4,1,m,s,0);
                int hotspot=BitConverter.ToInt32(pixels,center);
                foreach(int dir in new[]{-1,1})
                {
                    m.cues=new CueMotion{direction=dir,side=1,roll=dir};
                    Array.Clear(pixels,0,pixels.Length);
                    renderer.Draw((IntPtr)ptr,n,n,n*4,1,m,s,200);
                    Check(BitConverter.ToInt32(pixels,center)==hotspot && pixels[center+4*(3*n+dir*8)+3]>220,"navigation dot");
                    m.cues.roll=0;
                    Array.Clear(pixels,0,pixels.Length);
                    renderer.Draw((IntPtr)ptr,n,n,n*4,1,m,s,200);
                    Check(pixels[center+4*8*n+3]>220,"navigation dot must roll below the hotspot");
                    for(int i=center+4*(n*12-n/2)+3;i<pixels.Length;i+=4)
                        Check(pixels[i]==0,"unexpected navigation arc");
                }
                foreach(string label in new[]{"RU","EN","A","a"})
                {
                    m.cues=new CueMotion{label=label,badge=1,spread=label.Length==2?1:0};
                    if(label.Length==2)
                    {
                        Array.Clear(pixels,0,pixels.Length);
                        renderer.Draw((IntPtr)ptr,n,n,n*4,1,m,s,94);
                        int first=255,second=255;
                        for(int y=52;y<59;y++)for(int x=83;x<89;x++)
                        {
                            int red=4*(n*y+x)+2;
                            first=Math.Min(first,(int)pixels[red]);
                            second=Math.Min(second,(int)pixels[red+8*4]);
                        }
                        Check(first+10<second,"missing letter stagger "+label);
                    }
                    Array.Clear(pixels,0,pixels.Length);
                    renderer.Draw((IntPtr)ptr,n,n,n*4,1,m,s,200);
                    int dark=0,light=0;
                    for(int y=52;y<65;y++)for(int x=80;x<(label.Length==2?100:90);x++)
                    {
                        int i=4*(n*y+x);
                        if(pixels[i+3]<220)continue;
                        if(pixels[i+2]<135)dark++;
                        else light++;
                    }
                    Check(dark>=7 && light>=7 && BitConverter.ToInt32(pixels,center)==hotspot,"glyph or hotspot "+label);
                }
            }
        }
    }
}
