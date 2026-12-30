using System;

namespace Hypr
{
    internal enum SystemCue { None, Snip, Clipboard, PlayPause, Previous, Next }

    internal struct SystemMotion
    {
        internal SystemCue kind;
        SystemCue pending;
        internal double lead,follow,tail;
        internal bool gathering;
        bool selecting,repeat,play;
        double start,leadSpeed,followSpeed,tailSpeed;
        internal bool active { get { return kind!=SystemCue.None; } }

        internal static bool Enabled(SystemCue cue,Settings s)
        {
            return cue==SystemCue.Snip || cue==SystemCue.Clipboard ? s.shortcutsOn : s.mediaOn;
        }

        internal void Step(Input f,Settings s,double now,double dt)
        {
            if(active && !Enabled(kind,s))this=new SystemMotion();
            if(selecting && !f.snipping && kind==SystemCue.Snip)start=now-525;
            selecting=f.snipping;
            if(selecting && kind==SystemCue.Snip)pending=SystemCue.None;
            else if(f.systemCue!=SystemCue.None && Enabled(f.systemCue,s))pending=f.systemCue;
            if(pending!=SystemCue.None && !Enabled(pending,s))
                pending=SystemCue.None;
            if(pending!=SystemCue.None && (!active || kind==pending))
            {
                if(active && kind==SystemCue.PlayPause)
                {
                    // Reverse the running fold in place, carrying its velocity through rapid key presses.
                    play=repeat?!play:tail<.5;
                    repeat=true;
                }
                else if(active && !gathering && now-start>75)
                {
                    leadSpeed=-7*lead;
                    followSpeed=-4*follow;
                    tailSpeed=-4*tail;
                }
                start=now;
                kind=pending;
                pending=SystemCue.None;
            }
            if(!active)return;
            bool switching=pending!=SystemCue.None;
            double age=now-start,flex=Math.Sqrt(s.spring*.01);
            bool player=kind==SystemCue.PlayPause,fan=kind==SystemCue.Clipboard;
            const double gatherAt=315,stagger=38;
            bool open=!switching && (selecting || age<(fan?gatherAt:player?760:525));
            double damping=fan?Math.Max(.38,1-.82*flex):1-.62*flex;
            var spring=new Motion.Spring(dt,switching?49:open?29:23,open?damping:fan?.78-.32*flex:.76);
            // Stagger the targets, keeping each bead's momentum on a second Win+V.
            if(fan)
            {
                gathering|=age>=gatherAt;
                spring.Step(ref tail,ref tailSpeed,!switching && age<gatherAt+2*stagger && (gathering || age>=32)?1:0);
            }
            else if(player && open)
            {
                if(!repeat)play=age>=260;
                if(!repeat || tail!=0 || Math.Min(lead,follow)>.92)
                    new Motion.Spring(dt,27,Math.Max(.41,1-.84*flex)).Step(ref tail,ref tailSpeed,play?1:0,false);
            }
            spring.Step(ref lead,ref leadSpeed,open || fan && !switching && age<gatherAt+stagger?1:0);
            spring.Step(ref follow,ref followSpeed,open && (repeat || gathering || age>=32)?1:0);
            if(!open && lead<.025 && follow<.025 && (!fan || tail<.025))
            {
                kind=SystemCue.None;
                lead=follow=tail=leadSpeed=followSpeed=tailSpeed=0;
                gathering=repeat=play=false;
                if(switching){kind=pending;pending=SystemCue.None;start=now;}
            }
        }
    }

    internal sealed unsafe partial class Renderer
    {
        void DrawSystemCue(SystemMotion cue,Springs v,double r)
        {
            var origin=tr;
            double a=cue.lead,b=cue.follow;
            double lag=cue.kind==SystemCue.Snip?0:.34*r*(cue.gathering?Math.Max(a,cue.tail):a);
            tr.Translate(lag*v.lagX,lag*v.lagY);
            if(cue.kind==SystemCue.Snip)
            {
                for(int i=0;i<4;i++)
                {
                    double k=i%2==0?a:b;
                    Capsule(0,2.27*r*k,.29*r*k,.35*r*k,accent,Math.Min(settings.edge,.15*r*k));
                    tr.Rotate(Pi*.5);
                }
            }
            else if(cue.kind==SystemCue.Clipboard)
            {
                double flex=cue.gathering?Math.Sqrt(settings.spring*.01):0;
                for(int i=-1;i<=1;i++)
                {
                    double k=i<0?b:i==0?a:cue.tail;
                    if(k<=0)continue;
                    double bend=k*Math.Max(0,1-k)*flex;
                    double angle=i*.72*(cue.gathering?1:b)-1.42*bend;
                    double reach=r*k*(2.26+7.5*k*k*bend);
                    Capsule(reach*Math.Sin(angle),-reach*Math.Cos(angle),0,.62*r*k,accent,Math.Min(settings.edge,.21*r*k));
                }
            }
            else if(cue.kind==SystemCue.PlayPause && cue.tail!=0)
            {
                // The left pause bar becomes the spine. Fold the other bar into the play tip.
                double size=r*a,t=cue.tail,bend=Math.Sin(Pi*t);
                double y=-1.52*size,h=(.76-.145*bend)*size,w=.39*size;
                double left=(1.83+.09*bend)*size,hinge=left+1.16*Math.Max(0,1-t)*size;
                double tip=Math.Max(hinge,(2.99+.31*t-.21*bend)*size);
                path[0].Set(left,y-h,left,y+h);
                path[1].Set(hinge,y-h,hinge,y+h);
                for(int i=-2;i<=2;i++)path[4+i].Set(hinge,y+i*h*.5,tip,y);
                Stroke(Bounds(left-w,y-h-w,tip+w,y+h+w),7,w,accent,Math.Min(settings.edge,.16*size),1);
            }
            else
            {
                bool pause=cue.kind==SystemCue.PlayPause;
                double sign=cue.kind==SystemCue.Previous?-1:1;
                double x=sign*r*(pause?1.83:2.86)*a,y=-1.52*r*a;
                Capsule(x,y,.76*r*a,.39*r*a,accent,Math.Min(settings.edge,.16*r*a));
                double width=(pause?.39:.65)*r*b;
                Capsule(sign*r*(pause?2.99:1.55)*b,y*b-(1-b)*r*b,pause?.76*r*b:0,width,accent,Math.Min(settings.edge,.4*width));
            }
            tr=origin;
        }
    }
}
