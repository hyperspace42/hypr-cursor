using System;
using System.Runtime.InteropServices;

namespace Hypr
{
    internal static class InteractionTests
    {
        [DllImport("user32.dll", EntryPoint = "LoadCursorW", ExactSpelling = true)]
        static extern IntPtr LoadCursor(IntPtr module, IntPtr resource);

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Interactions: " + detail);
        }

        static void CheckPointers()
        {
            var pointers = new Pointers();
            var info = new Pointers.Info { size = Marshal.SizeOf(typeof(Pointers.Info)), flags = 1 };
            var fallback=new Settings{coveredDot=true};
            IntPtr panel=(IntPtr)1;
            double angle;
            Action<int, string, double> verify = (id, kind, expected) =>
            {
                info.cursor = LoadCursor(IntPtr.Zero, (IntPtr)id);
                Check(info.cursor != IntPtr.Zero, "LoadCursor " + id);
                Check(pointers.Identify(info, out angle) == kind && Math.Abs(angle - expected) < 1e-8, "cursor " + id);
                Check(pointers.IsCross(info)==(id==32515),"stock selection cursor "+id);
                Check(pointers.MenuRole(info.cursor)==(kind=="dot" || kind=="link" || kind=="text" ? id : 0),"shell role "+id);
                Check(pointers.CoveredRole(info,fallback,panel)==(id==32512?id:0),"only a covered stock arrow "+id);
            };
            Check(SystemPolicy.SnippingHost("snippingtool.exe") && SystemPolicy.SnippingHost("ScreenClippingHost.exe") &&
                !SystemPolicy.SnippingHost("Editor.exe"),"limit selection to Windows capture hosts");
            verify(32512, "dot", 0); verify(32513, "text", 0);
            verify(32649, "link", 0); verify(32646, "move", 0);
            verify(32644, "resize", 0); verify(32645, "resize", Math.PI / 2);
            verify(32642, "resize", Math.PI / 4); verify(32643, "resize", -Math.PI / 4);
            verify(32514, "busy", 0); verify(32650, "working", 0);
            foreach (int id in new[] { 32515, 32516, 32648, 32651 }) verify(id, null, 0);
            foreach (IntPtr unknown in new[] { IntPtr.Zero, new IntPtr(-1234567) })
            {
                info.cursor = unknown;
                Check(pointers.Identify(info, out angle) == null, "custom or missing handle");
                Check(pointers.CoveredRole(info,fallback,panel)==0,"keep private cursors when covered");
            }
            info.cursor = LoadCursor(IntPtr.Zero, (IntPtr)32512);
            Check(pointers.CoveredRole(info,new Settings(),panel)==0 && pointers.CoveredRole(info,fallback,IntPtr.Zero)==0 &&
                pointers.CoveredRole(info,fallback.Toggle(),panel)==0,"fallback requires opt-in, an enabled pointer and a covering window");
            foreach (int flags in new[] { 0, 2, 3 })
            {
                info.flags = flags;
                Check(pointers.Identify(info, out angle) == null, "hidden/suppressed flags " + flags);
                Check(pointers.CoveredRole(info,fallback,panel)==0,"leave hidden and touch-suppressed cursors alone");
            }
        }

        internal static void CheckTyping(InputWindow keyboard)
        {
            foreach (string start in new[]{"text","dot","aeTextEdit","prTextEdit","aeVerticalText","prVerticalText",
                "aeHorizontalText","prHorizontalText","aeVerticalTextBox","prVerticalTextBox"})
            foreach (int style in new[]{0,1,2})
            {
                var history=new PointerHistory();
                var model=new Interactions();
                var settings=new Settings { typingChoice=style, typingThreshold=3, typingDelay=900 };
                var info=new Pointers.Info { point=new XY(40,70), flags=1 };
                IntPtr window=(IntPtr)1, focus=(IntPtr)2;
                model.Reset(info.point,1,0);
                int key=0;
                Func<int,bool> down=vk=>vk==key;
                double height=0;
                for (int ms=0;ms<3200;ms+=4)
                {
                    // Windows hides the pointer during the first keystroke. A held key counts once.
                    bool hidden=ms>=1000 && ms<2900;
                    info.flags=hidden?0:1;
                    if (ms==1172 || ms==1700) info.point.x+=180;
                    bool typing=model.IsTyping(settings,ms);
                    string kind=history.Candidate(hidden?null:start,info,window,focus,ms,typing);
                    Check(kind==start,"base shape during typing");
                    int old=key;
                    key=ms>=1000 && ms<1080?65:ms>=1180 && ms<1252?65:ms>=1400 && ms<1472?66:0;
                    var f=new Input {kind=kind,p=info.point,activity=old!=key};
                    keyboard.ReadKeys(ref f,ms,down,typing);
                    Check(history.Accept(f,hidden,window,focus,ms,typing),"hidden pointer during typing");
                    model.Step(f,settings,ms,.004,1);
                    Check(model.kind==(ms>=1400 && ms<2300?"typing":start),"typing threshold or timeout "+ms);
                    if (ms==996) height=model.motion.b.value.bar;
                    if (ms>=1000 && ms<1400) Check(Math.Abs(model.motion.b.value.bar-height)<.02,"caret restarted");
                    if (ms==1820) Check(model.motion.b.value.typing>.9 && model.motion.b.typing==style,"typing animation");
                    if(Motion.AdobeText(start) && ms>=1000)
                    {
                        var pose=model.motion.b.value;
                        Check(model.motion.b.fold==0 && pose.reaction+pose.typing>.97,"Adobe typing lost the caret");
                    }
                }
                info.flags=1; info.cursor=(IntPtr)123;
                Check(history.Candidate(null,info,window,focus,3200)==null,"visible custom pointer during typing");
                info.flags=0; info.cursor=IntPtr.Zero;
                Check(!history.Accept(new Input {kind=start,p=info.point},true,window,focus,3300),"unrelated hidden cursor");
                info.point.x++;
                Check(history.Candidate(null,info,window,focus,3304)==null,"hidden pointer after timeout");
            }
            var shortcut=new Input {kind="text",activity=true};
            keyboard.ReadKeys(ref shortcut,3460,vk=>vk==17 || vk==16 || vk==67);
            Check(shortcut.shortcut==null,"Ctrl+Shift+C is not copy");
            keyboard.ReadKeys(ref shortcut,3470,vk=>vk==17 || vk==67);
            Check(shortcut.shortcut==null,"releasing Shift during pre-compose is not copy");
            keyboard.ReadKeys(ref shortcut,3480,vk=>vk==17);
            keyboard.ReadKeys(ref shortcut,3500,vk=>vk==17 || vk==67);
            Check(shortcut.shortcut=="copy" && shortcut.chars==0,"copy is not typing");
            shortcut.shortcut=null;
            keyboard.ReadKeys(ref shortcut,3520,vk=>vk==67);
            Check(shortcut.shortcut==null && shortcut.chars==0,"Ctrl release is not typing");
            keyboard.ReadKeys(ref shortcut,3550,vk=>vk==17 || vk==86);
            Check(shortcut.shortcut=="paste" && shortcut.chars==0,"paste is not typing");
            foreach(int modifier in new[]{17,18,91,92})
            {
                var chord=new Input {kind="text",activity=true};
                keyboard.ReadKeys(ref chord,3600,key=>key==modifier || key==90,true);
                Check(chord.undo==(modifier==17),"only Ctrl+Z triggers undo");
                keyboard.ReadKeys(ref chord,3610,key=>key==modifier || key==90,true);
                Check(!chord.undo,"held undo key");
                keyboard.ReadKeys(ref chord,3620,key=>key==90,true);
                Check(chord.chars==0,"modifier released before Z "+modifier);
                keyboard.ReadKeys(ref chord,3640,key=>false,true);
                keyboard.ReadKeys(ref chord,3660,key=>key==90,true);
                Check(chord.chars==1,"new letter after shortcut");
                keyboard.ReadKeys(ref chord,3680,key=>false,true);
            }
            var redo=new Input {kind="dot",activity=true};
            keyboard.ReadKeys(ref redo,3690,key=>key==17||key==90||key==16);
            Check(!redo.undo && redo.gesture==EditGesture.Redo && redo.chars==0,"Ctrl+Shift+Z is redo");
            keyboard.ReadKeys(ref redo,3691,key=>key==17||key==90);
            Check(redo.gesture==EditGesture.None,"releasing Shift must not trigger undo");
            keyboard.ReadKeys(ref redo,3695,key=>false);
            foreach(int modifier in new[]{16,18,91,92})
            {
                var save=new Input{kind="dot",activity=true};
                keyboard.ReadKeys(ref save,3695,key=>key==17||key==83||key==modifier);
                Check(save.gesture==EditGesture.None,"modified Ctrl+S or screenshot");
                keyboard.ReadKeys(ref save,3696,key=>key==17||key==83);
                Check(save.gesture==EditGesture.None,"modifier released before S");
                keyboard.ReadKeys(ref save,3697,key=>false);
                keyboard.ReadKeys(ref save,3698,key=>key==17||key==83);
                Check(save.gesture==EditGesture.Save && save.chars==0,"Ctrl+S");
                keyboard.ReadKeys(ref save,3699,key=>key==17||key==83);
                Check(save.gesture==EditGesture.None,"held Ctrl+S");
                keyboard.ReadKeys(ref save,3700,key=>false);
            }
            foreach(int vk in new[]{88,89,90})
            {
                var f=new Input {kind="dot",activity=true};
                keyboard.ReadKeys(ref f,3696,key=>key==17||key==vk);
                Check(f.chars==0 && f.gesture==(vk==88?EditGesture.None:vk==89?EditGesture.Redo:EditGesture.Undo)
                    && f.shortcut==(vk==88?"cut":null),
                    "edit gesture key "+vk);
                f.shortcut=null;
                keyboard.ReadKeys(ref f,3697,key=>key==17||key==vk);
                Check(f.gesture==EditGesture.None && f.shortcut==null,"do not repeat held edit gesture");
                keyboard.ReadKeys(ref f,3698,key=>false);
                keyboard.ReadKeys(ref f,3699,key=>key==18||key==17||key==vk);
                Check(f.gesture==EditGesture.None && f.shortcut==null,"ignore AltGr edit gesture");
                keyboard.ReadKeys(ref f,3700,key=>false);
            }
            var historyFocus=new PointerHistory();
            historyFocus.Accept(new Input{kind="text"},false,(IntPtr)1,(IntPtr)1,3700);
            Check(!historyFocus.ChangedFocus((IntPtr)1) && historyFocus.ChangedFocus((IntPtr)2),"active window change");
            foreach(int vk in new[]{9,27})
            {
                var exit=new Input {kind="text",activity=true};
                keyboard.ReadKeys(ref exit,3720,key=>key==vk,true);
                Check(exit.cancelTyping && exit.chars==0,"exit typing "+vk);
            }
        }

