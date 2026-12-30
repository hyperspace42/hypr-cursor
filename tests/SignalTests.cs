using System;

namespace Hypr
{
    internal static class SignalTests
    {
        static void Check(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException("Input indicators: "+why);
        }

        static void SystemActions()
        {
            var s=new Settings { languageOn=false,capsOn=false };
            var keys=new InputWindow.Signals();
            var pointer=new Input {kind="dot"};
            foreach(int key in new[]{44,83,86,0xb0,0xb1,0xb3})
            {
                SystemCue expected=key==44 || key==83?SystemCue.Snip:key==86?SystemCue.Clipboard:key==0xb0?
                    SystemCue.Next:key==0xb1?SystemCue.Previous:SystemCue.PlayPause;
                keys.SystemKey(key,true,k=>k==91 || k==16 && key==83);
                keys.SystemKey(key,false,k=>false);
                keys.Read(ref pointer,s,10,IntPtr.Zero);
                Check(pointer.systemCue==expected,"short press "+key);
                pointer=new Input{kind="dot"};
                keys.Read(ref pointer,s,15,IntPtr.Zero);
                Check(pointer.systemCue==SystemCue.None,"single delivery");
            }
            keys.SystemKey(83,true,k=>k==17);
            keys.SystemKey(86,true,k=>k==17);
            keys.Read(ref pointer,s,20,IntPtr.Zero);
            Check(pointer.systemCue==SystemCue.None,"Ctrl+S/V cannot trigger Windows shortcuts");
            keys.Pause();
            keys.SystemKey(86,true,k=>k==92);
            keys.Read(ref pointer,s,22,IntPtr.Zero);
            Check(pointer.systemCue==SystemCue.Clipboard && pointer.cancelTyping,"Windows clipboard ends typing");
            pointer=new Input{kind="dot"};
            keys.SystemKey(86,true,k=>k==92);
            keys.Read(ref pointer,s,30,IntPtr.Zero);
            Check(pointer.systemCue==SystemCue.None,"held shortcut");
            s.shortcutsOn=s.mediaOn=s.systemZoomOn=false;
            keys.Pause();
            keys.SystemKey(0xb3,true,k=>false);
            keys.Read(ref pointer,s,31,IntPtr.Zero);
            keys.SystemKey(83,true,k=>k==91 || k==16);
            keys.Read(ref pointer,s,32,IntPtr.Zero);
            InputWindow.CtrlWheel(ref pointer,s,120,"explorer.exe");
            Check(pointer.systemCue==SystemCue.None && pointer.wheel==0,"muted effects stay quiet");
            s.shortcutsOn=s.mediaOn=s.systemZoomOn=true;
            foreach(var skip in new[]{new Input{browser=true},new Input{horizontal=true},new Input{panCursor=true},
                new Input{left=true},new Input{middle=true}})
            {
                var sample=skip;
                InputWindow.CtrlWheel(ref sample,s,-120,"Telegram.exe");
                Check(sample.zoom==null && sample.wheel==0 && !sample.fastScroll,"native input keeps priority");
            }
            foreach(int hz in new[]{60,144,240})
            {
                var model=new Interactions();
                double dt=1.0/hz;
                foreach(int dir in new[]{-120,120})
                {
                    model.Reset(new XY(),1,0);
                    var sample=new Input{kind="dot"};
                    InputWindow.CtrlWheel(ref sample,s,dir,"TelegramHelper.exe");
                    model.Step(sample,s,1,dt,1);
                    Check(model.kind==(dir<0?"prZoomIn":"prZoomOut"),"Ctrl+wheel zoom direction");
                    foreach(string exe in new[]{"Telegram.exe","fagram.exe","AYUGRAM.EXE"})
                    {
                        model.Reset(new XY(),1,0);
                        var step=new Input{kind="text"};
                        InputWindow.CtrlWheel(ref step,s,dir,exe);
                        Check(step.wheel==dir && step.fastScroll && step.zoom==null,"Telegram wheel routing "+exe);
                        model.Step(step,s,0,dt,1);
                        for(int i=1;i<=hz/10;i++)model.Step(new Input{kind="text"},s,i*dt*1000,dt,1);
                        Check(model.kind=="scrollY" && model.sy==Math.Sign(dir) && model.motion.rush>.5,
                            "Telegram fast scroll on the first step "+exe);
                        model.Step(new Input{kind="text"},s,400,dt,1);
                        Check(model.kind=="text","return to text after Telegram scroll");
                    }
                }
                model.Reset(new XY(),1,0);
                for(int i=0;i<12*hz;i++)
                {
                    bool selecting=i<11*hz;
                    model.Step(new Input{kind="dot",snipping=selecting,p=new XY{x=Math.Min(i,hz)},
                        systemCue=i==hz?SystemCue.Clipboard:SystemCue.None},s,i*1000*dt,dt,1);
                    var cross=model.motion.cues.system;
                    if(selecting && i>hz/4)Check(model.kind=="dot" && cross.kind==SystemCue.Snip &&
                        cross.lead>.9 && cross.follow>.9,"selection stays open while moving and at rest");
                }
                Check(!model.motion.cues.active,"selection ends on release or Esc");
                var renderer=new Renderer();
                foreach(SystemCue cue in Enum.GetValues(typeof(SystemCue)))
                {
                    if(cue==SystemCue.None)continue;
                    model.Reset(new XY(),1,0);
                    for(int i=0;i<2*hz;i++)
                    {
                        var sample=new Input{kind="dot",systemCue=i==0?cue:SystemCue.None};
                        model.Step(sample,s,i*1000*dt,dt,1);
                        var pose=model.motion.cues.system;
                        if(i==1)Check(pose.lead>0 && pose.follow==0,"stagger "+cue);
                        if(cue==SystemCue.PlayPause)
                        {
                            if(i==hz/4)Check(pose.tail==0,"pause first");
                            if(i==hz*3/10)Check(pose.tail>0 && pose.tail<1,"fold without switching glyphs");
                            if(i==hz*39/100)Check(pose.tail>1.1,"play tip springs outward");
                            if(i==hz/2 || i==hz*4/5)Check(pose.tail>.94 && pose.lead>0,"play through release");
                        }
                        if(i==hz/4)
                        {
                            Check(pose.kind==cue && pose.follow>.9,"visible "+cue);
                            var image=Tests.Raster(renderer,model.motion,s,250);
                            Check(image[4*(40*80+40)+3]>240,"solid hotspot "+cue);
                        }
                    }
                    Check(!model.motion.cues.active,"settled "+cue);
                }
                model.Reset(new XY(),1,0);
                for(int i=0;i<3*hz;i++)
                {
                    bool link=i>=hz/2 && i<hz || i>=hz*3/2 && i<2*hz;
                    var drag=new Input {kind=i>=2*hz?"dot":link?"dropLink":"prCursorID-5",left=i<2*hz};
                    double before=model.motion.actions.link;
                    model.Step(drag,s,i*1000*dt,dt,1);
                    double progress=model.motion.actions.link;
                    Check(Math.Abs(before-progress)<.36 && (i>=2*hz || model.kind=="prCursorID-5"),"continuous link morph");
                    if(i==hz*3/4 || i==hz*5/4 || i==2*hz)
                        Check(Math.Abs(progress-(i==hz*5/4?0:1))<.04,"copy / shortcut / release");
                    if(i==2*hz)Check(model.motion.b.value.reaction>.8,"shortcut keeps its shape through release");
                }
                Check(model.kind=="dot" && model.motion.b.value.reaction==0,"drag returns to the dot");
            }
        }

