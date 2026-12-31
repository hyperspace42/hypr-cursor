using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Hypr
{
    internal sealed class ShellCursors
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,int flag);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowBand(IntPtr h,out uint band);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int count);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr root,IntPtr prev,string name,string text);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr module,IntPtr id,int type,int w,int h,int flags);
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr cursor);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Icon
        {
            public int size,icon,x,y;
            public IntPtr mask,color;
            public ushort id;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string module;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetIconInfoEx(IntPtr cursor,ref Icon info);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);

        enum Effect { Other, Forbidden, File, Move, Copy, Link, Arrow, Transparent, Empty }
        static Effect DragEffect(int id)
        {
            if(id==105)return Effect.Arrow;
            if(id==104 || id==1003 || id==1004)return Effect.Copy;
            if(id==2 || id==5)return Effect.Move;
            if(id==4 || id==7)return Effect.Link;
            return id==1 ? Effect.Forbidden : id==3 || id==6 ? Effect.Copy : Effect.File;
        }
        readonly int dx=Math.Max(1,GetSystemMetrics(68)), dy=Math.Max(1,GetSystemMetrics(69));
        readonly StringBuilder name=new StringBuilder(80);
        readonly Dictionary<string,Effect> effects=new Dictionary<string,Effect>();
        readonly IntPtr forbidden=LoadImage(IntPtr.Zero,(IntPtr)32648,2,0,0,0x8040); // Shared IDC_NO.
        readonly Func<IntPtr,string> fingerprint;
        XY origin;
        int source;
        uint sourceThread;
        double dropUntil, copyUntil, emptySince=-1;
        bool held=true, moved, dragging, layerDrag, archive;
        IntPtr lastCursor,pressRoot;
        Effect effect;
        internal bool MissingPointer { get; private set; }

        static IntPtr DragCursor(int id,int size)
        {
            IntPtr module=GetModuleHandle(id>=1000?"shell32.dll":id>=100?"comctl32.dll":"ole32.dll");
            return module==IntPtr.Zero ? IntPtr.Zero : LoadImage(module,(IntPtr)id,2,size,size,0);
        }

        internal ShellCursors(Func<IntPtr,string> fingerprint)
        {
            this.fingerprint=fingerprint;
            // OLE 1 is forbidden. 2..4 and 5..7 are move, copy and link in two colour depths.
            foreach (int size in new[]{0,GetSystemMetrics(13)})
            foreach (int id in new[]{1,2,3,4,5,6,7,104,105,1003,1004})
            {
                IntPtr cursor=DragCursor(id,size);
                if (cursor==IntPtr.Zero) continue;
                try
                {
                    string hash=AdobeCatalog.Capture(cursor);
                    if (hash.Length!=0) effects[hash]=DragEffect(id);
                }
                finally { DestroyCursor(cursor); }
            }
        }

        Effect Identify(IntPtr cursor)
        {
            if (cursor==IntPtr.Zero) return Effect.Empty;
            if (cursor==forbidden) return Effect.Forbidden;
            if (lastCursor==cursor) return effect;
            lastCursor=cursor;
            // The same OLE resource can rasterise differently on the next monitor.
            var info=new Icon {size=Marshal.SizeOf(typeof(Icon))};
            if (GetIconInfoEx(cursor,ref info))
            {
                if (info.mask!=IntPtr.Zero) DeleteObject(info.mask);
                if (info.color!=IntPtr.Zero) DeleteObject(info.color);
                string library=Path.GetFileName(info.module);
                if (String.Equals(library,"ole32.dll",StringComparison.OrdinalIgnoreCase) && info.id>=1 && info.id<=7)
                    return effect=DragEffect(info.id);
                if (String.Equals(library,"comctl32.dll",StringComparison.OrdinalIgnoreCase) && (info.id==104 || info.id==105))
                    return effect=DragEffect(info.id);
                if (String.Equals(library,"shell32.dll",StringComparison.OrdinalIgnoreCase))
                {
                    if (info.id==1003 || info.id==1004) return effect=Effect.Copy;
                    if (info.id==1005) return effect=Effect.Transparent;
                }
            }
            string hash=fingerprint(cursor);
            Effect found;
            if (effects.TryGetValue(hash,out found)) return effect=found;
            return effect=hash.Length==0 ? Effect.Empty : Effect.Other;
        }

        string Class(IntPtr h)
        {
            return GetClassName(h,name,name.Capacity)>0 ? name.ToString() : "";
        }

        IntPtr lastHit,lastFocus;
        internal enum Panel { Desktop, Overlay, Shell, Other }
        Panel hitPanel,focusPanel;
        bool canReadBand=true;
        internal static bool ShellPanel(string owner,string host)
        {
            switch(owner.ToLowerInvariant())
            {
                case "startmenuexperiencehost": case "shellexperiencehost": case "shellhost":
                case "searchhost": case "searchapp": case "searchui": return true;
                case "explorer":
                    return host=="Shell_TrayWnd" || host=="Shell_SecondaryTrayWnd" ||
                        host=="NotifyIconOverflowWindow" || host=="TaskListThumbnailWnd" || host=="#32768" ||
                        host=="Windows.UI.Core.CoreWindow" || host=="Xaml_WindowedPopupClass" ||
                        host=="Microsoft.UI.Content.PopupWindowSiteBridge" || host=="TopLevelWindowForOverflowXamlIsland" ||
                        host=="XamlExplorerHostIslandWindow" || host=="Windows.UI.Composition.DesktopWindowContentBridge";
                default: return false;
            }
        }
        uint? Band(IntPtr h)
        {
            if(canReadBand)
            {
                uint band;
                try { if(GetWindowBand(h,out band))return band; }
                catch(EntryPointNotFoundException) { canReadBand=false; }
            }
            return null;
        }
        static Panel ShellRoute(uint? band)
        {
            return band<=1 ? Panel.Overlay : Panel.Shell;
        }
        Panel SystemLayer(IntPtr h)
        {
            if(h==IntPtr.Zero)return Panel.Other;
            int pid;
            if(GetWindowThreadProcessId(h,out pid)!=0)
            {
                try
                {
                    using(var p=Process.GetProcessById(pid))
                        if(ShellPanel(p.ProcessName,Class(h)))return Panel.Shell;
                }
                catch(ArgumentException) { }
                catch(InvalidOperationException) { }
                catch(System.ComponentModel.Win32Exception) { }
            }
            // Some shell windows sit in a band above desktop TOPMOST and never appear in GW_HWNDPREV.
            return Band(h)>1 ? Panel.Other : Panel.Desktop;
        }
        internal Panel NativePanel(IntPtr root,IntPtr focus,XY point)
        {
            if(root==IntPtr.Zero)return Panel.Other;
            if(root!=lastHit) { lastHit=root;hitPanel=SystemLayer(root); }
            if(hitPanel==Panel.Other)return Panel.Other;
            // Opening Start promotes the existing taskbar HWND to a higher band, even under a stationary mouse.
            Panel hit=hitPanel==Panel.Shell ? ShellRoute(Band(root)) : Panel.Desktop;
            if(hit==Panel.Shell || focus==root || focus==IntPtr.Zero)return hit;
            if(focus!=lastFocus) { lastFocus=focus;focusPanel=SystemLayer(focus); }
            if(focusPanel==Panel.Desktop || !Layer.Covers(focus,point))return hit;
            if(focusPanel==Panel.Other)return Panel.Other;
            return ShellRoute(Band(focus))==Panel.Shell ? Panel.Shell : hit;
        }

        static bool Commander(string host)
        {
            return host.StartsWith("HwndWrapper[OneCommander.exe;",StringComparison.OrdinalIgnoreCase);
        }
        static bool Owner(string host,string process)
        {
            return String.Equals(process,Commander(host)?"OneCommander":"explorer",StringComparison.OrdinalIgnoreCase);
        }
        static bool ArchiveManager(string process)
        {
            switch(process.ToLowerInvariant())
            {
                case "nanazip.modern.filemanager": case "nanazip": case "7zfm": case "winrar": return true;
                default: return false;
            }
        }
        int Source(IntPtr target,IntPtr root,bool basic)
        {
            string host=Class(root);
            bool list=false;
            if (!Commander(host))
            {
                // Exclude Explorer's address bar, rename controls and tabs.
                string leaf=Class(target);
                if (host!="CabinetWClass" && host!="ExploreWClass" && host!="Progman" && host!="WorkerW")
                {
                    if(leaf!="SysListView32" && leaf!="NanaZip::Panel" && leaf!="7-Zip::Panel" && leaf!="RarFileList")return 0;
                    list=true;
                }
                else if (leaf=="DirectUIHWND")
                {
                    for (int i=0;i<12 && target!=IntPtr.Zero && target!=root && Class(target)!="SHELLDLL_DefView";i++)
                        target=GetAncestor(target,1);
                    if (target==IntPtr.Zero || target==root || Class(target)!="SHELLDLL_DefView") return 0;
                }
                else if (leaf!="SysListView32" && leaf!="SHELLDLL_DefView" && leaf!="SysTreeView32") return 0;
            }
            int pid;
            uint thread=GetWindowThreadProcessId(root,out pid);
            if (thread==0) return 0;
            try
            {
                using (var p=Process.GetProcessById(pid))
                    if (list ? !ArchiveManager(p.ProcessName) : !Owner(host,p.ProcessName)) return 0;
                archive=list;
                if (basic && Engine.InClient(root,origin)) sourceThread=thread;
                return pid;
            }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
            catch (System.ComponentModel.Win32Exception) { return 0; }
        }

        bool DragImage()
        {
            IntPtr h=IntPtr.Zero;
            int pid;
            while ((h=FindWindowEx(IntPtr.Zero,h,"SysDragImage",null))!=IntPtr.Zero)
                if (IsWindowVisible(h) && GetWindowThreadProcessId(h,out pid)!=0 && pid==source) return true;
            return false;
        }

        internal void Reset()
        {
            held=true; moved=dragging=layerDrag=MissingPointer=false; source=0; lastCursor=pressRoot=IntPtr.Zero;
            emptySince=-1; sourceThread=0; copyUntil=0; archive=false;
        }

        // False keeps Windows in control, even over an Adobe window or taskbar.
        internal bool Allow(Settings s,Pointers.Info info,IntPtr target,IntPtr root,bool down,ref string kind,double now=0,string adobe=null)
        {
            MissingPointer=false;
            if (!down)
            {
                source=0; moved=false; sourceThread=0; emptySince=-1;
                if ((dragging || layerDrag) && held) dropUntil=now+120;
                if (now>=dropUntil) dragging=layerDrag=archive=false;
            }
            else if (!held)
            {
                dragging=layerDrag=archive=false;
                pressRoot=root;
                lastCursor=IntPtr.Zero;
                origin=info.point;
                bool basic=kind=="dot" || kind=="link";
                source=basic || kind==null ? Source(target,root,basic) : 0;
            }
            held=down;
            if (!s.enabled || (info.flags&~1)!=0) { Reset(); return false; }
            if(!down || !s.context || kind!=null && kind!="dot")copyUntil=0;
            if (kind!=null) { emptySince=-1; layerDrag=false; }
            if (kind=="busy") return s.context && s.busyOn;
            if (kind=="working") return s.context && s.workingOn;
            bool drag=down || dragging || layerDrag;
            Effect glyph=drag && kind==null ? Identify(info.cursor) : Effect.Other;
            if(glyph==Effect.Arrow && !archive && source==0)glyph=Effect.Other;
            bool missing=info.flags==0 || glyph==Effect.Empty || glyph==Effect.Transparent;
            // OLE may retain the last cursor handle while hiding it, even for a drag from an unknown source.
            if (dragging && missing)
            {
                MissingPointer=true;
                kind=down && s.context && now<copyUntil ? "prCursorID-5" : "dot";
                return true;
            }
            if ((info.cursor!=IntPtr.Zero && info.cursor==forbidden) || glyph==Effect.Forbidden)
            {
                emptySince=-1; copyUntil=0; dragging=layerDrag=false;
                if(info.flags!=1 || !s.context)return false;
                kind="forbidden";
                return true;
            }
            if (!drag) return true;
            if (!missing) emptySince=-1;
            // AE uses the dashed OLE move arrow, then can hide it for the rest of a stationary hold.
            layerDrag=s.context && s.aeOn && root!=IntPtr.Zero && root==pressRoot &&
                (down ? adobe=="ae" : layerDrag) && (glyph==Effect.Move || layerDrag && missing);
            if(layerDrag)
            {
                copyUntil=0;
                dragging=false;
                MissingPointer=missing;
                kind=down?"aeLayerMove":"dot";
                return true;
            }
            if(glyph==Effect.Link)
            {
                copyUntil=0;
                if(!s.context || !s.linkDragOn || s.reduced || missing){dragging=false;return false;}
                dragging=down;
                kind=down?"dropLink":"dot";
                return true;
            }
            // Archive managers may offer a move when handing off extracted temporary files.
            bool fileArrow=s.context && (archive && glyph==Effect.Move || glyph==Effect.Arrow);
            if (!down)
            {
                // OLE may restore the real pointer a few frames after button-up.
                if (!missing && (glyph==Effect.Copy && s.context || fileArrow)) { kind="dot"; return true; }
                if (!missing) { dragging=false; return true; }
                MissingPointer=true;kind="dot";return true;
            }
            // Bridge only neutral frames between copy reports. An explicit effect wins immediately.
            if(glyph==Effect.Copy && (!missing || archive) && s.context)copyUntil=now+120;
            else if(glyph==Effect.Move || glyph==Effect.File || !missing && kind!="dot" && !fileArrow)copyUntil=0;
            if(now<copyUntil || fileArrow)
            {
                kind=now<copyUntil?"prCursorID-5":"dot";
                dragging=true;
                MissingPointer=missing;
                return true;
            }
            if (adobe=="pr" && s.context && s.prOn && !missing && kind==null && glyph==Effect.Other)
            {
                dragging=false;
                return true;
            }
            if (glyph==Effect.Copy || glyph==Effect.Move) glyph=Effect.File;
            if (source==0) { dragging=false; return glyph!=Effect.File && glyph!=Effect.Transparent; }
            moved|=Math.Abs(info.point.x-origin.x)>=dx || Math.Abs(info.point.y-origin.y)>=dy;
            if (!moved && !missing) return kind!=null;
            // An opaque, unfamiliar application cursor must keep its own semantics.
            if (kind==null && !missing && glyph!=Effect.File) { dragging=false; return false; }
            if (kind!=null && kind!="dot" && kind!="link" && kind!="move") return true;
            bool confirmed=moved && (glyph==Effect.File || glyph==Effect.Transparent || (missing && dragging) || DragImage());
            // WPF can hide the pointer throughout a drag without creating a SysDragImage.
            if (!confirmed && moved && missing && sourceThread!=0)
            {
                if (emptySince<0) emptySince=now;
                confirmed=now-emptySince>=60 && InputWindow.CanDragFiles(sourceThread);
            }
            if (!confirmed && !missing) { dragging=false; return true; }
            dragging=confirmed;
            MissingPointer=missing;
            if (!missing) return kind=="dot";
            kind="dot";
            return true;
        }

        static void ArchiveDragTest()
        {
            if(!ArchiveManager("NanaZip.Modern.FileManager") || !ArchiveManager("7zFM") || !ArchiveManager("WinRAR") ||
                ArchiveManager("NanaZip.Universal.Console") || ArchiveManager("AfterFX"))
                throw new InvalidOperationException("Archive manager process matching");
            var shell=new ShellCursors(AdobeCatalog.Capture){source=1,archive=true};
            var options=new Settings();
            var point=new XY(shell.dx+2,0);
            double now=0;
            Action<int,string> sample=(id,want)=>{
                IntPtr cursor=id==0 ? IntPtr.Zero : id>=32000 ? Pointers.LoadCursor(IntPtr.Zero,(IntPtr)id) : DragCursor(id,0);
                if(cursor==IntPtr.Zero && id!=0)
                {
                    if(id==104 || id==105)return;
                    throw new InvalidOperationException("Missing drag resource "+id);
                }
                try
                {
                    var info=new Pointers.Info {flags=id==0?0:1,cursor=cursor,point=point};
                    string kind=id==32512?"dot":null;
                    now+=16;
                    if(shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind,now)!=(want!=null) ||
                        kind!=want || shell.MissingPointer!=(id==0))
                        throw new InvalidOperationException("Archive cursor "+id+" at "+now+": "+kind+" vs "+want);
                }
                finally { if(id>0 && id<32000)DestroyCursor(cursor); }
            };
            const string plus="prCursorID-5";
            sample(3,plus); sample(0,plus); sample(32512,plus); sample(105,plus);
            now+=130;
            sample(32512,"dot"); sample(104,plus); sample(6,plus); sample(2,"dot");
            sample(5,"dot"); sample(105,"dot"); sample(6,plus); sample(1,"forbidden"); sample(32512,"dot");
            sample(3,plus); sample(4,"dropLink"); sample(7,"dropLink");
            options.linkDragOn=false;
            sample(4,null); sample(7,null);
            options.linkDragOn=true; sample(3,plus); sample(32513,null);
            sample(3,plus); sample(32648,"forbidden");
            options.context=false;
            sample(2,null); sample(6,null);
        }

        internal static void SelfTest()
        {
            ArchiveDragTest();
            const string core="Windows.UI.Core.CoreWindow";
            if(!ShellPanel("StartMenuExperienceHost",core) || !ShellPanel("ShellExperienceHost",core) ||
                !ShellPanel("explorer","Xaml_WindowedPopupClass") || !ShellPanel("explorer","Shell_TrayWnd") ||
                !ShellPanel("explorer","Shell_SecondaryTrayWnd") || !ShellPanel("explorer","NotifyIconOverflowWindow") ||
                !ShellPanel("explorer","TaskListThumbnailWnd") || !ShellPanel("explorer","#32768") ||
                !ShellPanel("SearchHost",core) || !ShellPanel("SearchUI",core) || !ShellPanel("SearchApp",core) ||
                ShellPanel("Editor","Shell_TrayWnd") || ShellPanel("Editor","#32768") ||
                ShellPanel("explorer","CabinetWClass") || ShellPanel("Editor",core))
                throw new InvalidOperationException("Recognize taskbars, Start, Search and shell flyouts only");
            if(ShellRoute(1)!=Panel.Overlay || ShellRoute(6)!=Panel.Shell || ShellRoute(7)!=Panel.Shell ||
                ShellRoute(null)!=Panel.Shell || ShellRoute(0)!=Panel.Overlay)
                throw new InvalidOperationException("Choose the live overlay only in desktop bands");
            var pointers=new Pointers();
            foreach(double dpi in new[]{1,1.25,1.5,2,5})
            {
                string first=null;
                foreach(string color in new[]{"#161616","#ffffff"})
                {
                    IntPtr dot=Layer.MenuDot(new Settings {size=8,color=color},dpi);
                    var icon=new Icon {size=Marshal.SizeOf(typeof(Icon))};
                    try
                    {
                        string hash=AdobeCatalog.Capture(dot);
                        if(dot==IntPtr.Zero || pointers.MenuRole(dot)!=0 || hash=="" || hash==first ||
                            !GetIconInfoEx(dot,ref icon) || icon.icon!=0 || icon.x!=16*dpi || icon.y!=icon.x)
                            throw new InvalidOperationException("Shell dot colour or hotspot at "+dpi);
                        first=hash;
                    }
                    finally
                    {
                        if(dot!=IntPtr.Zero)DestroyCursor(dot);
                        if(icon.mask!=IntPtr.Zero)DeleteObject(icon.mask);
                        if(icon.color!=IntPtr.Zero)DeleteObject(icon.color);
                    }
                }
            }
            var shell=new ShellCursors(AdobeCatalog.Capture);
            var options=new Settings();
            string kind;
            var info=new Pointers.Info { flags=1,point=new XY(shell.dx+1,0) };
            foreach (string state in new[]{"busy","working"})
            {
                foreach (bool context in new[]{false,true})
                foreach (bool enabled in new[]{false,true})
                {
                    options.context=context;
                    options.busyOn=state=="busy" ? enabled : !enabled;
                    options.workingOn=state=="working" ? enabled : !enabled;
                    kind=state;
                    if (shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,false,ref kind)!=(context&&enabled))
                        throw new InvalidOperationException("Native cursor override: "+state);
                }
            }
            const string wpf="HwndWrapper[OneCommander.exe;;example]";
            if (!Owner(wpf,"OneCommander") || Owner(wpf,"OneCommanderConnector") ||
                Owner("HwndWrapper[Other.exe;;example]","OneCommander") || Owner("CabinetWClass","AfterFX"))
                throw new InvalidOperationException("File manager context");
            foreach (int side in new[]{0,48})
            foreach(int id in new[]{1,2,3,4,5,6,7,1003,1004})
            {
                info.cursor=DragCursor(id,side);
                if (id>=1000 && info.cursor==IntPtr.Zero) continue;
                if (info.cursor==IntPtr.Zero) throw new InvalidOperationException("OLE cursor unavailable: "+id);
                try
                {
                    bool plus=id==3 || id==6 || id==1003 || id==1004;
                    if(id==2 || id==5)
                    {
                        IntPtr ae=(IntPtr)7;
                        shell.Reset(); shell.held=false; kind="move";
                        shell.Allow(options,new Pointers.Info{flags=1},ae,ae,true,ref kind);
                        kind=null;
                        if(shell.Allow(options,info,ae,(IntPtr)8,true,ref kind,10,"ae"))
                            throw new InvalidOperationException("External drag treated as layer reorder");
                        options.aeOn=false;
                        if(shell.Allow(options,info,ae,ae,true,ref kind,15,"ae"))
                            throw new InvalidOperationException("AE layer replacement disabled");
                        options.aeOn=true;
                        if(!shell.Allow(options,info,ae,ae,true,ref kind,20,"ae") || kind!="aeLayerMove" || shell.MissingPointer)
                            throw new InvalidOperationException("AE layer move "+id+" at "+side);
                        foreach(int flag in new[]{0,1})
                        {
                            kind=null;
                            var gap=new Pointers.Info{point=info.point,flags=flag};
                            if(!shell.Allow(options,gap,ae,ae,true,ref kind,15000+flag,"ae") ||
                                kind!="aeLayerMove" || !shell.MissingPointer)
                                throw new InvalidOperationException("AE layer lost during stationary drag");
                        }
                        kind=null;
                        if(!shell.Allow(options,info,ae,ae,false,ref kind,15010) || kind!="dot" || shell.MissingPointer)
                            throw new InvalidOperationException("AE reorder release");
                    }
                    foreach (bool enabled in new[]{false,true})
                    foreach (bool premiere in new[]{false,true})
                    foreach (int source in new[]{0,1})
                    {
                        shell.Reset(); shell.source=source; shell.held=true;
                        options.context=enabled; options.prOn=premiere;
                        kind=null;
                        string expected=!enabled ? null : plus ? "prCursorID-5" : id==1 ? "forbidden" : id==4 || id==7 ? "dropLink" : null;
                        if(shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind,0,premiere?"pr":null)!=(expected!=null) ||
                            kind!=expected || shell.MissingPointer)
                            throw new InvalidOperationException("Windows drag cursor "+id+" at "+side);
                        if(enabled && (plus || id==4 || id==7))
                        {
                            foreach(var retained in new[]{info.cursor,IntPtr.Zero})
                            {
                                kind=null;
                                var gap=new Pointers.Info{point=info.point,cursor=retained,flags=0};
                                if(!shell.Allow(options,gap,IntPtr.Zero,IntPtr.Zero,true,ref kind,500) || kind!="dot" || !shell.MissingPointer)
                                    throw new InvalidOperationException("Hidden drag "+id+" from source "+source);
                            }
                            kind=null;
                            if(!shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind,510) || kind!=expected || shell.MissingPointer)
                                throw new InvalidOperationException("Drag did not recover "+id);
                        }
                        if(plus && enabled)
                        {
                            foreach(double ms in new[]{520,552,600})
                            {
                                kind=null;
                                if(!shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,false,ref kind,ms) || kind!="dot" || shell.MissingPointer)
                                    throw new InvalidOperationException("Copy cursor cut off its release: "+id);
                            }
                        }
                    }
                }
                finally { DestroyCursor(info.cursor); }
            }
            shell.Reset(); shell.source=1; shell.dragging=true;
            info.cursor=IntPtr.Zero; info.flags=0; kind=null;
            if (!shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind) || kind!="dot" || !shell.MissingPointer)
                throw new InvalidOperationException("OLE cursor gap");
            info.flags=1; kind=null;
            if (!shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind) || kind!="dot" || !shell.MissingPointer)
                throw new InvalidOperationException("Invisible native drag fallback");
            kind=null;
            if (!shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,false,ref kind) || kind!="dot" || !shell.MissingPointer)
                throw new InvalidOperationException("Drop cursor gap");
            shell.Reset(); shell.source=1;
            info.flags=2; kind=null;
            if (shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind))
                throw new InvalidOperationException("Suppressed input");
            shell.source=1;
            info.flags=1; info.cursor=shell.forbidden;
            if (info.cursor==IntPtr.Zero || !shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind) || kind!="forbidden")
                throw new InvalidOperationException("System no-drop cursor");
            options.context=false; kind=null;
            if (shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind))
                throw new InvalidOperationException("Keep native disabled no-drop");
            options.context=true;
            info.cursor=LoadImage(IntPtr.Zero,(IntPtr)32513,2,0,0,0x8040);
            if (shell.Allow(options,info,IntPtr.Zero,IntPtr.Zero,true,ref kind))
                throw new InvalidOperationException("Unrecognised visible drag cursor");
        }
    }
}