        static void CheckEditingInput(InputWindow keyboard)
        {
            var renderer=new Renderer();
            foreach(int modifier in new[]{16,17,18,91,92})
            {
                var chord=new Input{kind="dot"};
                keyboard.ReadKeys(ref chord,0,key=>key==13 || key==modifier);
                Check(!chord.enterTap,"modified Enter");
                keyboard.ReadKeys(ref chord,1,key=>key==13);
                Check(!chord.enterTap,"modifier release restarts Enter");
                keyboard.ReadKeys(ref chord,2,key=>false);
            }
            foreach(int vk in new[]{8,46,13})
            foreach(string shape in new[]{"dot","link","typing","text"})
            {
                var s=new Settings{reduced=true,diskOn=false};
                var model=new Interactions();
                string kind=shape=="typing"?"dot":shape;
                model.Reset(new XY(),1,0);
                model.Step(new Input{kind=kind,chars=shape=="typing"?s.typingThreshold:0},s,0,.01,1);
                s.reduced=false;
                // Sample the same phase of the typing animation on press, hold and release.
                var basis=Tests.Raster(renderer,model.motion,s);
                for(int ms=10;ms<=700;ms+=10)
                {
                    bool held=ms<=600;
                    var edit=new Input{kind=kind,activity=true};
                    keyboard.ReadKeys(ref edit,ms,key=>held && key==vk,model.IsTyping(s,ms));
                    model.Step(edit,s,ms,.01,1);
                    Check(edit.editing==held && edit.enter==(held && vk==13) && edit.chars==0 &&
                        edit.shortcut==null && model.kind==shape,"editing preserves "+shape);
                    if(ms==50 || ms==550 || ms==650)
                    {
                        var frame=Tests.Raster(renderer,model.motion,s);
                        bool changed=!System.Linq.Enumerable.SequenceEqual(frame,basis);
                        Check(changed==(vk==13 && ms==50),"Enter once per press, other editing keys stay still on "+shape);
                    }
                }
            }
        }

        static void CheckEnterMotion()
        {
            foreach(int hz in new[]{60,144,240})
            foreach(int style in new[]{0,1,2})
            {
                var s=new Settings{typingChoice=style,diskOn=false,typingDelay=1200};
                var model=new Interactions();
                model.Reset(new XY(),1,0);
                double dt=1.0/hz,high=0,low=0;
                for(int i=0;i<2*hz;i++)
                {
                    bool tap=i==hz;
                    var f=new Input{kind="text",chars=i==0?4:0,enterTap=tap,enter=tap,editing=tap};
                    model.Step(f,s,i*dt*1000,dt,1);
                    if(i>=hz)
                    {
                        double pulse=model.motion.springValues.enter;
                        high=Math.Max(high,pulse);low=Math.Min(low,pulse);
                        Check(model.kind=="typing" && model.motion.springValues.press==0,"Enter preserves the typing beat");
                        if(i==hz+Math.Round(hz*.05))
                        {
                            var pixels=Tests.Raster(new Renderer(),model.motion,s,1000);
                            model.motion.springValues.enter=0;
                            var baseline=Tests.Raster(new Renderer(),model.motion,s,1000);
                            model.motion.springValues.enter=pulse;
                            int left=0,right=0;
                            for(int x=0;x<80;x++)for(int y=0;y<80;y++)
                            {
                                int a=(80*y+x)*4+3;
                                int delta=pixels[a]-baseline[a];
                                if(x<40)left+=delta*(x-40);else right+=delta*(x-40);
                            }
                            Check(left>0 && right<0,"both outer beads jump inward");
                        }
                    }
                }
                Check(high>.8 && low<-.1 && model.motion.springValues.enter==0,"Enter rebounds and settles");
                s.reduced=true;
                model.Step(new Input{kind="dot",enterTap=true},s,2000,dt,1);
                Check(model.motion.springValues.enter==0,"reduced motion suppresses Enter");
            }
        }

        static void CheckScrubReversal(InputWindow keyboard)
        {
            IntPtr root=(IntPtr)41;
            foreach(int hz in new[]{60,144,240})
            foreach(int mode in new[]{0,1,-1})
            foreach(bool pinned in new[]{false,true})
            {
                var s=new Settings{diskOn=false};
                var model=new Interactions();
                double now=0,dt=1.0/hz;
                int x=0;
                model.Reset(new XY(),1,now);
                Action<string,bool,int> step=(kind,down,dx)=>{
                    if(!pinned)x+=dx;
                    keyboard.MouseMotion(0,dx);
                    var f=new Input{kind=kind,left=down,numericMode=mode,p=new XY(x,0)};
                    keyboard.TrackNumber(ref f,root,root);
                    model.Step(f,s,now+=dt*1000,dt,1);
                };
                step("aeHandPointSlider",false,0);
                step("aeHandPointSlider",true,0);
                for(int i=0;i<hz/2;i++)step("aeResizeHorizontal",true,-2);
                for(int i=0;i<hz;i++)step("aeResizeHorizontal",true,0);
                Check(Math.Abs(model.motion.scrub)<.01,"numeric pause");
                step("dot",true,0);
                if(pinned)model.Reset(new XY(),1,now);
                foreach(int direction in new[]{1,-1})
                {
                    for(int i=0;i<hz/2;i++)step("aeResizeHorizontal",true,direction);
                    var pixels=Tests.Raster(new Renderer(),model.motion,s,now);
                    int balance=0;
                    for(int i=3;i<pixels.Length;i+=4)balance+=(i/4%80<40?-1:1)*pixels[i];
                    Check(direction*model.motion.scrub>.55 && balance*direction>0 &&
                        (mode!=1 || model.motion.toolDrag.stride>.95),"numeric reversal "+mode+" at "+hz+" pinned="+pinned);
                    Check(model.motion.point.x==x,"raw movement cannot move the hotspot");
                }
                step("dot",false,0);
                for(int i=0;i<hz/2;i++)step("aeResizeHorizontal",true,2);
                Check(Math.Abs(model.motion.scrub)<.01,"unrelated horizontal resize acquired number motion");
            }
            var input=new Input{kind="aeHandPointSlider",left=true};
            keyboard.TrackNumber(ref input,root,root);
            keyboard.MouseMotion(1,500);
            input.kind="aeResizeHorizontal";
            keyboard.TrackNumber(ref input,root,root);
            Check(input.numberDelta==0,"ignore absolute tablet samples");
            input.numberDelta=null;
            keyboard.TrackNumber(ref input,root,(IntPtr)42);
            keyboard.TrackNumber(ref input,root,root);
            Check(!input.numberDelta.HasValue,"focus change cancels numeric drag");
        }