        static void ClipboardReturn()
        {
            var s=new Settings();
            foreach(int hz in new[]{60,144,240})
            {
                var cue=new SystemMotion();
                double dt=1.0/hz;
                for(int i=0;i<2*hz;i++)
                {
                    double ms=i*dt*1000;
                    var action=i==0 || i==hz*42/100 ? SystemCue.Clipboard : SystemCue.None;
                    var previous=cue;
                    cue.Step(new Input{systemCue=action},s,ms,dt);
                    if(ms<315)Check(cue.follow==cue.tail,"clipboard opens symmetrically");
                    if(i==hz*14/100)Check(cue.lead>1.12,"clipboard opens with a rebound");
                    if(i==(int)(hz*.36))Check(cue.follow<.88 && cue.lead>.94 && cue.tail>.94,"left bead returns first");
                    if(i==(int)(hz*.40))Check(cue.follow<.45 && cue.lead<.88 && cue.tail>.94,"center precedes right bead");
                    if(i==hz*42/100)Check(cue.active && Math.Abs(cue.tail-previous.tail)<.28,"repeat catches the last bead");
                    if(i==hz*68/100)Check(cue.follow>.93 && cue.lead>.93 && cue.tail>.93,"repeat reopens the fan");
                }
                Check(!cue.active && cue.tail==0,"clipboard fully retracts");
            }
        }

