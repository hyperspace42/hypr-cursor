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
            Keys(keys);
            foreach(int code in new[]{65,70})
            {
                var wanted=code==65?EditGesture.SelectAll:EditGesture.Find;
                var pressed=new[]{17,code};
                Check(Keys(keys,pressed).gesture==wanted && Keys(keys,pressed).gesture==EditGesture.None,"held "+code);
                Keys(keys);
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
            foreach(var off in new[]{new Settings{reduced=true},new Settings{selectAllOn=false},new Settings{context=false}})
            {
                model.Step(new Input {kind="text",gesture=EditGesture.SelectAll},off,800,.01,1);
                Check(model.motion.actions.gesture==EditGesture.None,"disabled");
            }
        }

        static void Continuous(byte[] from,byte[] to,string label)
        {
            long delta=0,area=0;
            for(int i=0;i<from.Length;i++)
            {
                delta+=Math.Abs(from[i]-to[i]);
                area+=from[i];
            }
            Check(area>0 && delta<area/8,label+" frame change "+delta+"/"+area);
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
