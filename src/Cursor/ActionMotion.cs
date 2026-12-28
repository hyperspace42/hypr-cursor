using System;

namespace Hypr
{
    internal enum EditGesture { None, Undo, Redo }

    internal sealed class ActionMotion
    {
        internal EditGesture gesture;
        internal double start,ban;
        double banSpeed;
        internal double slider;
        double trackVelocity,sliderVelocity;
        internal bool onTrack;
        internal struct Pose
        {
            public double angle,span,orbit,visible;
        }
        Pose from;
        double turnSpeed;

        static double Ease(double t)
        {
            t=Math.Max(0,Math.Min(1,t));
            return t*t*(3-2*t);
        }

        // Damped unit step, evaluated on the render clock at any refresh rate.
        internal static double Rise(double ms)
        {
            return ms<=0?0:1-Math.Exp(-.018*ms)*(Math.Cos(.020*ms)+.9*Math.Sin(.020*ms));
        }

        internal Pose At(double now)
        {
            double ms=Math.Max(0,now-start);
            Pose v=new Pose();
            double direction=gesture==EditGesture.Undo?-1:1;
            double t=ms/560,launch=Rise(ms*.94);
            // The head accelerates before its tail catches up. Preserve tangential speed on a repeat.
            v.angle=from.angle+turnSpeed*ms*Math.Exp(-ms/62)+
                direction*Math.PI*1.83*(1-(1+6.6*t)*Math.Exp(-6.6*t));
            v.span=(from.span*(1-launch)+Math.PI*.435*launch)*(1-Ease((ms-170)/322));
            v.visible=(from.visible+(1-from.visible)*Ease(ms/60))*(1-Ease((ms-418)/142));
            double reach=Rise(ms*1.27);
            v.orbit=(from.orbit+(2.32-from.orbit)*reach)*(1-.66*Ease((ms-283)/277));
            return v;
        }

        internal void Reset()
        {
            gesture=EditGesture.None;
            ban=banSpeed=0;
            slider=trackVelocity=sliderVelocity=0;
            onTrack=false;
        }

        internal static bool Enabled(EditGesture key,Settings s)
        {
            return key!=EditGesture.None && s.historyOn;
        }

        internal bool Step(Input f,Settings s,XY previous,double scale,double now,double dt,bool blocked)
        {
            if(!s.enabled || !s.context){Reset();return false;}
            bool forbidden=f.kind=="forbidden";
            if(s.reduced){Reset();ban=forbidden?1:0;return false;}
            double oldBan=ban,oldSlider=slider;
            if(forbidden || ban>0)
                new Motion.Spring(dt,forbidden?24:32,forbidden?1-.36*Math.Sqrt(s.spring*.01):.82)
                    .Step(ref ban,ref banSpeed,forbidden?1:0);
            onTrack=f.kind=="slider" && s.sliderOn;
            if(!onTrack)slider=trackVelocity=sliderVelocity=0;
            else
            {
                // Filter signed velocity first so reversing direction briefly gathers the pair.
                double travel=(f.angle==0?f.p.x-previous.x:f.p.y-previous.y)/scale;
                double velocity=Math.Max(-1800,Math.Min(1800,travel/Math.Max(.001,dt)));
                if(f.left && (f.taps&1)==0)trackVelocity+=(velocity-trackVelocity)*(1-Math.Exp(-dt/.031));
                else trackVelocity=0;
                double target=.155*Math.Tanh(Math.Max(0,Math.Abs(trackVelocity)-14)/315);
                var tension=new Motion.Spring(dt,target>slider?39:28,.82-.31*Math.Sqrt(s.spring*.01));
                tension.Step(ref slider,ref sliderVelocity,target,false);
            }

            if(blocked || f.left || f.middle || f.cancelTyping || f.taps!=0 || f.wheel!=0 ||
                f.editing || f.shortcut!=null || !Enabled(gesture,s) || now-start>=560)
                gesture=EditGesture.None;
            if(!blocked && !f.left && !f.middle && f.taps==0 && Enabled(f.gesture,s))
            {
                bool repeat=gesture!=EditGesture.None;
                Pose prior=repeat?At(now):new Pose {angle=-Math.PI*.5,orbit=1.12};
                Pose last=repeat?At(now-1):prior;
                turnSpeed=prior.angle-last.angle;
                from=prior;
                gesture=f.gesture;start=now;
            }
            return gesture!=EditGesture.None || oldBan!=ban || oldSlider!=slider;
        }
    }

    internal sealed unsafe partial class Renderer
    {
        // Resolve the rim, coloured band and slash together so shared edges are sampled only once.
        void NoDrop(double r,double amount)
        {
            double outer=r*(1+1.18*amount),edge=Math.Min(settings.edge,r*.46);
            double band=.56*r*Smooth(amount/.84),slash=Smooth((amount-.22)/.78);
            double reach=(outer-edge-.5*band)*slash/Math.Sqrt(2);
            double width=.48*band*Smooth(slash/.5),aa=Lerp(unit,unit/samples,Smooth(amount/.55));
            Rgb face=Math.Abs(baseColor.luma-accent.luma)>=78000 ? baseColor :
                accent.luma>=128000 ? new Rgb(18,18,18) : new Rgb(248,248,248);
            face=normal.Mix(face,Smooth(amount/.8));
            var tile=Bounds(-outer,-outer,outer,outer);
            for(int j=tile.top;j<tile.bottom;j++,tile.y+=samples*tile.by)
            {
                byte* dst=bits+j*stride+tile.left*4;
                double x0=tile.x;
                for(int i=tile.left;i<tile.right;i++,dst+=4,x0+=samples*tile.ax)
                {
                    double total=0,inside=0,fill=0;
                    for(int v=0;v<samples;v++)
                    for(int u=0;u<samples;u++)
                    {
                        double x=x0+u*tile.ax,y=tile.y+v*tile.by;
                        double d=outer-Norm(x,y);
                        total+=Clamp(.5+d*aa);
                        double body=Clamp(.5+(d-edge)*aa);
                        inside+=body;
                        double hole=Math.Min(body,Clamp(.5+(d-edge-band)*unit));
                        if(width>0 && hole>0)
                        {
                            double h=Clamp((x-y)*.5,-reach,reach);
                            double line=Clamp(.5+(width-Norm(x-h,y+h))*aa)*Clamp(2*width*aa);
                            hole=Math.Min(hole,1-line);
                        }
                        fill+=hole;
                    }
                    if(total<=0)continue;
                    double rim=(total-inside)*weight,ink=(inside-fill)*weight;
                    fill*=weight;
                    Over(dst,face.r*fill+accent.r*ink+outline.r*rim,face.g*fill+accent.g*ink+outline.g*rim,
                        face.b*fill+accent.b*ink+outline.b*rim,total*weight);
                }
            }
        }

        bool ActionAccent(ActionMotion a,double r)
        {
            if(a.ban>0)
            {
                NoDrop(r,a.ban);
                return true;
            }
            if(a.gesture==EditGesture.None)return false;
            var pose=a.At(now);
            double radius=pose.orbit*r,thickness=.36*r*(.48+.52*pose.visible),ext=radius+thickness;
            Stroke(Bounds(-ext,-ext,ext,ext),0,thickness,accent,Math.Min(settings.edge,.42*thickness),
                pose.visible,radius,pose.angle,pose.span);
            return false;
        }
    }
}
