using System;
using System.Linq;

namespace Hypr
{
    internal static class ShortcutTests
    {
        static void Check(bool ok,string why)
        {
            if(!ok)throw new InvalidOperationException("Shortcut feedback: "+why);
        }

        static Input Keys(InputWindow keys,params int[] down)
        {
            var f=new Input {kind="text",activity=true};
            keys.ReadKeys(ref f,5000,k=>down.Contains(k));
            return f;
        }

        internal static void Run(InputWindow keys)
        {
            CheckInterruptions();
            Keys(keys);
            foreach(int code in new[]{65,70})
            {
                var wanted=code==65?EditGesture.SelectAll:EditGesture.Find;
                var pressed=new[]{17,code};
                Check(Keys(keys,pressed).gesture==wanted && Keys(keys,pressed).gesture==EditGesture.None,"held "+code);
                Keys(keys);
                CheckNavigation(keys,pressed,wanted);
                foreach(int modifier in new[]{16,18,91,92})
                {
                    Check(Keys(keys,17,modifier,code).gesture==EditGesture.None &&
                        Keys(keys,pressed).gesture==EditGesture.None,"other modifier "+code);
                    Keys(keys);
                }
                Check(!ActionMotion.Enabled(wanted,new Settings{hotkeyOn=true,hotkeyMods=2,hotkeyKey=code}),"reserved "+code);
                foreach(int rate in new[]{60,144,240})
                    foreach(string kind in new[]{"dot","link","text"}) CheckPose(wanted,rate,kind);
            }
            var escape=Keys(keys,27);
            Check(escape.cancelTyping && escape.gesture==EditGesture.None,"silent escape");
            escape=new Input{kind="dot",left=true};
            keys.ReadKeys(ref escape,5010,k=>k==27);
            Check(escape.escape && escape.gesture==EditGesture.None,"escape still cancels a drag");
            Keys(keys);
            var s=new Settings {releaseOn=false};
            var model=new Interactions();
            model.Reset(new XY(),1,0);
            var drag=new Input {kind="dot",left=true,taps=1,ctrl=true};
            model.Step(drag,s,0,.01,1);
            drag.taps=0;drag.p.x=3;
            model.Step(drag,s,520,.01,1);
            Check(model.kind=="dot" && model.motion.actions.duplicate==0,"Ctrl alone");
            drag.p.x=4;
            for(int i=1;i<=16;i++)model.Step(drag,s,520+10*i,.01,1);
            Check(model.motion.actions.duplicate>.9 && model.kind=="dot","Ctrl drag");
            drag.ctrl=false;
            model.Step(drag,s,690,.01,1);
            Check(model.motion.actions.duplicate>0,"drag return");
            var renderer=new Renderer();
            var bead=Tests.Raster(renderer,model.motion,s,690);
            drag.kind="prCursorID-5";
            model.Step(drag,s,700,.01,1);
            Check(model.motion.actions.duplicate==0,"native badge wins");
            var plus=Tests.Raster(renderer,model.motion,s,700);
            Continuous(bead,plus,"Ctrl bead disappeared before native copy");
            drag.ctrl=true;
            for(int ms=705;ms<=1220;ms+=5)model.Step(drag,s,ms,.005,1);
            s.diskOn=false;
            var prior=Tests.Raster(renderer,model.motion,s,1220);
            for(int ms=1225;ms<=1720;ms+=5)
            {
                drag.kind=ms>=1290 && ms<1335?"prCursorID-5":"dot";
                model.Step(drag,s,ms,.005,1);
                var frame=Tests.Raster(renderer,model.motion,s,ms);
                Continuous(prior,frame,"native copy to Ctrl bead at "+ms,.24);
                prior=frame;
            }
            Check(model.motion.actions.duplicate>.95 && model.motion.b.value.reaction==0,"Ctrl did not regain the drag");
            foreach(var off in new[]{new Settings{reduced=true},new Settings{selectAllOn=false},new Settings{context=false}})
            {
                model.Step(new Input {kind="text",gesture=EditGesture.SelectAll},off,800,.01,1);
                Check(model.motion.actions.gesture==EditGesture.None,"disabled");
            }
        }

