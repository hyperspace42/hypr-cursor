using System;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        internal static void CheckToolBridges()
        {
            if(Math.Abs(ToolSeconds("aePen","aePick",560)-.2296)>.0001 ||
                Math.Abs(ToolSeconds("aeHandPointSlider","aeResizeHorizontal",560)-.2072)>.0001 ||
                Math.Abs(ToolSeconds("prHandPointSlider","prResizeHorizontal",560)-.2408)>.0001)
                throw new InvalidOperationException("Adobe tool timing");
            var renderer=new Renderer{p=new Pose()};
            foreach(string tool in new[]{"aeZoomIn","prZoomIn","prSlide"})
            {
                var target=drawings[tool];
                var path=target.bridge;
                bool corner=tool=="prSlide";
                if(path==null || path.ms!=(corner?540:345) || path.from!=(corner?"prSlip":tool.Substring(0,2)+"Hand"))
                    throw new InvalidOperationException("Missing transition to "+tool);
                renderer.sources[0]=drawings[path.from];
                renderer.sources[1]=target;
                renderer.shares[1]=Smooth((corner?153:111.0)/path.ms);
                renderer.shares[0]=1-renderer.shares[1];
                for(int press=0;press<=1;press++)
                {
                    int count=renderer.BridgeStrokes(1,1,1,press,0);
                    var a=renderer.strokes[corner?2:1];
                    var b=renderer.strokes[corner?5:2];
                    if(count!=(corner?7:3) || !a.arc || !b.arc || a.sweep<.7 || a.sweep>1.2 ||
                        Math.Abs(a.x+b.x)+Math.Abs(a.y+b.y)+Math.Abs(a.w-b.w)>.001 || renderer.strokes[0].w<1)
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
