using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace Hypr
{
    // The guard owns independent recovery for visibility and for the temporary shell cursor.
    internal sealed class Visibility : IDisposable
    {
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagUninitialize();
        [DllImport("Magnification.dll")] static extern bool MagShowSystemCursor(bool show);
        readonly EventWaitHandle hidden,released;
        readonly Process guard;
        internal int GuardId { get { return guard.Id; } }
        readonly MenuPointer menu;
        int menuRole;
        bool active;
        readonly Func<string,string,string> T;
        internal Visibility(Func<string,string,string> translate=null)
        {
            T=translate??((en,ru)=>en);
            string token=Guid.NewGuid().ToString("N");
            hidden=new EventWaitHandle(false,EventResetMode.ManualReset,token);
            released=new EventWaitHandle(false,EventResetMode.ManualReset,token+"-released");
            try
            {
                menu=new MenuPointer(token);
                using (var parent=Process.GetCurrentProcess())
                using (var ready=new EventWaitHandle(false,EventResetMode.ManualReset,token+"-ready"))
                {
                    guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,
                        "--guard "+parent.Id+" "+token) { UseShellExecute=false, CreateNoWindow=true });
                    if (!ready.WaitOne(5000) || guard.HasExited || !MagInitialize())
                        throw new InvalidOperationException(T("Could not start cursor protection.","Не удалось запустить безопасное управление курсором."));
                }
            }
            catch
            {
                try { if(menu!=null)menu.Dispose(); }
                finally { ReleaseGuard(); }
                throw;
            }
        }
        sealed class ParentExit : WaitHandle
        {
            internal ParentExit(Process process)
            {
                SafeWaitHandle=new Microsoft.Win32.SafeHandles.SafeWaitHandle(process.Handle,false);
            }
        }
        internal static void Guard(string parent,string token)
        {
            using (var p=Process.GetProcessById(int.Parse(parent)))
            using (var exit=new ParentExit(p))
            using (var released=EventWaitHandle.OpenExisting(token+"-released"))
            using (var flag=EventWaitHandle.OpenExisting(token))
            using (var ready=EventWaitHandle.OpenExisting(token+"-ready"))
            using (var recovery=new MenuPointer(token,true))
            {
                ready.Set();
                // A failed renderer can stop while the tray and its parent process stay alive.
                WaitHandle.WaitAny(new WaitHandle[]{exit,released});
                if (flag.WaitOne(0) && MagInitialize())
                {
                    MagShowSystemCursor(true);
                    MagUninitialize();
                }
            }
        }
        internal void Cover(bool value)
        {
            if (value==active) return;
            if (value)
            {
                CheckGuard();
                hidden.Set();
            }
            if (!MagShowSystemCursor(!value))
                throw new InvalidOperationException(T("Windows blocked the pointer visibility change.","Windows не разрешила изменить видимость указателя."));
            if (!value) hidden.Reset();
            active=value;
        }
        internal void CheckGuard()
        {
            if (guard.HasExited) throw new InvalidOperationException(T("The cursor recovery process stopped.","Завершился процесс восстановления курсора."));
        }
        internal void Menu(int role,Settings s,double scale)
        {
            if(role!=0 && menuRole!=role)CheckGuard();
            menuRole=role;
            menu.Update(role,s,scale);
        }
        void ReleaseGuard()
        {
            released.Set();
            released.Dispose();
            hidden.Dispose();
            if(guard!=null)
                using(guard)guard.WaitForExit(1000);
        }
        public void Dispose()
        {
            try { using(menu) Cover(false); }
            finally { MagUninitialize(); ReleaseGuard(); }
        }
    }

    internal sealed class Scene : IDisposable
    {
        internal CursorHistory history;
        internal readonly Layer pointer=new Layer();
        readonly Renderer renderer=new Renderer();
        readonly Interactions state=new Interactions();
        readonly EyeSampler sampler=new EyeSampler();
        bool hideFromCapture;
        double screenshotUntil;
        internal void Capture(Settings s,double now,bool screenshot,bool selecting=false)
        {
            // Cover startup with the shortcut, then follow the actual selection for as long as it lasts.
            if (!s.enabled || s.hideScreenshots==s.hideVideo) screenshotUntil=0;
            else if (screenshot) screenshotUntil=now+750;
            bool hide=EyeSampler.Supported && s.enabled && (selecting || now<screenshotUntil?s.hideScreenshots:s.hideVideo);
            if (hide!=hideFromCapture) sampler.Reset();
            hideFromCapture=hide;
            pointer.Capture(hide);
        }
        readonly BackgroundContrast contrast=new BackgroundContrast();
        XY pickPoint;
        internal bool IsTyping(Settings s,double now) { return pointer.visible && state.IsTyping(s,now); }
        class Ring : Wave.Ripple
        {
            internal Layer layer=new Layer();
        }
        readonly Ring[] rings=new Ring[Wave.Capacity];
        int next;
        int pointerSize=144;
        double lastScale, lastFrame;
        IntPtr lastPanel;
        bool moving,pending;
        double nextPaint,paintHz;
        BrowserVideo video;

        bool PaintDue(double now,double hz,bool force)
        {
            if(hz<=0) { paintHz=0; return true; }
            double period=1000/hz;
            // Keep the cadence through timer jitter. Drop missed slots after a stall.
            if(force || hz!=paintHz || now>nextPaint+period*.5)
            {
                paintHz=hz;
                nextPaint=now+period;
                return true;
            }
            if(now+period*.22<nextPaint)return false;
            nextPaint+=period;
            return true;
        }

        internal void Relocate(XY p,bool follow)
        {
            pointer.MoveTo(p);
            if(follow)
                foreach(Ring w in rings)
                    if(w!=null && w.color!=null && w.penBorder==null)w.layer.MoveTo(p);
        }
        Settings last;
        XY previous;

        internal bool Animating
        {
            get
            {
                if(!pointer.visible)return false;
                if(pending || video.active || moving && !state.motion.ambientOnly)return true;
                foreach(Ring w in rings)if(w!=null && w.layer.visible)return true;
                return false;
            }
        }

        void StartRing(Input f, Settings s, double now, double scale, bool inward, bool pen=false)
        {
            int n=next++%rings.Length;
            Ring w=rings[n]??(rings[n]=new Ring());
            w.point=f.p; w.scale=scale; w.diameter=state.motion.b.value.diameter;
            w.inward=inward; w.start=now;
            w.color=inward||pen||state.kind=="link"?s.accent:s.color;
            w.penBorder=pen?renderer.Border:null;
            if(pen)w.diameter=s.size;
        }
        void Draw(Settings s,double now,double scale,XY p,double size=1)
        {
            pointer.Begin(scale,pointerSize);
            renderer.Draw(pointer.bits,pointer.width,pointer.width,pointer.stride,scale*size,state.motion,s,now);
            pointer.Present(p);
        }
        void HideRings()
        {
            foreach (Ring w in rings) if (w!=null) { w.layer.Hide(); w.color=null; }
        }
        internal void Hide()
        {
            if(!video.hidden)video=new BrowserVideo();
            sampler.Reset();
            pending=false;
            pointer.Hide();
            HideRings();
        }
        internal bool ShrinkVideo(XY point,double now,double refresh,out bool painted)
        {
            painted=false;
            if(!pointer.visible || point.x!=previous.x || point.y!=previous.y)return false;
            if(!video.hiding)HideRings();
            double size=video.Hide(now);
            if(video.hidden)return false;
            painted=PaintDue(now,refresh,pointer.NeedsRedraw);
            if(painted)Draw(last,lastFrame,lastScale,point,size);
            return true;
        }
        bool SampleColor(Input f,Settings s,double now)
        {
            var m=state.motion;
            bool enabled=s.pickOn && (s.aeOn || s.prOn) && s.context;
            bool picking=enabled && (s.aeOn && state.kind=="aePick" || s.prOn && state.kind=="prPick");
            bool click=picking && (f.taps&1)!=0;
            if(click)pickPoint=f.p;
            int before=m.picked;
            double age=m.PickAge(now,click,picking && f.left,!enabled || f.taps!=0);
            if(picking || age<100 && state.kind=="dot")
            {
                int rgb=sampler.Sample(pointer.Handle,age<100?pickPoint:f.p,now,click,hideFromCapture);
                if(rgb>=0 || age>=100)m.picked=rgb;
            }
            else
            {
                sampler.Reset();
                bool visible=PointerHistory.Picker(m.b.effect) && m.b.value.reaction>0;
                for(int i=0;i<m.b.count;i++)visible|=PointerHistory.Picker(m.b.sources[i]);
                if(!enabled || !visible && (age>=440 || state.kind!="dot" || s.reduced))m.picked=-1;
            }
            return before!=m.picked || age<440 && !(age==195 && f.left);
        }
        internal bool Frame(Input f,Settings s,double now,double dt,double scale,IntPtr panel=default(IntPtr),double refresh=0)
        {
            Capture(s,now,f.screenshot,f.snipping);
            if (f.kind==null || !s.enabled) { Hide(); return false; }
            if (s!=last)
            {
                // Reserve room for the outermost Adobe modifier during a spring overshoot.
                double reach=s.trailSize+s.size*Math.Max(1,s.hoverSize/100)*.5;
                pointerSize=Math.Max(144,(int)Math.Ceiling(Math.Max(2.5*reach+6,9.5*s.size)));
            }
            bool fresh=!pointer.visible;
            bool rescale=lastScale!=scale;
            bool wasVideo=video.active;
            if(wasVideo && (!f.browser || !s.browserVideoOn || !s.context || s.reduced || f.taps!=0 ||
                f.left || f.middle || panel!=lastPanel || s!=last || rescale))video=new BrowserVideo();
            if (fresh)
            {
                // A brief native cursor gap during navigation must not cancel a tab reaction.
                bool resume=panel!=IntPtr.Zero && panel==lastPanel && lastScale==scale && s==last &&
                    now-lastFrame<=120 && !f.left && !f.middle &&
                    (state.motion.cues.active || f.browser && state.motion.web.Active ||
                     f.kind==state.kind && Motion.Adobe(f.kind));
                if (!resume)
                {
                    // A change of foreground window resets the tool, but the language badge keeps its original clock.
                    var cue=state.motion.cues;
                    state.Reset(f.p,scale,now);
                    if(s==last && now-lastFrame<=180 && cue.label!=null && cue.label.Length==2)
                        state.motion.cues=cue;
                }
            }
            else if (rescale || pointer.NeedsRedraw) state.motion.Place(f.p.x/scale,f.p.y/scale);
            lastPanel=panel; lastFrame=now;
            string before=state.kind;
            bool changed=state.Step(f,s,now,dt,scale);
            changed|=SampleColor(f,s,now);
            string border=s.adaptiveOn && s.outline=="auto" && s.edge>0?
                contrast.Update(f.p,s,now,scale):null;
            changed|=renderer.adaptiveBorder!=border;
            renderer.adaptiveBorder=border;
            bool force=fresh || rescale || pointer.NeedsRedraw || s!=last;
            pending|=force || wasVideo || moving || changed || before!=state.kind ||
                f.p.x!=previous.x || f.p.y!=previous.y || f.taps!=0;
            bool paint=(pending || Animating) && PaintDue(now,refresh,force);
            bool presented=paint && pending;
            if(presented)
            {
                Draw(s,now,scale,f.p,video.Reveal(now,s));
                pending=false;
            }
            else pointer.MoveTo(f.p);
            bool pen=s.context && s.penOn && PointerHistory.Pen(state.kind) && (state.kind[0]=='p'?s.prOn:s.aeOn);
            if (!s.reduced)
            {
                if ((f.taps&1)!=0 && (pen || s.ripple && !(s.pickOn && PointerHistory.Picker(state.kind))))
                    StartRing(f,s,now,scale,false,pen);
                if (s.ripple && s.context && (f.taps&2)!=0) StartRing(f,s,now,scale,true);
            }
            if(s.followRipple)
                foreach(Ring w in rings)
                    if(w!=null && w.penBorder==null) { w.point=f.p; w.scale=scale; }
            // Chain waves in their existing front-to-back order instead of competing for the first slot.
            IntPtr above=pointer.Handle;
            for(int i=rings.Length-1;i>=0;i--)
            {
                Ring w=rings[i];
                if (w==null || w.color==null) continue;
                Layer l=w.layer;
                l.Capture(hideFromCapture);
                if(!paint)
                {
                    if(s.followRipple && w.penBorder==null)l.MoveTo(w.point);
                    continue;
                }
                l.Begin(w.scale,76);
                if (!s.reduced && (w.penBorder!=null ?
                    s.context && (s.aeOn || s.prOn) && s.penOn && Wave.Pen(l.bits,l.width,l.stride,w.scale,now-w.start,w.diameter,w.color,w.penBorder,s.edge) :
                    s.ripple && Wave.Draw(l.bits,l.width,l.stride,w,rings,now)))
                {
                    l.Present(w.point,above);
                    above=l.Handle;
                    presented=true;
                }
                else { l.Hide(); w.color=null; }
            }
            if(history!=null)history.Sample(state.kind,state.motion,s,now,scale,f.p,rings);
            moving=changed; lastScale=scale; last=s; previous=f.p;
            return presented;
        }
        internal bool AnyVisible()
        {
            foreach (Ring w in rings) if (w!=null && w.layer.visible) return true;
            return pointer.visible;
        }
        public void Dispose()
        {
            sampler.Dispose();
            pointer.Dispose();
            foreach (Ring w in rings) if (w!=null) w.layer.Dispose();
        }
    }

    internal sealed class Engine : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int l,t,r,b; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref XY p);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out Rect bounds);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(XY point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flags);
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int period);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int period);

        internal static IntPtr RootAt(XY point) { return GetAncestor(WindowFromPoint(point),2); }

        internal static bool AdobeEnabled(Settings s,string app)
        {
            return s.context && (app=="ae" && s.aeOn || app=="pr" && s.prOn);
        }

        internal static string CustomCursor(AdobeCatalog catalog,string app,IntPtr cursor,Settings s,ref Input f,int pid=0)
        {
            if (!s.context) return null;
            string browser=catalog.BrowserCursor(cursor);
            if (browser=="col-resize" || browser=="row-resize")
            {
                f.angle=browser=="row-resize" ? Math.PI/2 : 0;
                return "resize";
            }
            if (browser=="pan")
            {
                f.panCursor=true;
                return "dot";
            }
            if (browser!=null) return browser;
            if (!AdobeEnabled(s,app)) return null;
            string kind=catalog.IdentifyResource(app,cursor,out f.prResource,pid);
            if(kind=="aeResizeHorizontal")f.timelineDrag=catalog.HorizontalHandle(cursor);
            f.prSelect=kind=="prSelect";
            if (kind=="aeSelect" || f.prSelect) return "dot";
            return kind ?? (catalog.Visible(cursor)?"dot":null);
        }

        internal static string ShellFallback(Pointers.Info info,bool taskbar)
        {
            return taskbar && (info.flags==0 || info.flags==1 && info.cursor==IntPtr.Zero) ? "dot" : null;
        }

        internal static bool InsideStudio(IntPtr window,IntPtr root,XY p)
        {
            return window!=IntPtr.Zero && window==root && InClient(window,p);
        }
        internal static bool OnScrollRail(IntPtr window,IntPtr root,XY p,int[] bounds)
        {
            return bounds!=null && bounds.Length==4 && window!=IntPtr.Zero && window==root &&
                ScreenToClient(window,ref p) && p.x>=bounds[0] && p.y>=bounds[1] && p.x<bounds[2] && p.y<bounds[3];
        }
        internal static bool InClient(IntPtr window,XY p)
        {
            Rect rect;
            return ScreenToClient(window,ref p) && GetClientRect(window,out rect)
                && p.x>=0 && p.y>=0 && p.x<rect.r && p.y<rect.b;
        }

        internal volatile Settings settings;
        internal volatile CursorHistory replay;
        internal volatile CursorDiagnostics diagnostics;
        internal IntPtr studio;
        internal volatile int[] scrollRail;
        readonly Action<string> onError;
        readonly Action<IntPtr,string> onStudioLanguage;
        readonly Thread thread;
        volatile bool stopping;
        internal Engine(Settings initial,Action<string> failed,Action<IntPtr,string> studioLanguage)
        {
            settings=initial; onError=failed; onStudioLanguage=studioLanguage;
            thread=new Thread(Run) { IsBackground=true, Name="hypr Cursor", Priority=ThreadPriority.AboveNormal };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        void Run()
        {
            try
            {
                using (var scene=new Scene())
                using (var mouse=new InputWindow())
                using (var volume=new VolumeMonitor())
                using (var visibility=new Visibility((en,ru)=>settings.T(en,ru)))
                using (var clock=new FrameClock())
                {
                    var shapes=new Pointers();
                    var adobe=new AdobeCatalog();
                    var shell=new ShellCursors(adobe.Fingerprint);
                    Settings applied=null;
                    var history=new PointerHistory();
                    var watch=Stopwatch.StartNew();
                    var display=new Display();
                    var policy=new SystemPolicy();
                    IntPtr blocked=IntPtr.Zero;
                    double last=0, retry=0, fastUntil=0, lastAngle=0, checkGuard=1000;
                    XY previous=new XY();
                    bool timing=false,quietLast=true;
                    try
                    {
                        while (!stopping)
                        {
                            Application.DoEvents();
                            if (scene.pointer.SettingsChanged)
                            {
                                scene.pointer.SettingsChanged=false;
                                shapes=new Pointers();
                                blocked=IntPtr.Zero; retry=0;
                            }
                            Settings s=settings;
                            if (applied==null || s.bindings!=applied.bindings) adobe.SetBindings(s.bindings);
                            applied=s;
                            double now=watch.Elapsed.TotalMilliseconds, dt=(now-last)/1000;
                            var historyBuffer=replay;
                            if(historyBuffer!=null && !scene.pointer.visible)historyBuffer.Expire(now);
                            last=now;
                            if (now>=checkGuard) { visibility.CheckGuard(); checkGuard=now+1000; }
                            Input f=new Input {screenshot=mouse.ScreenshotPressed(s)};
                            int menuRole=0;
                            bool video=false,paused=true,localPointer=false,desktop=false;
                            IntPtr target=IntPtr.Zero, root=IntPtr.Zero, focus=IntPtr.Zero;
                            Pointers.Info info=new Pointers.Info();
                            bool positionChanged=false;
                            if (s.enabled && Pointers.Read(out info))
                            {
                                f.p=info.point;
                                f.left=mouse.PrimaryDown;
                                string kind=shapes.Identify(info,out f.angle);
                                bool arrow=kind=="dot";
                                bool horizontal=kind=="resize" && f.angle==0;
                                if (kind!=null) lastAngle=f.angle;
                                else f.angle=lastAngle;
                                IntPtr window=Interlocked.CompareExchange(ref studio,IntPtr.Zero,IntPtr.Zero);
                                target=WindowFromPoint(f.p);
                                root=GetAncestor(target,2);
                                positionChanged=f.p.x!=previous.x || f.p.y!=previous.y;
                                if (blocked!=IntPtr.Zero && (root!=blocked || positionChanged &&
                                    scene.pointer.Blocker!=IntPtr.Zero && !Layer.Covers(scene.pointer.Blocker,f.p)))
                                    blocked=IntPtr.Zero;
                                focus=GetForegroundWindow();
                                var panel=info.flags==1 && info.cursor!=IntPtr.Zero ?
                                    shell.NativePanel(root,focus,f.p) : ShellCursors.Panel.Desktop;
                                paused=policy.Pause(s,root,focus,now);
                                if(!paused)s=policy.Active;
                                localPointer=!(EyeSampler.Supported && (s.hideScreenshots || s.hideVideo)) && InsideStudio(window,root,f.p);
                                desktop=!paused && !localPointer && panel==ShellCursors.Panel.Desktop;
                                if(!paused && (panel==ShellCursors.Panel.Shell || panel==ShellCursors.Panel.Overlay))
                                    menuRole=shapes.MenuRole(info.cursor);
                                if(!paused && panel==ShellCursors.Panel.Overlay && kind==null && !f.left)
                                    kind=shapes.ShellCopy(info.cursor);
                                if (paused)
                                {
                                    shell.Reset();
                                    mouse.browser.Clear();
                                }
                                else if (panel==ShellCursors.Panel.Shell || panel==ShellCursors.Panel.Other)
                                {
                                    shell.Reset();
                                }
                                else if (s.context && s.shortcutsOn && !s.reduced && shapes.IsCross(info) && policy.Snipping &&
                                    (root!=blocked || now>=retry))
                                {
                                    // The snipping overlay owns the drag, so don't trigger a click or hold.
                                    f.kind="dot";
                                    f.snipping=f.cancelTyping=true;
                                    f.left=false;
                                    mouse.Clear(); shell.Reset(); history.Clear();
                                }
                                else if (shell.Allow(s,info,target,root,f.left,ref kind,now,
                                    f.left && kind==null && s.context && (s.aeOn || s.prOn) ? mouse.AdobeApp(root) : null) &&
                                    (shell.MissingPointer || root!=blocked || now>=retry) &&
                                    !localPointer)
                                {
                                    if (kind==null && info.flags==1 && info.cursor!=IntPtr.Zero && s.context)
                                    {
                                        kind=CustomCursor(adobe,mouse.AdobeApp(root),info.cursor,s,ref f,mouse.AdobePid);
                                        if(kind=="resize")lastAngle=f.angle;
                                    }
                                    if (kind==null) kind=ShellFallback(info,scene.pointer.IsShell(root));
                                    // CEP numeric fields use CSS ew-resize. Chromium's col-resize is a separate resource.
                                    string cep=horizontal && s.context ? mouse.CepNumber(target,root,s) : null;
                                    if(cep!=null)kind=cep;
                                    mouse.ReadPointer(ref f);
                                    f.kind=kind;
                                    mouse.CheckTimelineDrag(ref f,target,root);
                                    if(s.context && s.aeOn && root==focus && mouse.SpaceDown && mouse.AdobeApp(root)=="ae")
                                        history.PlaybackKey(now);
                                    if (history.HasTool || kind!=null && !arrow)
                                    {
                                        bool active=s.context && history.ToolEnabled(s,kind) && !(root==focus && (arrow || f.left) && mouse.Selecting);
                                        bool centering=active && root==focus && (kind=="aeCamera" || kind=="aeOrbit") && mouse.Centering;
                                        bool uninterrupted=root==focus && !history.ChangedFocus(focus) && !f.activity && f.taps==0 && f.wheel==0 && !f.middle;
                                        kind=history.ResolveTool(kind,arrow && active,target,f.p,now,active && f.left && focus==root,
                                            centering,root,f.timelineDrag,uninterrupted,cep!=null);
                                    }
                                    f.cancelTyping=history.ChangedFocus(focus);
                                    bool typing=!f.cancelTyping && scene.IsTyping(s,now);
                                    f.kind=history.Candidate(kind,info,root,focus,now,typing);
                                    if (f.kind!=null)
                                    {
                                        mouse.Read(ref f,s,now,target,root,typing,focus,policy.Executable);
                                        // WebView redirects the wheel on this rail after the native hook sees it.
                                        if(f.wheel!=0 && OnScrollRail(window,root,f.p,scrollRail)) f.horizontal=true;
                                        if (!history.Accept(f,kind==null,root,focus,now,typing)) f.kind=null;
                                    }
                                }
                                // The fullscreen player decides when to hide the pointer.
                                if(!paused && f.kind==null && s.browserVideoOn && s.context && !s.reduced && !f.left &&
                                    scene.pointer.visible && panel==ShellCursors.Panel.Desktop && (info.flags&~1)==0 &&
                                    mouse.browser.Video(root,focus,f.p))
                                    video=info.flags==0 || info.cursor==IntPtr.Zero || kind==null && !adobe.Visible(info.cursor);
                                if(positionChanged || f.activity)fastUntil=now+180;
                                previous=f.p;
                            }
                            else shell.Reset();
                            mouse.ReadSignals(ref f,s,now,focus,paused,localPointer);
                            mouse.TrackNumber(ref f,!paused && !localPointer && s.context ? root : IntPtr.Zero,focus);
                            if(localPointer && f.language!=null)onStudioLanguage(root,f.language);
                            bool needTiming=s.enabled && !clock.HighResolution;
                            if (needTiming!=timing)
                            {
                                if (needTiming) timeBeginPeriod(1); else timeEndPeriod(1);
                                timing=needTiming;
                            }
                            if(f.kind!=null || menuRole!=0)
                            {
                                display.Update(f.p,now,scene.pointer.DisplayChanged);
                                scene.pointer.DisplayChanged=false;
                            }
                            f.volume=volume.Read(s.enabled && s.context && s.volumeOn && !s.reduced,now);
                            double hz=display.refresh>0?Math.Round(display.refresh):120;
                            bool presented=false;
                            // Frame shows the layer. Check hidden retries first so the native arrow never gets a flashing dot.
                            bool ready=f.kind!=null && (scene.pointer.visible || shell.MissingPointer || scene.pointer.CheckOrder(root,f.p));
                            if (f.kind==null)
                            {
                                scene.Capture(s,now,f.screenshot);
                                if (desktop && blocked!=IntPtr.Zero && root==blocked && now<retry)
                                    menuRole=shapes.CoveredRole(info,s,scene.pointer.Blocker);
                                visibility.Menu(menuRole,s,display.scale);
                                visibility.Cover(false);
                                if(!video || !scene.ShrinkVideo(f.p,now,hz,out presented) || !scene.pointer.EnsureAbove(root,now))
                                { scene.Hide(); mouse.Clear(mouse.browser.CanResume(root,now)); history.Clear(); }
                            }
                            else if (ready)
                            {
                                if (s.context && !shell.MissingPointer && !f.snipping)
                                    mouse.Refine(ref f,target,f.kind=="move" && AdobeEnabled(s,mouse.AdobeApp(root)));
                                scene.history=historyBuffer;
                                if(positionChanged && dt*hz>1.5 && !quietLast && !scene.pointer.NeedsRedraw)
                                    scene.Relocate(f.p,s.followRipple);
                                presented=scene.Frame(f,s,now,dt,display.scale,f.browser?root:target,hz);
                                scene.history=null;
                                // A slow frame can leave the bitmap behind the mouse. Refresh only its screen position.
                                if(positionChanged && f.taps==0 && !f.left && !f.middle && f.wheel==0 && !f.snipping &&
                                    watch.Elapsed.TotalMilliseconds-now>500/hz)
                                {
                                    Pointers.Info latest;
                                    if(Pointers.Read(out latest) && latest.flags==info.flags && latest.cursor==info.cursor &&
                                        (latest.point.x!=f.p.x || latest.point.y!=f.p.y) && WindowFromPoint(latest.point)==target &&
                                        Display.At(latest.point)==display.monitor)
                                        scene.Relocate(latest.point,s.followRipple);
                                }
                            }
                            if (f.kind!=null)
                            {
                                // Verify again after presenting before hiding the system pointer.
                                if (ready && scene.pointer.EnsureAbove(root,now))
                                {
                                    if(f.language!=null)mouse.LanguageShown();
                                    blocked=IntPtr.Zero;
                                    visibility.Cover(!shell.MissingPointer);
                                    visibility.Menu(0,s,display.scale);
                                }
                                else
                                {
                                    // Keep the native dot until the overlay is confirmed above the panel again.
                                    int fallback=desktop ? shapes.CoveredRole(info,s,scene.pointer.Blocker) : menuRole;
                                    visibility.Menu(fallback,s,display.scale);
                                    visibility.Cover(false);
                                    if (!shell.MissingPointer)
                                    {
                                        blocked=root; retry=now+(menuRole!=0?100:scene.pointer.IsShell(root)?8:50);
                                        scene.Hide(); history.Clear();
                                    }
                                }
                            }
                            bool animating=scene.Animating;
                            bool quiet=s.enabled && now>=fastUntil && !animating && !f.left && !f.middle;
                            quietLast=quiet;
                            int rate=quiet?display.quiet:now<fastUntil?display.active:display.steady;
                            bool saving=s.enabled && policy.Saving(s,now);
                            var meter=diagnostics;
                            if(meter!=null)meter.Tick(presented,scene.pointer.visible,quiet,display.refresh,
                                !saving && (positionChanged || animating),
                                !paused && !localPointer && blocked!=IntPtr.Zero && root==blocked && now<retry ? scene.pointer.Blocker : IntPtr.Zero);
                            clock.Wait(!s.enabled?20:SystemPolicy.Rate(rate,saving,quiet),quiet,s.enabled && !quiet && !saving);
                        }
                    }
                    finally { if (timing) timeEndPeriod(1); }
                }
            }
            catch (Exception ex) { if (!stopping) onError(ex.Message); }
        }
        public void Dispose()
        {
            stopping=true;
            thread.Join(2000);
        }
    }
}
