using System;

namespace Hypr
{
    internal static class BrowserTransitions
    {
        static void Check(bool value,string label)
        {
            if(!value)throw new InvalidOperationException("Browser transition: "+label);
        }

        internal static void Run()
        {
            var s=new Settings();
            var input=new BrowserInput();
            Check(input.ReadShortcut(true,s,k=>k==17 || k==84)==WebAction.Open &&
                input.ReadShortcut(true,s,k=>k==17 || k==87)==WebAction.Close &&
                input.ReadShortcut(true,s,k=>k==17 || k==87)==WebAction.None,
                "adjacent shortcuts do not need a blank poll or repeat while held");
            var web=new BrowserMotion();
            var f=new Input{browser=true};
            foreach(double age in new double[]{55,225,350,490})
            {
                f.web=WebAction.Open;web.Step(f,s,0,false,false);
                var plus=Renderer.TabBud(web,age);
                f.web=WebAction.Close;web.Step(f,s,age,false,false);
                Check(web.closing && plus.Equals(Renderer.TabBud(web,age)),"close captures the current plus");
                f.web=WebAction.None;
                Check(!web.Step(f,s,age+411,false,false),"return settles");
            }
            foreach(double age in new double[]{47,118,235,352,423})
            {
                foreach(var next in new[]{WebAction.Open,WebAction.Close})
                {
                    web.Reset();
                    f.web=WebAction.Close;web.Step(f,s,0,false,false);
                    var pair=Renderer.TabBud(web,age);
                    f.web=next;web.Step(f,s,age,false,false);
                    Check(pair.Equals(Renderer.TabBud(web,age)),"restore or repeat uses both current beads");
                }
            }
            web.Reset();
            f.web=WebAction.Close;web.Step(f,s,0,false,false);
            Check(!web.closing && web.finish==470,"standalone close");
            foreach(WebAction dir in new[]{WebAction.Next,WebAction.Previous})
            {
                web.Reset();
                f.web=dir;web.Step(f,s,0,false,false);
                foreach(double now in new double[]{225,254,355,670})
                {
                    double age=now-web.start,phase=web.Phase(age),tail=web.Phase(age-60.48);
                    double life=Renderer.TabLife(web,age);
                    f.web=f.web==WebAction.Next?WebAction.Previous:WebAction.Next;
                    web.Step(f,s,now,false,false);
                    Check(web.reversing && web.departure==dir && web.Phase(0)==phase &&
                        Math.Abs(web.Phase(-60.48)-tail)<1e-8 && Renderer.TabLife(web,0)==life,"continuous reversal");
                    if(now==225)Check(web.Phase(1)>225 && web.Phase(355)==0,"inertia before return");
                }
                Check(web.Phase(355)==540 && Renderer.TabLife(web,399)==0,"mirrored landing");
                f.web=WebAction.None;
                Check(!web.Step(f,s,1069,false,false),"reversal settles");
            }
            foreach(double age in new double[]{42,86,360,411})
            {
                web.Reset();
                f.web=WebAction.ZoomIn;web.Step(f,s,0,false,false);
                double orbit=web.ZoomRadius(age),speed=orbit-web.ZoomRadius(age-.1);
                f.web=WebAction.ZoomOut;web.Step(f,s,age,false,false);
                Check(Math.Abs(web.ZoomRadius(age+.1)-orbit-speed)<.00003,"zoom reversal keeps radial speed");
            }
            foreach(var stop in new[]{new Input{browser=true,escape=true},new Input{browser=true,middle=true,taps=4},
                new Input{browser=true,panCursor=true}})
            {
                web.Reset();
                f.web=WebAction.ZoomIn;web.Step(f,s,0,false,false);
                Check(!web.Step(stop,s,190,false,false) && web.fadingZoom!=null &&
                    web.fadingZoom.ZoomRadius(190)==3.5 && web.fadingZoom.ZoomRadius(230)>2.7,
                    "interrupt releases the zoom ring at its own speed");
                Check(!web.Step(stop,s,350,false,false) && !web.Active,"held interrupt does not restart a stroke");
            }
            var video=new BrowserVideo();
            video.Hide(0);
            double prior=video.Hide(184.9),cut=video.Hide(185);
            Check(video.Reveal(185,s)==cut && Math.Abs(video.Reveal(185.1,s)-cut-(cut-prior))<.00002,
                "video pointer keeps size and speed on an early return");
            Check(video.Reveal(365,s)==1 && !video.active,"video pointer settles");
            video.Hide(400);video.Hide(720);
            Check(video.hidden,"video pointer finishes hiding");
            double wake=video.Reveal(740,s);
            Check(wake>.25 && wake<.6,"video pointer wakes from a visible dot");
            CheckStrokes();
            foreach(var style in new[]{s,new Settings{stretch=0},new Settings{followDelay=0},
                new Settings{otherDeform=0},new Settings{reduced=true}})
            {
                var model=new Interactions();
                var move=new Input{kind="dot",browser=true,web=WebAction.Open};
                model.Reset(move.p,1,0);model.Step(move,style,0,.01,1);
                move.p.x=20;move.web=WebAction.None;
                model.Step(move,style,16,.016,1);
                Check(model.motion.point.x==20 && (model.motion.springValues.lagX<0)==(style==s),
                    "tab inertia respects the hotspot and motion settings");
            }
        }

        static unsafe void CheckStrokes()
        {
            var s=new Settings { diskOn=false };
            var m=new Motion();
            m.Tick(s,"dot",0,0,false,0,0,0,0,.01);
            var renderer=new Renderer();
            const int n=96;
            var frames=new byte[2*n*n*4];
            var f=new Input { browser=true, web=WebAction.Next };
            m.web.Step(f,s,0,false,false);
            double now=225;
            foreach(var next in new[]{WebAction.Next,WebAction.ZoomIn,WebAction.Open,WebAction.Close,
                WebAction.ZoomOut,WebAction.None,WebAction.ZoomIn,WebAction.None,WebAction.ZoomReset})
            {
                Array.Clear(frames,0,frames.Length);
                fixed(byte* ptr=frames)
                {
                    renderer.Draw((IntPtr)ptr,n,n,n*4,2,m,s,now);
                    f.editing=next==WebAction.None && m.web.action==WebAction.ZoomIn;
                    f.wheel=next==WebAction.None && !f.editing?120:0;
                    f.web=next;
                    bool active=m.web.Step(f,s,now,false,false);
                    Check(active==(next!=WebAction.None),"typing and wheel take priority immediately");
                    renderer.Draw((IntPtr)(ptr+n*n*4),n,n,n*4,2,m,s,now);
                }
                for(int i=0;i<n*n*4;i++)Check(frames[i]==frames[i+n*n*4],"a fast shortcut erased an active stroke");
                now+=42;
            }
            f.web=WebAction.None;
            Check(!m.web.Step(f,s,now+500,false,false) && !m.web.Active,"interrupted strokes settle");
        }
    }
}