        static void CheckNavigation(InputWindow keys,int[] pressed,EditGesture key)
        {
            var renderer=new Renderer();
            var model=new Interactions();
            var s=new Settings {diskOn=false,duration=400,size=8};
            foreach(int direction in new[]{-1,1})
            foreach(int wait in new[]{80,280,360})
            {
                model.Reset(new XY(),1,0);
                for(int ms=0;ms<800;ms+=4)model.Step(new Input{kind="text"},s,ms,.004,1);
                for(int ms=800;ms<1000;ms+=4)model.Step(Keys(keys,pressed),s,ms,.004,1);
                var m=model.motion;
                Check(m.actions.gesture==key,"before navigation "+key);
                for(int ms=0;ms<=wait;ms+=4)
                {
                    var held=Keys(keys,pressed);
                    held.kind="dot";
                    if(ms==0)held.navigation=direction;
                    model.Step(held,s,1000+ms,.004,1);
                    Check(m.actions.gesture==EditGesture.None,"held through navigation "+key);
                }
                if(wait>176)Check(!m.actions.Leaving(key),"stale shortcut after navigation "+key);
                var before=Tests.Raster(renderer,m,s,1000+wait);
                Keys(keys,17);
                model.Step(Keys(keys,pressed),s,1001+wait,.001,1);
                Check(m.actions.gesture==key,"repeat after navigation "+key);
                Continuous(before,Tests.Raster(renderer,m,s,1001+wait),"navigation back to "+key,.08);
                Keys(keys);
            }
        }

        static void Continuous(byte[] from,byte[] to,string label,double tolerance=.125)
        {
            long delta=0,area=0;
            for(int i=0;i<from.Length;i++)
            {
                delta+=Math.Abs(from[i]-to[i]);
                area+=from[i];
            }
            Check(area>0 && delta<area*tolerance,label+" frame change "+delta+"/"+area);
        }

