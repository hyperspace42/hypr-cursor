using System;

namespace Hypr
{
    internal enum EditGesture { None, Undo, Redo, Save }

    internal sealed class ActionMotion
    {
        internal ActionMotion Snapshot() { return (ActionMotion)MemberwiseClone(); }
        internal EditGesture gesture;
        internal double start,ban;
        double banSpeed;
        bool badgeDrag;
        internal double slider;
        double trackVelocity,sliderVelocity;
        internal bool onTrack;
        internal bool inline;
        internal struct Sweep
        {
            public double amount,low,mid,high;

            public double Tint(double original,double position)
            {
                double end=position<0?low:high;
                return original*(1-amount)+mid+(end-mid)*Ease(Math.Abs(position));
            }
        }
        internal struct Pose
        {
            public double angle,span,orbit,visible;
            public Sweep sweep;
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
            if(inline)
            {
                // Carry the three visible stops into a repeat, even midway through a reversal.
                double pos=direction*(2*Ease((ms-48)/338)-1);
                double enter=Ease(ms/102),fade=1-Ease((ms-358)/202);
                double keep=(1-enter)*fade,light=.96*enter*fade;
                v.sweep.amount=keep*from.sweep.amount+light;
                v.sweep.low=keep*from.sweep.low+light*(1-Ease((1+pos)/1.18));
                v.sweep.mid=keep*from.sweep.mid+light*(1-Ease(Math.Abs(pos)/1.18));
                v.sweep.high=keep*from.sweep.high+light*(1-Ease((1-pos)/1.18));
                return v;
            }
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
            badgeDrag=false;
            slider=trackVelocity=sliderVelocity=0;
            onTrack=false;
        }

        internal static bool Enabled(EditGesture key,Settings s)
        {
            if(key==EditGesture.Save)return s.saveOn && !(s.hotkeyOn && s.hotkeyMods==2 && s.hotkeyKey==83);
            return key!=EditGesture.None && s.historyOn;
        }