        internal static void CheckEditingAndWheel(InputWindow keyboard)
        {
            var settings=new Settings();
            using(var slider=new System.Windows.Forms.TrackBar {Orientation=System.Windows.Forms.Orientation.Vertical})
            {
                var track=new Input {kind="dot"};
                keyboard.Refine(ref track,slider.Handle);
                Check(track.kind=="slider" && track.angle==Math.PI/2,"vertical Windows trackbar");
            }
            CheckEditingInput(keyboard);
            CheckEnterMotion();
            CheckScrubReversal(keyboard);
            keyboard.Clear();
            var combined=new Input {kind="dot",left=true};
            keyboard.ReadKeys(ref combined,4090,k=>k==27);
            Check(combined.escape,"cancel held gesture");
            keyboard.Wheel(120,false,false,false,false);
            keyboard.Wheel(120,true,false,false,false);
            keyboard.ReadPointer(ref combined);
            keyboard.Read(ref combined,settings,4100,IntPtr.Zero,IntPtr.Zero);
            Check(combined.horizontal && combined.wheel==120,"batched change of wheel axis");
            settings.systemZoomOn=false;
            foreach(bool ctrl in new[]{false,true})
            {
                var message=new Input{kind="dot"};
                keyboard.Wheel(30,false,false,ctrl,false);
                keyboard.ReadPointer(ref message);
                keyboard.Read(ref message,settings,4110,IntPtr.Zero,IntPtr.Zero,exe:"FAgram.exe");
                Check(message.wheel==-30 && message.fastScroll==ctrl && message.zoom==null,
                    "Telegram keeps fractional wheel input with system zoom disabled");
            }
            settings.systemZoomOn=true;
            keyboard.Clear();
            var f=new Input{kind="dot",wheel=-120};
            InputWindow.WheelAxis(ref f,"pr",false,false,false);
            Check(!f.horizontal && f.wheel==-120,"Premiere export and ordinary panels");
            InputWindow.WheelAxis(ref f,"pr",false,false,false,true);
            Check(f.horizontal && f.wheel==-120,"Premiere timeline wheel");
            InputWindow.WheelAxis(ref f,"pr",false,false,false);
            Check(f.horizontal,"native horizontal wheel in Premiere panels");
            InputWindow.WheelAxis(ref f,"pr",true,false,false,true);
            Check(!f.horizontal && f.wheel==-120,"Premiere Ctrl+wheel");
            InputWindow.WheelAxis(ref f,null,false,false,false);
            Check(!f.horizontal && f.wheel==-120,"ordinary wheel");
            InputWindow.WheelAxis(ref f,null,true,false,false);
            Check(f.wheel==0,"Ctrl+wheel zoom outside Premiere");
            foreach(int delta in new[]{-120,120})
            {
                var ae=new Input {kind="dot",wheel=delta};
                var lens=new Input {kind="aeLensIn",wheel=delta};
                InputWindow.WheelAxis(ref lens,"ae",false,false,false);
                Check(lens.zoom==(delta<0?"aeZoomIn":"aeZoomOut"),"wheel on a manually mapped magnifier");
                InputWindow.WheelAxis(ref ae,"ae",false,true,false,true);
                Check(ae.zoom==(delta<0?"aeZoomIn":"aeZoomOut") && ae.wheel==delta,"AE Alt+wheel timeline zoom");
                ae.zoom=null;
                InputWindow.WheelAxis(ref ae,"ae",false,true,false,false);
                Check(ae.zoom==null && !ae.horizontal,"AE Alt+wheel outside timeline");
                InputWindow.WheelAxis(ref ae,"ae",false,false,false,true);
                Check(ae.zoom==null && !ae.horizontal,"regular AE timeline wheel");
                InputWindow.WheelAxis(ref ae,"ae",false,true,true,true);
                Check(ae.zoom==null,"AE composition wins over a stale timeline hint");
                ae.horizontal=true;
                InputWindow.WheelAxis(ref ae,"ae",false,true,false,true);
                Check(ae.zoom==null && ae.horizontal,"preserve horizontal AE scroll");
            }
            foreach (string app in new[]{"ae","pr"})
            foreach (int wheel in new[]{-120,120})
            {
                var zoom=new Input {kind="dot",wheel=wheel};
                InputWindow.WheelAxis(ref zoom,app,false,app=="pr",app=="ae");
                Check(zoom.zoom==app+(wheel<0?"ZoomIn":"ZoomOut"),"zoom direction");
                var m=new Interactions();
                m.Reset(zoom.p,1,0);
                m.Step(zoom,new Settings(),1,.004,1);
                Check(m.kind==zoom.zoom && m.sx==0 && m.sy==0,"zoom replaces wheel");
                zoom.zoom=null;
                InputWindow.WheelAxis(ref zoom,app,false,false,false);
                Check(zoom.zoom==null && !zoom.horizontal,"wheel outside viewer and timeline");
            }
        }
        static void CheckClipFader()
        {
            var history=new PointerHistory();
            var shell=new ShellCursors(AdobeCatalog.Capture);
            var root=(IntPtr)9;
            var info=new Pointers.Info {flags=1};
            string kind=history.Candidate("prResizeVertical",info,root,root,0);
            Check(history.Accept(new Input {kind=kind,left=true,taps=1},false,root,root,0),"clip fader press");
            info.flags=0;
            kind=null;
            shell.Allow(new Settings(),info,(IntPtr)8,root,true,ref kind,200,"pr");
            Check(!shell.MissingPointer && history.Candidate(kind,info,root,root,200)==null,
                "honor Premiere's hidden clip fader");
        }
        static void CheckAdobeRest()
        {
            CheckClipFader();
            var history=new PointerHistory();
            var panel=(IntPtr)8;
            var p=new XY(200,100);
            var hand=new Input{kind="aeHand",p=p};
            foreach(int delay in new[]{0,1,3})
            {
                history.Clear();
                for(int pan=0;pan<3;pan++)
                {
                    int time=pan*200;
                    for(int i=0;i<4+delay;i++)
                    {
                        hand.middle=i<4;
                        if(i==4 && pan!=0)hand.p=p=new XY(p.x+1,p.y);
                        history.ResolveTool("aeHand",false,panel,p,time+=8,quiet:false);
                        history.Accept(hand,false,panel,panel,time);
                    }
                    Check(history.ResolveTool("dot",true,panel,p,time+8)=="dot","temporary AE hand survived release");
                    history.Accept(new Input{kind="dot",p=p},false,panel,panel,time+8);
                    Check(history.ResolveTool("dot",true,panel,p,time+120)=="dot","AE pan returned while still");
                }
            }
            history.Clear();
            foreach(string k in new[]{"aeCamera","aeTextEdit","aeHand","aeHandPointSlider","aePen","aeTrim",
                "prRazor","prIn","prOut","prRollingTrim","prExtract","prHandPointSlider","prSlip","prHand"})
            {
                history.Clear();
                history.ResolveTool(k,false,panel,p,0);
                foreach(int ms in new[]{45,125,454,5000,30000})
                    Check(history.ResolveTool("dot",true,panel,p,ms)==k,"stationary arrow erased "+k);
                p.x++;
                Check(history.ResolveTool("dot",true,panel,p,30001)=="dot","stuck after leaving "+k);
                history.ResolveTool(k,false,panel,p,31000);
                Check(history.ResolveTool("dot",false,panel,p,31001)=="dot","explicit selection after "+k);
                history.ResolveTool(k,false,panel,p,32000);
                Check(history.ResolveTool("dot",true,panel,p,33000,quiet:false)=="dot" &&
                    history.ResolveTool("dot",true,panel,p,33001)=="dot","input interrupted "+k);
                history.ResolveTool(k,false,panel,p,34000);
                Check(history.ResolveTool("dot",true,(IntPtr)9,p,34001)=="dot","panel exit "+k);
            }
            foreach(string k in new[]{"prCursorID-5","aeLayerMove","prFistNo","prUIFInsert","prNo"})
            {
                history.ResolveTool(k,false,panel,p,0);
                Check(history.ResolveTool("dot",true,panel,p,500)=="dot","stale drop "+k);
            }
            foreach(string app in new[]{"ae","pr"})
            {
                string slider=app+"HandPointSlider",drag=app+"ResizeHorizontal";
                history.Clear();
                // CEP trace: the horizontal handle disappears 107 ms into a press, then stays missing during capture.
                Check(history.ResolveTool(slider,false,panel,p,57300,cepHandle:true)==slider &&
                    history.ResolveTool(slider,false,panel,p,57877,true,cepHandle:true)==slider &&
                    history.ResolveTool("dot",true,panel,p,57984,true)==slider,"CEP number pressed");
                p.x+=4;
                Check(history.ResolveTool("dot",true,panel,p,58000,true,quiet:false)==drag,"CEP captured drag");
                p.x-=4;
                Check(history.ResolveTool("dot",true,panel,p,59780,true)==drag &&
                    history.ResolveTool(slider,false,panel,p,59788,cepHandle:true)==slider &&
                    history.ResolveTool("dot",true,panel,p,59820)==slider &&
                    history.ResolveTool("dot",true,panel,p,65000)==slider,"CEP release and idle");
                Check(history.ResolveTool("dot",true,panel,p,65100,true)==slider &&
                    history.ResolveTool("text",false,panel,p,65200)=="text","CEP click opens editor");
                history.ResolveTool(slider,false,panel,p,66000,cepHandle:true);
                Check(history.ResolveTool("resize",false,panel,p,66005)=="resize","real column divider");
            }
        }

        static void CheckAfterEffects()
        {
            var history=new PointerHistory();
            IntPtr panel=(IntPtr)1;
            var p=new XY(100,50);
            Func<string,double,string> read=(k,t)=>history.ResolveTool(k,k=="dot",panel,p,t);
            history.PlaybackKey(10);
            Check(read("aeHand",10)=="dot" && read("aeHand",71)=="dot" && read("aeHand",110)=="aeHand",
                "Space playback ignores the transient hand and its release");
            read("aePen",120);
            history.PlaybackKey(130);
            Check(read("aeHand",140)=="aePen" && history.ResolveTool("aeHand",false,panel,p,150,true)=="aeHand",
                "Space preserves the previous tool until the user actually pans");
            Check(read("prHand",160)=="prHand","Space filter is limited to AE");
            history.Clear();
            Check(history.ResolveTool("aeCamera",false,panel,p,10,false,true)=="dot" &&
                history.ResolveTool("aeOrbit",false,panel,p,140,true,true)=="dot" &&
                read("aeCamera",156)=="dot" && read("aeCamera",250)=="aeCamera" &&
                read("aeOrbit",252)=="aeOrbit","suppress temporary Ctrl+Alt cameras only");
            history.Clear();
            const string number="aeHandPointSlider";
            Func<double,bool,string> handle=(t,held)=>history.ResolveTool("aeResizeHorizontal",false,panel,p,t,held,timelineHandle:true);
            Check(handle(0,false)=="aeTrim" && read("dot",107)=="aeTrim" && handle(232,false)=="aeTrim" &&
                read("dot",5000)=="aeTrim" && handle(5100,true)=="aeTrim","AE edge survives stationary arrows");
            p.y+=10;
            Check(read("dot",5110)=="dot" && handle(5120,false)=="aeTrim" && read("aePen",5121)=="aePen",
                "leave the edge on movement or a real tool change");
            read(number,5130);
            Check(handle(5140,true)==number,"a number press precedes the shared horizontal handle");
            p.x+=10;
            Check(handle(5160,true)=="aeResizeHorizontal" && handle(5200,true)=="aeResizeHorizontal","preserve numeric scrub");
            history.Clear();
            read(number,300);
            Check(read("working",375)==number && read("aeTextEdit",386)==number &&
                read("dot",405)==number && read(number,415)==number,"uninterrupted number hover");
            Check(read("aeTextEdit",600)=="aeTextEdit","hover alone cannot arm a numeric editor");
            read(number,610);
            Check(read("aeResizeHorizontal",620)=="aeResizeHorizontal","immediate resize without a numeric press");
            Check(read("aeTrim",625)=="aeTrim" && history.ResolveTool("aeResizeHorizontal",false,panel,p,630,true)=="aeTrim"
                && read("aeResizeHorizontal",635)=="aeResizeHorizontal","keep the layer edge only through a held drag");
            read(number,700);
            Check(history.ResolveTool("aeResizeHorizontal",false,panel,p,715,true)==number &&
                history.ResolveTool("aeResizeHorizontal",false,panel,p,1620,true)==number &&
                read("dot",1637)=="text" && read("dot",2470)=="text","numeric click goes straight to the caret");
            p.x+=3;
            Check(read(number,2480)=="text","ignore the field's slider border");
            p.x+=10;
            Check(read("aeTextEdit",2640)=="text" && read("aeTextEdit",3170)=="text","numeric editor after a pause");
            p.x+=3;
            Check(read(number,3180)=="text","no slider flash on the way out");
            p.y+=20;
            Check(read("dot",3196)=="dot","leave the numeric editor on the first frame");
            read(number,3300);
            history.ResolveTool(number,false,panel,p,3305,true);
            Check(read("aeTextEdit",3344)=="text" &&
                history.ResolveTool("aeTextEdit",false,(IntPtr)2,p,3350)=="aeTextEdit","keep separate text creation tool");
            IntPtr host=(IntPtr)30, editor=(IntPtr)31;
            read(number,3400);
            history.Accept(new Input{kind=number,p=p,taps=1,left=true},false,host,host,3404);
            Check(read("aeResizeHorizontal",3450)=="text","numeric release before editor creation");
            Func<string,double,string> edit=(k,t)=>history.ResolveTool(k,k=="dot",editor,p,t,false,false,host);
            Check(edit("aeTextEdit",3511)=="text" && edit("dot",3667)=="text" &&
                edit("aeTextEdit",3824)=="text" && edit(null,3920)==null &&
                edit("aeTextEdit",3950)=="text","AE editor survives arrow and hidden samples");
            var sample=new Pointers.Info{point=p};
            history.Candidate("text",sample,host,host,3950);
            string retained=history.Candidate(edit(null,4105),sample,host,host,4105);
            Check(retained=="text" && history.Accept(new Input{kind=retained,p=p},true,host,host,4105),
                "keep the numeric caret through a 155 ms hidden signal");
            Check(read(number,4110)==number,"return from editor to the parent panel");
            history.ResolveTool(number,false,panel,p,4120,true);
            Check(read("dot",4140)=="text","reopen a numeric editor");
            history.Accept(new Input{kind="text",p=p,enter=true},false,host,host,4150);
            Check(read("dot",4160)=="dot" && !history.HasTool,"Enter clears the numeric editor at rest");
            read(number,4200);
            history.ResolveTool(number,false,panel,p,4204,true);
            Check(read(number,4260)=="text" && read(number,4565)==number,"unconfirmed editor on a slider expires");
            history.ResolveTool(number,false,panel,p,4600,true);
            Check(read("aeTextEdit",4650)=="text","numeric text on the original row");
            p.y+=20;
            Check(read("aeTextEdit",4660)=="aeTextEdit","separate text tool in the same window");
            history.Clear();
            read("aeHandPointSlider",401);
            history.ResolveTool("aeResizeHorizontal",false,panel,p,405,true);
            p.x+=10;
            Check(history.ResolveTool("aeResizeHorizontal",false,panel,p,414,true)=="aeResizeHorizontal" &&
                read(number,415)==number && read("dot",610)==number &&
                history.ResolveTool("dot",false,panel,p,620)=="dot","a real scrub keeps hover until selection without opening an editor");
            foreach(var k in new[]{"aeHandPointSlider","aeResizeHorizontal","aePen","aeHand"})
            {
                read(k,520);
                p.y+=20;
                Check(read("dot",535)=="dot" && read("dot",900)=="dot","leave a row and stop "+k);
                read(k,1000);
                p.y+=2;
                Check(read("dot",1016)==k && read("dot",1046)=="dot","expire a small move at rest "+k);
            }
            history.Clear();
            Check(read("aeSlip",0)=="aeSlip","AE slip on first frame");
            Check(read("dot",15)=="aeSlip" && read("dot",5297)=="aeSlip","AE stationary arrow");
            p.x+=2;
            Check(read("dot",5300)=="dot","release Pan Behind on movement after a stationary arrow");
            read("aeSlip",5400);
            p.y+=15;
            Check(read("dot",5415)=="dot","fast row exit cannot reset the tool origin");
            Check(read("aeSlip",5420)=="aeSlip" && read("dot",5435)=="aeSlip","AE slip refresh");
            Check(read("aeAnchor",5440)=="aeAnchor" && read("dot",7013)=="aeAnchor","AE tool change");
            Check(history.ResolveTool("dot",false,panel,p,7020)=="dot" && read("dot",7030)=="dot","AE explicit selection");
            read("aeSlip",7100);
            p.y+=10;
            Check(read("dot",7160)=="dot" && read("dot",7280)=="dot","AE leave tool");
            read("aeSlip",7300); panel=(IntPtr)2;
            Check(read("dot",7310)=="dot","AE different panel");
            read("aeSlip",7400);
            Check(read("text",7410)=="text" && read("dot",7420)=="dot","AE text");
            read("aeSlip",7500); history.Clear();
            Check(read("dot",7510)=="dot" && read("prSlip",7520)=="prSlip" && read("dot",7530)=="prSlip","AE reset and Premiere");
            read("prHandPointSlider",7540);
            Check(history.ResolveTool("prResizeHorizontal",false,panel,p,7550,true)=="prHandPointSlider" &&
                read("prTextEdit",7560)=="text","Premiere in-place numeric editor");
            read("prPick",7570);
            history.Accept(new Input{kind="prPick",p=p,taps=1,left=true},false,panel,panel,7571);
            Check(history.ResolveTool("dot",true,panel,p,7580,true)=="prPick","Premiere picker held on click");
            CheckAdobeRest();
            read("aePick",7600);
            history.Accept(new Input{kind="aePick",p=p,taps=1},false,panel,panel,7610);
            Check(read("dot",7630)=="aePick" && read("dot",7760)=="dot","return from a stationary pick");
            read("aePick",7770);
            history.Accept(new Input{kind="aePick",p=p,taps=1,left=true},false,panel,panel,7771);
            Check(history.ResolveTool("dot",true,panel,p,7990,true)=="aePick" &&
                history.ResolveTool(null,false,panel,p,9000,true)=="aePick" &&
                read("dot",9010)=="dot","keep sampling until the picker is released");
            var pick=new Motion();
            Check(pick.PickAge(0,true,true,false)==0 && pick.PickAge(120,false,true,false)==120 &&
                pick.PickAge(800,false,true,false)==195 && pick.PickAge(2200,false,false,false)==195 &&
                pick.PickAge(2445,false,false,false)==440,"hold filled picker and drain on release");
            Check(pick.PickAge(2500,true,false,false)==0 && pick.PickAge(2675,false,false,false)==175 &&
                pick.PickAge(2680,false,false,true)>440,"short picker tap and cancellation");
            read("aePen",7800);
            p.x+=3;
            Check(read("dot",7810)=="aePen" && read("dot",7844)=="aePen" && read("dot",7845)=="dot",
                "filter brief AE arrow gaps without holding a moving pointer for another 120 ms");
            foreach(string pen in new[]{"aePen","aePenAdd","prPen","prPenAdd"})
            {
                read(pen,8000);
                foreach(string k in new[]{"dot","move",null,"dot"})
                {
                    p.x+=120;
                    Check(history.ResolveTool(k,false,panel,p,8100+p.x,true)==pen,"pull a tangent through "+k);
                }
                Check(history.ResolveTool("dot",false,panel,p,8110+p.x)==pen,"pen release gap");
                Check(history.ResolveTool("aeHand",false,panel,p,8200+p.x,true)=="aeHand","pen tool change");
                read(pen,8300+p.x);
                Check(history.ResolveTool("dot",true,(IntPtr)3,p,8400+p.x,true)=="dot","pen leaves panel");
            }
        }
        static void CheckLayerDrag()
        {
            var model=new Interactions();
            var s=new Settings {sleepDelay=1};
            var f=new Input {kind="move",left=true,taps=1};
            model.Reset(f.p,1,0);
            model.Step(f,s,5,.005,1);
            f.taps=0;f.p.y=24;f.kind="aeLayerMove";
            for(int ms=10;ms<=1500;ms+=5)
            {
                model.Step(f,s,ms,.005,1);
                Check(model.kind==f.kind,"AE layer reorder takes priority while held");
            }
            Check(model.motion.b.value.reaction>.99,"stationary layer reorder remains visible");
            f.kind="dot";f.left=false;
            model.Step(f,s,1505,.005,1);
            Check(model.kind=="dot","release layer reorder");
        }