        static void MiddleClickAndPlayback()
        {
            var s=new Settings {diskOn=false,shadowOn=false,size=8};
            var renderer=new Renderer();
            foreach(int hz in new[]{60,144,240})
            {
                double dt=1.0/hz;
                var model=new Interactions();
                model.Reset(new XY(),1,0);
                for(int i=0;i<=hz;i++)
                {
                    double now=i*dt*1000;
                    model.Step(new Input{kind="dot",taps=i==0?4:0},s,now,dt,1);
                    if(i==hz*15/100 || i==hz)
                    {
                        var frame=Tests.Raster(renderer,model.motion,s,now);
                        int center=(40*80+40)*4+3;
                        Check(i==hz ? frame[center]>240 && frame[center+12*4]<8 :
                            frame[center]<8 && frame[center+7*4]<8 && frame[center+12*4]>240,
                            "middle click opens a wide clear center and returns to the original dot");
                    }
                }
                var cue=new SystemMotion();
                for(int i=0;i<2*hz;i++)
                {
                    bool tap=i==0 || i==hz*37/100 || i==hz*54/100;
                    double before=cue.tail;
                    cue.Step(new Input{systemCue=tap?SystemCue.PlayPause:SystemCue.None},s,i*dt*1000,dt);
                    if(i>hz/4 && i<hz)Check(cue.lead>.9 && cue.follow>.9 &&
                        Math.Abs(cue.tail-before)<24*dt,"repeated play/pause keeps the icon visible");
                    if(i==hz/2)Check(cue.tail<.1,"second tap unfolds the bars");
                    if(i==hz*68/100)Check(cue.tail>1,"third tap reforms the triangle");
                }
                Check(!cue.active,"play/pause clears after the last tap");
            }
        }