        static void CheckInterruptions()
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false};
            var model=new Interactions();
            var m=model.motion;
            var dot=new Input {kind="dot"};
            CheckReversals(renderer,model);
            WheelHandoff(renderer);
            LateTypingInterruptions(renderer);
            LateToolInterruptions(renderer);
            BadgeInterruptions(renderer);
            CrossWindowInterruptions(renderer);
            CarryTrailAndBadge(renderer);
            foreach(string kind in new[]{"dot","link"})
            {
                model.Reset(new XY(),1,0);
                for(int ms=0;ms<1000;ms+=5)model.Step(new Input{kind=kind},s,ms,.005,1);
                var before=Tests.Raster(renderer,m,s,1000);
                model.Step(new Input{kind=kind,chars=4},s,1000,.001,1);
                Continuous(before,Tests.Raster(renderer,m,s,1000),kind+" typing edge",.02);
            }
            foreach(var key in new[]{EditGesture.Save,EditGesture.Undo,EditGesture.Redo,EditGesture.SelectAll,EditGesture.Find})
            foreach(var next in new[]{new Input{kind="dot",left=true,taps=1},new Input{kind="dot",middle=true,taps=4},
                new Input{kind="dot",zoom="prZoomOut",wheel=-120},new Input{kind="dot",zoom="aeZoomIn",wheel=120},
                new Input{kind="link"},new Input{kind="dot",gesture=EditGesture.Save},new Input{kind="dot",shortcut="copy"}})
            {
                model.Reset(new XY(),1,0);
                model.Step(new Input {kind="dot",gesture=key},s,0,.005,1);
                for(int ms=5;ms<140;ms+=5)model.Step(dot,s,ms,.005,1);
                var before=Tests.Raster(renderer,m,s,140);
                model.Step(next,s,140,.001,1);
                Continuous(before,Tests.Raster(renderer,m,s,140),"interrupt "+key);
                for(int ms=145;ms<=1000;ms+=5)model.Step(dot,s,ms,.005,1);
                Check(m.actions.gesture==EditGesture.None && !m.actions.History && !m.actions.Leaving(key),"stale shortcut "+key);
            }
            s.size=5;s.gap=12;s.duration=1100;s.spring=100;s.edge=0;
            model.Reset(new XY(),1,0);
            s.reduced=true;
            model.Step(new Input {kind="text",chars=4},s,0,.005,1);
            s.reduced=false;
            var typing=Tests.Raster(renderer,m,s,1);
            model.Step(new Input {kind="text",shortcut="copy"},s,1,.001,1);
            Continuous(typing,Tests.Raster(renderer,m,s,1),"clipped outer typing beads");
            foreach(string clip in new[]{"copy","cut","paste"})
            foreach(bool select in new[]{true,false})
            {
                model.Reset(new XY(),1,0);
                for(int ms=0;ms<300;ms+=5)model.Step(ms==0?new Input{kind="dot",shortcut=clip}:dot,s,ms,.005,1);
                int start=select || clip=="paste"?300:540;
                for(int ms=300;ms<start;ms+=5)
                    model.Step(ms==300?new Input{kind="dot",shortcut="paste"}:dot,s,ms,.005,1);
                var next=select?new Input{kind="dot",gesture=EditGesture.SelectAll}:new Input{kind="dot",chars=4};
                for(int ms=0;ms<=156;ms+=4)
                {
                    model.Step(ms==0?next:dot,s,start+ms,.004,1);
                    var pixels=Tests.Raster(renderer,m,s,start+ms);
                    int area=0;
                    for(int i=3;i<pixels.Length;i+=4)area+=pixels[i];
                    Check(m.b.fold==0 && area>9*4*255,"lost pair "+clip+" at "+ms);
                }
                Check(select?m.actions.gesture==EditGesture.SelectAll:m.b.value.typing>.5,"missed handoff "+clip);
            }
        }

        static void CarryTrailAndBadge(Renderer renderer)
        {
            var s=new Settings {diskOn=false,shadowOn=false,size=8,edge=1.3,trailSize=15,stretch=100};
            foreach(var kind in new[]{"busy","working"})
            {
                var m=new Motion();
                m.Reset(0,0);
                for(int ms=0;ms<400;ms+=4)
                {
                    m.cues.Step(new Input {navigation=ms==300?-1:0},s,ms,.004,false);
                    m.Tick(s,"dot",ms,0,false,0,0,0,ms,.004);
                }
                var before=Tests.Raster(renderer,m,s,396);
                m.Tick(s,kind,396,0,false,0,0,0,396.1,.0001);
                Continuous(before,Tests.Raster(renderer,m,s,396.1),"moving navigation into "+kind,.08);
            }

            var a=new ActionMotion {badgeSource=1,badgeAt=1000};
            var next=new Input {kind="prFist"};
            for(int ms=1000;ms<=1410;ms+=5)
            {
                double old=a.badgeSource;
                a.Step(next,s,new XY(),1,ms,.005,false);
                Check(old>=a.badgeSource && old-a.badgeSource<.05,"copy badge popped on exit");
            }
            Check(a.badgeSource==0,"copy badge remained active");
        }

        static void CrossWindowInterruptions(Renderer renderer)
        {
            var s=new Settings {diskOn=false};
            var model=new Interactions();
            var m=model.motion;
            foreach(var key in new[]{EditGesture.SelectAll,EditGesture.Find,EditGesture.Save})
            {
                model.Reset(new XY(),1,0);
                var field=new Input {kind="text"};
                for(int ms=0;ms<1250;ms+=5)
                {
                    field.gesture=ms==1000?key:EditGesture.None;
                    model.Step(field,s,ms,.005,1);
                }
                var before=Tests.Raster(renderer,m,s,1250);
                var tool=new Input {kind="aeHandPointSlider"};
                model.Step(tool,s,1250,.001,1);
                Continuous(before,Tests.Raster(renderer,m,s,1250),key+" interrupted by an Adobe tool",.07);
                for(int ms=1255;ms<=1830;ms+=5)model.Step(tool,s,ms,.005,1);
                Check(!m.actions.Leaving(key) && m.b.value.reaction>.95,"tool did not take over from "+key);
            }

            s.size=20;s.hoverSize=230;s.spring=100;s.duration=1100;s.gap=12;s.feel="soft";
            m.Reset(0,0);
            for(int i=0;i<270;i++)
            {
                m.Tick(s,i<180?"link":"resize",0,0,false,Math.PI*.5,0,0,i*1000d/60,1d/60);
                if(i>=180)Check(m.b.value.diameter>4,"link disappeared while splitting into resize handles");
            }
        }

        static void BadgeInterruptions(Renderer renderer)
        {
            var s=new Settings {diskOn=false};
            var m=new Motion();
            m.Reset(0,0);
            m.Tick(s,"dot",0,0,false,0,0,0,0,.004);
            var events=new[]{new Input {caps=-1},new Input {language="RU"},new Input {caps=1},new Input {language="EN"}};
            int sequence=0;
            for(int ms=0;ms<1600;ms+=4)
            {
                m.cues.Step(new Input(),s,ms,.004,false);
                if(ms%92!=0)continue;
                var before=Tests.Raster(renderer,m,s,ms);
                m.cues.Step(events[sequence++%events.Length],s,ms,.00001,false);
                Continuous(before,Tests.Raster(renderer,m,s,ms),"Interrupted badge at "+ms,.04);
            }
            m.cues.Step(new Input(),s,2700,.004,false);
            Check(!m.cues.active,"Badge remained active");
        }

        static void LateToolInterruptions(Renderer renderer)
        {
            var s=new Settings {diskOn=false,duration=400,size=8,edge=1.3,shadowOn=false,accent="#978bff"};
            const double dt=1.0/240;
            foreach(string route in new[]{"aePenAdd aeDirectionHandleSelection 6 aePick","aeHandPointSlider text 18 scrollY",
                "forbidden aeLayerMove 6 aeZoomOut","dot right 8 forbidden","forbidden resize 16 text",
                "aeResizeHorizontal text 18 dot","prHandPointSlider text 18 link","dot grab 18 forbidden","scrollY text 12 aeHandPointSlider",
                "aeResizeHorizontal aeTrim 9 aeHandPointSlider","resize prResizeVertical 30 prSingleTransitionCenter"})
            {
                string[] path=route.Split(' ');
                var m=new Motion();
                m.Reset(0,0);
                int cut=int.Parse(path[2]);
                double now=1000;
                byte[] previous=null;
                for(int i=-230;i<80;i++)
                {
                    string kind=path[i<0?0:i<cut?1:3];
                    bool down=i<0 && path[0]=="aeHandPointSlider";
                    if(i==0 && path[0]=="aeHandPointSlider")m.Release(s,now);
                    now+=dt*1000;
                    var f=new Input {kind=kind,left=down};
                    m.actions.Step(f,s,new XY(),1,now,dt,kind=="forbidden",false);
                    if(kind=="aePick")m.picked=0xf49b33;
                    m.Tick(s,kind,0,0,down,kind=="resize"?-Math.PI/4:0,0,kind=="scrollY"?-1:0,now,dt);
                    if(i<0)continue;
                    byte[] current=Tests.Raster(renderer,m,s,now);
                    if(previous!=null)Continuous(previous,current,route+" at frame "+i,.5);
                    previous=current;
                }
            }
        }

        static void LateTypingInterruptions(Renderer renderer)
        {
            var s=new Settings {diskOn=false,duration=400};
            foreach(string first in new[]{"cut","copy","paste","typing"})
            foreach(int at in new[]{76,152,248})
            for(int style=0;style<3;style++)
            {
                var m=new Motion();
                m.Reset(0,0);
                s.typingChoice=style;
                s.reduced=true;
                m.Tick(s,first,0,0,false,0,0,0,0,.004);
                s.reduced=false;
                bool nav=first=="typing";
                byte[] last=null;
                for(int ms=0;ms<365;ms+=4)
                {
                    bool scroll=style==1 && ms>=at;
                    if(nav)m.cues.Step(new Input {navigation=ms==0?1:0},s,ms,.004,scroll);
                    string target=scroll?"scrollY":(ms<at)==nav?"text":"typing";
                    m.Tick(s,target,0,0,false,0,0,scroll?-1:0,ms,.004);
                    if(ms<at-4)continue;
                    var frame=Tests.Raster(renderer,m,s,ms);
                    if(last!=null)Continuous(last,frame,first+" → "+target+" at "+ms,.45);
                    last=frame;
                }
            }
        }

        static void WheelHandoff(Renderer renderer)
        {
            foreach(bool horizontal in new[]{false,true})
            for(int style=-2;style<3;style++)
            {
                bool copying=style==-2;
                var s=new Settings {diskOn=false,typingChoice=Math.Max(0,style),duration=copying?200:400,
                    size=copying?5:8,gap=copying?12:3,spring=100};
                var scene=new Interactions();
                scene.Reset(new XY(),1,0);
                string surface=copying?"dot":"text";
                for(int tick=-120;tick<0;tick++)
                    scene.Step(new Input {kind=surface,chars=style>=0 && tick==-48?4:0,
                        gesture=copying && tick==-24?EditGesture.SelectAll:EditGesture.None},s,1000+tick*1000d/120,1d/120,1);
                int end=copying?17:style==-1?9:4;
                for(int tick=0;tick<end;tick++)
                    scene.Step(new Input {kind=surface,shortcut=copying && tick==0?"copy":null,
                        navigation=!copying && tick==0?-1:0},s,1000+tick*1000d/120,1d/120,1);
                double now=1000+(end-1)*1000d/120;
                var before=Tests.Raster(renderer,scene.motion,s,now);
                scene.Step(new Input {kind=surface,wheel=120,horizontal=horizontal},s,now+1,.001,1);
                Check(scene.kind==(horizontal?"scrollX":"scrollY"),"missed the wheel interruption");
                var first=Tests.Raster(renderer,scene.motion,s,now+1);
                Continuous(before,first,"lost the orbit on wheel input "+style,.14);
                if(!copying)continue;
                scene.Step(new Input {kind=surface},s,now+9,.008,1);
                Continuous(first,Tests.Raster(renderer,scene.motion,s,now+9),"copy handles crossed the wheel",.4);
            }
        }

        static void CheckReversals(Renderer renderer,Interactions model)
        {
            var m=model.motion;
            var s=new Settings {diskOn=false,duration=400,size=8};
            foreach(string next in new[]{"text","cut","copy","paste"})
            {
                model.Reset(new XY(),1,0);
                s.reduced=true;
                m.Tick(s,"text",0,0,false,0,0,0,0,.004);
                s.reduced=false;
                for(int ms=4;ms<=228;ms+=4)m.Tick(s,"typing",0,0,false,0,0,0,ms,.004);
                var before=Tests.Raster(renderer,m,s,228);
                m.Tick(s,next,0,0,false,0,0,0,229,.001);
                Continuous(before,Tests.Raster(renderer,m,s,229),"turn to "+next);
                for(int ms=233;ms<=301;ms+=4)m.Tick(s,next,0,0,false,0,0,0,ms,.004);
                Check(m.b.fold==0 && (next=="text"?m.b.value.bar>1:next=="paste"?m.handoff.path=="paste":
                    m.b.clipboard && m.b.effect==next),"typing turn interrupted by "+next);
            }
            foreach(string source in new[]{"text","typing"})
            foreach(string next in new[]{"copy","cut","paste"})
            {
                model.Reset(new XY(),1,0);
                s.reduced=true;
                m.Tick(s,source,0,0,false,0,0,0,0,.004);
                s.reduced=false;
                for(int ms=4;ms<=40;ms+=4)
                    model.Step(new Input{kind="text",navigation=ms==4?1:0},s,ms,.004,1);
                var before=Tests.Raster(renderer,m,s,40);
                model.Step(new Input{kind="text",shortcut=next},s,41,.001,1);
                Continuous(before,Tests.Raster(renderer,m,s,41),source+" through navigation to "+next,.08);
            }
            model.Reset(new XY(),1,0);
            s.reduced=true;
            m.Tick(s,"typing",0,0,false,0,0,0,0,.004);
            s.reduced=false;
            m.Press(4);
            for(int ms=4;ms<=356;ms+=4)m.Tick(s,"text",0,0,true,0,0,0,ms,.004);
            var caret=Tests.Raster(renderer,m,s,356);
            m.Tick(s,"text",0,0,true,0,0,0,360,.004);
            Continuous(caret,Tests.Raster(renderer,m,s,360),"pressed caret landing",.035);

            model.Reset(new XY(),1,0);
            s.size=5;s.gap=12;s.duration=200;s.typingChoice=2;s.edge=0;
            for(int ms=0;ms<200;ms+=4)
                model.Step(new Input{kind="dot",gesture=ms==0?EditGesture.SelectAll:EditGesture.None},s,ms,.004,1);
            for(int ms=200;ms<324;ms+=4)model.Step(new Input{kind="dot",chars=4},s,ms,.004,1);
            var handles=Tests.Raster(renderer,m,s,324);
            model.Step(new Input{kind="dot",shortcut="cut"},s,324,.001,1);
            Continuous(handles,Tests.Raster(renderer,m,s,324),"selection through typing to cut");
        }

        static void CheckPose(EditGesture key,int rate,string kind)
        {
            var s=new Settings {diskOn=false};
            var model=new Interactions();
            model.Reset(new XY(),1,0);
            var m=model.motion;
            var renderer=new Renderer();
            double dt=1.0/rate;
            var f=new Input {kind=kind};
            for(int i=0;i<rate;i++)model.Step(f,s,i*dt*1000,dt,1);
            var before=Tests.Raster(renderer,m,s,1000);
            f.gesture=key;
            model.Step(f,s,1000,dt,1);
            Check(m.actions.gesture==key && before.SequenceEqual(Tests.Raster(renderer,m,s,1000)),"start "+key+" "+kind);
            f.gesture=EditGesture.None;
            for(int i=1;i<=rate;i++)
            {
                double now=1000+i*dt*1000;
                model.Step(f,s,now,dt,1);
                if(i==rate/6)
                {
                    var peak=Tests.Raster(renderer,m,s,now);
                    Check(!before.SequenceEqual(peak) && peak.Any(b=>b!=0),"peak "+key+" "+kind);
                    if(key==EditGesture.SelectAll)
                        Check(peak[4*(40*80+40)+3]>220,"connected selection");
                    else
                        Check(peak[4*(40*80+40)+3]==0 && peak[4*(40*80+51)+3]>220,"open lens");
                }
                if(key==EditGesture.Find && i==rate/4)
                {
                    var frame=Tests.Raster(renderer,m,s,now);
                    Check(frame[4*(57*80+57)+3]>220 && frame[4*(22*80+22)+3]==0,"single diagonal handle");
                }
            }
            Check(m.actions.gesture==EditGesture.None && before.SequenceEqual(Tests.Raster(renderer,m,s,2000)),"return "+key+" "+kind);
            if(key==EditGesture.SelectAll && rate==60)CheckBand(m,renderer,s);
            model.Reset(new XY(),1,0);
            s.typingChoice=rate==60?0:rate==144?1:2;
            for(int i=0;i<rate;i++)
                model.Step(new Input{kind=kind,chars=4},s,i*dt*1000,dt,1);
            Check(m.b.value.typing>.8,"typing before "+key);
            var other=key==EditGesture.Find?EditGesture.SelectAll:EditGesture.Find;
            Action<Input,double> interrupt=(input,time)=>{
                var previous=Tests.Raster(renderer,m,s,time);
                model.Step(input,s,time,.001,1);
                Continuous(previous,Tests.Raster(renderer,m,s,time),kind+" "+key+" at "+time);
            };
            interrupt(new Input{kind=kind,gesture=key},1000);
            Check(m.handoff.path==null && m.actions.typingTarget==key,"direct typing morph "+key);
            for(int i=1;i<=rate/4;i++)model.Step(f,s,1000+i*dt*1000,dt,1);
            Check(m.b.value.typing==0 && m.actions.gesture==key,"settled shortcut "+key);
            interrupt(new Input{kind=kind,gesture=other},1251);
            for(int i=1;i<=rate/40;i++)model.Step(f,s,1251+i*dt*1000,dt,1);
            interrupt(new Input{kind=kind,gesture=key},1277);
            for(int i=1;i<=rate/20;i++)model.Step(f,s,1277+i*dt*1000,dt,1);
            string clip=kind=="text"?"copy":kind=="dot"?"cut":"paste";
            interrupt(new Input{kind=kind,shortcut=clip},1328);
            Check(model.kind==clip && m.actions.Leaving(key) && m.actions.Leaving(other),key+" to "+clip);
            for(int i=1;i<=rate/4;i++)model.Step(f,s,1328+i*dt*1000,dt,1);
            Check(!m.actions.Leaving(key) && !m.actions.Leaving(other) && m.actions.typingTarget==EditGesture.None,"end "+key);
        }

        static unsafe void CheckBand(Motion motion,Renderer renderer,Settings settings)
        {
            const int w=320;
            var image=new byte[w*w*4];
            motion.actions.gesture=EditGesture.SelectAll;
            motion.actions.start=1000;
            fixed(byte* ptr=image)renderer.Draw((IntPtr)ptr,w,w,w*4,12,motion,settings,1240);
            // Both junctions stay flat. Only the pixel on the color boundary may be antialiased.
            foreach(int side in new[]{-1,1})
            {
                int mixed=0;
                for(int x=0;x<96;x++)
                {
                    int i=4*(160*w+160+(side<0?-1-x:x));
                    int red=image[i+2];
                    Check(image[i+3]==255 && red==image[i+2-6*w*4] && red==image[i+2+6*w*4],"flat selection joint");
                    if(red!=22 && red!=255)mixed++;
                    if(x<55)Check(red==22,"solid selection band");
                    if(x>78)Check(red==255 && image[i+1]==113,"accent over band");
                }
                Check(mixed<=1,"selection color boundary");
            }
            motion.actions.Reset();
        }
    }
}