        static void CheckPremiereDrop()
        {
            var model=new Interactions();
            var options=new Settings();
            model.Reset(new XY(),1,0);
            bool held=false;
            Func<int,string,bool,string> sample=(ms,name,down)=>{
                string tool=name==null?"dot":AdobeTools.Kind("pr",name);
                var f=new Input {kind=tool=="prSelect"?"dot":tool,prResource=name,left=down,taps=down&&!held?1:0};
                model.Step(f,options,ms,.005,1);
                held=down;
                return model.kind;
            };
            const string plus="prCursorID-5";
            Check(sample(0,null,true)=="dot" && sample(47,"FistNo",true)=="forbidden" &&
                sample(202,"UIFOverlay",true)==plus,"Project audio enters the timeline");
            Check(sample(215,"FistNo",true)==plus && sample(246,"UIFOverlay",true)==plus &&
                sample(310,"FistNo",true)==plus && sample(403,"FistNo",true)==plus &&
                sample(404,"UIFOverlay",true)==plus,"track boundary flicker");
            Check(sample(420,"FistNo",true)==plus && sample(560,"FistNo",true)=="forbidden" &&
                sample(580,"UIFOverlay",true)==plus,"sustained invalid drop and re-entry");
            Check(sample(600,"UIFOverlay",false)=="dot" && sample(610,"FistNo",false)=="dot" &&
                sample(650,null,true)=="dot" && sample(680,"UIFOverlay",true)=="dot" &&
                sample(720,"UIFOverlay",true)=="dot","moving an existing clip stays a dot");
            Check(sample(760,"Fist",true)=="prFist" && sample(780,"Hand",true)=="prHand","regular grab and pan");
            Check(sample(810,null,false)=="dot" && sample(830,"FistNo",true)=="forbidden" &&
                sample(880,"FistAdd",true)==plus && sample(940,"FistAdd",false)=="dot" &&
                AdobeTools.Kind("pr","FistAdd")==plus,"subtitle import and release");
            Check(sample(1000,"MoveCrossArrow",false)=="prAudioFade" && sample(1200,"MoveCrossArrow",true)=="prAudioFade" &&
                sample(2980,"MoveCrossArrow",true)=="prAudioFade" && sample(2990,"MoveCrossArrow",false)=="prAudioFade" &&
                sample(3010,"TrimTail",false)=="prOut" && sample(3020,"SelectVerticalAdjust",false)=="prResizeVertical",
                "fade hover, drag, stationary hold and release to the clip edge and volume line");
        }

