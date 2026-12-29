using System;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        internal static void CheckToolBridges()
        {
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
            var renderer=new Renderer{p=new Pose(),body=new Body(),motion=new Motion()};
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
