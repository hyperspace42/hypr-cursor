using System;

namespace Hypr
{
    internal enum EditGesture { None, Undo, Redo, Save, SelectAll, Find }

    internal sealed class ActionMotion
    {
        internal ActionMotion Snapshot() { return (ActionMotion)MemberwiseClone(); }
        internal EditGesture gesture;
        internal double start,ban;
        internal struct Pulse
        {
            public double age,weight,at;
            internal Pulse Release(double now)
            {
                double t=Math.Max(0,now-at);
                return new Pulse {age=age+42*(1-Math.Exp(-t/42)),weight=weight*(1-Ease(t/176))};
            }
        }
        Pulse resume,handles,lens;

        internal bool Leaving(EditGesture key)
        {
            return key==EditGesture.SelectAll?handles.weight>0:key==EditGesture.Find && lens.weight>0;
        }

        internal Pulse Sample(EditGesture key,double now)
        {
            if(key!=gesture)return (key==EditGesture.SelectAll?handles:lens).Release(now);
            double ms=now-start;
            if(resume.weight==0)return new Pulse {age=ms,weight=1};
            return new Pulse {age=ms+resume.age*(1-Ease(ms/235)),weight=1-(1-resume.weight)*(1-Ease(ms/132))};
        }

        internal double typingAt,typingAmount;
        internal EditGesture typingTarget;

        internal void FromTyping(Body b,Handoff handoff,double now)
        {
            if(handoff.path!=null){start+=96;return;}
            if(b.value.typing<.8 || b.value.bar>.1 || b.value.reaction>.05 || b.goal.typing<=0 || resume.weight>0)return;
            typingAt=now;
            typingAmount=Math.Min(1,b.value.typing);
            typingTarget=gesture;
        }
        internal double duplicate,badgeSource,badgeAt;
        double duplicateRate;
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
            typingTarget=EditGesture.None;
            resume=handles=lens=new Pulse();
            ban=banSpeed=0;
            duplicate=duplicateRate=badgeSource=0;
            badgeDrag=false;
            slider=trackVelocity=sliderVelocity=0;
            onTrack=false;
        }

        internal static bool Enabled(EditGesture key,Settings s)
        {
            bool reserved=s.hotkeyOn && s.hotkeyMods==2;
            if(key==EditGesture.Save)return s.saveOn && !(reserved && s.hotkeyKey==83);
            if(key==EditGesture.SelectAll)return s.selectAllOn && !(reserved && s.hotkeyKey==65);
            if(key==EditGesture.Find)return s.findOn && !(reserved && s.hotkeyKey==70);
            return (key==EditGesture.Undo || key==EditGesture.Redo) && s.historyOn;
        }