        internal bool Step(Input f,Settings s,XY previous,double scale,double now,double dt,bool blocked)
        {
            if(!s.enabled || !s.context){Reset();return false;}
            bool forbidden=f.kind=="forbidden";
            if(s.reduced){Reset();ban=forbidden?1:0;return false;}
            double oldBan=ban,oldSlider=slider;
            badgeDrag=f.kind=="prCursorID-5" || f.kind=="aeLayerMove" || forbidden && badgeDrag;
            if(forbidden || ban>0)
            {
                // Both drag badges use the slash as a shared stroke, even through a reversal.
                double rate=badgeDrag?Math.Max(12,Math.Min(26,9800/s.duration)):forbidden?24:32;
                double damping=badgeDrag?1-.05*Math.Sqrt(s.spring*.01):forbidden?1-.36*Math.Sqrt(s.spring*.01):.82;
                new Motion.Spring(dt,rate,damping).Step(ref ban,ref banSpeed,forbidden?1:0);
            }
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

            if(blocked || f.left || f.middle || f.cancelTyping || f.taps!=0 || f.wheel!=0 || gesture==EditGesture.Save && f.kind!="dot" ||
                f.editing || f.shortcut!=null || !Enabled(gesture,s) || now-start>=560)
                gesture=EditGesture.None;
            if(!blocked && !f.left && !f.middle && f.taps==0 && Enabled(f.gesture,s))
            {
                if(gesture==EditGesture.Save && f.gesture==gesture)return true;
                bool inside=f.kind=="text" || Motion.AdobeText(f.kind) || Motion.NumberTool(f.kind);
                bool repeat=gesture!=EditGesture.None && gesture!=EditGesture.Save && inline==inside;
                Pose prior=repeat?At(now):new Pose {angle=-Math.PI*.5,orbit=1.12};
                Pose last=repeat?At(now-1):prior;
                turnSpeed=prior.angle-last.angle;
                from=prior;
                inline=inside;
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
            bool layer=this.body.effect=="aeLayerMove";
            bool dragging=(layer || this.body.effect=="prCursorID-5") && this.body.count==0 && p.reaction>0;
            double outer=r*(1+1.18*amount),edge=Math.Min(settings.edge,r*.46);
            // The ring and caret share a capsule, including when a drag crosses the boundary twice.
            double shaft=0,gradient=0;
            if(!dragging && p.bar>0 && amount<1)
            {
                double radius=Math.Max(1,p.diameter*.5);
                shaft=CaretStem(ref radius)*(1-Smooth((amount-.32)/.68));
                outer=Lerp(radius,2.18*r,amount);
                edge=Math.Min(settings.edge,outer*Lerp(.46,.3,Clamp(shaft/outer)));
                gradient=Clamp(shaft/outer)*(1-Smooth(amount/.8));
            }
            double band=.56*r*Smooth(amount/.84),slash=Smooth((amount-.22)/.78);
            double reach=(outer-edge-.5*band)*slash/Math.Sqrt(2);
            double width=.48*band*Smooth(slash/.5),aa=Lerp(unit,unit/samples,Smooth(amount/.55));
            double extent=outer,badge=0,rimWidth=0;
            int arms=0;
            double second=0,secondRim=0;
            if(dragging)
            {
                double phase=layer?Clamp((p.reaction-.18)/.82):Clamp(p.reaction),press=Clamp(motion.springValues.press);
                var marks=drawings[this.body.effect].marks;
                var core=new StrokePose();var line=new StrokePose();var upright=new StrokePose();
                core.Add(marks[0],p.reaction,press,1,0,settings.spring,0);
                line.Add(marks[1],phase,press,1,0,settings.spring,0);
                upright.Add(marks[2],phase,press,1,0,settings.spring,0);
                StretchDrag(ref line,!layer);
                StretchDrag(ref upright,!layer);
                double k=Clamp(amount),travel=1-k,join=Smooth(p.reaction/.16);
                outer+=r*(core.w-1)*travel;
                edge=Lerp(edge,Math.Min(settings.edge,.44*r*core.w),travel);
                if(layer)
                {
                    // The upper rail leads. Its partner follows the bend and joins it as a single slash.
                    double angle=-Pi*.25*Smooth((k-.05)/.71),bend=.29*r*Math.Sin(Pi*Smooth(k/.73));
                    double cs=Math.Cos(angle),sn=Math.Sin(angle);
                    for(int i=0;i<2;i++)
                    {
                        StrokePose bar=i==0?line:upright;
                        double move=Smooth((k-.095*i)/.84),leave=1-move;
                        double x=r*leave*(bar.x+bar.a)*.5+bend,y=r*leave*bar.y-bend;
                        double span=Lerp(r*(bar.a-bar.x)*.5,outer-edge-.5*band,move)*(1-.19*Math.Sin(Pi*move));
                        double rim=Math.Min(settings.edge,.44*r*bar.w)*(1-Smooth((k-.6)/.31));
                        double w=Lerp(r*bar.w,band*.48+rim,move);
                        if(i==0){badge=w;rimWidth=rim;}
                        else {second=w;secondRim=rim;}
                        path[i].Set(x-span*cs,y-span*sn,x+span*cs,y+span*sn);
                        extent=Math.Max(extent,Math.Max(x,y)+span+w);
                    }
                    arms=1;
                }
                else
                {
                    double lift=Smooth(k/.055)*Smooth(p.reaction/.32);
                    double x=r*travel*join*Lerp((line.x+line.a)*.5,2.48,lift);
                    double y=r*travel*join*Lerp(line.y,2.48,lift);
                    double angle=-Pi*.25*Lerp(1,Smooth((k-.14)/.7),join);
                    double c=Math.Cos(angle),s=Math.Sin(angle);
                    double half=r*Lerp((line.a-line.x)*.5,.98,lift);
                    double span=Lerp(reach*Math.Sqrt(2),Lerp(half,outer-edge-.5*band,k),join);
                    double stem=r*Lerp((upright.b-upright.y)*.5,.98,lift)*Smooth((travel-.42)/.51);
                    path[0].Set(x-span*c,y-span*s,x+span*c,y+span*s);
                    path[1].Set(x+stem*s,y-stem*c,x-stem*s,y+stem*c);
                    arms=stem>0?2:1;
                    double radius=Lerp(width,r*Lerp(Lerp(line.w,.43,lift),.48*.56,k),join);
                    double detached=Smooth(travel/.27)*join;
                    badge=radius+Math.Min(settings.edge,.44*radius)*Smooth((k-.2)/.4)*detached;
                    rimWidth=Math.Min(settings.edge,.44*badge)*detached;
                    extent=Math.Max(outer,Math.Max(x,y)+Math.Max(span,stem)+badge);
                }
            }
            Rgb face=Math.Abs(baseColor.luma-accent.luma)>=78000 ? baseColor :
                accent.luma>=128000 ? new Rgb(18,18,18) : new Rgb(248,248,248);
            face=normal.Mix(face,Smooth(amount/.8));
            var tile=Bounds(-outer,-outer-shaft,extent,extent+shaft);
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
                        double d=outer-Norm(x,shaft>0?Math.Max(0,Math.Abs(y)-shaft):y);
                        double cover=Clamp(.5+d*aa);
                        double body=Clamp(.5+(d-edge)*aa);
                        double hole=Math.Min(body,Clamp(.5+(d-edge-band)*unit));
                        if(gradient>0)hole*=1-gradient*Smooth(.34-y/(shaft+outer));
                        if(dragging)
                        {
                            double gap=badge-PathDistance(x,y,arms);
                            double opacity=Clamp(2*badge*aa);
                            double paint=Clamp(.5+(gap-rimWidth)*aa)*opacity;
                            cover=Math.Max(cover,Clamp(.5+gap*aa)*opacity);
                            if(layer && second>0)
                            {
                                gap=second-Math.Sqrt(path[1].SquaredDistance(x,y));
                                opacity=Clamp(2*second*aa);
                                paint=Math.Max(paint,Clamp(.5+(gap-secondRim)*aa)*opacity);
                                cover=Math.Max(cover,Clamp(.5+gap*aa)*opacity);
                            }
                            body=Math.Max(body,paint);
                            hole=Math.Min(hole,body-paint);
                        }
                        else if(width>0 && hole>0)
                        {
                            double h=Clamp((x-y)*.5,-reach,reach);
                            double line=Clamp(.5+(width-Norm(x-h,y+h))*aa)*Clamp(2*width*aa);
                            hole=Math.Min(hole,1-line);
                        }
                        total+=cover;inside+=body;fill+=hole;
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
            if(a.gesture==EditGesture.Save)
            {
                double ms=now-a.start,arrive=Smooth(ms/105),fall=Smooth((ms-82)/222);
                // Transfer the bead's area into the dot before their centres coincide.
                double absorb=Smooth((ms-170)/90),pigment=Smooth((ms-190)/110);
                double glow=pigment*(1-Smooth((ms-300)/260));
                ink.offsetX=r*(1.9-.38*arrive-.87*fall)*(1-fall);
                ink.lift=r*(1.2+1.02*arrive+.8*fall)*(1-fall);
                ink.boundX=ink.offsetX+r;
                ink.bead=.69*r*arrive;
                ink.neck=.88*r*arrive*(1-absorb);
                ink.dye=arrive*(1-pigment);
                normal=normal.Mix(accent,.72*glow);
                double bounce=.215*absorb*(1-Smooth((ms-260)/300))*Math.Min(1,settings.dotDeform*.01);
                tr.Scale(1+bounce,1+bounce);
                return false;
            }
            var pose=a.At(now);
            if(a.inline){ink.history=pose.sweep;return false;}
            double radius=pose.orbit*r,thickness=.36*r*(.48+.52*pose.visible),ext=radius+thickness;
            Stroke(Bounds(-ext,-ext,ext,ext),0,thickness,accent,Math.Min(settings.edge,.42*thickness),
                pose.visible,radius,pose.angle,pose.span);
            return false;
        }
    }
}