        static void CheckAudioFade()
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false,shadowOn=false,size=8};
            foreach(int hz in new[]{60,144,240})
            {
                var motion=new Motion();
                motion.Reset(0,0);
                for(int i=0;i<2*hz;i++)
                {
                    double t=i/(double)hz;
                    string kind=t<.45?"prAudioFade":t<.88?"prSingleTransitionStart":t<1.4?"prSingleTransitionEnd":"dot";
                    motion.Tick(s,kind,0,0,t>=.55 && t<1,0,0,0,t*1000,1.0/hz);
                    if(i%(hz/60)!=0)continue;
                    var pixels=Tests.Raster(renderer,motion,s,t*1000);
                    int reach=0,error=0;
                    for(int y=0;y<80;y++)
                    for(int x=0;x<40;x++)
                    {
                        int left=pixels[(y*80+x)*4+3],right=pixels[(y*80+79-x)*4+3];
                        error+=Math.Abs(left-right)+Math.Abs(left-pixels[(x*80+y)*4+3]);
                        if(left>128 || right>128)reach=Math.Max(reach,40-x);
                    }
                    Check(error<320 && reach<=17,"asymmetric or oversized audio fade");
                    if(t>.42 && t<.54 || t>1.22 && t<1.35)Check(reach>=12 && reach<=13,"fade corner size");
                    if(t>.78 && t<.98)Check(reach>=10 && reach<=11,"held fade should pull into a smaller circle");
                }
            }
        }

        static void CheckTimelineZoom()
        {
            var s=new Settings {duration=1100,sleepOn=false};
            foreach(string origin in new[]{"dot","prRazor","scrollY","move"})
            {
                var model=new Interactions();
                var f=new Input {kind=origin=="scrollY"?"dot":origin};
                model.Reset(f.p,1,0);
                var b=model.motion.b;
                double now=0;
                Action<int> run=frames=>{
                    for(int i=0;i<frames;i++)
                    {
                        model.Step(f,s,now+=5,.005,1);
                        f.wheel=f.taps=0;f.zoom=null;
                    }
                };
                run(250);
                if(origin=="move")
                {
                    double span=b.goal.cross;
                    f.left=true;f.taps=1;run(60);
                    Check(model.kind=="hold" && b.value.angle==0 && b.goal.cross>span,"centred move grip");
                    f.kind="prCursorID-5";run(1);
                    Check(model.kind==f.kind,"clip add replaces held drag");
                    f.kind="dot";run(1);
                    Check(model.kind=="dot","plain dot on clip movement");
                    continue;
                }
                if(origin=="scrollY"){f.wheel=120;run(46);}
                f.zoom="prZoomIn";f.wheel=-120;run(19);
                double progress=origin=="prRazor" ? b.mix : b.value.reaction;
                Check(b.effect=="prZoomIn" && progress>.37 && progress<.75,
                    "timeline zoom onset from "+origin);
                run(21);
                Check(b.value.reaction==1 && b.toolFrom==null,"timeline zoom ready from "+origin);
                run(20);
                Check(model.kind=="prZoomIn" && b.value.reaction==1,"hold zoom between slow wheel steps");
                f.zoom="prZoomIn";f.wheel=-120;run(6);
                Check(b.value.reaction==1 && model.motion.springValues.pressure>.3,"repeat zoom pulses in place");
                f.zoom="prZoomOut";f.wheel=120;run(27);
                Check(b.effect=="prZoomOut" && b.mix>.8 && b.value.reaction==1,"zoom reversal responds before the rebound");
                run(9);
                Check(b.effect=="prZoomOut" && b.toolFrom==null && b.value.reaction==1,"timeline reversal");
                run(48);
                double remaining=origin=="prRazor"?1-b.mix:b.value.reaction;
                Check(remaining>.1 && remaining<.6,"zoom closing in place "+origin);
                f.zoom="prZoomIn";f.wheel=-120;run(1);
                if(origin=="prRazor")Check(b.count>0 && b.mix<.01,"resume the partial tool transition");
                else Check(Math.Abs(b.value.reaction-remaining)<.04,"resume the partial zoom");
                run(106);
                Check(model.kind==f.kind && b.toolFrom==null && (f.kind=="dot"?b.value.reaction==0:b.effect==f.kind),
                    "timeline zoom return to "+f.kind);
                model.Reset(f.p,1,now);
                b=model.motion.b;
                f.kind="prZoomIn";run(33);
                Check(b.value.reaction==1,"selected zoom responds promptly");
                f.zoom="prZoomIn";f.wheel=-120;run(66);
                Check(b.effect=="prLensIn" && b.value.reaction==1,"selected lens restored after wheel zoom");
            }
        }

        static void CheckLensBridge()
        {
            var renderer=new Renderer();
            var settings=new Settings {diskOn=false,duration=560};
            foreach(int hz in new[]{60,144,240})
            foreach(string app in new[]{"ae","pr"})
            foreach(string sign in new[]{"In","Out"})
            foreach(string wheel in new[]{"In","Out"})
            {
                var model=new Interactions();
                model.Reset(new XY(),1,0);
                var f=new Input {kind=app+"Zoom"+sign};
                double dt=1.0/hz;
                bool leaving=false,returning=false;
                for(int frame=-hz;frame<hz;frame++)
                {
                    f.wheel=frame==0?(wheel=="In"?-120:120):0;
                    f.zoom=frame==0?app+"Zoom"+wheel:null;
                    double now=1000+frame*dt*1000;
                    model.Step(f,settings,now,dt,1);
                    var b=model.motion.b;
                    if(frame<0 || b.toolFrom==null || b.mix<.44 || b.mix>.56)continue;
                    var image=Tests.Raster(renderer,model.motion,settings,now);
                    // The lens rim must still wrap the central mark at the crossover.
                    int above=0,below=0;
                    for(int y=8;y<=18;y++)
                    {
                        above+=image[4*((39-y)*80+40)+3];
                        below+=image[4*((40+y)*80+40)+3];
                    }
                    Check(above>510 && below>510 && image[4*(40*80+40)+3]>200,"lost lens rim or hotspot");
                    if(b.effect==app+"Lens"+sign)returning=true;
                    if(b.effect==app+"Zoom"+wheel)leaving=true;
                }
                Check(leaving && returning && model.kind==app+"Lens"+sign,"incomplete wheel and lens handoff");
            }
        }

        static void CheckEffects()
        {
            var s=new Settings();
            var model=new Interactions();
            var f=new Input{kind="dot",p=new XY(0,0)};
            var m=model.motion;
            double now=0;
            model.Reset(f.p,1,now);
            Action<int> run=frames=>{
                for(int i=0;i<frames;i++)
                {
                    model.Step(f,s,now+=5,.005,1);
                    f.taps=0;
                }
            };
            f.taps=1; f.left=true;run(1);
            f.p.y+=3;run(12);
            Check(m.dragY==0 && m.dragX==0,"small click travel");
            f.p.y+=35;run(50);
            Check(m.springValues.pullX<-.1,"vertical drag tension");
            f.left=false;run(11);
            Check(m.springValues.pullX>.045 && m.springValues.pullX<.17,"soft drag release");
            run(200);
            Check(Math.Abs(m.springValues.pullX)<.001,"settled motion");
            s.longPressOn=false;
            foreach(string zoom in new[]{"aeZoomIn","aeZoomOut","prZoomIn","prZoomOut"})
            {
                f.kind=zoom;run(185);
                string lens=zoom.Replace("Zoom","Lens");
                Check(model.kind==lens && m.b.effect==lens,"persistent magnifier "+zoom);
                f.left=true;f.taps=1;run(50);
                Check(model.kind==lens && m.b.effect==lens,"magnifier held "+zoom);
                f.left=false; f.kind="dot";run(140);
                f.wheel=120;f.zoom=zoom;run(1);f.wheel=0;f.zoom=null;run(63);
                Check(m.b.effect==zoom,"wheel stays compact "+zoom);
                for(int i=1;i<=32;i++)
                {
                    run(1);
                    Check(Math.Abs(m.b.value.reaction-(1-i/32.0))<.001 && m.ringAt<0,
                        "reverse the zoom track without a separate wave "+zoom);
                }
                run(180);
            }
            s.reduced=true;f.kind="dot";f.taps=1;run(1);f.p.x-=80;run(10);
            Check(m.springValues.pullX==0,"reduced animation");
        }
        static void CheckCursorGaps()
        {
            var history=new PointerHistory();
            var info=new Pointers.Info{point=new XY(100,50),flags=1};
            IntPtr desktop=(IntPtr)1,tray=(IntPtr)2;
            string kind=history.Candidate("link",info,desktop,desktop,0);
            history.Accept(new Input{p=info.point,kind=kind},false,desktop,desktop,0);
            info.flags=0;
            Check(Engine.ShellFallback(info,true)=="dot" && Engine.ShellFallback(info,false)==null,"hidden taskbar");
            for (int ms=1;ms<=100;ms++)
            {
                info.point.x++;
                kind=history.Candidate(null,info,tray,tray,ms);
                if(ms<90)Check(kind=="dot","neutral cursor across a hidden window handoff");
                bool show=kind!=null && history.Accept(new Input{kind=kind,p=info.point,activity=true},true,tray,tray,ms);
                Check(show==(ms<90),"bounded shell gap "+ms);
            }
            history.Candidate("dot",info,tray,tray,110);
            info.flags=2;
            Check(Engine.ShellFallback(info,true)==null,"taskbar touch");
            Check(history.Candidate(null,info,tray,tray,111)==null,"touch during shell gap");
            info.flags=1; info.cursor=(IntPtr)123;
            Check(Engine.ShellFallback(info,true)==null,"custom on taskbar");
            Check(history.Candidate(null,info,tray,tray,112)==null,"custom during shell gap");
            history.Clear();
            info.cursor=IntPtr.Zero;
            history.Candidate("aePen",info,desktop,desktop,0);
            history.Accept(new Input{kind="aePen",p=info.point},false,desktop,desktop,0);
            Check(history.Candidate(null,info,tray,desktop,4)=="dot","don't carry a pen into a different window");
            history.Candidate("dot",info,tray,tray,0);
            history.Accept(new Input{kind="dot",p=info.point},false,tray,tray,0);
            Check(history.Accept(new Input{kind="dot",p=info.point,activity=true},true,tray,tray,8),"short hidden gap");
            Check(!history.Accept(new Input{kind="dot",p=info.point},true,tray,tray,91),"media key must not keep video pointer visible");
            Check(history.Accept(new Input{kind="text",p=info.point,editing=true},true,tray,tray,100),"hidden typing");
            Check(!history.Accept(new Input{kind="text",p=info.point,cancelTyping=true},true,tray,tray,115,true),"cancel hidden typing");
            foreach(string transient in new[]{"busy","working"})
            {
                history.Candidate(transient,info,desktop,desktop,120);
                history.Accept(new Input{kind=transient},false,desktop,desktop,120);
                info.cursor=IntPtr.Zero;
                Check(history.Candidate(null,info,desktop,desktop,140)==null,"stale "+transient);
            }
        }
        static void CheckUndo()
        {
            foreach (string tool in new[]{"aePen","prHand","prRazorNA"})
            {
                var s=new Settings();
                var model=new Interactions();
                var f=new Input {kind=tool};
                model.Reset(f.p,1,0);
                model.Step(f,s,10,.01,1);
                double normal=model.motion.b.value.reaction;
                f.undo=true;
                model.Step(f,s,20,.01,1);
                Check(model.kind==tool && Math.Abs(model.motion.b.value.reaction/normal-(tool=="prRazorNA"?2:2.2))<.0001,
                      "undo speed "+tool);
                f.undo=false;
                double before=model.motion.b.value.reaction;
                model.Step(f,s,420,.01,1);
                Check(Math.Abs(model.motion.b.value.reaction-before-normal)<.0001,"undo speed expires");
                f.kind=tool=="aePen"?"aeHand":tool=="prHand"?"prPen":"prSlide";
                model.Step(f,s,430,.01,1);
                double step=model.motion.b.toolProgress;
                f.undo=true;
                model.Step(f,s,440,.01,1);
                Check(step>0 && step<1 && Math.Abs(model.motion.b.toolProgress/step-(tool=="prRazorNA"?2:2.2))<.0001,
                      "undo between tools "+tool);
            }
        }
        static void CheckBrowser()
        {
            Check(BrowserInput.Supported("chrome") && BrowserInput.Supported("Helium") &&
                BrowserInput.Supported("firefox") && !BrowserInput.Supported("msedgewebview2") &&
                !BrowserInput.Supported("AfterFX") && !BrowserInput.Supported("Telegram"),"browser scope");
            Check(BrowserInput.Shortcut(k=>k==17 || k==84)==WebAction.Open &&
                BrowserInput.Shortcut(k=>k==17 || k==16 || k==84)==WebAction.Open &&
                BrowserInput.Shortcut(k=>k==17 || k==87)==WebAction.Close &&
                BrowserInput.Shortcut(k=>k==17 || k==16 || k==87)==WebAction.None &&
                BrowserInput.Shortcut(k=>k==17 || k==9)==WebAction.Next &&
                BrowserInput.Shortcut(k=>k==17 || k==9 || k==16)==WebAction.Previous &&
                BrowserInput.Shortcut(k=>k==17 || k==18 || k==84)==WebAction.None &&
                BrowserInput.Shortcut(k=>k==116)==WebAction.Load,"browser shortcuts");
            var model=new Interactions();
            var s=new Settings();
            var f=new Input {kind="link",browser=true,middle=true,taps=4};
            var browser=new BrowserInput();
            Check(browser.ReadShortcut(false,s,k=>k==17 || k==84)==WebAction.None &&
                browser.ReadShortcut(false,s,k=>k==17 || k==87)==WebAction.None &&
                browser.ReadShortcut(false,s,k=>k==116)==WebAction.None &&
                browser.ReadShortcut(true,s,k=>k==17 || k==9 || k==16)==WebAction.Previous &&
                browser.ReadShortcut(true,s,k=>k==17 || k==9)==WebAction.None &&
                browser.ReadShortcut(true,s,k=>k==17)==WebAction.None &&
                browser.ReadShortcut(true,s,k=>k==17 || k==9)==WebAction.Next,"focused browser shortcut edges");
            model.Reset(f.p,1,0);
            var web=model.motion.web;
            model.Step(f,s,4,.004,1);
            Check(model.kind=="middle" && web.action==WebAction.None,"regular middle click on browser link");
            f.taps=0; f.middle=false; f.web=WebAction.Open;
            model.Step(f,s,35,.031,1);
            Check(web.action==WebAction.Open && model.kind=="link","open keeps hotspot");
            f.web=WebAction.Load;
            model.Step(f,s,75,.04,1);
            Check(web.action==WebAction.Open && web.start==35,"navigation cannot interrupt tab launch");
            for(int frame=0;frame<=120;frame++)
            {
                double x,y,backX,backY;
                Renderer.TabPoint(WebAction.Next,frame/120.0,out x,out y);
                Renderer.TabPoint(WebAction.Previous,frame/120.0,out backX,out backY);
                Check(x==-backX && y==backY && x*x+y*y>4,"switch direction and clear hotspot");
            }
            f.web=WebAction.None;
            model.Step(f,s,615,.004,1);
            Check(web.action==WebAction.None,"tab launch settles");
            var tab=new BrowserMotion();
            var openTab=new Input{browser=true,web=WebAction.Open};
            tab.Step(openTab,s,0,false,false);
            foreach(double repeatAt in new double[]{75,240,475,520,810})
            {
                double exit=tab.TabExit(repeatAt);
                tab.Step(openTab,s,repeatAt,false,false);
                Check(tab.start==0 && Math.Abs(tab.TabExit(repeatAt)-exit)<1e-9,
                    "repeating Ctrl+T keeps the tab at its current size");
            }
            Check(tab.TabExit(950)==0 && tab.TabExit(tab.finish)==1,"tab reopens and settles");
            f.web=WebAction.Close;
            model.Step(f,s,620,.005,1);
            Check(model.kind=="link" && web.action==WebAction.Close,"keyboard close keeps hotspot");
            f.taps=0;f.panCursor=true;f.web=WebAction.None;
            model.Step(f,s,650,.03,1);
            Check(web.action==WebAction.None && model.kind=="pan","late autoscroll overrides tab");
            f.p.y+=26;model.Step(f,s,658,.008,1);
            Check(model.kind=="scrollY" && model.pan,"confirmed drag on browser");
            f.panCursor=false;f.taps=4;
            model.Step(f,s,690,.032,1);
            Check(model.kind=="link" && !model.pan && web.action==WebAction.None,
                "click that stops autoscroll does not start a second reaction");
            model.Reset(f.p,1,700);
            f.taps=0;f.web=WebAction.Load;model.Step(f,s,710,.01,1);
            model.Step(f,s,738,.028,1);
            Check(web.start==710,"reload event after F5 continues the same arc");
            f.web=WebAction.Complete;model.Step(f,s,940,.016,1);
            Check(web.finish==940 && web.action==WebAction.Load,"finish browser load");
            f.web=WebAction.None;model.Step(f,s,1320,.016,1);
            Check(web.action==WebAction.None,"load clears");
            f.web=WebAction.Next;model.Step(f,s,1350,.03,1);
            Check(web.action==WebAction.Next,"switch direction");
            f.web=WebAction.None; f.wheel=120;model.Step(f,s,1370,.02,1);
            Check(web.action==WebAction.None && model.kind=="scrollY","wheel takes priority");
            f.wheel=0; f.web=WebAction.Open;
            s.browserOpenOn=false;model.Step(f,s,1400,.03,1);
            Check(web.action==WebAction.None,"disabled browser setting");
            s.browserOpenOn=true; s.reduced=true;model.Step(f,s,1410,.01,1);
            Check(web.action==WebAction.None,"reduced browser motion");
            f.browser=false;s.reduced=false;model.Step(f,s,1420,.01,1);
            Check(web.action==WebAction.None,"no leak to other programs");
            f=new Input {kind="text",browser=true,editing=true,chars=s.typingThreshold};
            model.Step(f,s,1450,.03,1);
            Check(model.kind=="typing","typing in browser");
            f.editing=false; f.chars=0; f.web=WebAction.Close;
            model.Step(f,s,1480,.03,1);
            Check(web.action==WebAction.Close && !model.IsTyping(s,1480),"close while typing");
            f=new Input {kind="dot",browser=true,middle=true,taps=4};
            model.Step(f,s,1500,.02,1);
            Check(model.kind=="middle" && web.action==WebAction.None,"browser frame uses normal middle");
            f.taps=0;f.p.y+=26;model.Step(f,s,1540,.02,1);
            Check(model.pan && model.kind=="scrollY","ordinary middle drag in browser");
            f=new Input {kind="working",browser=true};
            model.Step(f,s,1560,.02,1);
            Check(web.action==WebAction.Load && model.kind=="dot","browser load replaces working");
            model.Reset(f.p,1,1600);model.Step(f,s,1610,.01,1);
            Check(web.action==WebAction.Load,"browser busy after reset");
            f.kind="dot";model.Step(f,s,1620,.01,1);
            Check(web.finish==1800,"quick busy pulse has a minimum display time");
            foreach(double duration in new[]{190,240,425,650,850,1540,5200})
            {
                double arc=Math.PI,dist=2.12,tip=double.NegativeInfinity;
                for(int i=0;i<=BrowserMotion.LoadExit;i++)
                {
                    double mid,sweep,orbit,width;
                    Renderer.LoadArc(duration+i,duration,out mid,out sweep,out orbit,out width);
                    Check(sweep<Math.PI && sweep<=arc && orbit<=dist && mid+sweep>=tip-1e-10,
                        "load exit cannot fill, expand or reverse");
                    arc=sweep;dist=orbit;tip=mid+sweep;
                }
                Check(arc==0 && dist==0,"load arc ends at the hotspot");
            }
            foreach(var command in new[]{WebAction.ZoomIn,WebAction.ZoomOut})
            {
                web.Reset();
                web.Step(new Input{browser=true,web=command},s,0,false,false);
                for(int i=0;i<=Motion.ZoomRise;i++)
                    Check(Math.Abs(web.ZoomRadius(i)-web.ZoomRadius(web.finish+Motion.ZoomRise-i))<1e-9,
                        "browser zoom closes on the same path");
            }
        }
        static void CheckActionReplays()
        {
            var settings=new Settings();
            var a=new ActionMotion();
            foreach(var initial in new[]{EditGesture.Undo,EditGesture.Redo})
            {
                var f=new Input {kind="dot",gesture=initial};
                a.Reset();
                a.Step(f,settings,f.p,1,0,.01,false);
                foreach(double ms in new[]{58.0,198,485,922})
                {
                    var before=a.At(ms);
                    f.gesture=f.gesture==EditGesture.Undo?EditGesture.Redo:EditGesture.Undo;
                    a.Step(f,settings,f.p,1,ms,.01,false);
                    var after=a.At(ms);
                    Check(Math.Abs(before.angle-after.angle)+Math.Abs(before.orbit-after.orbit)+
                        Math.Abs(before.span-after.span)+Math.Abs(before.visible-after.visible)<1e-8,"continuous replay "+initial);
                }
                var end=a.At(a.start+560);
                Check(end.visible==0 && end.span==0,
                    "clean return "+initial);
            }
            foreach(double hz in new[]{60.0,144,240})
            {
                var f=new Input {kind="forbidden"};
                a.Reset();
                for(int i=0;i<hz/2;i++)a.Step(f,settings,f.p,1,0,1/hz,true);
                Check(Math.Abs(a.ban-1)<.001,"forbidden settle");
                f.kind="dot";
                a.Step(f,settings,f.p,1,0,1/hz,false);
                Check(a.ban>.88 && a.ban<1,"fold without an instant size change");
                double interrupted=a.ban;
                f.kind="forbidden";
                a.Step(f,settings,f.p,1,0,1/hz,true);
                Check(a.ban<1 && Math.Abs(a.ban-interrupted)<.16,"forbidden re-entry preserves velocity");
                for(int i=0;i<hz/2;i++)a.Step(f,settings,f.p,1,0,1/hz,true);
                Check(Math.Abs(a.ban-1)<.001,"forbidden re-entry settles");
                f.kind="dot";
                for(int i=0;i<hz/5;i++)a.Step(f,settings,f.p,1,0,1/hz,false);
                Check(a.ban==0,"release forbidden");
            }
        }
        static void CheckGestures()
        {
            var s=new Settings();
            var model=new Interactions();
            var a=model.motion.actions;
            var f=new Input {kind="dot",browser=true};
            model.Reset(f.p,1,0);
            foreach(int vk in new[]{187,107,189,109,48,96})
            {
                var expected=vk==187 || vk==107 ? WebAction.ZoomIn : vk==189 || vk==109 ? WebAction.ZoomOut : WebAction.ZoomReset;
                Check(BrowserInput.Shortcut(k=>k==17 || k==vk)==expected,"browser zoom key "+vk);
            }
            Check(BrowserInput.WheelZoom(-1,true,s)==WebAction.ZoomIn && BrowserInput.WheelZoom(120,true,s)==WebAction.ZoomOut &&
                BrowserInput.WheelZoom(-120,false,s)==WebAction.None,"focused browser wheel zoom");
            f.web=WebAction.ZoomIn;model.Step(f,s,10,.01,1);
            model.Step(f,s,18,.008,1);
            Check(model.kind=="dot" && model.motion.web.start==10 && model.motion.web.action==WebAction.ZoomIn,
                "trackpad deltas preserve the ring");
            var zoom=model.motion.web;
            Check(zoom.finish==338 && zoom.ZoomRadius(10)<1 && zoom.ZoomRadius(90)<3 && zoom.ZoomRadius(170)==3.5,
                "browser zoom grows from the centre");
            model.Step(f,s,318,.016,1);
            Check(zoom.ZoomRadius(318)==3.5 && zoom.ZoomRadius(618)==3.5,"slow browser zoom renews the hold");
            double radius=zoom.ZoomRadius(718);
            f.web=WebAction.ZoomOut;model.Step(f,s,718,.016,1);
            Check(radius>0 && radius<3.5 && zoom.ZoomRadius(718)==radius &&
                Math.Abs(zoom.ZoomRadius(878)-1.46)<.001,"browser reverses a partially closed ring");
            f.web=WebAction.None;
            f.browser=false;Check(model.Step(f,s,725,.007,1),"erase zoom ring on browser exit");
            Check(model.motion.web.action==WebAction.None,"no zoom outside browsers");
            s.browserZoomOn=false;f.browser=true;f.web=WebAction.ZoomIn;model.Step(f,s,730,.005,1);
            Check(model.motion.web.action==WebAction.None && BrowserInput.WheelZoom(-120,true,s)==WebAction.None,"zoom disabled");
            f.web=WebAction.None;
            foreach(var command in new[]{EditGesture.Undo,EditGesture.Redo,EditGesture.Save})
            {
                f.gesture=command;
                model.Reset(f.p,1,0);model.Step(f,s,10,.01,1);
                Check(a.gesture==command && a.start==10 && model.kind=="dot","start "+command);
                f.gesture=EditGesture.None;
                Check(model.Step(f,s,650,.01,1),"erase "+command+" on a stationary cursor");
                Check(a.gesture==EditGesture.None,"finish "+command);
            }
            s.historyOn=false;
            s.hotkeyOn=true;s.hotkeyMods=2;s.hotkeyKey=88;
            f.shortcut="cut";model.Step(f,s,660,.01,1);
            Check(a.gesture==EditGesture.None && model.kind=="dot","cursor hotkey wins over cut");
            s.hotkeyKey=83;s.reduced=true;model.Step(f,s,661,.001,1);
            Check(model.kind=="dot","reduced motion suppresses cut");
            s.reduced=false;model.Step(f,s,662,.001,1);
            Check(model.kind=="cut","cut stays available independently of optional effects");
            model.Reset(f.p,1,663);
            f.shortcut=null;
            f.gesture=EditGesture.Undo;model.Step(f,s,670,.01,1);
            Check(a.gesture==EditGesture.None,"history disabled");
            f.gesture=EditGesture.Save;s.saveOn=false;model.Step(f,s,671,.001,1);
            Check(a.gesture==EditGesture.None,"save disabled");
            s.saveOn=true;s.hotkeyMods=2;s.hotkeyKey=83;model.Step(f,s,672,.001,1);
            Check(a.gesture==EditGesture.None,"cursor hotkey wins over save");
            s.hotkeyOn=false;model.Step(f,s,673,.001,1);
            Check(a.gesture==EditGesture.Save,"save independent of history");
            f.kind="aePen";model.Step(f,s,674,.001,1);
            Check(a.gesture==EditGesture.None,"tool interrupts save");
            f=new Input {kind="slider",left=true,angle=Math.PI/2,taps=1};
            model.Step(f,s,680,.01,1);
            f.taps=0;f.p.x+=30;model.Step(f,s,696,.016,1);
            Check(a.slider==0,"cross-axis slider movement");
            f.p.y+=30;model.Step(f,s,712,.016,1);
            Check(a.slider>0 && a.slider<=.18 && Math.Abs(Math.Cos(model.motion.b.goal.angle))<.001,"vertical slider velocity");
            s.sliderOn=false;model.Step(f,s,728,.016,1);
            Check(a.slider==0,"slider disabled");
            f.kind="forbidden";model.Step(f,s,740,.012,1);
            Check(a.ban>0 && model.kind=="forbidden","no-drop takes priority during drag");
            s.reduced=true;model.Step(f,s,760,.02,1);
            Check(a.ban==1,"reduced motion keeps the no-drop sign");
        }
        internal static void Run()
        {
            CheckPointers();
            CheckBrowser();
            CheckGestures();
            CheckActionReplays();
            CheckTimelineZoom();
            CheckLensBridge();
            CheckLayerDrag();
            CheckPremiereDrop();
            CheckAudioFade();
            CheckEffects();
            CheckUndo();
            CheckAfterEffects();
            CheckCursorGaps();
            var s = new Settings();
            var limits=new Settings {sleepDelay=0,typingStartDelay=2050}.Validate();
            Check(limits.sleepDelay==1 && limits.typingStartDelay==2000,"timing limits");
            Check(new Settings {typingStartDelay=-10}.Validate().typingStartDelay==0,"minimum entry delay");
            Check(new Settings {sleepDelay=61}.Validate().sleepDelay==60,"maximum sleep delay");
            var model = new Interactions();
            var input = new Input { p = new XY(-320, 180), kind = "dot" };
            const double scale = 2;
            double now = 0;
            model.Reset(input.p, scale, now);
            Action<double, string> expect = (ms, expected) =>
            {
                now += ms;
                model.Step(input, s, now, ms / 1000, scale);
                Check(model.kind == expected, now + "ms: expected " + expected + ", got " + model.kind);
                input.taps = input.chars = input.wheel = 0;
                input.shortcut = null;
                input.editing = false;
                input.cancelTyping = input.escape = input.activity = false;
            };

            expect(9999, "dot"); expect(1, "sleep");
            Check(model.motion.idleMs==10000,"idle clock includes sleep");
            input.activity = true; expect(8, "sleep");
            input.editing = true; expect(8, "dot");
            Check(model.motion.idleMs==0 && model.motion.wakeAt<0,"keyboard activity without wake impulse");
            s.sleepDelay=5;
            expect(5000, "sleep");
            input.p.x += 2; expect(8, "dot");
            Check(model.motion.point.x == -159 && model.motion.point.y == 90, "DIP conversion");
            Check(model.motion.wakeAt==now && model.motion.wakeX==1 && model.motion.wakeY==0,"wake direction");
            input.p.y++; expect(8,"dot"); Check(model.motion.wakeAt==now-8,"single wake impulse");
            input.taps = 2; expect(8, "dot");
            Check(model.motion.wakeAt<0,"click cancels wake");
            foreach (string hover in new[]{"link","text"})
            {
                input.kind=hover; input.activity=true; expect(2400,hover);
                Check(model.motion.relaxed>.99,"first idle stage "+hover);
                input.activity=true; expect(2600,"sleep");
                expect(7000,"sleep"); Check(model.motion.faded>.99,"idle halo fades "+hover);
                expect(8000,"sleep"); Check(model.motion.deep>.99,"deep rest "+hover);
                input.p.x++; expect(8,hover);
                Check(model.motion.wakeAt==now && model.motion.idleMs==0,"wake from "+hover);
            }
            input.kind="dot"; expect(8,"dot"); s.idleOn=s.wakeOn=false; expect(5000,"sleep");
            Check(model.motion.idleMs==0,"legacy sleep without stages");
            input.p.x--; expect(8,"dot"); Check(model.motion.wakeAt<0,"wake disabled");
            s.idleOn=s.wakeOn=true;
            s.sleepDelay=1; expect(999,"dot"); expect(1,"sleep");
            s.sleepOn=false; input.p.x++; expect(8,"dot"); expect(61000,"dot");
            Check(model.motion.idleMs==0 && model.motion.wakeAt<0,"sleep off cancels the entire cycle");
            s.sleepOn=true; s.sleepDelay=60; expect(59999,"dot"); expect(1,"sleep");
            input.p.x--; expect(8,"dot"); Check(model.motion.wakeAt==now,"wake after custom delay");
            s.sleepDelay=5;

            input.left=true; input.taps=1; expect(8,"dot"); expect(419,"dot"); expect(1,"longPress");
            input.p.x+=8; expect(8,"dot"); input.p.x-=8; expect(500,"dot");
            Check(model.motion.ringPower<.1 && model.motion.ringSweep<.01,"partial hold flashed a full ring");
            input.left=false; expect(8,"dot");
            input.kind="link"; input.left=true; input.taps=1; expect(8,"link");
            Check(model.motion.springValues.press>0,"normal link press");
            expect(420,"longPress");
            Check(model.motion.longLink && model.motion.b.goal.ink==1,"held link retains accent");
            for(int i=0;i<100;i++)expect(8,"longPress");
            input.left=false; expect(8,"link");
            Check(model.motion.springValues.pop>0,"normal link release");
            Check(model.motion.ringAt==now && model.motion.b.effect!="longPress" &&
                model.motion.b.value.reaction==0,"closed ring releases independently");
            input.left=true; input.taps=1; expect(8,"link"); input.p.x-=8; expect(8,"link");
            Check(model.motion.ringEnd>now && model.motion.ringEnd<=now+116,"next press must ease out the outgoing ring");
            input.p.x+=8; expect(420,"link"); input.left=false; expect(8,"link");
            s.longPressOn=false; input.left=true; input.taps=1; expect(8,"link"); expect(500,"link");
            input.left=false; expect(8,"link"); s.longPressOn=true;
            input.kind="text"; input.left=true; input.taps=1; expect(8,"text");
            input.p.x-=12; expect(500,"text"); input.p.x+=20; expect(8,"text");
            input.p.y+=8; expect(8,"text");
            input.kind="dot"; expect(8,"dot"); input.kind="text"; expect(8,"text");
            input.left=false; expect(8,"text");

            foreach(string cursor in new[]{"busy","working"})
            {
                input.shortcut="copy"; expect(8,"copy");
                input.kind=cursor; input.wheel=360; expect(8,cursor);
                input.kind="dot"; expect(8,"dot"); Check(model.motion.rush==0,"no stale wheel");
                input.kind="move"; input.left=true; input.taps=1; expect(8,"hold");
                input.kind=cursor; expect(8,cursor); input.kind="dot"; expect(500,"dot");
                input.left=false; expect(8,"dot");
                s.busyOn=s.workingOn=false; input.kind=cursor; expect(8,"dot");
                s.busyOn=s.workingOn=true;
                s.context=false; expect(8,"dot"); s.context=true;
                input.kind="dot"; expect(8,"dot");
            }
            input.kind = "resize";
            foreach (double a in new[] { Math.PI / 4, -Math.PI / 4, Math.PI / 2, 0 })
            {
                input.angle = a; expect(16, "resize");
                Check(Math.Abs(Math.Sin(model.motion.b.goal.angle - a)) < 1e-8, "resize axis");
            }
            input.kind = "move"; expect(16, "move");
            input.taps = 1; input.left = true; expect(8, "hold");
            input.kind = "text"; expect(16, "hold");
            input.left = false; expect(16, "text");
            foreach (string app in new[]{"pr","ae"})
            {
                bool editor=Engine.AdobeEnabled(s,app);
                input.kind=InputWindow.MoveKind("move",editor,0);
                input.left=true; input.taps=1; expect(8,"dot");
                input.kind=InputWindow.MoveKind("dot",false,2); expect(8,"hold");
                input.kind=InputWindow.MoveKind("move",editor,2); expect(8,"hold");
                input.kind="dot"; expect(250,"hold");
                Check(model.motion.b.goal.cross>0 && model.motion.b.goal.grip==1,"four-dot title bar drag");
                input.left=false; expect(8,"dot");
            }
            Check(InputWindow.MoveKind("resize",false,2)=="resize" &&
                InputWindow.MoveKind("move",false,0)=="move","preserve native resize and move");
            input.kind="text";
            input.chars = 3; expect(8, "text");
            input.p.x+=80; input.kind="link"; expect(40,"link");
            input.kind="text";
            input.chars = 1; expect(8, "typing"); expect(499, "typing"); expect(1, "text");
            input.chars = 4; expect(8, "typing");
            input.p.x += 90; input.kind="link"; expect(8, "typing");
            input.p.y -= 110; input.kind="dot"; expect(491,"typing"); expect(1,"dot");
            input.kind="text"; input.chars=4; expect(8,"typing");
            input.taps=1; expect(8,"text");
            s.typingThreshold=1; s.typingDelay=200;
            input.editing=true; expect(8,"text");
            input.chars=1; expect(8,"typing"); expect(199,"typing"); expect(1,"text");
            s.typingThreshold=10; s.typingDelay=3000;
            model.Reset(input.p,scale,now);
            input.chars=9; expect(8,"text"); input.chars=1; expect(3000,"text");
            input.chars=9; expect(2999,"typing"); expect(2999,"typing"); expect(1,"text");
            s=new Settings {typingThreshold=3,typingStartDelay=300,typingDelay=600};
            model.Reset(input.p,scale,now);
            input.chars=2; expect(8,"text");
            input.chars=1; expect(200,"text");
            input.chars=1; expect(150,"text");
            input.p.x++; input.kind="dot"; expect(149,"dot"); expect(1,"typing");
            input.chars=1; expect(100,"typing"); expect(599,"typing"); expect(1,"dot");
            input.chars=1; expect(5,"typing"); input.taps=1; expect(8,"dot");
            input.chars=3; expect(5,"dot"); input.taps=1; expect(80,"dot"); expect(225,"dot");
            s.typingStartDelay=900;
            input.chars=3; expect(8,"dot"); expect(600,"dot"); expect(300,"dot");
            input.chars=1; expect(10,"dot"); expect(300,"dot");
            model.Reset(input.p,scale,now);
            s=new Settings {typingThreshold=4,typingStartDelay=100,typingDelay=500};
            input.chars=4; expect(8,"dot"); expect(100,"typing"); expect(400,"dot");
            input.chars=1; expect(649,"typing"); expect(500,"dot");
            input.chars=1; expect(650,"dot"); expect(100,"dot");
            input.chars=3; expect(20,"dot"); expect(100,"typing");
            input.cancelTyping=true; expect(4,"dot"); input.chars=1; expect(10,"dot");
            input.chars=3; expect(20,"dot"); expect(100,"typing"); expect(400,"dot");
            input.taps=1; expect(10,"dot"); input.chars=1; expect(10,"dot"); expect(100,"dot");
            input.chars=2; expect(10,"dot"); input.cancelTyping=true; expect(10,"dot");
            input.chars=1; expect(10,"dot"); expect(100,"dot");
            s=new Settings(); input.kind="text";

            input.shortcut = "copy"; expect(8, "copy");
            input.wheel = 120; expect(8, "scrollY");
            Check(model.sy == 1 && model.sx == 0, "vertical sign");
            Check(model.motion.rush==0,"single wheel step");
            input.wheel=120; expect(200,"scrollY"); Check(model.motion.rush==0,"slow wheel");
            for(int i=0;i<4;i++){input.wheel=120; expect(35,"scrollY");}
            double peak=model.motion.rush;
            Check(peak>.6 && peak<=1,"rapid detents");
            expect(150,"scrollY"); Check(model.motion.rush>0 && model.motion.rush<peak,"smooth wheel decay");
            double beforeTurn=model.motion.rush;
            input.wheel=-120; expect(8,"scrollY");
            Check(Math.Abs(model.motion.rush-beforeTurn)<.08,"reverse without cutting the stroke");
            Check(model.motion.b.value.scrollY<-.8 && model.motion.b.value.reverse>.9,"wheel collapsed on reversal");
            for(int i=0;i<20;i++){input.wheel=-20; expect(8,"scrollY");}
            Check(model.motion.rush>.2,"fractional wheel deltas");
            for(int i=0;i<16;i++)
            {
                input.wheel=i<8?-120:120;
                expect(35,"scrollY");
                if(i>=8)Check(model.motion.rush>.94,"steady scroll keeps its length when reversed");
            }
            beforeTurn=model.motion.rush;
            input.horizontal = true; input.wheel = -120; expect(8, "scrollX");
            Check(model.sx == -1 && model.sy == 0, "horizontal sign");
            Check(Math.Abs(model.motion.rush-beforeTurn)<.08,"carry the length through an axis change");
            input.wheel=-360; expect(20,"scrollX"); Check(model.motion.rush>0,"batched detents");
            input.zoom="aeZoomIn"; input.wheel=-360; expect(8,"aeZoomIn");
            input.p.y+=100; expect(75,"aeZoomIn");
            Check(model.motion.rush<beforeTurn,"wheel acceleration decays during zoom");
            expect(225,"aeZoomIn");
            input.wheel=-120;expect(8,"aeZoomIn");expect(319,"aeZoomIn");expect(1,"text");
            input.zoom=null; input.wheel=-360; expect(8,"scrollX");
            Check(model.motion.rush>0,"fast scroll is a standard wheel response");
            expect(399, "scrollX"); expect(1, "text");
            foreach (bool horizontal in new[]{false,true})
            {
                input.horizontal=horizontal;
                string axis=horizontal?"scrollX":"scrollY";
                model.Reset(input.p,scale,now);
                input.kind="dot"; input.wheel=360; expect(8,axis);
                for(int i=0;i<5;i++)
                {
                    if(horizontal)input.p.y+=2; else input.p.x+=2;
                    expect(12,axis);
                }
                var pose=model.motion.b.value;
                double length=pose.scrollX+pose.scrollY, rush=model.motion.rush;
                if(horizontal)input.p.y+=2; else input.p.x+=2;
                expect(4,"dot");
                Check(pose.scrollX+pose.scrollY>0 && pose.scrollX+pose.scrollY<length &&
                    model.motion.rush>0 && Math.Abs(model.motion.rush-rush)<.05,"coast from fast scroll "+axis+" "+length+" -> "+
                    (pose.scrollX+pose.scrollY)+", rush "+rush+" -> "+model.motion.rush);
                input.p.x+=50; input.wheel=-120; expect(4,axis);
                input.kind="link"; input.p.y+=30; expect(8,"link");
                input.kind="text";
                input.wheel=120; expect(8,horizontal?"scrollX":"scrollY");
                input.wheel=120; input.chars=1; expect(8,"text");
                input.chars=s.typingThreshold-1; expect(60,"typing");
                input.editing=true; input.wheel=-60; expect(60,"typing");
                input.editing=true; expect(70,"typing");
                input.wheel=-120; expect(80,"typing");
                input.editing=true; expect(80,"typing");
                input.wheel=-120; expect(100,"typing");
                Check(model.motion.b.goal.scrollX==0 && model.motion.b.goal.scrollY==0,"no wheel during edits");
                input.wheel=120; expect(90,horizontal?"scrollX":"scrollY");
                expect(380,axis);
                input.wheel=-120; expect(8,axis);
                expect(399,axis); expect(1,"text");
            }
            for(int i=0;i<80;i++)expect(8,"text");
            input.shortcut="cut"; expect(8,"cut"); expect(70,"cut");
            Check(model.motion.b.clipboard && model.motion.b.value.bar>0 && model.motion.b.value.reaction>0 &&
                model.motion.actions.gesture==EditGesture.None,"cut uses the caret instead of an overlay");
            input.shortcut = "paste"; expect(8, "paste"); expect(389, "paste"); expect(1, "text");
            input.shortcut = "paste"; expect(8, "paste"); input.chars = 1; expect(8, "text");
            input.shortcut = "copy"; expect(8, "copy"); input.taps = 1; expect(8, "text");

            input.kind = "dot"; input.taps = 4; input.horizontal=false;
            expect(8, "middle"); expect(409, "middle"); expect(1, "dot");
            input.middle = true; input.taps = 4; expect(8, "middle");
            input.p.x += 18; expect(600, "dot"); Check(!model.pan, "unconfirmed click expires inside dead zone");
            input.p.x++; expect(8, "scrollX");
            Check(model.pan && model.sx > 0 && model.sy == 0, "horizontal autoscroll");
            Check(model.motion.rush==0,"pan has no rapid wheel impulse");
            var anchor=model.origin;
            input.wheel=-120; expect(4,"scrollX");
            Check(model.pan && model.sx>0 && model.sy==0 && model.motion.rush==0,"wheel preserves held pan");
            input.p = new XY(model.origin.x - 24, model.origin.y + 32); expect(8, "scrollY");
            input.horizontal=true; input.wheel=30; expect(4,"scrollY"); input.horizontal=false;
            Check(model.pan && model.sx < 0 && model.sy > 0 && Math.Abs(model.sx / model.sy + .75) < 1e-8,
                  "diagonal autoscroll");
            input.p=model.origin; expect(8,"pan"); Check(!model.pan,"return to stationary pan marker");
            input.wheel=120; expect(4,"pan");
            Check(model.origin.x==anchor.x && model.origin.y==anchor.y,"wheel keeps the original pan centre");
            input.escape = true; expect(8, "dot"); Check(!model.pan, "escape");
            input.taps = 4; expect(8, "middle"); input.p.y -= 50; input.wheel=120; expect(8, "scrollY");
            Check(model.sy < 0, "upward autoscroll");
            input.middle = false; expect(8, "dot"); Check(!model.pan, "middle release");
            input.wheel=120; expect(4,"scrollY"); Check(model.sy>0,"wheel resumes after pan");
            input.panCursor=true; expect(8,"pan"); expect(1800,"pan");
            Check(model.motion.b.nextEffect=="pan","browser center distinct from a click");
            input.p.y+=26; expect(8,"scrollY");
            input.wheel=-120; expect(4,"scrollY"); expect(8,"scrollY");
            Check(model.pan && model.sy>0 && model.sx==0,"latched browser autoscroll");
            input.p=model.origin; expect(8,"pan");
            input.taps=4; expect(8,"dot"); expect(8,"dot");
            input.panCursor=false; expect(8,"dot"); Check(!model.pan,"no stranded middle marker");
            input.taps=4; expect(8,"middle");
            input.p.x+=30; input.panCursor=true; expect(30,"scrollX");
            input.escape=true; expect(8,"dot"); expect(8,"dot");
            input.panCursor=false; expect(8,"dot");
            input.kind="dot"; input.middle=true; input.taps=4; expect(8,"middle");
            input.kind="aeHand";expect(8,"aeHand");
            input.middle=false;input.kind="dot";expect(8,"dot");
            input.kind="aeHand"; input.middle=true; input.taps=4; expect(8,"aeHand");
            input.p.x+=40;input.wheel=120; expect(80,"aeHand");
            Check(!model.pan && model.motion.springValues.press>.5,"AE middle pan starts with a held hand");
            input.middle=false;
            input.kind="grab"; expect(16,"grab");
            input.taps=1; input.left=true; expect(16,"grabbing");
            input.kind="dot"; expect(16,"grabbing");
            Check(model.motion.b.nextEffect=="aeHand" && model.motion.b.goal.grip==1,"continuous hand grip");
            input.left=false; input.kind="grab"; expect(16,"grab");
            Check(model.motion.b.goal.grip==0,"released hand");

            s.context = false; input.kind = "link"; input.shortcut = "paste";
            input.wheel = 120; input.chars = s.typingThreshold; input.taps = 4; expect(8, "dot");
            s.context = true; s.reduced = true; expect(8, "link");
            Check(model.motion.b.value.ink == 1, "reduced motion");
            model.Reset(input.p, scale, now); input.kind = "dot"; expect(8, "dot");
            expect(10000,"sleep"); input.p.y++; expect(8,"dot");
            input.horizontal=true; input.wheel=480; expect(8,"scrollX");
            Check(model.motion.rush==0 && model.motion.wakeAt<0 && model.motion.idleMs==0,"reduced effects");
        }
    }
}
