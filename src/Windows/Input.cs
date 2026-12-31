using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Hypr
{
    internal sealed class Pointers
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Info
        {
            public int size,flags;
            public IntPtr cursor;
            public XY point;
        }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref Info info);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out XY point);
        static readonly int infoSize=Marshal.SizeOf(typeof(Info));
        internal static bool Read(out Info info)
        {
            // Windows can clear cbSize on return. Supply it again for every frame.
            info=new Info { size=infoSize };
            if (GetCursorInfo(ref info)) return true;
            info=new Info();
            return GetCursorPos(out info.point);
        }
        [DllImport("user32.dll",EntryPoint="LoadCursorW")] internal static extern IntPtr LoadCursor(IntPtr module,IntPtr resource);
        readonly IntPtr cross=LoadCursor(IntPtr.Zero,(IntPtr)32515);
        internal bool IsCross(Info info) { return info.flags==1 && cross!=IntPtr.Zero && info.cursor==cross; }
        readonly Dictionary<IntPtr,int> ids=new Dictionary<IntPtr,int>();
        internal Pointers()
        {
            foreach (int id in new[]{32512,32513,32514,32650,32649,32646,32644,32645,32642,32643})
            {
                IntPtr h=LoadCursor(IntPtr.Zero,(IntPtr)id);
                if (h!=IntPtr.Zero) ids[h]=id;
            }
        }
        internal int MenuRole(IntPtr cursor)
        {
            int id;
            return ids.TryGetValue(cursor,out id) && MenuPointer.Supported(id) ? id : 0;
        }
        internal int CoveredRole(Info info,Settings s,IntPtr blocker)
        {
            // Only borrow a visible stock arrow. A private pointer can have the same pixels.
            return s.enabled && s.coveredDot && blocker!=IntPtr.Zero && info.flags==1 && MenuRole(info.cursor)==32512 ? 32512 : 0;
        }
        IntPtr shellCopy;
        string shellKind;
        internal string ShellCopy(IntPtr cursor)
        {
            if(cursor==IntPtr.Zero)return null;
            if(cursor==shellCopy)return shellKind;
            shellCopy=cursor;
            shellKind=null;
            // Some Explorer controls copy a stock cursor. Only accept an exact shape and hotspot match.
            string hash=AdobeCatalog.ExactCursor(cursor);
            if(hash.Length!=0)
                foreach(var entry in ids)
                    if(MenuPointer.Supported(entry.Value) && AdobeCatalog.ExactCursor(entry.Key)==hash)
                    {
                        shellKind=entry.Value==32512?"dot":entry.Value==32513?"text":"link";
                        break;
                    }
            return shellKind;
        }
        internal string Identify(Info info, out double angle)
        {
            angle=0;
            int id;
            // An unrecognized handle belongs to the application, even if it looks like an arrow.
            if (info.flags!=1 || !ids.TryGetValue(info.cursor,out id)) return null;
            switch(id)
            {
                case 32512: return "dot";
                case 32513: return "text";
                case 32514: return "busy";
                case 32650: return "working";
                case 32649: return "link";
                case 32646: return "move";
                case 32644: return "resize";
                case 32645: angle=Math.PI/2; return "resize";
                case 32642: angle=Math.PI/4; return "resize";
                case 32643: angle=-Math.PI/4; return "resize";
                default: return null;
            }
        }
    }

    internal struct Input
    {
        internal XY p;
        internal int navigation,caps;
        internal string language;
        internal string kind, shortcut, zoom, prResource;
        internal WebAction web;
        internal EditGesture gesture;
        internal VolumeChange volume;
        internal SystemCue systemCue;
        internal bool dropLink;
        internal bool ctrl,fastScroll;
        internal int numericMode;
        internal int? numberDelta;
        internal bool browser, prSelect, screenshot, snipping, timelineDrag;
        internal int taps, wheel;
        internal bool left, middle, horizontal, escape, activity, editing, enter, enterTap, panCursor, cancelTyping, undo;
        internal int chars;
        internal double angle;
    }

    // Windows can return hidden samples even after the pointer has started moving.
    internal sealed class PointerHistory
    {
        string previous, visible;
        XY point;
        IntPtr root, foreground;
        double lastKey=double.NegativeInfinity;
        double graceEnd,neutralEnd;
        bool hiddenByTyping, picked, penDrag;
        string aeTool;
        IntPtr aePanel;
        XY aePoint;
        double aeSeen, cameraUntil, playbackUntil, numberBorderUntil;
        IntPtr numberPanel;
        bool numberPressed,cepValue,toolDown,canRest,panHand;
        internal bool HasTool { get { return aeTool!=null || numberPanel!=IntPtr.Zero; } }

        internal static bool Pen(string kind) { return kind=="aePen" || kind=="aePenAdd" || kind=="prPen" || kind=="prPenAdd"; }
        internal static bool Picker(string kind) { return kind=="aePick" || kind=="prPick"; }
        internal bool ToolEnabled(Settings s,string kind)
        {
            string tool=Motion.Adobe(kind)?kind:aeTool;
            return tool!=null && tool[0]=='p'?s.prOn:s.aeOn;
        }
        internal void PlaybackKey(double now) { playbackUntil=now+95; }
        static bool RestingTool(string kind)
        {
            // Drop targets and status icons belong to an operation, not a persistent tool.
            return kind!="aeLayerMove" && kind!="aeDragDropCopy" && kind!="aeDragDropAlias" &&
                kind!="prFist" && kind!="prFistNo" && kind!="prNo" && kind!="prUIFInsert" &&
                !kind.StartsWith("prCursorID-",StringComparison.Ordinal);
        }
        internal string ResolveTool(string kind,bool arrow,IntPtr panel,XY p,double now,bool down=false,bool centering=false,
            IntPtr window=default(IntPtr),bool timelineHandle=false,bool quiet=true,bool cepHandle=false)
        {
            bool same=panel==aePanel && aePoint.x==p.x && aePoint.y==p.y;
            bool fallback=arrow && kind=="dot";
            if(!quiet || !same || toolDown!=down || !fallback)canRest=false;
            // A stock arrow at the same pixel can persist until the next WM_SETCURSOR.
            if(canRest && aeTool!=null && !numberPressed && !picked && !penDrag)return aeTool;
            // CEP reports the stock arrow during pointer capture. The drag keeps its original panel.
            if(cepHandle || (cepValue && fallback && panel==aePanel && down && (toolDown || same)))
            {
                if(!cepValue || panel!=aePanel || !down || !toolDown)aePoint=p;
                bool drag=down && (Math.Abs(p.x-aePoint.x)>=4 || (toolDown && Motion.Horizontal(aeTool)));
                bool pr=(cepHandle?kind:aeTool)[0]=='p';
                aeTool=pr?(drag?"prResizeHorizontal":"prHandPointSlider"):(drag?"aeResizeHorizontal":"aeHandPointSlider");
                aePanel=panel; aeSeen=now; toolDown=down; cepValue=true; canRest=true;
                numberPanel=IntPtr.Zero;
                numberPressed=picked=penDrag=false;
                return aeTool;
            }
            if(cepValue) { cepValue=false;aeTool=null;numberPressed=false; }
            // Space briefly reports Hand even when the user only starts or stops playback.
            if(kind=="aeHand" && !down && now<playbackUntil)
                return panel==aePanel && aeTool!=null ? aeTool : "dot";
            // AE can keep the camera handle for one more frame after Ctrl+Alt is released.
            if(centering)cameraUntil=now+65;
            if(now<cameraUntil && (kind=="aeCamera" || kind=="aeOrbit"))
            {
                aeTool=null;
                numberPanel=IntPtr.Zero;
                numberPressed=false;
                return "dot";
            }
            // AE uses the generic horizontal handle on layer edges and during numeric scrubs.
            if(timelineHandle && kind=="aeResizeHorizontal" &&
                !(down && panel==aePanel && (aeTool=="aeHandPointSlider" || aeTool=="aeResizeHorizontal")))
                kind="aeTrim";
            if(down && aeTool=="aeTrim" && kind=="aeResizeHorizontal" && panel==aePanel)return aeTool;
            if(Motion.Slider(aeTool) || numberPanel!=IntPtr.Zero)
            {
                int dx=Math.Abs(p.x-aePoint.x), dy=Math.Abs(p.y-aePoint.y);
                bool near=dx<=4 && dy<=4;
                bool caret=(kind=="aeTextEdit" || kind=="prTextEdit" || kind=="text") && dy<=8;
                bool numeric=Motion.NumberTool(kind) || caret || kind=="working" || arrow && kind=="dot";
                // The in-place editor sometimes gets a new child window just after release.
                bool open=numberPanel==aePanel && numberPanel!=IntPtr.Zero && now-aeSeen<240;
                bool child=panel!=aePanel && window!=IntPtr.Zero && root==window && near &&
                    (numberPressed || open) && (caret || arrow || kind==null);
                if(child && !down)numberPanel=panel;
                // AE switches to horizontal resize on mouse-down, even for a stationary click.
                if(Motion.Slider(aeTool) && panel==aePanel && near && numeric)
                {
                    if(down) { numberPressed=true; return aeTool; }
                    if(numberPressed) { numberPanel=panel; aeSeen=now; }
                    else if(!Motion.NumberTool(kind) && dx==0 && dy==0 && now-aeSeen<120)return aeTool;
                }
                if(numberPressed || !Motion.Slider(kind))numberBorderUntil=now+300;
                numberPressed=false;
                // The editor can report the arrow until the next movement, then the slider on its padding.
                if(numberPanel==panel && panel!=IntPtr.Zero)
                {
                    bool padding=Motion.Slider(kind) ? dx<=12 && dy<=4 && now<numberBorderUntil : near;
                    if(kind==null && near)return null;
                    if(caret || numeric && !down && padding)
                    {
                        if(caret)aePoint=p;
                        aeTool=null;
                        return "text";
                    }
                }
                numberPanel=IntPtr.Zero;
            }
            if(picked && Picker(aeTool) && panel==aePanel && down && (kind==null || kind=="dot"))
                return aeTool;
            // AE substitutes a selection, move or empty pointer while a new tangent is being pulled.
            if (Pen(aeTool) && panel==aePanel && (kind=="dot" || kind=="move" || kind==null) &&
                (down || penDrag && now-aeSeen<65))
            {
                if(down) { penDrag=true; aePoint=p; aeSeen=now; }
                return aeTool;
            }
            penDrag=false;
            if(kind==null)return null;
            if (panel!=IntPtr.Zero && Motion.Adobe(kind))
            {
                if(!Picker(kind) || aeTool!=kind || panel!=aePanel)picked=false;
                aeTool=kind; aePanel=panel; aePoint=p; aeSeen=now;
                toolDown=down;
                canRest=RestingTool(kind);
            }
            else if (aeTool!=null)
            {
                if (fallback && panel==aePanel && (aeTool[0]=='a' || Pen(aeTool) || Picker(aeTool) || Motion.NumberTool(aeTool)))
                {
                    double x=p.x-aePoint.x, y=p.y-aePoint.y;
                    if(x*x+y*y<=64 && now-aeSeen<(picked?110:45))return aeTool;
                }
                aeTool=null;
            }
            return kind;
        }

        internal void Clear()
        {
            visible=aeTool=null; graceEnd=neutralEnd=0;
            canRest=cepValue=toolDown=panHand=false;
            cameraUntil=playbackUntil=0;
            numberPressed=false;
            numberPanel=IntPtr.Zero;
            penDrag=false;
            EndTyping();
        }
        void EndTyping()
        {
            previous=null;
            hiddenByTyping=false;
            lastKey=double.NegativeInfinity;
        }

        internal bool ChangedFocus(IntPtr focus) { return foreground!=IntPtr.Zero && focus!=foreground; }

        internal string Candidate(string kind, Pointers.Info info, IntPtr window, IntPtr focus, double now,bool typing=false)
        {
            bool retain=typing && foreground==focus;
            if (foreground!=focus || (!retain && (root!=window || point.x!=info.point.x || point.y!=info.point.y)))
                EndTyping();
            if (kind!=null)
            {
                // A stale task indicator would outlive the operation.
                visible=kind=="busy" || kind=="working" ? null : kind;
                // AE can hide the pointer for ~155 ms while swapping a numeric editor.
                neutralEnd=now+90;
                graceEnd=kind=="text" && numberPanel!=IntPtr.Zero ? now+220 : neutralEnd;
                return kind;
            }
            // Shell menus sometimes report no cursor between two valid samples.
            // A real custom pointer or touch suppression must always take over immediately.
            if (info.flags!=0 && !(info.flags==1 && info.cursor==IntPtr.Zero)) return null;
            if (retain) return previous ?? "dot";
            if (visible!=null && (root!=window || foreground!=focus))
            {
                // Bridge a short gap without carrying an editor tool or its extended timeout into another app.
                visible="dot";
                graceEnd=neutralEnd;
            }
            return now<graceEnd ? visible : previous;
        }

        internal bool Accept(Input input, bool hidden, IntPtr window, IntPtr focus, double now,bool typing=false)
        {
            if(input.cancelTyping || input.enter || input.wheel!=0 || (input.taps&6)!=0)
            {
                numberPanel=IntPtr.Zero;
                numberPressed=false;
            }
            else if(!cepValue && Motion.Slider(input.kind) && (input.taps&1)!=0)numberPressed=true;
            if(input.escape && Pen(aeTool)) { aeTool=null;penDrag=false; }
            if(Picker(input.kind) && (input.taps&1)!=0)picked=true;
            bool button=input.cancelTyping || input.taps!=0 || (input.wheel!=0 && !input.editing && now-lastKey>=180) || input.left || input.middle;
            if (button) EndTyping();
            // Mouse reports and media keys also count as activity. They must not pin a hidden video pointer.
            else if (input.chars>0 || input.shortcut!=null || input.editing) lastKey=now;
            hiddenByTyping=hidden && (hiddenByTyping || now-lastKey<=160 || (typing && foreground==focus && !button));
            if (hidden && !hiddenByTyping && now>=graceEnd) return false;
            previous=input.kind=="text" || input.kind=="dot" || Motion.AdobeText(input.kind) ? input.kind : null;
            // AE may keep the temporary hand for a few frames after middle-button release.
            panHand=input.kind=="aeHand" && (input.middle || panHand && root==window && foreground==focus);
            if(panHand && aeTool=="aeHand")aeTool=null;
            root=window; foreground=focus; point=input.p;
            return true;
        }
    }

    // Raw input wakes the renderer. Nothing is intercepted or replayed.
    internal sealed class InputWindow : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Device
        {
            public ushort page,usage;
            public int flags;
            public IntPtr target;
        }
        [StructLayout(LayoutKind.Sequential)] struct ThreadInfo
        {
            public int size,flags;
            public IntPtr active,focus,capture,menu,move,caret;
            public int l,t,r,b;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Bounds
        {
            public int left,top,right,bottom;
            public int width { get { return right-left; } }
            public int height { get { return bottom-top; } }
        }
        [StructLayout(LayoutKind.Sequential)] struct LastInput
        {
            public int size,time;
        }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref ThreadInfo info);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern short GetKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref Device device, int count,int size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h,int command,IntPtr data,ref int size,int header);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int id);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int limit);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int limit);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,int flag);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Bounds rect);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string type,string title);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
        internal static readonly Func<int,bool> Down=key=>GetAsyncKeyState(key)<0;

        readonly StringBuilder className=new StringBuilder(128);
        IntPtr target;
        bool slider,editField;
        int lastPid,cepPid;
        internal int AdobePid { get { return lastPid; } }
        bool isCep;
        string program;
        IntPtr viewer, viewerRoot, timeline, timelineRoot, aeTimeline, aeTimelineRoot, handRoot;
        IntPtr dragPanel,dragRoot;
        bool timelineHandle;
        bool wheelCtrl, wheelAlt;

        internal static string ProgramAt(IntPtr window)
        {
            int pid;
            return GetWindowThreadProcessId(window,out pid)==0 ? null : ProgramFor(pid);
        }
        static string ProgramFor(int pid,bool includeCep=false)
        {
            try
            {
                using (var app=Process.GetProcessById(pid))
                {
                    if (String.Equals(app.ProcessName,"Adobe Premiere Pro",StringComparison.OrdinalIgnoreCase)) return "pr";
                    if (String.Equals(app.ProcessName,"AfterFX",StringComparison.OrdinalIgnoreCase)) return "ae";
                    if (includeCep && String.Equals(app.ProcessName,"CEPHtmlEngine",StringComparison.OrdinalIgnoreCase)) return "cep";
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return null;
        }
        internal string AdobeApp(IntPtr root)
        {
            int pid;
            if (GetWindowThreadProcessId(root,out pid)==0) return null;
            if (pid!=lastPid) { lastPid=pid; program=ProgramFor(pid); }
            return program;
        }
        internal string CepNumber(IntPtr hwnd,IntPtr root,Settings settings)
        {
            if(hwnd==root || hwnd==IntPtr.Zero)return null;
            string app=AdobeApp(root);
            int pid;
            if(!Engine.AdobeEnabled(settings,app) || GetWindowThreadProcessId(hwnd,out pid)==0 || pid==lastPid)return null;
            if(pid!=cepPid){cepPid=pid;isCep=ProgramFor(pid,true)=="cep";}
            return !isCep?null:app=="ae"?"aeHandPointSlider":"prHandPointSlider";
        }
        static bool SeparatePane(IntPtr hwnd,IntPtr root)
        {
            Bounds pane,host;
            return hwnd!=root && GetClientRect(hwnd,out pane) && GetClientRect(root,out host) && pane.width>100 && pane.height>80 &&
                (pane.width<host.width*.9 || pane.height<host.height*.8);
        }
        internal void RememberViewer(IntPtr hwnd,IntPtr root)
        {
            if ((hwnd==viewer && root==viewerRoot) || !SeparatePane(hwnd,root)) return;
            viewer=hwnd; viewerRoot=root;
        }
        internal bool Composition(IntPtr hwnd,IntPtr root)
        {
            if (hwnd!=IntPtr.Zero && hwnd==viewer && root==viewerRoot) return true;
            for (int i=0;i<12 && hwnd!=IntPtr.Zero && hwnd!=root;i++,hwnd=GetAncestor(hwnd,1))
            {
                if (GetClassName(hwnd,className,className.Capacity)>0)
                {
                    string name=className.ToString();
                    if (name.IndexOf("CompViewer",StringComparison.OrdinalIgnoreCase)>=0 ||
                        name.IndexOf("CompositionPanel",StringComparison.OrdinalIgnoreCase)>=0) return true;
                }
                if (GetWindowText(hwnd,className,24)>0)
                {
                    string title=className.ToString();
                    if (title=="Composition" || title.StartsWith("Composition:") || title.StartsWith("Composition ") ||
                        title=="Композиция" || title.StartsWith("Композиция:") || title.StartsWith("Композиция ")) return true;
                }
            }
            return false;
        }
        static readonly string[] timelineNames={"Timeline","Timeline Panel","Таймлайн","Панель «Таймлайн»",
            "Schnittfenster","Montage","Línea de tiempo","Linha de tempo","タイムライン","타임라인","时间轴"};
        internal bool RememberTimeline(string kind,IntPtr hwnd,IntPtr root)
        {
            if(kind=="aeSlip" || kind=="aeScissors" || kind=="aeTrim")
            {
                if((hwnd!=aeTimeline || root!=aeTimelineRoot) && SeparatePane(hwnd,root))
                {
                    aeTimeline=hwnd; aeTimelineRoot=root;
                }
                return true;
            }
            // Premiere can reuse MoveCrossArrow. It cannot identify a timeline panel on its own.
            if(kind=="prAudioFade")return false;
            string[] row;
            if (kind==null || !kind.StartsWith("pr",StringComparison.Ordinal) || !AdobeTools.tools.TryGetValue(kind,out row) ||
                (row[2]!="Монтаж" && row[2]!="Выделение" && row[2]!="Переходы")) return false;
            // Unnamed docked panels keep their HWND when the tool returns to the selection dot.
            if ((hwnd!=timeline || root!=timelineRoot) && SeparatePane(hwnd,root))
            {
                timeline=hwnd; timelineRoot=root;
            }
            return true;
        }
        // Premiere can give the timeline and Export identical panel titles and arrow cursors.
        internal static bool TimelineLayout(Bounds frame,Bounds strip,double scale)
        {
            double gap=6*scale;
            return strip.width>=28*scale && strip.width<=104*scale && frame.width>3*strip.width &&
                frame.height>=150*scale && Math.Abs(frame.left-strip.right)<=gap &&
                Math.Abs(frame.top-strip.top)<=gap && Math.Abs(frame.bottom-strip.bottom)<=gap;
        }
        static bool BesideTools(IntPtr panel,IntPtr frame,IntPtr root)
        {
            Bounds pane,box,strip;
            if (frame==IntPtr.Zero || frame==panel || !SeparatePane(frame,root) ||
                !GetWindowRect(panel,out pane) || !GetWindowRect(frame,out box)) return false;
            double scale=Display.Scale(Display.At(new XY(box.left,box.top)),1);
            if (pane.top-box.top<14*scale) return false;
            IntPtr sibling=IntPtr.Zero;
            for(int i=0;i<32;i++)
            {
                sibling=FindWindowEx(root,sibling,"DroverLord - Window Class",null);
                if(sibling==IntPtr.Zero) break;
                if(sibling!=frame && IsWindowVisible(sibling) && GetWindowRect(sibling,out strip) &&
                    TimelineLayout(box,strip,scale)) return true;
            }
            return false;
        }
        // AE's unnamed timeline has an inset search box next to the timecode.
        internal static bool AeTimelineLayout(Bounds panel,Bounds search,double scale)
        {
            return panel.width>=360*scale && panel.height>=100*scale &&
                search.left-panel.left>=60*scale && search.left-panel.left<panel.width*.6 &&
                search.top>=panel.top && search.top-panel.top<=56*scale &&
                search.height>=10*scale && search.height<=32*scale && search.width>=48*scale;
        }
        static bool AeSearchBar(IntPtr panel)
        {
            Bounds box,field;
            if(!GetWindowRect(panel,out box))return false;
            IntPtr row=IntPtr.Zero;
            for(int i=0;i<8;i++)
            {
                row=FindWindowEx(panel,row,"DroverLord - Window Class",null);
                if(row==IntPtr.Zero)break;
                IntPtr wrapper=FindWindowEx(row,IntPtr.Zero,"DroverLord - Window Class",null);
                if(wrapper==IntPtr.Zero)continue;
                IntPtr edit=FindWindowEx(wrapper,IntPtr.Zero,"Edit",null);
                if(edit!=IntPtr.Zero && IsWindowVisible(edit) && GetWindowRect(edit,out field) &&
                    AeTimelineLayout(box,field,Display.Scale(Display.At(new XY(box.left,box.top)),1)))return true;
            }
            return false;
        }
        internal bool Timeline(IntPtr hwnd,IntPtr root,bool select=false,bool tool=false,bool ae=false)
        {
            int pid,owner;
            if (GetWindowThreadProcessId(hwnd,out pid)==0 || GetWindowThreadProcessId(root,out owner)==0 || pid!=owner)
                return false;
            // A native Premiere selection cursor is only a hint for this frame, never a learned panel.
            bool known=tool, unnamed=!ae && select && SeparatePane(hwnd,root);
            IntPtr panel=hwnd,frame=IntPtr.Zero;
            for (int i=0;i<12 && hwnd!=IntPtr.Zero;i++,hwnd=GetAncestor(hwnd,1))
            {
                if (GetWindowText(hwnd,className,className.Capacity)>0)
                {
                    string title=className.ToString();
                    if (title.StartsWith("Export",StringComparison.OrdinalIgnoreCase) || title.StartsWith("Экспорт",StringComparison.OrdinalIgnoreCase))
                        return false;
                    if (hwnd!=root) unnamed=false;
                    if(ae && title=="DroverLord - TabPanel Window" && AeSearchBar(hwnd))known=true;
                    foreach (string name in timelineNames)
                        if (title.Equals(name,StringComparison.OrdinalIgnoreCase) || title.StartsWith(name+":",StringComparison.OrdinalIgnoreCase))
                            known=true;
                }
                if (GetClassName(hwnd,className,className.Capacity)>0)
                {
                    string type=className.ToString();
                    if (type.IndexOf("Timeline",StringComparison.OrdinalIgnoreCase)>=0) known=true;
                    if (hwnd!=root && type=="DroverLord - Window Class") frame=hwnd;
                }
                if (hwnd==root) break;
                if (hwnd==(ae?aeTimeline:timeline) && root==(ae?aeTimelineRoot:timelineRoot) && SeparatePane(hwnd,root)) known=true;
            }
            return known || unnamed || !ae && BesideTools(panel,frame,root);
        }
        // AE shares a horizontal pointer between markers and other controls. Inspect the panel once per drag.
        internal void CheckTimelineDrag(ref Input input,IntPtr panel,IntPtr root)
        {
            if(!input.timelineDrag || input.kind!="aeResizeHorizontal" || input.left && root==numberRoot && numberHandle!=null)
            {
                dragPanel=IntPtr.Zero;
                input.timelineDrag=false;
                return;
            }
            if(panel!=dragPanel || root!=dragRoot || (input.taps&1)!=0)
            {
                dragPanel=panel;dragRoot=root;
                timelineHandle=Timeline(panel,root,ae:true);
            }
            input.timelineDrag=timelineHandle && panel!=IntPtr.Zero;
        }

        static bool ViewerZoom(string kind)
        {
            return kind=="aeZoomIn" || kind=="aeZoomOut" || kind=="aeLensIn" || kind=="aeLensOut";
        }
        static readonly string[] TelegramClients={"Telegram.exe","FAgram.exe","AyuGram.exe"};
        internal static void CtrlWheel(ref Input input,Settings s,int delta,string exe)
        {
            if(delta==0 || !s.enabled || !s.context || input.browser || input.left || input.middle ||
                input.panCursor || input.horizontal || input.zoom!=null)return;
            // Keep the original wheel delta. Only the animation gets the fast-scroll boost.
            input.fastScroll=SystemPolicy.Matches(TelegramClients,exe);
            if(!input.fastScroll)
            {
                if(!s.systemZoomOn || s.reduced)return;
                input.zoom=delta<0?"prZoomIn":"prZoomOut";
            }
            input.wheel=delta;
        }
        internal static void WheelAxis(ref Input input,string app,bool ctrl,bool alt,bool composition,bool timeline=false)
        {
            bool zoom=app=="pr" && alt || app=="ae" && !ctrl && !input.horizontal &&
                (alt ? timeline && !composition : composition || ViewerZoom(input.kind));
            if (zoom) input.zoom=app+(input.wheel<0?"ZoomIn":"ZoomOut");
            else if (app=="pr") input.horizontal=!ctrl && (input.horizontal || timeline);
            else if (ctrl) input.wheel=0;
        }
        internal void Wheel(int delta,bool side,bool shift,bool ctrl,bool alt)
        {
            if (horizontal!=(side || shift) || wheelCtrl!=ctrl || wheelAlt!=alt) wheel=0;
            horizontal=side || shift;
            wheelCtrl=ctrl;
            wheelAlt=alt;
            wheel+=side?delta:-delta;
        }
        // Adobe also uses the move cursor for ordinary selections inside the editor.
        internal static string MoveKind(string kind,bool adobeMove,int flags)
        {
            if ((flags&2)!=0 && (kind=="dot" || kind=="move")) return "move"; // GUI_INMOVESIZE
            return adobeMove && kind=="move" ? "dot" : kind;
        }
        internal void Refine(ref Input input,IntPtr hwnd,bool adobeMove=false)
        {
            if (input.kind!="dot" && !adobeMove && !Motion.AdobeText(input.kind)) return;
            var gui=new ThreadInfo {size=72};
            bool dragging=input.left && (input.kind=="dot" || adobeMove) && GetGUIThreadInfo(0,ref gui);
            input.kind=MoveKind(input.kind,adobeMove,dragging ? gui.flags : 0);
            if (input.kind=="move") return;
            // The thumb stays captured even when the pointer leaves the track.
            if(dragging && gui.capture!=IntPtr.Zero)hwnd=gui.capture;
            if (target!=hwnd)
            {
                target=hwnd;
                string name=GetClassName(hwnd,className,className.Capacity)>0?className.ToString():"";
                slider=name.IndexOf("msctls_trackbar32",StringComparison.OrdinalIgnoreCase)>=0;
                editField=name.Equals("Edit",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase);
            }
            if (input.kind!="dot")
            {
                if(editField)input.kind="text";
                return;
            }
            if (slider)
            {
                input.kind="slider";
                input.angle=(GetWindowLong(hwnd,-16)&2)!=0 ? Math.PI/2 : 0; // TBS_VERT
            }
        }

        readonly bool swapped=GetSystemMetrics(23)!=0;
        internal readonly BrowserInput browser=new BrowserInput();
        internal bool PrimaryDown { get { return Down(swapped?2:1); } }
        internal bool Selecting { get { return Down(86) && !Down(17) && !Down(18) && !Down(91) && !Down(92); } }
        internal bool Centering { get { return Down(17) && Down(18); } }
        internal bool SpaceDown { get { return Down(32); } }
        internal static bool CanDragFiles(uint thread)
        {
            var gui=new ThreadInfo {size=72};
            // Moving/resizing the host or tracking a menu is not an OLE operation.
            return thread!=0 && GetGUIThreadInfo(thread,ref gui) && (gui.flags&0x1e)==0;
        }
        int taps, wheel, lastInput, relativeX;
        IntPtr numberRoot;
        string numberHandle;

        internal void MouseMotion(int flags,int dx)
        {
            if(numberHandle!=null && (flags&1)==0)relativeX+=dx; // Ignore absolute tablet coordinates.
        }

        internal void TrackNumber(ref Input f,IntPtr root,IntPtr focus)
        {
            int dx=relativeX;
            relativeX=0;
            if(!f.left || numberRoot!=root)numberHandle=null;
            if(root==IntPtr.Zero || root!=focus || f.escape || f.middle || f.cancelTyping)
            {
                numberHandle=null;
                return;
            }
            // A clamped value can briefly expose the arrow or hide the pointer during the same drag.
            if(Motion.Slider(f.kind))
            {
                numberRoot=root;
                numberHandle=f.kind[0]=='a'?"aeResizeHorizontal":"prResizeHorizontal";
            }
            else if(numberHandle!=null && f.kind==numberHandle)f.numberDelta=dx;
            else if(f.kind!=null && f.kind!="dot" && f.kind!="working" && f.kind!="forbidden" && f.kind!="busy")
                numberHandle=null;
        }
        XY lastPoint;
        double checkKeysUntil;
        bool horizontal, copy, paste, undo, redo, cut, save, left, right, middle;
        bool selectAll,find,enterHeld;
        bool watchKeys, watchShots, shotPulse, shotHeld;
        Signals signals;
        internal void ReadSignals(ref Input input,Settings settings,double now,IntPtr focus,bool paused,bool localPointer)
        {
            signals.Read(ref input,settings,now,focus,paused,localPointer);
        }
        internal void LanguageShown() { signals.Presented(); }
        internal struct Signals
        {
            double next,languageUntil;
            int caps,localCaps,locale,navigation,heldKeys;
            SystemCue cue;
            bool held,pending;
            Task<int> check;
            string language;

            internal void Pause()
            {
                // Win+Space can temporarily put a shell window above the overlay.
                navigation=heldKeys=0;
                cue=SystemCue.None;
                pending=false;
                check=null;
            }
            internal void Mouse(int flags)
            {
                // Raw mouse flags report changes, so movement while held never retriggers the effect.
                if ((flags&0x40)!=0) navigation=-1;
                if ((flags&0x100)!=0) navigation=1;
            }
            internal void SystemKey(int key,bool down,Func<int,bool> pressed)
            {
                SystemCue action;
                switch(key)
                {
                    case 44:
                    case 83: action=SystemCue.Snip; break;
                    case 86: action=SystemCue.Clipboard; break;
                    case 0xb3: action=SystemCue.PlayPause; break;
                    case 0xb1: action=SystemCue.Previous; break;
                    case 0xb0: action=SystemCue.Next; break;
                    default: return;
                }
                int bit=1<<(key==44?0:(int)action);
                if(!down){heldKeys&=~bit;return;}
                if((heldKeys&bit)!=0)return;
                heldKeys|=bit;
                if((key==83 || key==86) && (!(pressed(91)||pressed(92)) || pressed(16)!=(key==83) ||
                    pressed(17) || pressed(18)))return;
                cue=action;
            }
            internal void CapsKey(bool down)
            {
                if (down && !held && caps!=0) pending=true;
                held=down;
            }
            static int Toggle() { return (GetKeyState(0x14)&1)!=0 ? 1 : -1; }
            int ReadCaps()
            {
                int current=Toggle();
                if (caps==0 || current!=localCaps)
                {
                    pending=false;
                    check=null;
                    return localCaps=current;
                }
                // A background input queue can be stale. On a press, verify on a fresh thread without blocking the renderer.
                if (pending)
                {
                    pending=false;
                    check=Task.Factory.StartNew<int>(Toggle,TaskCreationOptions.LongRunning);
                }
                if (check==null || !check.IsCompleted) return caps;
                int value=check.Status==TaskStatus.RanToCompletion ? check.Result : caps;
                check=null;
                return value;
            }
            internal void Read(ref Input input,Settings settings,double now,IntPtr focus,bool paused=false,bool localPointer=false)
            {
                // Changing pages ends the typing session even when visual feedback is off.
                if (!paused && navigation!=0) input.cancelTyping=true;
                if (paused || !settings.enabled || !settings.context || settings.reduced)
                {
                    this=default(Signals);
                    return;
                }
                if (settings.navigationOn) input.navigation=navigation;
                // Some keyboards expose media controls as virtual keys only.
                if(settings.mediaOn && (input.activity || heldKeys!=0))
                {
                    SystemKey(0xb3,Down(0xb3),Down);
                    SystemKey(0xb0,Down(0xb0),Down);
                    SystemKey(0xb1,Down(0xb1),Down);
                }
                if(cue!=SystemCue.None && SystemMotion.Enabled(cue,settings))
                {
                    input.systemCue=cue;
                    if(cue==SystemCue.Snip || cue==SystemCue.Clipboard)input.cancelTyping=true;
                }
                cue=SystemCue.None;
                navigation=0;
                if (settings.capsOn && (input.activity || held)) CapsKey(Down(0x14));
                if (!settings.languageOn) { locale=0; language=null; languageUntil=0; }
                if (now>=next)
                {
                    if (now-next>1000) { caps=locale=0; language=null; }
                    next=now+32;
                    int id=settings.languageOn && focus!=IntPtr.Zero ? Layout(focus) : 0;
                    Sample(ref input,settings.capsOn ? ReadCaps() : 0,id,now);
                }
                // A shell panel or rejected pointer can hide the first frame after a layout change.
                input.language=(input.kind!=null || localPointer) && now<languageUntil ? language : null;
                if(localPointer) Presented();
            }
            internal void Presented() { languageUntil=0; }
            static int Layout(IntPtr foreground)
            {
                // A focused child can belong to a different input thread than the top-level window.
                var gui=new ThreadInfo {size=72};
                int pid;
                uint thread=GetGUIThreadInfo(0,ref gui) && gui.focus!=IntPtr.Zero ?
                    GetWindowThreadProcessId(gui.focus,out pid) : 0;
                if (thread==0) thread=GetWindowThreadProcessId(foreground,out pid);
                return thread==0 ? 0 : (int)(GetKeyboardLayout(thread).ToInt64()&0xffff);
            }
            internal void Sample(ref Input input,int toggle,int id,double now)
            {
                if (caps!=0 && toggle!=0 && toggle!=caps) input.caps=toggle;
                caps=toggle;
                if (id==0 || id==locale) return;
                locale=id;
                string name;
                try { name=CultureInfo.GetCultureInfo(id).TwoLetterISOLanguageName; }
                catch (CultureNotFoundException) { return; } // Windows also assigns transient layout IDs.
                if (name.Length!=2 || name=="iv") return;
                string code=name.ToUpperInvariant();
                if (language!=null && code!=language) languageUntil=now+800;
                language=code;
            }
        }
        internal static bool ScreenshotChord(Func<int,bool> down)
        {
            return down(44) || (down(91) || down(92)) && down(16) && down(83);
        }
        internal bool ScreenshotPressed(Settings s)
        {
            bool watch=EyeSampler.Supported && s.enabled && s.hideScreenshots!=s.hideVideo;
            bool keys=watch || s.enabled && s.context && (s.capsOn || s.mediaOn || s.shortcutsOn) && !s.reduced;
            if (keys!=watchKeys)
            {
                // Wake on brief presses even when the pointer is idle.
                var keyboard=new Device {page=1,usage=6,flags=keys?0x100:1,target=keys?Handle:IntPtr.Zero};
                RegisterRawInputDevices(ref keyboard,1,Marshal.SizeOf(keyboard));
                watchKeys=keys;
            }
            if (watch!=watchShots)
            {
                watchShots=watch;
                shotPulse=shotHeld=false;
            }
            if (!watch) return false;
            bool down=ScreenshotChord(Down), pressedNow=(down || shotPulse) && !shotHeld;
            shotHeld=down;
            shotPulse=false;
            return pressedNow;
        }
        ulong pressed;
        internal InputWindow()
        {
            CreateHandle(new CreateParams { Parent=(IntPtr)(-3) });
            var device=new Device {page=1, usage=2, flags=0x100, target=Handle};
            if (!RegisterRawInputDevices(ref device,1,Marshal.SizeOf(device))) throw new System.ComponentModel.Win32Exception();
        }
        protected override unsafe void WndProc(ref Message m)
        {
            if (m.Msg==0xff)
            {
                int bytes=64;
                byte* data=stackalloc byte[64];
                int received=GetRawInputData(m.LParam,0x10000003,(IntPtr)data,ref bytes,24);
                if (received>=40 && *(int*)data==1 && watchKeys)
                {
                    int key=*(ushort*)(data+30);
                    bool down=(*(ushort*)(data+26)&1)==0;
                    if (key==0x14) signals.CapsKey(down);
                    else if(key==44 || key==83 || key==86 || key>=0xb0 && key<=0xb3)signals.SystemKey(key,down,Down);
                    if (watchShots && down && (key==44 || key==83 && (Down(91) || Down(92)) && Down(16))) shotPulse=true;
                }
                else if (received>=48 && *(int*)data==0)
                {
                    int flags=*(ushort*)(data+28);
                    MouseMotion(*(ushort*)(data+24),*(int*)(data+36));
                    if ((flags&1)!=0) taps|=swapped?2:1;
                    if ((flags&4)!=0) taps|=swapped?1:2;
                    if ((flags&16)!=0) taps|=4;
                    if ((flags&0x140)!=0) signals.Mouse(flags);
                    if ((flags&0xc00)!=0)
                        Wheel(*(short*)(data+30),(flags&0x800)!=0,Down(16),Down(17),Down(18));
                }
            }
            base.WndProc(ref m);
        }
        internal void Clear(bool retainBrowser=false)
        {
            taps=wheel=relativeX=0; pressed=0;
            signals.Pause();
            if(!retainBrowser)browser.Clear();
            // A press that began over a custom pointer is not a new click on return.
            left=right=middle=copy=paste=undo=redo=cut=save=selectAll=find=enterHeld=true;
        }
        internal void ReadPointer(ref Input input)
        {
            bool l=input.left, r=Down(swapped?1:2), mid=Down(4);
            input.middle=mid;
            // A raw down can arrive one frame after async polling already saw the same press.
            input.taps=(taps | (l?1:0) | (r?2:0) | (mid?4:0)) & ~((left?1:0) | (right?2:0) | (middle?4:0));
            left=l; right=r; middle=mid;
            input.wheel=wheel; input.horizontal=horizontal;
            taps=wheel=0;
            var last=new LastInput {size=8};
            if (GetLastInputInfo(ref last)) { input.activity=lastInput!=last.time; lastInput=last.time; }
        }
        internal void Read(ref Input input, Settings settings, double now, IntPtr targetWindow, IntPtr root,bool typing=false,IntPtr focus=default(IntPtr),string exe=null)
        {
            bool mid=input.middle,l=input.left;
            if (!mid || !settings.context || !settings.aeOn || handRoot!=root)handRoot=IntPtr.Zero;
            if (!settings.context) { pressed=0; browser.Clear(); return; }
            if (settings.aeOn && ViewerZoom(input.kind))
                RememberViewer(targetWindow,root);
            bool timelineTool=!input.left && (settings.prOn || settings.aeOn) && RememberTimeline(input.kind,targetWindow,root);
            // AE may publish the hand a frame after the button press, or briefly show the arrow mid-pan.
            if(mid && !l && settings.aeOn && root!=IntPtr.Zero && !input.panCursor)
            {
                if(input.kind=="aeHand" || (input.taps&4)!=0 && AdobeApp(root)=="ae" && Timeline(targetWindow,root,false,timelineTool,true))
                    handRoot=root;
                if(handRoot==root && input.kind!="forbidden")input.kind="aeHand";
            }
            int ctrlWheel=wheelCtrl && !wheelAlt && !input.horizontal ? input.wheel : 0;
            if (input.wheel!=0)
            {
                string app=AdobeApp(root);
                if (app=="ae" && !settings.aeOn || app=="pr" && !settings.prOn) app=null;
                bool timelineWheel=!wheelCtrl && !input.horizontal && (app=="ae" && wheelAlt || app=="pr" && !wheelAlt);
                WheelAxis(ref input,app,wheelCtrl,wheelAlt,app=="ae" && Composition(targetWindow,root),
                    timelineWheel && Timeline(targetWindow,root,input.prSelect || input.kind=="prAudioFade",timelineTool,app=="ae"));
            }
            ReadKeys(ref input,now,Down,typing,focus);
            if(input.escape)handRoot=IntPtr.Zero;
            browser.Read(ref input,settings,root,focus,now,Down,ctrlWheel);
            if(ctrlWheel!=0 && !Down(91) && !Down(92) && AdobeApp(root)==null)
                CtrlWheel(ref input,settings,ctrlWheel,exe);
            if (input.undo) input.undo=Engine.AdobeEnabled(settings,AdobeApp(focus));
        }
        internal void ReadKeys(ref Input input,double now,Func<int,bool> down,bool typing=false,IntPtr focus=default(IntPtr))
        {
            bool still=input.p.x==lastPoint.x && input.p.y==lastPoint.y;
            lastPoint=input.p;
            bool esc=down(27);
            input.escape=(input.left || input.middle || input.panCursor) && esc;
            bool ctrl=down(17), c=ctrl && down(67), v=ctrl && down(86);
            bool system=down(18) || down(91) || down(92);
            bool z=ctrl && down(90), y=ctrl && down(89), x=ctrl && down(88), shift=down(16);
            bool a=down(65),f=down(70);
            input.ctrl=ctrl && !system && !shift;
            input.numericMode=input.left && !system && ctrl!=shift ? (ctrl?-1:1) : 0;
            bool saving=ctrl && down(83);
            input.gesture=EditGesture.None;
            if(!system)
            {
                if(z && !undo) input.gesture=shift?EditGesture.Redo:EditGesture.Undo;
                else if(y && !redo && !shift) input.gesture=EditGesture.Redo;
                else if(saving && !save && !shift) input.gesture=EditGesture.Save;
                else if(input.ctrl && a && !selectAll) input.gesture=EditGesture.SelectAll;
                else if(input.ctrl && f && !find) input.gesture=EditGesture.Find;
            }
            input.undo=input.gesture==EditGesture.Undo;
            undo=z; redo=y; save=saving;
            selectAll=a; find=f;
            input.cancelTyping|=down(9) || esc;
            bool suppress=ctrl || system || input.cancelTyping;
            bool enter=down(13);
            input.enterTap=enter && !enterHeld && !suppress && !shift;
            enterHeld=enter;
            if (!system)
            {
                input.enter=enter;
                input.editing=!suppress && (down(8) || down(46) || input.enter);
                if (c&&!copy&&!shift) input.shortcut="copy";
                if (v&&!paste) input.shortcut="paste";
                if (x&&!cut&&!shift) input.shortcut="cut";
            }
            bool caret=input.kind=="text" || Motion.AdobeText(input.kind);
            if (input.activity && (typing || still || caret || suppress)) checkKeysUntil=now+28;
            if (!input.left && (now<checkKeysUntil || pressed!=0 || input.cancelTyping))
            {
                var gui=new ThreadInfo {size=72};
                // In Adobe editors a bare letter usually selects a tool.
                if (suppress || typing || caret || (GetGUIThreadInfo(0,ref gui) && gui.caret!=IntPtr.Zero) ||
                    (input.kind=="dot" && still && (focus==IntPtr.Zero || AdobeApp(focus)==null)))
                {
                    // Track held shortcut keys too, so releasing a modifier cannot create a new character.
                    ulong mask=down(32)?1UL:0;
                    for (int i=48;i<=57;i++) if (down(i)) mask|=1UL<<(i-47);
                    for (int i=65;i<=90;i++) if (down(i)) mask|=1UL<<(i-54);
                    for (int i=96;i<=105;i++) if (down(i)) mask|=1UL<<(i-59);
                    for (int i=186;i<=192;i++) if (down(i)) mask|=1UL<<(i-139);
                    for (int i=219;i<=222;i++) if (down(i)) mask|=1UL<<(i-165);
                    if (!suppress)
                        for (ulong n=mask&~pressed;n!=0;n&=n-1) input.chars++;
                    if (input.chars>0) input.editing=true;
                    pressed=mask;
                }
                else pressed=0;
            }
            copy=c; paste=v; cut=x;
        }
        public void Dispose()
        {
            browser.Clear();
            var device=new Device {page=1,usage=2,flags=1};
            RegisterRawInputDevices(ref device,1,Marshal.SizeOf(device));
            if (watchKeys) { device.usage=6; RegisterRawInputDevices(ref device,1,Marshal.SizeOf(device)); }
            DestroyHandle();
        }
    }
}
