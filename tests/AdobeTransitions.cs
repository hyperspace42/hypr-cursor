using System;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        static void CheckSampleBorder()
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false,outline="auto",color="#ffffff",accent="#000000",reduced=true};
            var m=new Motion();
            m.Reset(0,0);
            m.Tick(s,"aePen",0,0,false,0,0,0,0,.01);
            m.picked=0x777777;
            Tests.Raster(renderer,m,s,0);
            int last=renderer.outline.r;
            if(last!=118)throw new InvalidOperationException("Hidden sample changed the outline");
            s.reduced=false;
            for(int i=1;i<=240;i++)
            {
                m.Tick(s,"aePick",0,0,false,0,0,0,i*1000d/240,1d/240);
                Tests.Raster(renderer,m,s,i*1000d/240);
                int shade=renderer.outline.r;
                if(Math.Abs(shade-last)>18)throw new InvalidOperationException("Picker flashed on entry");
                last=shade;
            }
            if(last>=55)throw new InvalidOperationException("Grey sample merged with its rim");
            for(int i=100;i<160;i++)
            {
                m.picked=i*0x010101;
                Tests.Raster(renderer,m,s,1000);
                if(Math.Abs(renderer.outline.r-last)>5)throw new InvalidOperationException("Picker flashed on a grey ramp");
                last=renderer.outline.r;
            }
        }

        static void CheckToolDrags()
        {
            var renderer=new Renderer();
            var options=new Settings {diskOn=false};
            var pixels=new byte[80*80*4];
            foreach(int hz in new[]{60,144,240})
            foreach(string kind in new[]{"aeRotate","aeRotateCopy","prRotate","aePen","prPenAdd","aeTrim","aeResizeHorizontal","aeSlip","prSlip","prSlide"})
            {
                var model=new Motion();
                double dt=1.0/hz;
                bool rotate=kind=="aeRotate" || kind=="aeRotateCopy" || kind=="prRotate",pen=PointerHistory.Pen(kind);
                if(rotate)
                {
                    var small=new AdobeDrag {origin=kind};
                    foreach(int sign in new[]{1,-1,1,0})
                    {
                        for(int i=0;i<hz/3;i++)
                        {
                            small.Step(options,kind,true,false,5*sign,3*sign,0,dt,1);
                            if(Math.Abs(small.turn)>.06 || small.reach>.03)
                                throw new InvalidOperationException("Rotation flipped at the press point "+kind);
                        }
                        if(sign==0 ? small.turn!=0 : small.turn*sign<.035)
                            throw new InvalidOperationException("Fine rotation failed to reverse "+kind);
                    }
                }
                for(int i=0;i<=5*hz/2;i++)
                {
                    double time=i*dt,x=time<.5?80*time:40-640*Math.Min(.5,time-.5),y=Math.Min(30,60*time);
                    model.Tick(options,kind,x,y,time<1.5,0,0,0,time*1000,dt,kind=="aeResizeHorizontal");
                    var drag=model.toolDrag;
                    if(model.toolDrag.stride!=0)throw new InvalidOperationException("Unexpected numeric mode on "+kind);
                    if(i==hz/2)
                    {
                        Array.Clear(pixels,0,pixels.Length);
                        fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,80,80,320,2,model,options,500);
                        if(pixels[4*(40*80+40)+3]!=255 || model.point.x!=x || model.point.y!=y)
                            throw new InvalidOperationException("Adobe drag moved the hotspot "+kind);
                        var line=renderer.strokes[drawings[kind].marks.Length];
                        if(rotate ? drag.turn<.31 || drag.turn>.38 || renderer.strokes[1].sweep>1.6 :
                            pen ? Math.Abs(line.a+2.76)>.03 || Math.Abs(line.b+2.07)>.03 :
                            drag.travel<.2 || drag.travel>.26)
                            throw new InvalidOperationException("Adobe drag direction "+kind+" "+hz);
                        var body=model.b;
                        string next=rotate?(kind=="prRotate"?"pr3DRotate":"aeCamera"):pen?kind.Substring(0,2)+"Pick":
                            kind=="prSlip"?"prSlide":kind=="prSlide"?"prSlip":kind=="aeTrim"?"aeSlip":"aeTrim";
                        model.b=new Body {effect=kind,nextEffect=next,value=body.value};
                        model.b.Retarget();
                        model.b.phaseSeconds=ToolSeconds(kind,next,options.duration);
                        model.b.toolProgress=.25;
                        CheckReversal(renderer,model,options);
                        model.b=body;
                    }
                    if(pen && i==hz/4 && (-drag.tangentX<.35 || -drag.tangentX>.55))
                        throw new InvalidOperationException("Pen reached full extension on a short pull "+kind);
                    if(i==hz && (rotate?drag.turn>-.3 || drag.turn<-.5:pen?drag.tangentX<1.15 || drag.tangentX>1.23:drag.travel>-.9))
                        throw new InvalidOperationException("Adobe drag reversal "+kind);
                    if(i==3*hz/2 && Math.Abs(drag.travel)>.001)
                        throw new InvalidOperationException("Timeline motion continued at rest "+kind);
                }
                var end=model.toolDrag;
                if(end.reach!=0 || end.turn!=0 || end.tangentX!=0 || end.tangentY!=0 || end.travel!=0)
                    throw new InvalidOperationException("Adobe release "+kind);
            }
            foreach(string kind in new[]{"dot","prSlideNA","prSlipNA","aeResizeHorizontal","prResizeHorizontal","aePen","prRotate","aeSlip"})
            {
                var s=new Settings {penOn=false,reduced=kind=="prRotate",otherDeform=kind=="aeSlip"?0:100};
                var drag=new AdobeDrag {origin=kind};
                if(drag.Step(s,kind,true,false,30,30,500,.016,1))
                    throw new InvalidOperationException("Unexpected Adobe gesture "+kind);
            }
        }

        static void CheckNumberPace()
        {
            var renderer=new Renderer();
            foreach(int hz in new[]{60,144,240})
            foreach(string app in new[]{"ae","pr"})
            {
                var s=new Settings { diskOn=false,reduced=true };
                var m=new Motion();
                double dt=1.0/hz,x=0;
                m.Tick(s,app+"HandPointSlider",0,0,true,0,0,0,0,dt);
                s.reduced=false;
                for(int i=1;i<=3*hz;i++)
                {
                    int stage=(i-1)/hz;
                    double step=stage==0?16:stage==1?-540:0;
                    x+=step*dt;
                    double now=i*1000*dt;
                    m.Tick(s,app+"ResizeHorizontal",Math.Round(x),0,true,0,0,0,now,dt);
                    if(stage==2 && m.toolDrag.stride<-.05)
                        throw new InvalidOperationException("Fast scrub collapsed into precision at rest");
                    if(i%hz!=0)continue;
                    var pixels=Tests.Raster(renderer,m,s,now);
                    var left=renderer.strokes[1];
                    var right=renderer.strokes[2];
                    if(pixels[4*(40*80+40)+3]!=255 || m.point.x!=Math.Round(x) ||
                        (stage==0 && (m.toolDrag.stride>-.72 || right.a>2.54 || right.w<=left.w || Math.Abs(right.x-right.a)>.001)) ||
                        (stage==1 && (left.x-left.a<1 || right.w>=left.w)) ||
                        (stage==2 && (Math.Abs(m.toolDrag.stride)>.001 || Math.Abs(left.w-right.w)>.001)))
                        throw new InvalidOperationException("Numeric adjustment "+app+" "+stage+" at "+hz);
                }
                if(app!="ae")continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    for(int i=1;i<=hz/2;i++)
                    {
                        x+=(sign<0?640:16)*dt;
                        m.Tick(s,"aeResizeHorizontal",x,0,true,0,0,0,3500+sign*250+i*dt*1000,dt,false,sign);
                    }
                    if(sign*m.toolDrag.stride<.99)throw new InvalidOperationException("Numeric modifier lost at "+hz);
                }
                for(int i=1;i<=5;i++)
                    m.Tick(s,"aeHandPointSlider",x,0,false,0,0,0,4250+i*5,.005);
                double release=m.toolDrag.stride;
                m.Tick(s,"aeResizeHorizontal",x-1,0,true,0,0,0,4276,.001);
                if(release<.5 || Math.Abs(m.toolDrag.stride-release)>.04)
                    throw new InvalidOperationException("Repress interrupted scrub release at "+hz);
                s.otherDeform=0;
                m.Tick(s,"aeResizeHorizontal",x+5,0,true,0,0,0,4300,dt,false,1);
                if(m.toolDrag.stride!=0)throw new InvalidOperationException("Numeric drag ignored zero deformation");
            }
        }

        static int ToolArea(byte[] frame)
        {
            int area=0;
            for(int i=3;i<frame.Length;i+=4)area+=frame[i];
            return area;
        }

        static int CheckReversal(Renderer renderer,Motion m,Settings options)
        {
            var frame=Tests.Raster(renderer,m,options,500);
            m.b.nextEffect=m.b.toolFrom;m.b.Retarget();
            var reversed=Tests.Raster(renderer,m,options,500);
            for(int i=0;i<frame.Length;i++)
                if(Math.Abs(reversed[i]-frame[i])>1)
                    throw new InvalidOperationException("Reversal moved "+m.b.toolFrom+" to "+m.b.effect);
            if(frame[4*(40*80+40)+3]!=255)throw new InvalidOperationException("Adobe reversal lost its hotspot");
            return ToolArea(frame);
        }

        static void CheckToolSilhouettes()
        {
            var renderer=new Renderer();
            var options=new Settings {diskOn=false,reduced=true};
            const int center=4*(40*80+40);
            foreach(string kind in new[]{"aeStopwatch","prCursorID-2","prNo","aeNoZoom"})
            {
                var m=new Motion();
                m.Tick(options,kind,0,0,false,0,0,0,0,.005);
                var frame=Tests.Raster(renderer,m,options);
                int rim=kind=="aeNoZoom"?4*(20*80+60):center-4*80*(kind=="prNo"?17:20);
                if(frame[center+2]<180 || frame[rim+3]<220)
                    throw new InvalidOperationException("Adobe symbol collapsed to a dot: "+kind);
            }
            var blade=new Motion();
            blade.Tick(options,"prRazorNA",0,0,false,0,0,0,0,.005);
            var still=Tests.Raster(renderer,blade,options);
            var ring=renderer.strokes[2];var slash=renderer.strokes[3];
            options.reduced=false;
            blade.springValues.lagX=.8;blade.springValues.lagY=-.6;
            Tests.Raster(renderer,blade,options);
            double dx=renderer.strokes[2].x-ring.x,dy=renderer.strokes[2].y-ring.y;
            if(!AdobeFollower("prRazorNA") || AdobeFollower("prRazor") || dx<.25 || dy>-.2 ||
                Math.Abs(renderer.strokes[3].a-slash.a-dx)+Math.Abs(renderer.strokes[3].y-slash.y-dy)>.0001)
                throw new InvalidOperationException("The whole unavailable badge should follow the blade");
            options.otherDeform=0;
            var fixedBlade=Tests.Raster(renderer,blade,options);
            for(int i=0;i<still.Length;i++)if(still[i]!=fixedBlade[i])
                throw new InvalidOperationException("Badge motion ignored zero deformation");
            options=new Settings {diskOn=false,reduced=true};
            foreach(string pair in new[]{"aePen:aePick","prPenAdd:prPick","aeTrim:aeSlip","aeOrbit:aeDolly",
                "aePen:aeDirectionHandleSelection","prPenAdd:prDirectionHandleSelection","aeEditAnchor:aeFeather",
                "prMultiSelectLeft:prMultiSelectRight","aeLensIn:aeNoZoom","aeLensOut:aeNoZoom",
                "aeCamera:aeDolly","aeResizeHorizontal:aeVerticalTextBox","prResizeHorizontal:prHorizontalText",
                "prIn:prSlip","prOut:prSlip","prRollingTrim:prSlip","prSlipNA:prSlideNA",
                "prIn:prSlide","prRollingTrim:prSlide","aeResizeHorizontal:aeLensIn","aePen:aeResizeHorizontal",
                "prResizeVertical:prSingleTransitionCenter","prCursorID-5:prUIFInsert","prCursorID-2:prNo"})
            {
                string[] tools=pair.Split(':');
                int minimum=int.MaxValue;
                foreach(string tool in tools)
                {
                    var end=new Motion();
                    end.Tick(options,tool,0,0,false,0,0,0,0,.005);
                    minimum=Math.Min(minimum,ToolArea(Tests.Raster(renderer,end,options)));
                }
                for(int direction=0;direction<2;direction++)
                {
                    var m=new Motion();
                    m.Tick(options,tools[direction],0,0,false,0,0,0,0,.005);
                    m.b.nextEffect=tools[1-direction];m.b.Retarget();
                    m.b.phaseSeconds=ToolSeconds(m.b.toolFrom,m.b.effect,options.duration);
                    m.b.toolProgress=.5;
                    if(CheckReversal(renderer,m,options)<.8*minimum)
                        throw new InvalidOperationException("Lost the body of "+pair);
                    if(tools[1]=="aeNoZoom")
                    {
                        var rim=renderer.strokes[2];
                        if(!rim.arc || rim.x<1 || rim.y>-.9 || rim.a<1.3 || rim.w<.35)
                            throw new InvalidOperationException("Lens rim failed to become the disabled mark");
                    }
                    if(pair=="prMultiSelectLeft:prMultiSelectRight")
                    {
                        var a=renderer.strokes[2];var b=renderer.strokes[3];
                        if(Math.Abs(a.x+b.x)>2.8 || Math.Abs(b.x-a.x-1.58)>.001 || a.y>-3.6 || a.w<.4 || b.w<.4)
                            throw new InvalidOperationException("Multi Select duplicated its bars on a reversal");
                    }
                }
            }
        }

        static void CheckCaretTools()
        {
            var renderer=new Renderer();
            var options=new Settings {diskOn=false,shadowOn=false,outline="#ffffff",size=8,edge=1.3,duration=400};
            foreach(string kind in new[]{"aeHand","prHand","aePick","prPick"})
            {
                var m=new Motion {picked=0xf49b33};
                bool down=kind.EndsWith("Pick",StringComparison.Ordinal);
                options.reduced=true;
                m.Tick(options,"text",0,0,false,0,0,0,0,.005);
                options.reduced=false;
                var frame=Tests.Raster(renderer,m,options,0);
                int area=ToolArea(frame);
                double now=0;
                // Interrupt a real 60 Hz caret spring after four frames and a partial fifth.
                while(now<76)
                {
                    bool click=down && now==0;
                    double dt=Math.Min(1000d/60,76-now);
                    now+=dt;
                    if(click)m.Press(now);
                    m.PickAge(now,click,down,false);
                    m.Tick(options,kind,0,0,down,0,0,0,now,dt*.001);
                    frame=Tests.Raster(renderer,m,options,now);
                    if(ToolArea(frame)<.75*area || frame[4*(40*80+40)+3]!=255)
                        throw new InvalidOperationException("Caret collapsed before "+kind);
                }
                if(down)
                {
                    m.Release(options,now);
                    while(m.b.value.reaction>0 && now<400)
                    {
                        now+=1000d/60;
                        m.PickAge(now,false,false,false);
                        m.Tick(options,"text",0,0,false,0,0,0,now,1d/60);
                    }
                    frame=Tests.Raster(renderer,m,options,now);
                    m.picked=-1;
                    var clean=Tests.Raster(renderer,m,options,now);
                    for(int i=0;i<frame.Length;i++)if(frame[i]!=clean[i])
                        throw new InvalidOperationException("Caret inherited a stale "+kind+" sample");
                    continue;
                }
                m.Tick(options,kind+"PointSlider",0,0,false,0,0,0,now+.01,.00001);
                var next=Tests.Raster(renderer,m,options,now+.01);
                int change=0;
                for(int i=0;i<frame.Length;i++)change+=Math.Abs(next[i]-frame[i]);
                if(change>.35*ToolArea(frame))
                    throw new InvalidOperationException("Slider flashed on a text to "+kind+" interruption");
            }
        }

        static void CheckToolInterruptions()
        {
            var renderer=new Renderer();
            var options=new Settings {diskOn=false,duration=400};
            foreach(string route in new[]{"aeVerticalTextBox:aeTextEdit:aeHandPointSlider",
                "aeLensIn:aeLensOut:aeNoZoom","aeNoZoom:aeLensOut:aeLensIn",
                "aeResizeHorizontal:aeRotate:aeHandPointSlider","aeResizeHorizontal:aeTrim:aeHandPointSlider",
                "aeResizeHorizontal:aeVerticalTextBox:aePen","prSlip:prRollingTrim:prIn",
                "prIn:prSingleTransitionCenter:prResizeVertical","prHand:prIn:prSlide","prPick:prHand:prAudioFade"})
            foreach(double cut in new[]{.1,.25,.5,.75,.99})
            {
                var tools=route.Split(':');
                var m=new Motion();
                options.reduced=true;
                m.Tick(options,tools[0],0,0,false,0,0,0,0,.005);
                options.reduced=false;
                m.b.nextEffect=tools[1];m.b.Retarget();
                m.b.phaseSeconds=ToolSeconds(tools[0],tools[1],options.duration);
                m.b.toolProgress=cut;
                var frame=Tests.Raster(renderer,m,options,500);
                m.b.nextEffect=tools[2];m.b.Retarget();
                // Zero progress cannot catch a track that appears at the first positive share.
                m.b.toolProgress=AdvanceTool(m.b,options.duration,.001);
                var next=Tests.Raster(renderer,m,options,501);
                int change=0;
                for(int i=0;i<frame.Length;i++)change+=Math.Abs(next[i]-frame[i]);
                if(change>.35*ToolArea(frame) || next[4*(40*80+40)+3]!=255)
                    throw new InvalidOperationException("Adobe interruption flashed at "+cut+" in "+route);
            }
            var pick=new Motion {picked=0xf49b33};
            options.reduced=true;
            pick.Tick(options,"aePick",0,0,false,0,0,0,0,.005);
            options.reduced=false;
            pick.PickAge(0,true,false,false);
            foreach(int at in new[]{117,202})
            {
                var frame=Tests.Raster(renderer,pick,options,at);
                bool click=at==202;
                double age=pick.PickAge(at,click,click,!click);
                var next=Tests.Raster(renderer,pick,options,at);
                if(click?age!=0:age<=440)throw new InvalidOperationException("Picker sample time changed");
                for(int i=0;i<frame.Length;i++)if(Math.Abs(next[i]-frame[i])>1)
                    throw new InvalidOperationException("Picker fill jumped during a second press");
            }
        }

        internal static void CheckToolBridges()
        {
            CheckSampleBorder();
            CheckToolDrags();
            CheckNumberPace();
            CheckToolSilhouettes();
            CheckCaretTools();
            CheckToolInterruptions();
            if(Math.Abs(ToolSeconds("aePen","aeEditAnchor",560)-.2296)>.0001 ||
                Math.Abs(ToolSeconds("aePen","aePick",560)-.25)>.0001 ||
                Math.Abs(ToolSeconds("aeHandPointSlider","aeResizeHorizontal",560)-.268)>.0001 ||
                Math.Abs(ToolSeconds("prHandPointSlider","prResizeHorizontal",560)-.268)>.0001)
                throw new InvalidOperationException("Adobe tool timing");
            foreach(var sequence in new[]{new[]{"aePen","aePick","aePen"},new[]{"prRazor","prRazorNA","prSlip"}})
            {
                var b=new Body{effect=sequence[0],nextEffect=sequence[1]};
                b.Retarget();
                double full=ToolSeconds(b.toolFrom,b.effect,560);
                b.toolProgress=AdvanceTool(b,560,.4*full);
                double w=b.mix,o=b.lead;
                b.toolProgress=AdvanceTool(b,560,.0001);
                double dw=b.mix-w,dO=b.lead-o;
                b.nextEffect=sequence[2];
                b.Retarget();
                b.toolProgress=AdvanceTool(b,560,.0001);
                double share,shift;
                b.Source(1,b.toolProgress,b.mix,b.lead,out share,out shift);
                if(Math.Abs(share-w-2*dw)>.02*dw || Math.Abs(shift-o-2*dO)>.02*Math.Abs(dO))
                    throw new InvalidOperationException("Interrupted tool lost momentum "+sequence[1]);
                full=ToolSeconds(b.toolFrom,b.effect,560);
                if(AdvanceTool(b,560,.82*full)!=1)
                    throw new InvalidOperationException("Rapid tool switch did not speed up "+sequence[2]);
            }
            var renderer=new Renderer{p=new Pose(),body=new Body(),motion=new Motion(),settings=new Settings()};
            foreach(var pair in drawings)
            {
                if(pair.Value.corner!=0)Physics34Tests.Modifier(pair.Key);
                if(!pair.Key.StartsWith("ae",StringComparison.Ordinal))continue;
                Drawing twin;
                if(drawings.TryGetValue("pr"+pair.Key.Substring(2),out twin) && twin.motion!=pair.Key)
                    throw new InvalidOperationException("Adobe tools diverged: "+pair.Key);
            }
            foreach(string id in new[]{"aeHand","aeTrim","aeSlip","prSlide","prLift","prExtract","prUIFInsert","prRemixTool"})
            {
                var parts=drawings[id].marks;
                int first=parts[0].orbit==0?5:6;
                if(parts[0].track[3*first+4]<=0 || parts[1].track[3*first+4]!=0 ||
                    parts[1].track[parts[1].track.Length-2*first+4]<=0)
                    throw new InvalidOperationException("Missing stagger or second mark on "+id);
            }
            foreach(string id in new[]{"prLift","prExtract","prUIFInsert"})
            {
                var shape=drawings[id];
                var l=shape.marks[0].track;
                var r=shape.marks[1].track;
                int end=l.Length-10;
                if(shape.corner!=0 || l[end]!=-r[end] || l[end+2]!=-r[end+2] ||
                    (l[end+2]==0)!=(id!="prLift") || (shape.marks.Length==4)!=(id=="prUIFInsert"))
                    throw new InvalidOperationException("Broken edit sign on "+id);
            }
            foreach(string side in new[]{"prIn","prOut","prRippleHead","prRippleTail"})
            {
                renderer.sources[0]=drawings[side];
                renderer.sources[1]=drawings["prRollingTrim"];
                for(int frame=1;frame<60;frame++)
                {
                    renderer.shares[1]=Smooth(frame/60.0);
                    renderer.shares[0]=1-renderer.shares[1];
                    int count=renderer.BridgeStrokes(1,1,1,1,0);
                    var arm=renderer.strokes[1];
                    if(count!=2 || Math.Abs(renderer.strokes[0].w-.69)>.0001 || arm.x>0 || arm.a<0 ||
                        (renderer.sources[0].trim=="trimIn"?arm.a:-arm.x)<1.9)
                        throw new InvalidOperationException("Lost the trim pivot from "+side+" at "+frame);
                }
            }
            var turn=new Body{effect="aeHandPointSlider",nextEffect="aeResizeHorizontal"};
            turn.Retarget();
            turn.toolProgress=AdvanceTool(turn,560,.055);
            turn.nextEffect="aeTextEdit";
            turn.Retarget();
            if(AdvanceTool(turn,560,.2)>.8)throw new InvalidOperationException("Two-segment switch rushed through the beads");
            for(int style=1;style<=2;style++)
            {
                int peaks=0;
                for(int frame=0;frame<240;frame++)
                {
                    double step=2*Pi/240,t=frame*step;
                    if(TypingBeat(style,t,0)>TypingBeat(style,t-step,0) && TypingBeat(style,t,0)>=TypingBeat(style,t+step,0))peaks++;
                }
                if(peaks!=1)throw new InvalidOperationException("Typing should have one crest per cycle");
            }
            foreach(string zoom in new[]{"aeZoomIn","aeZoomOut","prZoomIn","prZoomOut"})
            {
                var marks=drawings[zoom].marks;
                if(marks.Length!=1 || !marks[0].core || marks[0].orbit!=0 || marks[0].dark)
                    throw new InvalidOperationException("Keep zoom on the accent core "+zoom);
            }
            foreach(string tool in new[]{"aeZoomIn","prZoomIn","aeResizeHorizontal","aeTextEdit","prResizeHorizontal","prTextEdit","prRazorNA","prOut","prSlide"})
            {
                var target=drawings[tool];
                var path=target.bridge;
                bool grip=tool.EndsWith("ZoomIn",StringComparison.Ordinal);
                if(path==null || path.elastic==grip || grip && path.ms!=345 ||
                    tool=="aeTextEdit" && ToolSeconds(path.from,tool,560)>.2)
                    throw new InvalidOperationException("Missing transition to "+tool);
                renderer.sources[0]=drawings[path.from];
                renderer.sources[1]=target;
                renderer.shares[1]=Smooth(grip?111.0/path.ms:.5);
                renderer.shares[0]=1-renderer.shares[1];
                for(int press=0;press<=1;press++)
                {
                    int count=renderer.BridgeStrokes(1,1,1,press,0);
                    var a=renderer.strokes[1];
                    var b=renderer.strokes[2];
                    bool valid=renderer.strokes[0].w>.5;
                    if(grip)valid&=count==3 && a.arc && b.arc && a.sweep>0 && a.sweep<.57 && a.a<1.6;
                    else if(tool=="prOut")valid&=count==2 && a.x<0 && a.a>0 && renderer.strokes[0].w==.69;
                    else if(tool=="prRazorNA")valid&=count==4 && b.arc && b.sweep>0;
                    else valid&=count==3 && Math.Abs(a.x+a.a+b.x+b.a)+Math.Abs(a.y+a.b+b.y+b.b)+Math.Abs(a.w-b.w)<.001;
                    if(!valid)
                        throw new InvalidOperationException("Broken transition to "+tool);
                }
                var body=new Body{effect=tool};
                body.nextEffect=path.from;
                body.Retarget();
                double seconds=ToolSeconds(tool,path.from,560);
                body.toolProgress=AdvanceTool(body,560,seconds-.001);
                if(body.toolProgress>=1 || AdvanceTool(body,560,.002)!=1)
                    throw new InvalidOperationException("Wrong reverse timing for "+tool);
            }
        }
    }
}