        internal bool Step(Input f,Settings s,XY previous,double scale,double now,double dt,bool blocked,bool copying=false)
        {
            if(!s.enabled || !s.context){Reset();return false;}
            bool forbidden=f.kind=="forbidden";
            if(s.reduced){Reset();ban=forbidden?1:0;return false;}
            double oldBan=ban,oldSlider=slider;
            double oldCopy=duplicate;
            bool surface=f.kind=="dot" || f.kind=="link";
            if(blocked && !forbidden || !s.ctrlDragOn || f.escape || now-badgeAt>400)badgeSource=0;
            if(f.kind=="prCursorID-5" && duplicate>0 && !blocked && s.ctrlDragOn && !f.escape)
            {
                badgeSource=duplicate;
                badgeAt=now;
            }
            if(blocked || !surface || !s.ctrlDragOn || f.escape)duplicate=duplicateRate=0;
            else if(copying || duplicate!=0 || duplicateRate!=0)
                new Motion.Spring(dt,copying?32:25,copying?1-.6*Math.Sqrt(s.spring*.01):.86)
                    .Step(ref duplicate,ref duplicateRate,copying?1:0);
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

            bool plain=surface || f.kind=="text";
            bool retiring=handles.weight>0 || lens.weight>0;
            if(handles.weight>0 && (now-handles.at>=176 || !Enabled(EditGesture.SelectAll,s)))handles=new Pulse();
            if(lens.weight>0 && (now-lens.at>=176 || !Enabled(EditGesture.Find,s)))lens=new Pulse();
            EditGesture old=gesture;
            double oldStart=start;
            Pulse current=old>=EditGesture.SelectAll?Sample(old,now):new Pulse();
            if(blocked || f.left || f.middle || f.cancelTyping || f.taps!=0 || f.wheel!=0 ||
                gesture==EditGesture.Save && f.kind!="dot" || gesture>=EditGesture.SelectAll && !plain ||
                f.editing || f.chars>0 || f.shortcut!=null || !Enabled(gesture,s) || now-start>=560)
                gesture=EditGesture.None;
            if(!blocked && !f.left && !f.middle && f.taps==0 && f.wheel==0 && f.shortcut==null &&
                (f.gesture<EditGesture.SelectAll || plain) && Enabled(f.gesture,s))
            {
                if(gesture>=EditGesture.Save && f.gesture==gesture)return true;
                bool inside=f.kind=="text" || Motion.AdobeText(f.kind) || Motion.NumberTool(f.kind);
                bool repeat=(gesture==EditGesture.Undo || gesture==EditGesture.Redo) && inline==inside;
                Pose prior=repeat?At(now):new Pose {angle=-Math.PI*.5,orbit=1.12};
                Pose last=repeat?At(now-1):prior;
                turnSpeed=prior.angle-last.angle;
                from=prior;
                inline=inside;
                gesture=f.gesture;start=now;
            }
            if(gesture!=old)
            {
                // A rapid A → F → A reversal resumes the handles still on screen.
                resume=new Pulse();
                if(gesture==EditGesture.SelectAll){resume=handles.Release(now);handles=new Pulse();}
                if(gesture==EditGesture.Find){resume=lens.Release(now);lens=new Pulse();}
            }
            if(old>=EditGesture.SelectAll && old!=gesture && now-oldStart<560 && Enabled(old,s))
            {
                current.at=now;
                if(old==EditGesture.SelectAll)handles=current;
                else lens=current;
            }
            if(now-typingAt>=192 || typingTarget!=gesture && !Leaving(typingTarget))typingTarget=EditGesture.None;
            return gesture!=EditGesture.None || retiring || old!=gesture || oldBan!=ban || oldSlider!=slider || duplicate!=oldCopy;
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
                if(!layer && motion.actions.badgeSource>0)
                {
                    double seed=CopyBadge(ref line,phase);
                    join=Lerp(join,1,seed);
                    double scale=1+seed*travel*(1-phase)*(-.16*press+.18*motion.springValues.pop);
                    tr.Scale(scale,scale);
                }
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

        void Shortcut(EditGesture key,double r,double ms,double weight=1)
        {
            double flex=Math.Sqrt(settings.spring*.01);
            if(key==EditGesture.SelectAll)
            {
                double outwards=Smooth(ms/164)+.19*flex*Smooth(ms/138)*(1-Smooth((ms-138)/119));
                double gather=Smooth((ms-234)/239);
                ink.all=outwards*(1-gather);
                ink.handles=weight;
                normal=normal.Mix(baseColor,Smooth(ink.all)*weight);
                double rebound=.095*flex*weight*Smooth((ms-413)/51)*(1-Smooth((ms-464)/96));
                tr.Scale(1+rebound,1+rebound);
                return;
            }
            // Open the lens in the existing shape. Retract its handle before the center closes.
            ink.search=Smooth(ms/144)*(1-Smooth((ms-332)/228))*weight;
            ink.lens=r*(1.95+.19*flex*Smooth(ms/132)*(1-Smooth((ms-132)/143)));
            ink.aperture=.9*r*Smooth((ms-61)/118)*(1-Smooth((ms-330)/132))*weight;
            double extend=Smooth((ms-64)/143)*(1-Smooth((ms-279)/119));
            ink.stick=r*extend*(3.22+.26*flex*(1-Smooth((ms-186)/104)))*Smooth(weight);
            normal=normal.Mix(baseColor,ink.search);
        }

        bool ActionAccent(ActionMotion a,double r)
        {
            if(a.ban>0)
            {
                NoDrop(r,a.ban);
                return true;
            }
            if(a.duplicate>0 && p.reaction<=0 && p.typing<=0)
            {
                double q=a.duplicate;
                var bead=CopyBead(q);
                ink.offsetX=r*bead.x;
                ink.lift=-r*bead.y;
                ink.bead=r*bead.w;
                ink.dye=bead.tint;
                ink.boundX=ink.offsetX+r;
                ink.neck=r*.93*Math.Sin(Pi*Clamp(q));
            }
            for(EditGesture key=EditGesture.SelectAll;key<=EditGesture.Find;key++)
            {
                if(a.gesture!=key && !a.Leaving(key))continue;
                var pulse=a.Sample(key,now);
                Shortcut(key,r,pulse.age,pulse.weight);
            }
            if(a.gesture==EditGesture.None || a.gesture>=EditGesture.SelectAll)return false;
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
