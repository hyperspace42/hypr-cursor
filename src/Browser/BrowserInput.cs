using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using Accessibility;

namespace Hypr
{
    internal enum WebAction { None, Open, Close, Next, Previous, Load, Complete, ZoomIn, ZoomOut, ZoomReset }

    internal sealed class BrowserInput
    {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromPoint(XY point,
            [MarshalAs(UnmanagedType.Interface)] out IAccessible element, [MarshalAs(UnmanagedType.Struct)] out object child);
        delegate void WinEvent(IntPtr hook,uint id,IntPtr h,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,
            WinEvent callback,int process,int thread,int flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        const uint DocumentLoaded=0x105,DocumentReload=0x107; // IAccessible2 document events.
        readonly WinEvent notify;
        IntPtr root,hook;
        int pid;
        bool active,watchLoad,link;
        WebAction navigation,key;
        Task<bool> hit,hover;
        XY origin,last,hoverPoint;
        double pressedAt,hoverAt,lastRead;

        internal BrowserInput() { notify=OnDocument; }
        internal static bool Supported(string program)
        {
            switch(program.ToLowerInvariant())
            {
                case "chrome": case "helium": case "chromium": case "msedge": case "brave":
                case "vivaldi": case "opera": case "opera_gx": case "firefox": case "waterfox":
                case "zen": case "yandex": case "browser": case "thorium": case "librewolf": return true;
                default: return false;
            }
        }
        void OnDocument(IntPtr source,uint id,IntPtr window,int obj,int child,uint thread,uint time)
        {
            if(source==hook && IsWindowVisible(window) && GetAncestor(window,2)==root)
                navigation=id==DocumentReload?WebAction.Load:WebAction.Complete;
        }
        internal void Clear()
        {
            if(root==IntPtr.Zero)return;
            if(hook!=IntPtr.Zero)UnhookWinEvent(hook);
            hook=root=IntPtr.Zero;
            active=watchLoad=link=false;
            hoverAt=double.NegativeInfinity;
            key=navigation=WebAction.None;
            pressedAt=double.NegativeInfinity;
        }
        void Attach(IntPtr window)
        {
            Clear();
            root=window;
            pressedAt=double.NegativeInfinity;
            if(GetWindowThreadProcessId(window,out pid)==0)return;
            try { using(var p=Process.GetProcessById(pid))active=Supported(p.ProcessName); }
            catch(ArgumentException) { }
            catch(InvalidOperationException) { }
            catch(System.ComponentModel.Win32Exception) { }
        }
        // Only a primary click on a confirmed link can start a page-load cue.
        static bool IsLink(XY point,IntPtr window)
        {
            try
            {
                IAccessible item; object child;
                if(Engine.RootAt(point)!=window || AccessibleObjectFromPoint(point,out item,out child)!=0)
                    return false;
                for(int i=0;item!=null && i<20;i++)
                {
                    var role=(AccessibleRole)Convert.ToInt32(item.get_accRole(child??0));
                    if(role==AccessibleRole.Link)return true;
                    if(role==AccessibleRole.Document || role==AccessibleRole.Window)break;
                    if(Convert.ToInt32(child)==0)item=item.accParent as IAccessible;
                    child=0;
                }
            }
            catch(Exception) { } // Navigation can remove the element mid-query.
            return false;
        }
        static readonly System.Threading.SemaphoreSlim providers=new System.Threading.SemaphoreSlim(2);
        static Task<bool> Query(XY point,IntPtr window)
        {
            // A stalled accessibility provider must neither queue clicks nor occupy every worker.
            if(!providers.Wait(0))return Task.FromResult(false);
            return Task.Run(()=>{
                try { return Resolve(point,window); }
                finally { providers.Release(); }
            });
        }
        static bool Resolve(XY point,IntPtr window)
        {
            if(IsLink(point,window))return true;
            if(Engine.RootAt(point)!=window)return false;
            // Chromium may initially expose just the document. UI Automation wakes its web tree.
            try
            {
                var item=AutomationElement.FromPoint(new System.Windows.Point(point.x,point.y));
                for(int i=0;item!=null && i<20;i++)
                {
                    var type=item.Current.ControlType;
                    if(type==ControlType.Hyperlink)return true;
                    if(type==ControlType.Button || type==ControlType.Edit)return false;
                    if(type==ControlType.Document || type==ControlType.Window)break;
                    item=TreeWalker.ControlViewWalker.GetParent(item);
                }
            }
            catch(Exception) { return false; }
            for(int i=1;i<=2;i++)
            {
                System.Threading.Thread.Sleep(35*i);
                if(IsLink(point,window))return true;
            }
            return false;
        }
        internal static WebAction Shortcut(Func<int,bool> down)
        {
            if(down(18) || down(91) || down(92))return WebAction.None;
            if(down(116))return WebAction.Load;
            if(!down(17))return WebAction.None;
            if(down(187) || down(107))return WebAction.ZoomIn;
            if(down(189) || down(109))return WebAction.ZoomOut;
            if(!down(16) && (down(48) || down(96)))return WebAction.ZoomReset;
            if(down(9))return down(16)?WebAction.Previous:WebAction.Next;
            if(down(84))return WebAction.Open;
            if(down(87) && !down(16))return WebAction.Close;
            return down(82)?WebAction.Load:WebAction.None;
        }
        internal static bool Enabled(WebAction action,Settings s)
        {
            switch(action)
            {
                case WebAction.Open: return s.browserOpenOn;
                case WebAction.Close: return s.browserCloseOn;
                case WebAction.Next: case WebAction.Previous: return s.browserSwitchOn;
                case WebAction.Load: case WebAction.Complete: return s.browserLoadOn;
                case WebAction.ZoomIn: case WebAction.ZoomOut: case WebAction.ZoomReset: return s.browserZoomOn;
                default: return false;
            }
        }
        internal bool Video(IntPtr window,IntPtr focus,XY point)
        {
            if(!active || window!=root || focus!=root || point.x!=last.x || point.y!=last.y)return false;
            return Layer.Fullscreen(root);
        }
        internal bool CanResume(IntPtr window,double now)
        {
            return active && window==root && now-lastRead<=120;
        }
        internal WebAction ReadShortcut(bool focused,Settings s,Func<int,bool> down)
        {
            var current=focused && (down(17) || down(116))?Shortcut(down):WebAction.None;
            // Releasing Shift before Tab must not animate a second switch in reverse.
            bool sameTab=(key==WebAction.Next || key==WebAction.Previous) &&
                (current==WebAction.Next || current==WebAction.Previous);
            bool fire=current!=key && !sameTab && Enabled(current,s);
            key=current;
            return fire?current:WebAction.None;
        }
        internal static WebAction WheelZoom(int delta,bool focused,Settings s)
        {
            if(delta==0 || !focused || !s.browserZoomOn)return WebAction.None;
            return delta<0 ? WebAction.ZoomIn : WebAction.ZoomOut;
        }
        internal void Read(ref Input f,Settings s,IntPtr window,IntPtr focus,double now,Func<int,bool> down,int zoomWheel)
        {
            if(s.reduced || !s.context || window==IntPtr.Zero ||
                !(s.browserOpenOn || s.browserCloseOn || s.browserSwitchOn || s.browserLoadOn || s.browserVideoOn || s.browserZoomOn || s.systemZoomOn && zoomWheel!=0))
            { Clear(); return; }
            if(window!=root)Attach(window);
            if(!active)return;
            lastRead=now;
            f.browser=true;
            last=f.p;
            if(watchLoad!=s.browserLoadOn)
            {
                if(hook!=IntPtr.Zero)UnhookWinEvent(hook);
                watchLoad=s.browserLoadOn;
                hook=watchLoad?SetWinEventHook(DocumentLoaded,DocumentReload,IntPtr.Zero,notify,pid,0,0):IntPtr.Zero;
            }
            f.web=navigation;
            navigation=WebAction.None;
            var shortcut=ReadShortcut(window==focus,s,down);
            if(zoomWheel!=0)shortcut=WheelZoom(zoomWheel,window==focus,s);
            if(shortcut!=WebAction.None)
            {
                f.web=shortcut;
                pressedAt=double.NegativeInfinity;
            }
            if(!watchLoad || f.middle || f.panCursor || f.escape || f.wheel!=0 || f.editing || (f.taps&6)!=0)
            {
                link=false;
                pressedAt=hoverAt=double.NegativeInfinity;
                return;
            }
            bool wasLink=link;
            link=f.kind=="link";
            if(f.web==WebAction.Complete)hoverAt=double.NegativeInfinity;
            if(link && !wasLink && !f.left && f.taps==0 && (hover==null || hover.IsCompleted))
            {
                hoverPoint=f.p;
                hoverAt=now;
                hover=Query(f.p,window);
            }
            if((f.taps&1)!=0)
            {
                pressedAt=double.NegativeInfinity;
                if(!(link || wasLink) || down(17) || down(16) || down(18))return;
                origin=f.p;
                pressedAt=now;
                bool cached=now-hoverAt<=450 && Math.Abs(f.p.x-hoverPoint.x)<=7 && Math.Abs(f.p.y-hoverPoint.y)<=7 &&
                    hover!=null && (!hover.IsCompleted || hover.Result);
                hit=cached?hover:Query(f.p,window);
                hoverAt=double.NegativeInfinity;
            }
            if(double.IsNegativeInfinity(pressedAt))return;
            double age=now-pressedAt;
            if(age>=1500 || f.left && (Math.Abs(f.p.x-origin.x)>8 || Math.Abs(f.p.y-origin.y)>8))
            {
                pressedAt=double.NegativeInfinity;
                return;
            }
            if(!hit.IsCompleted && age<350)return;
            if(hit.IsCompleted && hit.Result)
            {
                if(f.left)return;
                f.web=WebAction.Load;
            }
            pressedAt=double.NegativeInfinity;
        }
    }
}
