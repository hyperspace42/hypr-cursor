using System;

namespace Hypr
{
    internal enum EditGesture { None, Undo, Redo, Cut }

    internal sealed class ActionMotion
    {
        internal EditGesture gesture;
        internal double start,ban;
        double banSpeed;
        internal double slider;
        double trackVelocity,sliderVelocity;
        internal bool onTrack;
        internal bool splitCore;
        internal struct Pose
        {
            public double angle,span,orbit,visible;
            public double gap,squeeze;
        }
        Pose from;
        double turnSpeed,gapSpeed;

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
            if(gesture==EditGesture.Cut)
            {
                // A bounded cubic carries the current velocity through repeated cuts without crossing the centre.
                double phase=Math.Min(1,ms/230),span=.78-from.gap;
                double speed=Math.Max(-3*from.gap,Math.Min(3*span,230*gapSpeed));
                v.gap=(from.gap+span*Ease(phase)+speed*phase*(1-phase)*(1-phase))*(1-Ease((ms-240)/270));
                v.squeeze=(from.squeeze+(.055-from.squeeze)*Ease(ms/105))*(1-Ease((ms-105)/145))-
                    .045*Ease((ms-332)/160)*(1-Ease((ms-492)/128));
                return v;
            }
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
            return key==EditGesture.Cut ? s.cutOn : key!=EditGesture.None && s.historyOn;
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

            if(f.kind!="dot" && f.kind!="link")splitCore=false;
            if(blocked || f.left || f.middle || f.cancelTyping || f.taps!=0 || f.wheel!=0 ||
                f.editing || f.shortcut!=null || !Enabled(gesture,s) || now-start>=(gesture==EditGesture.Cut?620:560))
                gesture=EditGesture.None;
            if(!blocked && !f.left && !f.middle && f.taps==0 && Enabled(f.gesture,s))
            {
                bool repeat=gesture!=EditGesture.None && (gesture==EditGesture.Cut)==(f.gesture==EditGesture.Cut);
                Pose prior=repeat?At(now):new Pose {angle=-Math.PI*.5,orbit=1.12};
                Pose last=repeat?At(now-1):prior;
                turnSpeed=prior.angle-last.angle;
                gapSpeed=prior.gap-last.gap;
                from=prior;
                gesture=f.gesture;start=now;
                splitCore=f.kind=="dot" || f.kind=="link";
            }
            return gesture!=EditGesture.None || oldBan!=ban || oldSlider!=slider;
        }
    }

    internal sealed unsafe partial class Renderer
    {
        // Draw the two halves in one coverage pass, with a seam that closes on contact.
        void SplitDot(double r,ActionMotion.Pose v,bool core)
        {
            double k=Math.Max(0,v.gap),gap=r*k,seam=Smooth(k/.45);
            double sx=1-v.squeeze,sy=1+v.squeeze;
            double rim=Math.Min(settings.edge,r*Lerp(.46,.265,seam))*unit;
            double coverage=weight*(core?1:seam),inset=rim*seam;
            double w=r*sx+gap,h=r*sy;
            var tile=Bounds(-w,-h,w,h);
            var right=normal.Mix(normal.accentShare>.5?baseColor:accent,Smooth(k/.78));
            for(int j=tile.top;j<tile.bottom;j++,tile.y+=samples*tile.by)
            {
                byte* dst=bits+j*stride+tile.left*4;
                double x=tile.x;
                for(int i=tile.left;i<tile.right;i++,dst+=4,x+=samples*tile.ax)
                {
                    var color=x<0?normal:right;
                    double outer=0,inner=0;
                    for(int u=0;u<samples;u++)
                    {
                        double px=x+u*tile.ax,dx=(Math.Abs(px)-gap)/sx;
                        // A pixel straddling the cut receives coverage from both halves.
                        double near=dx*unit+.5,far=.5-(Math.Abs(px)+gap)*unit/sx;
                        double outside=Clamp(near)+Clamp(far),fill=Clamp(near-inset)+Clamp(far-inset);
                        for(int sample=0;sample<samples;sample++)
                        {
                            double inside=(r-Norm(dx,(tile.y+sample*tile.by)/sy))*unit+.5;
                            outer+=Math.Min(Clamp(inside),outside);
                            inner+=Math.Min(Clamp(inside-rim),fill);
                        }
                    }
                    if(outer==0)continue;
                    double edge=(outer-inner)*coverage;
                    inner*=coverage;
                    Over(dst,color.r*inner+outline.r*edge,color.g*inner+outline.g*edge,
                        color.b*inner+outline.b*edge,outer*coverage);
                }
            }
        }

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
            if(a.gesture==EditGesture.Cut)
            {
                SplitDot(a.splitCore?Math.Max(.65,p.diameter*.5):r,pose,a.splitCore);
                // Leave the active tool or caret visible at the hotspot.
                return a.splitCore;
            }
            double radius=pose.orbit*r,thickness=.36*r*(.48+.52*pose.visible),ext=radius+thickness;
            Stroke(Bounds(-ext,-ext,ext,ext),0,thickness,accent,Math.Min(settings.edge,.42*thickness),
                pose.visible,radius,pose.angle,pose.span);
            return false;
        }
    }
}