        internal static void Run()
        {
            MiddleClickAndPlayback();
            SystemActions();
            ClipboardReturn();
            var state=new InputWindow.Signals();
            var f=new Input {kind="dot"};
            var layout=new Settings {capsOn=false};
            state.Sample(ref f,-1,0x409,0);
            state.Read(ref f,layout,0,IntPtr.Zero);
            Check(f.language==null && f.caps==0,"first sample");
            state.Sample(ref f,-1,0x809,32);
            state.Read(ref f,layout,32,IntPtr.Zero);
            Check(f.language==null,"same language on a different layout");
            state.Mouse(0x40);
            state.Pause();
            state.Read(ref f,layout,96,IntPtr.Zero);
            Check(f.navigation==0,"no stale click on return");
            state.Sample(ref f,-1,0,97);
            state.Sample(ref f,-1,0xffff,98);
            state.Read(ref f,layout,99,IntPtr.Zero);
            Check(f.language==null,"missing or unsupported layout");
            state.Sample(ref f,-1,0x419,100);
            state.Read(ref f,layout,100,IntPtr.Zero);
            Check(f.language=="RU","layout change");
            state.Presented();
            f=new Input {kind="text",chars=1,editing=true,shortcut="paste"};
            state.Sample(ref f,1,0x409,101);
            state.Read(ref f,layout,101,IntPtr.Zero);
            Check(f.language=="EN" && f.caps==1,"independent simultaneous changes");
            state.Presented();
            f=new Input {kind="text",chars=1,editing=true,shortcut="paste"};
            for (int i=0;i<480;i++) state.Sample(ref f,1,0x409,102);
            state.Read(ref f,layout,102,IntPtr.Zero);
            Check(f.language==null && f.caps==0 && f.chars==1 && f.editing && f.shortcut=="paste","holding and typing");
            state.Sample(ref f,-1,0x419,103);
            state.Read(ref f,layout,103,IntPtr.Zero);
            Check(f.language=="RU" && f.caps==-1,"switch back");
            state.Presented();
            f=new Input();
            for (int t=110;t<=1630;t+=32)
            {
                state.Read(ref f,layout,t,IntPtr.Zero);
                state.Pause();
            }
            state.Sample(ref f,0,0x409,1640);
            state.Read(ref f,layout,1640,IntPtr.Zero);
            Check(f.language==null,"no delivery while hidden");
            state.Pause();
            f=new Input {kind="typing",left=true,wheel=120};
            state.Read(ref f,layout,1660,IntPtr.Zero);
            Check(f.language=="EN" && f.left && f.wheel==120,"switch after a long Win+Space overlay");
            f=new Input {kind="aePen"};
            state.Read(ref f,layout,1680,IntPtr.Zero);
            Check(f.language=="EN","retry after an obscured frame");
            state.Presented();
            state.Read(ref f,layout,1690,IntPtr.Zero);
            Check(f.language==null,"deliver once");
            state.Sample(ref f,0,0x419,1691);
            state.Read(ref f,layout,2510,IntPtr.Zero);
            Check(f.language==null,"ignore old hidden changes");
            state.Sample(ref f,0,0x409,2511);
            state.Read(ref f,layout,2512,IntPtr.Zero,true);
            state.Read(ref f,layout,2513,IntPtr.Zero);
            state.Sample(ref f,0,0x419,2513);
            state.Read(ref f,layout,2514,IntPtr.Zero);
            Check(f.language==null,"no replay after pausing");
            f=new Input();
            state.Sample(ref f,0,0x409,2515);
            state.Read(ref f,layout,2516,IntPtr.Zero,localPointer:true);
            Check(f.language=="EN","send to the local Studio pointer without a native frame");
            state.Read(ref f,layout,2517,IntPtr.Zero,localPointer:true);
            Check(f.language==null,"no repeat on the web pointer");
            f.kind="text";
            state.Read(ref f,layout,2518,IntPtr.Zero);
            Check(f.language==null,"leaving Studio must not replay a delivered change");
            state=new InputWindow.Signals();

            var settings=new Settings {languageOn=false,capsOn=false};
            f=new Input {taps=1,wheel=120};
            state.Mouse(0x40);
            state.Mouse(0x80);
            state.Read(ref f,settings,200,IntPtr.Zero);
            Check(f.navigation==-1 && f.taps==1 && f.wheel==120,"short back press alongside left click and wheel");
            state.Mouse(0x100);
            state.Read(ref f,settings,201,IntPtr.Zero);
            Check(f.navigation==1,"forward between keyboard samples");
            state.Mouse(0x400);
            state.Read(ref f,settings,202,IntPtr.Zero);
            Check(f.navigation==0,"no side button repeat while scrolling");
            settings.navigationOn=false;
            f=new Input();
            state.Mouse(0x40);
            state.Read(ref f,settings,203,IntPtr.Zero);
            Check(f.cancelTyping && f.navigation==0,"hidden navigation still ends a typing session");
            settings.navigationOn=true;
            f=new Input();
            state.Read(ref f,settings,204,IntPtr.Zero);
            state.Sample(ref f,1,0x419,204);
            f.kind="dot";
            state.Read(ref f,layout,205,IntPtr.Zero);
            Check(f.navigation==0 && f.language==null && f.caps==0,"no stale events after re-enable");
            state.Pause();
            state.Read(ref f,new Settings {capsOn=false},2200,IntPtr.Zero);
            state.Sample(ref f,-1,0x409,2200);
            state.Read(ref f,layout,2201,IntPtr.Zero);
            Check(f.language==null && f.caps==0,"silent baseline after a long pause");
        }
    }
}
