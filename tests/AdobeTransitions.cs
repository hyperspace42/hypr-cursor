using System;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        static void CheckToolDrags()
        {
            var renderer=new Renderer();
            var options=new Settings {diskOn=false};
            var pixels=new byte[80*80*4];
            foreach(int hz in new[]{60,144,240})
            foreach(string kind in new[]{"aeRotate","prRotate","aePen","prPenAdd","aeTrim","aeResizeHorizontal","aeSlip","prSlip","prSlide"})
            {
                var model=new Motion();
                double dt=1.0/hz;
                bool rotate=kind=="aeRotate" || kind=="prRotate",pen=PointerHistory.Pen(kind);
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
                        if(rotate ? Math.Abs(drag.turn-Math.Atan2(3,4))>.01 || renderer.strokes[1].sweep>1.6 :
                            pen ? Math.Abs(line.a+2.76)>.03 || Math.Abs(line.b+2.07)>.03 :
                            drag.travel<.2 || drag.travel>.26)
                            throw new InvalidOperationException("Adobe drag direction "+kind+" "+hz);
                    }
                    if(i==hz && (rotate?drag.turn<2.9:pen?drag.tangentX<.95:drag.travel>-.9))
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
                        (stage==0 && (m.toolDrag.stride>-.72 || right.a>2.54 || right.w<=left.w)) ||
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

        internal static void CheckToolBridges()
        {
            CheckToolDrags();
            CheckNumberPace();
            if(Math.Abs(ToolSeconds("aePen","aePick",560)-.2296)>.0001 ||
                Math.Abs(ToolSeconds("aeHandPointSlider","aeResizeHorizontal",560)-.207)>.0001 ||
                Math.Abs(ToolSeconds("prHandPointSlider","prResizeHorizontal",560)-.207)>.0001)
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
