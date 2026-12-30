using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
#pragma warning disable 0649
        public struct Mark
        {
            public string channel;
            public double[] track,close;
            public double orbit,zoom;
            public bool dark,core,ellipse,solid;
        }
        public sealed class Drawing
        {
            public Mark[] marks;
            public int split,corner;
            public string family,badge,motion,trim;
            public double angle;
            public Bridge bridge;
        }
        public sealed class Bridge
        {
            public string from;
            public int steps,travel,ms;
            public bool elastic;
            public double[][] tracks;
        }
#pragma warning restore 0649
        static readonly Dictionary<string,Drawing> drawings;
        // Decode the tracks while the native pointer is still visible, before the first frame.
        static readonly int maxMarks;
        static Renderer()
        {
            drawings=LoadDrawings();
            foreach(var shape in drawings.Values)maxMarks=Math.Max(maxMarks,shape.marks.Length);
        }
        static Dictionary<string,Drawing> LoadDrawings()
        {
            using (var stream=typeof(Renderer).Assembly.GetManifestResourceStream("marks"))
            using (var reader=new StreamReader(stream))
                return new JavaScriptSerializer().Deserialize<Dictionary<string,Drawing>>(reader.ReadToEnd());
        }
        internal static string MotionKey(string kind)
        {
            Drawing drawing;
            if(kind==null || !drawings.TryGetValue(kind,out drawing))return kind;
            return drawing.family=="text"?"aeTextEdit":drawing.motion;
        }
        internal static bool AdobeFollower(string kind)
        {
            Drawing drawing;
            return kind!=null && drawings.TryGetValue(kind,out drawing) && drawing.corner!=0;
        }

        internal static bool BlockMark(string kind)
        {
            Drawing d;
            return kind=="prNo" || kind!=null && drawings.TryGetValue(kind,out d) && d.badge=="no";
        }
        internal static bool Related(string a,string b) { return drawings[a].family==drawings[b].family; }
        static bool Conflicting(Drawing a,Drawing b)
        {
            return a.corner!=0 && a.corner==b.corner && (a.marks[a.split].orbit!=0)!=(b.marks[b.split].orbit!=0);
        }
        internal static double ToolSeconds(string a,string b,double duration)
        {
            if(a=="aeNoZoom" && b=="aeLensOut")b="aeLensIn";
            if(b=="aeNoZoom" && a=="aeLensOut")a="aeLensIn";
            if(drawings[a].family=="audioFade" || drawings[b].family=="audioFade")
                return Clamp(duration*.5/1000,.22,.38);
            if(Motion.Zoom(a) && drawings[b].family=="lens" || Motion.Zoom(b) && drawings[a].family=="lens")
                return Clamp(duration*.22/560,.17,.29);
            var path=drawings[b].bridge;
            bool forward=path!=null && path.from==a;
            if(!forward)path=drawings[a].bridge;
            if(path!=null && (forward || path.from==b))
            {
                if(path.elastic)return path.ms*.001*Clamp(duration/560,.76,1.52);
                return (forward?path.ms:path.travel+.2*(path.ms-path.travel))*.001;
            }
            if(Motion.Zoom(b))return Motion.Zoom(a) ? .176 : .175;
            if(Motion.Zoom(a))return .175;
            bool ae=drawings[b].motion.StartsWith("ae",StringComparison.Ordinal);
            if(Related(a,b) && !Conflicting(drawings[a],drawings[b]))
                return ae ? Clamp(duration*.00037,.165,.35) : Clamp(duration*.00043,.19,.405);
            return ae ? Clamp(duration*.00041,.19,.385) : Clamp(duration*.00064,.315,.585);
        }
        internal static double AdvanceTool(Body b,double duration,double dt)
        {
            var reverse=drawings[b.toolFrom].bridge;
            if(reverse==null || reverse.elastic || reverse.from!=b.effect || b.count!=1 || b.sources[0]!=b.toolFrom)
            {
                b.phaseSeconds=ToolSeconds(b.toolFrom,b.effect,duration)*b.toolScale;
                return Math.Min(1,b.toolProgress+dt/b.phaseSeconds);
            }
            // Cross the quiet settling tail quickly when leaving a fully formed tool.
            double tail=reverse.ms-reverse.travel,ms=b.toolProgress*reverse.ms;
            double elapsed=ms-.8*Math.Min(tail,ms)+dt*1000/b.toolScale;
            b.phaseSeconds=reverse.ms*.001*b.toolScale*(elapsed<.2*tail?.2:1);
            return Math.Min(1,(elapsed+Math.Min(.8*tail,4*elapsed))/reverse.ms);
        }
        internal static double ToolAngle(Body body,string kind)
        {
            var target=drawings[kind];
            if(target.family!="resize" || body.count==0)return target.angle;
            double sum=0,turn=0;
            for(int i=0;i<body.count;i++)
                if(drawings[body.sources[i]].family=="resize")
                {
                    sum+=body.weights[i];
                    turn+=body.weights[i]*body.angles[i];
                }
            if(sum==0)return target.angle;
            double delta=target.angle-turn/sum;
            return Math.Abs(delta)<=Pi/2?target.angle:target.angle-Pi*Math.Floor(delta/Pi+.5);
        }

        struct StrokePose
        {
            // Lines use a,b for the other end. Arcs use them for radius and bearing.
            public double x,y,a,b,w,sweep,tint,angle,squash,taper;
            public bool arc,pipette,badge;
            public string family;
            public void Add(Mark m,double t,double pressure,double share,double turn,double spring,double pressTint,bool sharedCore=false,double lead=0,double closing=0)
            {
                arc=m.orbit!=0;
                if(m.ellipse)squash+=.34*share;
                int stride=arc?6:5;
                double[] data=m.track;
                int down=data.Length-stride;
                double frame=Clamp(t)*(down/stride-1);
                int n=Math.Min((int)frame,down/stride-2);
                double fraction=frame-n;
                pressure*=Smooth(t);
                double rebound=(spring-45)*.013*Smooth((t-.48)/.26);
                // Rotate each core into screen space before blending unrelated silhouettes.
                double cos=1,sin=0;
                if(sharedCore && turn!=0){cos=Math.Cos(turn);sin=Math.Sin(turn);turn=0;}
                for(int j=0;j<stride;j++)
                {
                    int k=n*stride+j;
                    double v=Lerp(data[k],data[k+stride],fraction);
                    if(j<(arc?3:4))v+=rebound*(v-data[down-stride+j]);
                    if(closing>0 && m.close!=null)v=Lerp(v,Lerp(m.close[k],m.close[k+stride],fraction),closing);
                    v=(share+(j==4?0:lead))*(v+pressure*data[down+j]);
                    if(j==0){x+=v*cos;y+=v*sin;}
                    else if(j==1){y+=v*cos;x-=v*sin;}
                    else if(j==2){a+=v*cos;b+=v*sin;}
                    else if(j==3){b+=v*cos;a-=v*sin;}
                    else if(j==4)w+=v;
                    else sweep+=v;
                }
                if(!m.dark)tint+=share*(m.core?Smooth(t):1);
                else if(!m.solid && m.channel!="dot/0")tint+=share*pressTint*pressure;
                angle+=share*turn;
            }
        }

        // Reused on every frame, including at high refresh rates. One shared core stays on top.
        readonly Drawing[] sources=new Drawing[Body.MaxSources+1];
        readonly double[] shares=new double[Body.MaxSources+1];
        readonly double[] offsets=new double[Body.MaxSources+1];
        readonly StrokePose[] strokes=new StrokePose[1+maxMarks*(Body.MaxSources+1)];

        static double ToolTime(double share) { return .5+Math.Sin(Math.Asin(2*Clamp(share)-1)/3); }

        // A newly arriving track must grow out of the remaining pose before replacing it.
        static double BridgeCoverage(double amount,double share)
        {
            return amount>=1?1:Smooth(share/(.25*Math.Sqrt(1-amount)));
        }

        // Recover the path from the visible blend so reversing or interrupting a turn keeps its pose.
        int BridgeStrokes(int last,int count,double t,double pressure,double wheel,double travel=0)
        {
            for(int i=0;i<=last;i++)
            {
                var shape=sources[i];
                var path=shape.bridge;
                if(shares[i]<=0)continue;
                bool handle=shape.family=="handle";
                bool nib=shape.motion=="aePick" || handle;
                bool lockLens=shape.motion=="aeNoZoom";
                double source=0,target=0,rival=0,roll=0,textTurn=0,support=-1,plusArm=0;
                bool flipStem=false;
                double edgeShare=0;
                if(shape.trim!=null)
                {
                    // The rolling edit sits halfway across the pass, with both ends extended.
                    path=drawings["prOut"].bridge;
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k].trim=="trimIn")source+=shares[k];
                        if(sources[k].trim=="trimOut")target+=shares[k];
                        if(sources[k].trim=="trimRoll")roll+=shares[k];
                    }
                    if(source+target<=0)continue;
                    support=source+target+roll-Math.Max(roll,Math.Max(source,target));
                    source+=roll*.5;target+=roll*.5;
                }
                else if(lockLens)
                {
                    if(ink.scrollX!=0 || ink.scrollY!=0)continue;
                    double drift=0,lead=0;
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k].family=="lens"){source+=shares[k];drift+=offsets[k];}
                        if(sources[k].motion=="aeLensIn"){plusArm+=shares[k];lead+=offsets[k];}
                        if(sources[k]==shape)target+=shares[k];
                    }
                    if(source>0)plusArm=plusArm/source*(1-drift)+lead;
                }
                else if(nib)
                {
                    if(handle)path=drawings["aeDirectionHandleSelection"].bridge;
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k].family=="pen")source+=shares[k];
                        if(sources[k].family==shape.family)target+=shares[k];
                        else if(sources[k].family=="handle" || sources[k].motion=="aePick")rival+=shares[k];
                    }
                }
                else if(shape.motion=="prSlide" || shape.motion=="prSlideNA")
                {
                    path=drawings["prSlide"].bridge;
                    for(int k=0;k<=last;k++)
                    {
                        string tool=sources[k].motion;
                        if(tool=="aeSlip" || tool=="prSlipNA")source+=shares[k];
                        if(tool=="prSlide" || tool=="prSlideNA")target+=shares[k];
                    }
                }
                else if(Motion.NumberTool(shape.motion) || shape.family=="text")
                {
                    // Treat all three poses as one track. A third tool can interrupt either segment.
                    double rails=0,dots=0,text=0,drift=0,turn=0,axis=0;
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k].motion=="aeHandPointSlider")rails+=shares[k];
                        if(sources[k].motion=="aeResizeHorizontal")dots+=shares[k];
                        if(sources[k].motion=="aeTrim")edgeShare+=shares[k];
                        if(sources[k].family=="text")
                        {
                            if(text==0)axis=sources[k].angle;
                            text+=shares[k];
                            textTurn+=sources[k].angle*shares[k];
                            drift+=offsets[k];
                            turn+=sources[k].angle*offsets[k];
                        }
                    }
                    if(rails+text==0)continue;
                    support=rails+dots+text-Math.Max(text,Math.Max(rails,dots));
                    double delta=rails-text;
                    path=drawings[delta>0?"aeResizeHorizontal":"aeTextEdit"].bridge;
                    source=delta>0?delta:dots+2*rails;
                    target=delta>0?dots+2*text:-delta;
                    if(text>0)textTurn=delta>0?0:textTurn/text*(1-drift)+turn-2*axis;
                    flipStem=delta<0 && axis!=0;
                }
                else
                {
                    if(path==null)continue;
                    var from=drawings[path.from];
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k]==from)source+=shares[k];
                        if(sources[k]==shape)target+=shares[k];
                    }
                }
                if(source<=0 || target<=0 && path.from!="aeResizeHorizontal")continue;
                double weight=source+target;
                double amount=nib ? Smooth((weight-.35)/.65)*Smooth(t) : Smooth((weight-.6)/.4)*Smooth((t-.55)/.45);
                double handles=path.from=="aeHandPointSlider"?Smooth(edgeShare/.1):path.from=="prResizeVertical"?Smooth((1-t)/.1):0;
                double coverage=BridgeCoverage(amount,(support<0?Math.Min(source,target):support)*(1-.4*handles));
                // Both pen paths can survive a reversal. Exchange them through their shared live strokes.
                if(rival>0)coverage*=Smooth((target-rival)/(.78*target));
                double spanScale=amount,inkScale=amount*Smooth(2*coverage),leave=Smooth(2*coverage-1);
                // Interrupted grips keep both ends visible as the new handles take over.
                if(handles>0)
                {
                    inkScale=Lerp(inkScale,amount*coverage*(2-coverage),handles);
                    leave=Lerp(leave,coverage,handles);
                }
                amount*=coverage;
                if(amount<=0)continue;
                // Hand the pen's round point to the shaft before the cap becomes the picker bulb.
                double transfer=nib && !handle?Smooth((source-.35)/.42)*Smooth((t-.3)/.61):0;
                double pivot=Lerp(amount,spanScale*Smooth((coverage-.42)/.18),transfer);
                double mix=Clamp(target/weight);
                textTurn*=mix;
                double frame=path.steps*ToolTime(mix);
                int n=Math.Min((int)frame,path.steps-1);
                double contact=path.elastic?pressure:Lerp(Math.Max(pressure,Clamp(p.grip)),pressure,mix);
                int lanes=path.elastic?3:2;
                double spring=path.elastic?Math.Sqrt(body.elasticity):0;
                if(roll>0)
                {
                    double u=ToolTime(roll/weight);
                    roll=1-(1-u)*(1-u)*(1-u)*(1+3*u-(4+8*spring)*u*u);
                }
                // Ctrl can briefly select Ripple before Rolling Trim. Keep its badge on its own track.
                // Exchange matching marks at full width, even on a last-frame interruption.
                bool railsMatch=path.from=="prSlip";
                double retain=railsMatch?1-Smooth(2*amount-1):1-spanScale*leave;
                int kept=1;
                for(int k=1;k<count;k++)
                {
                    if(nib)
                    {
                        if(!strokes[k].badge && (strokes[k].family=="pen" || strokes[k].family==shape.family))
                            strokes[k].w*=1-leave;
                    }
                    else if(!strokes[k].badge || shape.trim==null && !railsMatch)strokes[k].w*=retain;
                    if(strokes[k].w>0)strokes[kept++]=strokes[k];
                }
                count=kept;
                for(int k=0;k<path.tracks.Length;k++)
                {
                    double[] row=path.tracks[k];
                    int size=row.Length/(lanes*(path.steps+1));
                    var m=new StrokePose{arc=size==6,tint=path.from=="prIn"?(opposing?0:.38*pressure):1};
                    double press=m.arc?contact:pressure;
                    for(int d=0;d<size;d++)
                    {
                        int a=n*size*lanes+d,b=a+size*lanes;
                        double v=Lerp(row[a]+press*row[a+size],row[b]+press*row[b+size],frame-n);
                        if(path.elastic)v+=spring*Lerp(row[a+2*size],row[b+2*size],frame-n);
                        if(d==0)m.x=v;
                        else if(d==1)m.y=v;
                        else if(d==2)m.a=v;
                        else if(d==3)m.b=v;
                        else if(d==4)m.w=v;
                        else if(d==5)m.sweep=v;
                        else m.taper=v;
                    }
                    if(roll>0)
                    {
                        double span=(k==0?2.4:2.1)*(1+(k==0?.1:.13)*press);
                        if(k==0){m.y=Lerp(m.y,-span,roll);m.b=-m.y;}
                        else {m.x=Lerp(m.x,-span,roll);m.a=Lerp(m.a,span,roll);m.w=Lerp(m.w,.6,roll);}
                    }
                    if(textTurn!=0)
                    {
                        double c=Math.Cos(textTurn),s=Math.Sin(textTurn),x=m.x,a=m.a;
                        m.x=x*c-m.y*s;m.y=x*s+m.y*c;
                        m.a=a*c-m.b*s;m.b=a*s+m.b*c;
                    }
                    if(k==0)
                    {
                        if(flipStem){m.x=-m.x;m.y=-m.y;m.a=-m.a;m.b=-m.b;}
                        if(nib && !handle)strokes[0].tint=Lerp(strokes[0].tint,1,pivot);
                        if(!path.elastic || lockLens)m.w+=.12*wheel*mix;
                        if(path.elastic)
                        {
                            strokes[0].x=Lerp(strokes[0].x,m.x,pivot);
                            strokes[0].y=Lerp(strokes[0].y,m.y,pivot);
                            strokes[0].a=Lerp(strokes[0].a,m.a,pivot);
                            strokes[0].b=Lerp(strokes[0].b,m.b,pivot);
                        }
                        strokes[0].w=Lerp(strokes[0].w,m.w,amount);
                        strokes[0].w*=1-transfer*Smooth((coverage-.25)/.17)*(1-Smooth((coverage-.6)/.17));
                    }
                    else if(m.w>0)
                    {
                        if(lockLens)
                        {
                            if(k==1)
                            {
                                m.y*=plusArm;m.b=-m.y;
                                m.tint=strokes[0].tint;
                            }
                            else
                            {
                                m.badge=true;
                                FollowModifier(ref m,shape.corner,-1,mix);
                            }
                        }
                        if(nib)
                        {
                            // A third tool closes the whole nib around the shaft at the hotspot.
                            if(k<=5)
                            {
                                m.tint=handle && k==1 && !opposing?.38*pressure*mix:0;
                                m.pipette=!handle && k==1;
                            }
                            m.x*=spanScale;m.y*=spanScale;m.a*=spanScale;m.b*=spanScale;
                        }
                        // Carry a displaced rail into the path before the tool takes over.
                        if(path.from=="aeSlip")
                        {
                            if(pressure>0)StretchDrag(ref m,false,1-mix);
                            ShiftBead(ref m,travel,motion.toolDrag.origin=="aeSlip");
                            AdjustBead(ref m,mix,pressure,0);
                        }
                        else if(railsMatch)
                        {
                            if(pressure>0)StretchDrag(ref m,false,1-mix);
                            if(motion.toolDrag.origin=="prSlide")
                            {
                                m.x+=1.38*Math.Max(0,travel);
                                m.a+=1.38*Math.Min(0,travel);
                            }
                            else ShiftBead(ref m,travel,true);
                        }
                        else if(path.from=="prCursorID-5")
                        {
                            var plus=m;
                            StretchDrag(ref plus,true);
                            StretchDrag(ref m,false);
                            m.x=Lerp(plus.x,m.x,mix);m.y=Lerp(plus.y,m.y,mix);
                            m.a=Lerp(plus.a,m.a,mix);m.b=Lerp(plus.b,m.b,mix);
                        }
                        else if(path.from=="prRazor" && k>1)FollowModifier(ref m,shape.corner);
                        if(path.from=="aeHandPointSlider" || path.from=="aeResizeHorizontal")
                            ShiftBead(ref m,travel,false);
                        double dots=path.from=="aeHandPointSlider"?mix:path.from=="aeResizeHorizontal"?1-mix:0;
                        if(dots>.72)AdjustBead(ref m,dots,pressure,motion.toolDrag.stride);
                        m.w*=railsMatch || nib && k==1?Smooth(2*(1+transfer)*amount):inkScale;
                        strokes[count++]=m;
                    }
                }
                return count;
            }
            return count;
        }

        // The stems of the I and its two caps become the same three dots used by Windows.
        void TypeFromTool(double r,double amount,double presence)
        {
            double turn=Lerp(strokes[0].angle,Pi/2, Lerp(amount,Smooth(amount),.36));
            double along=Smooth(amount),open=Smooth((amount-.14)/.86);
            double nx=Math.Sin(turn),ny=Math.Cos(turn);
            var v=motion.springValues;
            double lift=.12*(v.xx+v.yy);
            double flex=along*presence;
            TypingLayout(r,presence,now*.008,.31*Clamp(p.blend),(v.xx+lift)*flex,v.xy*flex,(v.yy+lift)*flex);
            for(int i=0;i<3;i++)
            {
                var dot=glyphs[i==0?1:i==1?2:0];
                var bar=strokes[i];
                double cx=.5*(bar.x+bar.a),cy=.5*(bar.y+bar.b);
                double dx=(bar.a-cx)*(1-along),dy=(bar.b-cy)*(1-Smooth(amount/.87));
                cx=Lerp(cx,0,along)+nx*dot.y*open/r;
                cy=Lerp(cy,-dot.x/r,along)+ny*dot.y*open/r;
                double h=dot.h*open/r;
                bar.x=cx-dx-nx*h;bar.y=cy-dy-ny*h;
                bar.a=cx+dx+nx*h;bar.b=cy+dy+ny*h;
                bar.w=Lerp(bar.w,dot.size/r,along);
                bar.tint=Lerp(bar.tint,dot.tint,open);
                bar.angle=turn;
                strokes[i]=bar;
            }
        }

        Rgb Picked()
        {
            int rgb=motion.picked;
            return new Rgb(rgb>>16,(rgb>>8)&255,rgb&255);
        }

        double BadgeWeight(bool layer)
        {
            if(settings.otherDeform==0 || settings.reduced)return 0;
            // The nearest rail must stay outside the hotspot as it trails diagonally.
            double inward=Math.Min(0,motion.springValues.lagX+motion.springValues.lagY);
            return (layer?.46/Math.Sqrt(1+inward*inward):.60)*Smooth(p.reaction)*(1-Smooth(motion.actions.ban));
        }

        void FollowModifier(ref StrokePose stroke,int corner,double right=-1,double amount=1)
        {
            var v=motion.springValues;
            double dx=v.lagX,dy=v.lagY;
            if(dx==0 && dy==0)return;
            // Both strokes trail as one mark. Limit the inward component near the main silhouette.
            double x=right>=0?2*right-1:Math.Abs(corner)==1?-1:1,y=Math.Sign(corner);
            double inward=.38*Math.Min(0,x*dx+y*dy),weight=.78*BadgeWeight(false)*amount;
            dx=(dx-x*inward)*weight;dy=(dy-y*inward)*weight;
            stroke.x+=dx;stroke.y+=dy;
            if(!stroke.arc){stroke.a+=dx;stroke.b+=dy;}
        }

        // Transfer the strain suppressed on contact to the rails, leaving the hotspot round.
        void StretchDrag(ref StrokePose bar,bool plus,double share=1,bool layer=false)
        {
            var v=motion.springValues;
            double k=share*.68*settings.otherDeform*.01*Smooth(2*v.press)*Clamp(p.reaction)*(1-Smooth(motion.actions.ban));
            double x=k*(v.xx-.34*v.yy),y=k*(v.yy-.34*v.xx);
            if(plus)
            {
                // Both arms travel together and keep their original length.
                double dx=(bar.x+bar.a)*.5*x,dy=(bar.y+bar.b)*.5*y;
                bar.x+=dx;bar.a+=dx;bar.y+=dy;bar.b+=dy;
            }
            else
            {
                bar.x*=1+x;bar.a*=1+x;bar.y*=1+y;bar.b*=1+y;
            }
            if(plus || layer)
            {
                double weight=BadgeWeight(layer),dx=v.lagX*weight,dy=v.lagY*weight;
                bar.x+=dx;bar.a+=dx;bar.y+=dy;bar.b+=dy;
            }
        }

        StrokePose CopyBead(double q)
        {
            var v=motion.springValues;
            // Limit radial compression near the dot, keeping tangential motion free.
            double inward=.65*Math.Min(0,.85*v.lagX+.53*v.lagY);
            return new StrokePose {x=q*(1.84+.55*(v.lagX-.85*inward)),
                y=q*(1.15-.56*Math.Sin(Pi*q)+.55*(v.lagY-.53*inward)),w=.81*Smooth(q/.78),tint=Smooth(q)};
        }

        // Use the visible arm length in either direction, including a reversal halfway through.
        double CopyBadge(ref StrokePose bar,double phase)
        {
            double q=Math.Max(motion.actions.badgeSource,motion.actions.duplicate);
            if(q<=0)return 0;
            double join=1-Smooth((phase-.15)/.4);
            if(join<=0)return 0;
            var bead=CopyBead(q);
            double radius=settings.size/Math.Max(1.3,p.diameter);
            double weight=BadgeWeight(false);
            double x=Lerp(bead.x*radius,2.48+weight*motion.springValues.lagX,Smooth(phase/.56));
            double y=Lerp(bead.y*radius,2.48+weight*motion.springValues.lagY,Smooth(phase/.42));
            double dx=join*(x-(bar.x+bar.a)*.5),dy=join*(y-(bar.y+bar.b)*.5);
            bar.x+=dx;bar.a+=dx;bar.y+=dy;bar.b+=dy;
            double seed=join*(1-Smooth(phase/.37));
            bar.w=Lerp(bar.w,bead.w*radius,seed);
            bar.tint=Lerp(bar.tint,bead.tint,seed);
            return join;
        }

        // Bend the two arms of the copy badge into one arrowhead without moving its center.
        static StrokePose ShortcutArrow(ref StrokePose arm,ref StrokePose post,double amount)
        {
            double x=(arm.x+arm.a)*.5,y=(post.y+post.b)*.5;
            double dx=(arm.a-arm.x)*.5*amount,dy=(post.b-post.y)*.5*amount;
            arm.x+=.27*dx;arm.a-=.20*dx;arm.y=arm.b=y-.80*dy;
            post.y+=.20*dy;post.b-=.27*dy;post.x=post.a=x+.80*dx;
            var tail=arm;
            tail.x=x-.93*dx;tail.y=y+.93*dy;
            tail.a=post.x;tail.b=arm.y;
            return tail;
        }

        void AdjustBead(ref StrokePose bead,double dots,double pressure,double stride)
        {
            double side=Math.Sign(bead.a),lead=Clamp(side*motion.scrub);
            double weight=Smooth((dots-.72)/.28)*pressure;
            double give=Smooth(-stride)*lead*weight;
            bead.w*=1+.26*lead*weight+.08*give;
            double gap=.30*stride*weight-.09*give,pull=Smooth(stride)*lead*weight;
            bead.x+=side*(gap+.10*pull);
            bead.a+=side*(gap+1.25*pull);
        }

        static void ShiftBead(ref StrokePose stroke,double travel,bool slip)
        {
            double side=Math.Sign(stroke.a),lead=Clamp(side*travel);
            stroke.x+=side*lead;
            stroke.a+=side*lead;
            if(slip)stroke.w*=1+.34*lead;
        }

        // Grow the rim around the wheel mark. Keep the handle seated as the rim rebounds.
        static void OpenLens(ref StrokePose stroke,int index,double open,double spring)
        {
            if(index==1)
            {
                double arm=Smooth((open-.19)/.7);
                stroke.y*=arm;stroke.b*=arm;stroke.w*=arm;
                return;
            }
            double pop=spring*Smooth((open-.18)/.56)*(1-Smooth((open-.74)/.26));
            double reach=.03+.97*open+.30*pop;
            if(index==2)
            {
                stroke.a*=reach;
                stroke.w*=Smooth(open/.22)*(1+.52*Math.Sin(Pi*open));
                return;
            }
            double handle=Smooth((open-.47)/.45)+.11*pop;
            double length=(stroke.a-stroke.x)*handle;
            stroke.x=stroke.y=stroke.x*reach;
            stroke.a=stroke.b=stroke.x+length;
            stroke.w*=Smooth((open-.43)/.28);
        }

        void AdobeShape(string kind,double r,double t)
        {
            double pressure=Clamp(motion.springValues.press);
            double pressTint=opposing?0:.38;
            double typing=Motion.AdobeText(kind) && p.typing>0 ? p.typing/(t+p.typing) : 0;
            if(typing>0)t=Clamp(t+p.typing);
            int last=body.count;
            double delta=last>0?body.lead:0,amount=body.mix;
            for(int i=0;i<last;i++)
            {
                sources[i]=drawings[body.sources[i]];
                body.Source(i,body.toolProgress,amount,delta,out shares[i],out offsets[i]);
            }
            offsets[last]=delta;
            sources[last]=drawings[kind]; shares[last]=amount;
            double slider=0, number=0, trim=0, zoom=0, lens=0, spread=0, hand=0, picker=0;
            double fade=0,fadeLead=0,rail=0,dolly=0,slip=0,dot=0;
            for(int i=0;i<=last;i++)
            {
                string tool=i==last?kind:body.sources[i];
                if(sources[i].family=="audioFade"){fade+=shares[i];fadeLead+=offsets[i];}
                if(sources[i].trim!=null)rail+=shares[i];
                if(sources[i].motion=="aeDolly")dolly+=shares[i];
                if(sources[i].family=="dot")dot+=shares[i];
                if(sources[i].motion=="aeSlip" || sources[i].motion=="prSlipNA" ||
                    sources[i].motion=="prSlide" || sources[i].motion=="prSlideNA")slip+=shares[i];
                if(sources[i].motion=="aePick")picker+=shares[i];
                if(sources[i].motion=="aeHand")hand+=shares[i];
                if(sources[i].motion=="aeHandPointSlider")slider+=shares[i];
                if(Motion.NumberTool(tool))number+=shares[i];
                if(tool=="aeTrim")trim+=shares[i];
                if(sources[i].family=="lens")lens+=shares[i];
                if(sources[i].family=="zoom")
                {
                    zoom+=shares[i];
                    if(tool=="prZoomOut" || tool=="aeZoomOut")spread+=offsets[i];
                }
            }
            // Use the visible shares, including interrupted drags, rather than restarting a clip.
            double edit=number>0 && p.bar>0 ? number*CaretShare() : 0;
            // A short caret can own the whole blend. Keep its length separate from its share.
            double editReach=edit>0?Clamp(t+number*p.bar/(6.8*Math.Sqrt(settings.size/6))):t;
            double drag=number-slider, pinch=4*slider*drag*Smooth(t+edit)*(1-edit);
            double closing=body.beadExit>=1 ? 1 : Smooth((body.beadExit-t)/(1-body.beadExit));
            closing*=Smooth(drag+trim)*(1-Smooth(edit));
            double flow=4*edit*(1-edit)*Smooth(editReach), spring=Math.Sqrt(body.elasticity);
            double exchange=Smooth(fade/.32),foldRail=exchange*Smooth(rail/.25);
            double splitRail=slip>0 && rail>0?Smooth((slip+rail-.6)/.4)*Smooth((t-.55)/.45):0;
            if(splitRail>0)splitRail*=BridgeCoverage(splitRail,Math.Min(slip,rail));
            // As the button lifts, let the beads feed the rails without a second outward pull.
            double tension=pinch*pressure, pull=tension*pressure;
            double neck=.28*pinch*(1-pressure);
            double leadScale=1-number*(1-pressure);
            double recoil=.48*pull*spring*Smooth((drag-.57)/.33);
            double age=now-motion.pickFillAt;
            double taken=settings.reduced?0:Smooth(age/175)*(1-Smooth((age-195)/245));
            if(picker>0 && p.bar>0)taken*=1-Smooth(p.bar/r);
            double fillSample=motion.picked>=0?picker*Math.Max(Smooth(t),taken):0;
            double targetAngle=ToolAngle(body,kind);
            var gesture=motion.toolDrag;
            double tx=gesture.tangentX,ty=gesture.tangentY;
            // A reversal can put the same moving tool on both sides of the blend.
            double active=gesture.origin==kind?amount:0;
            if(gesture.origin!=null)
                for(int i=0;i<last;i++)if(body.sources[i]==gesture.origin)active+=shares[i];
            double visible=Smooth((active-.35)/.65)*Smooth(t);
            double travel=gesture.travel*visible;
            bool stemFirst=false;
            int count=1;
            double grip=last==0 && Motion.DragSign(kind) && p.cross>0?p.cross/r:0;
            double spreadGrip=grip>0?p.cross*Math.Sqrt(2)/((2*r+.36*p.gap)*(1+.12*Clamp(p.grip))):0;
            double grab=grip>0?spreadGrip/(spreadGrip+t):0;
            double up=grip>0?grip*FollowPair(spreadGrip):0;
            int lensArm=0,orbitBead=0;
            strokes[0]=new StrokePose();
            for(int i=0;i<=last;i++)
            {
                Drawing shape=sources[i];
                double group=0, angle=0, drift=0, turn=0;
                for(int j=0;j<=last;j++)
                {
                    Drawing d=sources[j];
                    if(d.family!=shape.family)continue;
                    angle+=shares[j]*(j==last?targetAngle:body.angles[j]);
                    turn+=offsets[j]*(j==last?targetAngle:body.angles[j]);
                    drift+=offsets[j];
                    group+=shares[j];
                }
                if(group<=0)continue;
                angle=angle/group*(1-drift)+turn;
                double contact=shape.family=="hand" ? Math.Max(pressure,Clamp(p.grip)) : pressure;
                double presence=shape.family=="zoom" || shape.family=="lens" ? zoom+lens : shape.family=="fade" ? group+fade : group;
                bool fan=splitRail>0 && (shape.trim!=null || shape.family=="slip");
                if(fan)presence=Lerp(presence,rail+slip,splitRail);
                // The authored strokes have their own easing. Give both sides time to meet at the core.
                double phaseTime=ToolTime(presence);
                double unfold=shape.family=="audioFade"?group:Lerp(phaseTime*(.4+.6*phaseTime),presence,exchange);
                if(dot>0 && shape.family=="clock")
                {
                    double enter=Smooth((dot+group-.6)/.4);
                    unfold=Lerp(unfold,phaseTime,enter*BridgeCoverage(enter,dot));
                }
                string tool=i==last?kind:body.sources[i];
                bool dragMark=tool=="aeLayerMove" || tool=="prCursorID-5" || shape.motion=="aeSlip" || shape.family=="edit";
                for(int k=0;k<shape.marks.Length;k++)
                {
                    Mark mark=shape.marks[k];
                    // The rails and volume beads meet the corners while the handle is still open.
                    double phase=(shape.family=="resize"?editReach:t)*unfold;
                    if(mark.core)
                    {
                        double force=mark.zoom!=0 ? contact+.7*Clamp(motion.springValues.pressure) : contact;
                        strokes[0].Add(mark,phase,force,shares[i],angle,settings.spring,pressTint,last>0,
                            (group*offsets[i]-shares[i]*drift)*(shape.family=="resize"?leadScale:1),closing);
                        strokes[0].w+=.16*t*shares[i]*(1-presence)*(1-exchange);
                        continue;
                    }
                    // A shared corner keeps matching strokes. Conflicting symbols take turns.
                    bool seen=false, badge=k>=shape.split;
                    double total=0,conflict=0,shift=0,rightShare=0;
                    bool crossing=badge && shape.family=="direction";
                    for(int j=0;j<=last;j++)
                    {
                        var d=sources[j];
                        if(badge && Conflicting(shape,d))conflict+=shares[j];
                        int index=badge?d.split+k-shape.split:k;
                        if(index>=d.marks.Length || d.marks[index].channel!=mark.channel)continue;
                        if(j<i){seen=true;break;}
                        total+=shares[j];
                        shift+=offsets[j];
                        if(crossing && d.corner==-2)rightShare+=shares[j];
                    }
                    if(seen || total<=0)continue;
                    if(badge)
                    {
                        double support=Math.Max(group,total);
                        double strength=Clamp(total-conflict);
                        strength+=.05*Math.Sin(2*Pi*strength);
                        double open=shape==drawings["prCursorID-5"] ? t : Clamp((t-.18)/.82);
                        if(grip>0)open=Math.Max(.00001,Lerp(open,t,grab));
                        phase=open*Math.Min(strength,total*support*support);
                    }
                    else if(shape.motion!="aeDolly" || k!=3)phase*=Clamp(total/group);
                    if(shape.family=="pen" && (tx!=0 || ty!=0))
                    {
                        // Fold only the strokes that would cover the tangent's endpoint.
                        double overlap=badge?.707*(tx+ty):tx*Math.Sin(angle)-ty*Math.Cos(angle);
                        phase*=1-Smooth((overlap-.59)/.32);
                    }
                    if(phase<=0)continue;
                    if(shape.family=="text")stemFirst=true;
                    var stroke=new StrokePose{badge=badge,family=shape.family};
                    stroke.pipette=mark.channel=="pick/0";
                    // A closing orbit keeps its weight until the last arc meets the bead.
                    double wind=shape.family=="orbit" && k==0 ? Clamp(dolly/group) : 0;
                    double lead=crossing?.44:wind>0?1-Smooth(wind/.25):shape.family=="resize" && !badge?leadScale:1;
                    for(int j=i;j<=last;j++)
                    {
                        var d=sources[j];
                        int index=badge?d.split+k-shape.split:k;
                        if(index>=d.marks.Length || d.marks[index].channel!=mark.channel)continue;
                        Mark part=d.marks[index];
                        double weight=shares[j]/total;
                        stroke.Add(part,phase,contact,weight,badge?0:angle,settings.spring,pressTint,false,
                            (offsets[j]-weight*shift)*lead,closing);
                    }
                    if(shape.family=="lens" && k==2 && t<.41 && (ink.scrollX!=0 || ink.scrollY!=0))
                    {
                        // Start the opening rim on the dyed end of the departing wheel.
                        double dx=ink.scrollX*(1-2*p.reverse),dy=ink.scrollY*(1-2*p.reverse);
                        double origin=Math.Atan2(dy-dx,dy+dx);
                        stroke.b+=origin*Smooth(Norm(dx,dy)/.48)*(1-Smooth((t-.085)/.325))*lens;
                    }
                    if(shape.motion=="aeHand" && !badge && p.bar>0)
                        stroke.angle+=Pi*.5*Smooth(p.bar/(6.8*Math.Sqrt(settings.size/6)));
                    if(shape.family=="lens" && zoom>0)
                    {
                        OpenLens(ref stroke,k,Clamp(lens/presence),spring);
                        if(k==1 && stroke.w>0)lensArm=count;
                    }
                    if(exchange>0 && !badge)
                    {
                        // The arm retracts first. The spine feeds the upper and lower corners.
                        if(shape.trim!=null && k==2)
                        {
                            double retract=1-.86*Smooth(fade/.62);
                            stroke.x*=retract;stroke.a*=retract;
                        }
                        if(shape.motion=="aeResizeVertical")
                        {
                            double pullIn=exchange*Smooth(group/.44);
                            stroke.x*=1-.46*pullIn;
                            stroke.w*=1-.2*pullIn;
                        }
                        if(shape.family=="fade")
                        {
                            // Uncurl two opposite corners of the handle, one just ahead of the other.
                            double open=Clamp(group/presence),load=4*open*(1-open);
                            double lift=open+load*((k==0?.11:.025)+.42*spring*open);
                            stroke.a=Lerp(.85,stroke.a,lift);
                            stroke.sweep*=Smooth((open-.06)/.87);
                            stroke.w*=Smooth((open-.025)/.42)*(1+.18*load);
                        }
                    }
                    if(fan && !badge)
                    {
                        // Split the edit point into two rails. Slide turns them once they clear the anchor.
                        double open=slip/(rail+slip);
                        double seat=Smooth(2*splitRail);
                        if(shape.trim!=null)
                        {
                            if(k==0)stroke.w*=1-Lerp(Smooth(2*splitRail-1),seat,open);
                            if(k==2)
                            {
                                double retract=1-seat*Smooth(open/.64);
                                stroke.x*=retract;stroke.a*=retract;
                            }
                        }
                        else
                        {
                            double reach=open+4*open*(1-open)*((k==0?.045:-.025)+.37*spring*open);
                            double closed=splitRail*(1-open)*(1-open)*(1-open),h=2.4+.24*pressure;
                            stroke.angle*=1-seat*(1-Smooth((open-.09)/.81));
                            stroke.x*=Lerp(1,reach,seat);stroke.a=stroke.x;
                            stroke.y=Lerp(stroke.y,-h,closed);stroke.b=-stroke.y;
                            stroke.w=Lerp(stroke.w,.69,closed)-.22*splitRail*open*(1-open);
                        }
                    }
                    if(shape.family=="hand" && !badge)
                    {
                        var v=motion.springValues;
                        double spacing=1+.8*contact*(v.xx+v.yy)*settings.otherDeform*.01;
                        stroke.x*=spacing;stroke.a*=spacing;
                    }
                    if(dragMark)StretchDrag(ref stroke,tool=="prCursorID-5",1,tool=="aeLayerMove");
                    else if(crossing)
                    {
                        // Carry one symbol over the hotspot as the selection changes sides.
                        rightShare/=total;
                        double lift=2.16*rightShare*(1-rightShare)*Smooth(phase);
                        stroke.y-=lift;stroke.b-=lift;
                        FollowModifier(ref stroke,shape.corner,rightShare);
                    }
                    else if(badge)FollowModifier(ref stroke,shape.corner);
                    if(tool=="prCursorID-5" && badge)CopyBadge(ref stroke,phase);
                    // The right and lower beads of the window grip become the two badge strokes.
                    if(grip>0 && badge)
                    {
                        bool first=k==shape.split;
                        double peel=first?grip:up;
                        double bow=(first?-.38:.18)*peel*t;
                        double x=first?peel:bow,y=first?bow:peel;
                        stroke.x=x+stroke.x*(1-grab);
                        stroke.a=x+stroke.a*(1-grab);
                        stroke.y=y+stroke.y*(1-grab);
                        stroke.b=y+stroke.b*(1-grab);
                        stroke.w=Lerp(stroke.w,1,Math.Sqrt(grab));
                        stroke.tint=Lerp(stroke.tint,first?0:Clamp(p.grip),grab);
                    }
                    if(number>0 && shape.family=="resize" && !badge)
                    {
                        double side=Math.Sign(stroke.a);
                        double gather=(1-.19*slider*pressure)*(1-edit)*(1+.26*edit);
                        stroke.x*=gather;
                        stroke.a*=gather;
                        stroke.y*=1-number;
                        stroke.b*=1-number;
                        // Pool the rails at their tips before the two beads pull free.
                        stroke.a+=side*(pull*(.21+.62*spring)*(.31+slider)-recoil);
                        stroke.x-=side*(tension*slider*.94+neck+recoil+flow*drag*.98*(1-edit));
                        stroke.w*=(1+.29*pull+.12*slider*flow)*(1-Smooth((edit-.27)/.73));
                        double length=Math.Abs(stroke.a-stroke.x);
                        stroke.taper=Math.Min(.14*length*length,stroke.w*(neck+.54*tension+.35*flow));
                    }
                    // Resize handles use the same path but only a number or a layer edge carries weight.
                    if(drag+trim>.72 && shape.family=="resize" && !badge)
                        AdjustBead(ref stroke,drag+trim,pressure,drag*gesture.stride);
                    if(travel!=0 && !badge)
                    {
                        if(shape.motion=="prSlide")
                        {
                            // Slide rails are turned a quarter turn in screen space.
                            stroke.y-=1.38*Math.Max(0,travel);
                            stroke.b-=1.38*Math.Min(0,travel);
                        }
                        else if(shape.motion=="aeSlip" || shape.motion=="aeTrim" || shape.motion=="aeResizeHorizontal")
                            ShiftBead(ref stroke,travel,shape.motion=="aeSlip");
                    }
                    if(!badge && shape.family=="orbit" && k==0)
                    {
                        if(wind>0)stroke.w*=Smooth((1-wind)/.52)/Math.Max(.001,1-wind);
                        double gather=.16*stroke.sweep*visible*gesture.reach;
                        stroke.b+=gesture.turn+gather;
                        stroke.sweep-=2*gather;
                    }
                    if(!badge && shape.family=="orbit" && k==1)
                    {
                        if(count<2)continue;
                        var arc=strokes[count-1];
                        stroke.x=stroke.a=arc.a*Math.Cos(arc.b+arc.sweep);
                        stroke.y=stroke.b=arc.a*Math.Sin(arc.b+arc.sweep)*(1-arc.squash);
                        if(stroke.w>0)orbitBead=count;
                    }
                    if(shape.motion=="aeDolly" && k==3 && orbitBead>0)
                    {
                        var bead=strokes[orbitBead];
                        double split=Smooth((total/group-.055)/.72);
                        stroke.x=stroke.a=Lerp(-bead.x,stroke.x,split);
                        stroke.y=stroke.b=Lerp(-bead.y,stroke.y,split);
                        stroke.w*=split;
                    }
                    if(tool=="prCursorID-5" && k==shape.split+1 && count>1 && strokes[count-1].badge && motion.actions.link>0)
                    {
                        var tail=ShortcutArrow(ref strokes[count-1],ref stroke,motion.actions.link);
                        strokes[count++]=tail;
                    }
                    if(stroke.w>0 || typing>0 || shape.family=="orbit" && k==0)strokes[count++]=stroke;
                }
            }
            if(splitRail>0)
            {
                double tint=Lerp(1,pressTint*pressure,Smooth((slip/(slip+rail)-.17)/.44));
                strokes[0].tint=Lerp(strokes[0].tint,tint,splitRail);
            }
            if(grip>0)
            {
                double proximity=Smooth((spreadGrip+t-.38)/.55);
                strokes[count++]=new StrokePose{x=-grip,a=-grip,w=Smooth(grab/.43)};
                strokes[count++]=new StrokePose{y=-up,b=-up,w=Smooth(grab/.43),tint=Clamp(p.grip)*grab};
                strokes[0].w*=1-proximity*Smooth((grab-.35)/.48);
            }
            if(lensArm!=0)strokes[lensArm].tint=strokes[0].tint;
            if(last>0)count=BridgeStrokes(last,count,t,pressure,.7*Clamp(motion.springValues.pressure),travel);
            if((tx!=0 || ty!=0) && visible>0)
            {
                double weight=visible*Clamp(1.45*Norm(tx,ty)),x=3.45*visible*tx,y=3.45*visible*ty;
                strokes[count++]=new StrokePose{a=x,b=y,w=.34*weight,tint=1};
                strokes[count++]=new StrokePose{x=x,y=y,a=x,b=y,w=.71*weight,tint=1};
            }
            double carried=0;
            if(zoom>0 && zoom+lens>.6)
            {
                // Exchange width for reach on the same core, even if the wheel reverses midway.
                double join=Smooth((zoom+lens-.6)/.4);
                double flex=spread*Smooth(t)*Math.Sqrt(body.elasticity)*zoom;
                double w=Math.Max(.54-.1*lens,strokes[0].w-.84*flex);
                double reach=Math.Max(0,strokes[0].a+.45*flex);
                // Roll the minus into the rim before the sign opens inside it.
                double gather=Smooth(lens/.22)*(1-Smooth((lens-.22)/.34));
                strokes[0].w=Lerp(strokes[0].w,w+.46*reach*gather,join);
                reach*=1-.62*gather;
                strokes[0].a=Lerp(strokes[0].a,reach,join);
                strokes[0].x=Lerp(strokes[0].x,-reach,join);
                // Keep the outgoing shortcut on a wheel zoom, without dropping a blended tool.
                if(lens==0 && zoom>.99999 && p.bar==0 && p.axis==0 &&
                   (Norm(ink.scrollX,ink.scrollY)>.001 || ink.all>0 || ink.search>0 || ink.lift>0))
                {
                    ink.focus=Clamp(strokes[0].tint);
                    ink.reach=strokes[0].a*r;
                    Paint(2*r*strokes[0].w);
                    return;
                }
            }
            // A third tool can arrive before the wheel has finished contracting into zoom.
            double wheelSpan=zoom+lens>.6?Norm(ink.scrollX,ink.scrollY):0;
            if(wheelSpan>.001)
            {
                var tipPose=strokes[0];
                double weight=Smooth((zoom+lens-.6)/.4)*Smooth(wheelSpan/.27)*(1-lens*Smooth((t-.035)/.405));
                double focus=Clamp(tipPose.tint);
                double ux=ink.scrollX/wheelSpan,uy=ink.scrollY/wheelSpan;
                double half=Math.Max(0,tipPose.a), bias=.048*(1-2*Clamp(p.reverse));
                if(half>0)ZoomAxis(ref ux,ref uy,Math.Max(focus,lens*(1-weight)),half,tipPose.w);
                // Open the lens across the same axis before the handle and rim separate.
                double side=ux<0?-1:1;
                double length=WheelLength(r*tipPose.w,wheelSpan,motion.rush)*(1-focus)/r;
                double back=half+length*(.5-bias),front=half+length*(.5+bias);
                strokes[0].x=Lerp(side<0?tipPose.a:tipPose.x,-ux*back,weight);
                strokes[0].y=Lerp(side<0?tipPose.b:tipPose.y,-uy*back,weight);
                strokes[0].a=Lerp(side<0?tipPose.x:tipPose.a,ux*front,weight);
                strokes[0].b=Lerp(side<0?tipPose.y:tipPose.b,uy*front,weight);
                carried=weight*Clamp(wheelSpan)*(1-focus);
            }
            if(typing>0 && count>=3)
            {
                TypeFromTool(r,typing,t);
                for(int i=3;i<count;i++)strokes[i].w*=1-Smooth(typing/.46);
            }
            strokes[0].w+=.135*tension;
            double square=0;
            if(fade>0)
            {
                double f=Clamp(t*fade);
                square=.64*Smooth(f/.76)*(1-pressure);
                var handlePose=strokes[0];
                handlePose.tint=Lerp(handlePose.tint,1,Math.Max(Smooth(f/.60),foldRail*Smooth(t)));
                handlePose.y*=1-foldRail;handlePose.b*=1-foldRail;
                handlePose.w=Lerp(handlePose.w,.69+.52*Smooth((f-.18)/.57),foldRail);
                // Retain the incoming velocity across a reversal. The hotspot never translates.
                handlePose.w+=spring*(.42*t*fadeLead+.115*Math.Sin(Pi*f)*Math.Sin(Pi*(2*f-.85)));
                strokes[0]=handlePose;
            }
            double gripDye=0;
            if(p.bar>0 && hand+picker>0)
            {
                // The guards peel away from the stem. The picker lifts its upper end first.
                double radius=r,stem=CaretStem(ref radius)/radius;
                double share=hand+picker,feed=picker*Smooth(.74*stem);
                if(edit<=0)r=Lerp(r,radius,share);
                strokes[0].x*=1-.22*feed;strokes[0].y=strokes[0].y*(1-.22*feed)-stem*share;
                strokes[0].a*=1-feed;strokes[0].b=strokes[0].b*(1-feed)+stem*share;
                strokes[0].w-=.5*feed*t*(1-t)*(1-.68*pressure);
                for(int i=1;i<count;i++)if(strokes[i].pipette)
                {
                    strokes[i].a=Lerp(strokes[i].a,strokes[0].x,feed);
                    strokes[i].b=Lerp(strokes[i].b,strokes[0].y,feed);
                }
                gripDye=share*Clamp(stem)*(1-Smooth(t));
            }
            if(edit>0)
            {
                double stem=number*CaretStem(ref r)/r;
                // Let the shoulders load the centre, then release the mass along the caret.
                double stretch=stem*(1-edit)*spring*(2.1*edit-.48);
                strokes[0].y=strokes[0].y*(1-edit)-stem-stretch;
                strokes[0].b=strokes[0].b*(1-edit)+stem+stretch;
                strokes[0].w=Lerp(strokes[0].w,1,edit)+flow*(.17*slider+.22*drag);
                strokes[0].tint*=1-edit;
            }
            strokes[0].w+=.18*fillSample*taken;
            Transform original=tr;
            bool historyText=ink.history.amount>0 && Motion.AdobeText(kind);
            bool historyNumber=ink.history.amount>0 && Motion.NumberTool(kind);
            int left=width,top=height,right=0,bottom=0,used=0;
            for(int i=1;i<=count;i++)
            {
                StrokePose m=strokes[i==count?0:i];
                if(ink.blockMark!=null && (m.badge || ink.blockMark=="prNo" && (i==count || m.arc)))
                    m.w*=1-ink.blockShare;
                double w=m.w*r;
                if(w<=0)continue;
                AdobeBrush brush=new AdobeBrush();
                if(historyNumber)m.tint=ink.history.Tint(Clamp(m.tint),i==count?0:Math.Sign(m.x+m.a));
                brush.color=normal.Mix(accent,Clamp(m.tint));
                if(historyText)
                {
                    brush.history=ink.history;
                    brush.stem=(drawings[kind].angle==0?1:-1)*2.36*r;
                    brush.sample=accent;
                    brush.color=normal;
                    brush.tint=Clamp(m.tint);
                }
                if(fillSample>0)
                {
                    if(i==count)brush.color=brush.color.Mix(Picked(),fillSample);
                    else if(m.pipette)
                    {
                        brush.sample=Picked();brush.dye=fillSample;brush.pulse=taken;
                    }
                }
                brush.outer=w*unit+.5;
                if(i==count)
                {
                    brush.square=w*square;
                    if(carried>0)
                    {
                        brush.wheel=new WheelColor(1-2*Clamp(p.reverse),motion.rush,WheelLag());
                        brush.flow=carried*w;
                        brush.sample=accent;
                        brush.ramp=carried;
                    }
                }
                brush.taper=m.taper*unit*r;
                brush.opacity=Math.Min(1,2*w*unit);
                brush.inner=brush.outer-Math.Min(settings.edge,.44*w)*unit;
                if(i==count && (edit>0 || gripDye>0))
                {
                    brush.sample=accent;
                    brush.stem=p.bar+w;
                    double stemShare=edit*Clamp(p.bar/r);
                    brush.dye=Clamp(Smooth(stemShare/.86)+gripDye);
                    brush.inner=brush.outer-Math.Min(settings.edge,(.44-.14*(stemShare+gripDye))*w)*unit;
                }
                tr=original;
                if(m.angle!=0)tr.Rotate(m.angle);
                double x=m.x*r,y=m.y*r,a=m.a*r;
                if(m.arc)
                {
                    if(m.squash>0)tr.Scale(1,1-m.squash);
                    tr.Translate(x,y);
                    double e=a+w,sweep=Math.Min(Pi,m.sweep);
                    brush.arc=true;brush.orbit=a;
                    brush.cos=Math.Cos(m.b);brush.sin=Math.Sin(m.b);
                    brush.endX=Math.Cos(sweep);brush.endY=Math.Sin(sweep);
                    brush.tile=Bounds(-e,-e,e,e);
                }
                else
                {
                    double b=m.b*r;
                    brush.line.Set(x,y,a,b);
                    w+=.415*brush.square+.31*brush.flow;
                    brush.tile=Bounds(Math.Min(x,a)-w,Math.Min(y,b)-w,Math.Max(x,a)+w,Math.Max(y,b)+w);
                }
                brushes[used++]=brush;
                left=Math.Min(left,brush.tile.left);right=Math.Max(right,brush.tile.right);
                top=Math.Min(top,brush.tile.top);bottom=Math.Max(bottom,brush.tile.bottom);
            }
            tr=original;
            if(used==0)return;
            // Merge borders and fills on the sample grid before touching the destination.
            int steps=samples*samples,span=grid.Length/steps;
            Rgb core=brushes[used-1].color;
            double wash=Wash(core,(brushes[used-1].inner-.5)/unit);
            double center=(strokes[0].y+strokes[0].b)*r*.5;
            for(int y=top;y<bottom;y++)
            for(int x=left;x<right;x+=span)
            {
                if(wash>0)brushes[used-1].color=WashRow(core,wash,y,center);
                int end=Math.Min(x+span,right);
                // Keep both coloured caps uninterrupted across the stem.
                if(stemFirst)brushes[used-1].Cover(x,end,y,samples,unit,grid);
                for(int i=0;i<(stemFirst?used-1:used);i++)brushes[i].Cover(x,end,y,samples,unit,grid);
                int j=0;
                for(int col=x;col<end;col++)
                {
                    double alpha=0,red=0,green=0,blue=0;
                    for(int i=0;i<steps;i++,j++)
                    {
                        if(grid[j].outer<=0)continue;
                        AdobeSample s=grid[j];
                        double rim=s.outer-s.fill;
                        alpha+=s.outer;red+=s.r+rim*outline.r;green+=s.g+rim*outline.g;blue+=s.b+rim*outline.b;
                        grid[j]=new AdobeSample();
                    }
                    if(alpha<=0)continue;
                    double limit=255*(alpha*weight);
                    Over(bits+y*stride+col*4,Math.Min(limit,red*weight),Math.Min(limit,green*weight),
                         Math.Min(limit,blue*weight),alpha*weight);
                }
            }
        }

        readonly AdobeBrush[] brushes=new AdobeBrush[1+maxMarks*(Body.MaxSources+1)];
        readonly AdobeSample[] grid=new AdobeSample[32*16];
        struct AdobeSample
        {
            public double outer,fill,r,g,b;
            public void Add(double edge,double ink,ref Rgb color)
            {
                if(edge>outer)outer=edge;
                if(ink<=0)return;
                // Later strokes (the core last) replace only the covered part of earlier ink.
                double keep=ink>=fill?0:1-ink/fill;
                r=r*keep+ink*color.r;g=g*keep+ink*color.g;b=b*keep+ink*color.b;
                if(ink>fill)fill=ink;
            }
        }
        struct AdobeBrush
        {
            public Tile tile;
            public Segment line;
            public Rgb color,sample;
            public ActionMotion.Sweep history;
            public double tint;
            public double dye,pulse,stem,taper,square,flow,ramp;
            public WheelColor wheel;
            public double outer,inner,opacity,orbit,cos,sin,endX,endY;
            public bool arc;
            public void Cover(int start,int end,int row,int n,double unit,AdobeSample[] grid)
            {
                if(start>=tile.right || end<=tile.left || row<tile.top || row>=tile.bottom)return;
                int col=Math.Max(start,tile.left);
                end=Math.Min(end,tile.right);
                int dx=(col-tile.left)*n,dy=(row-tile.top)*n;
                double x0=tile.x+dx*tile.ax+dy*tile.bx,y0=tile.y+dx*tile.ay+dy*tile.by;
                int i=(col-start)*n*n;
                for(;col<end;col++,x0+=n*tile.ax,y0+=n*tile.ay)
                for(int v=0;v<n;v++)
                {
                    double x=x0+v*tile.bx,y=y0+v*tile.by;
                    for(int u=0;u<n;u++,x+=tile.ax,y+=tile.ay,i++)
                    {
                        double d,along=0;
                        if(arc)
                        {
                            double a=x*cos+y*sin,b=Math.Abs(y*cos-x*sin);
                            d=endX<=-1 || a*endY>=b*endX ? Math.Abs(Norm(x,y)-orbit)
                                : Norm(a-orbit*endX,b-orbit*endY);
                        }
                        else
                        {
                            double a=x-line.x,b=y-line.y;
                            along=(a*line.dx+b*line.dy)*line.inv;
                            double projection=Clamp(along);
                            d=Norm(a-projection*line.dx,b-projection*line.dy);
                            if(flow>0)d-=flow*wheel.Taper(projection);
                            if(square>0)
                            {
                                // A single signed distance keeps the rim uniform even at sharp corners.
                                double cx=Math.Abs(a-.5*line.dx),cy=Math.Abs(b-.5*line.dy);
                                double major=(cx+cy)*.7071067811865476-square;
                                double minor=Math.Abs(cx-cy)*.7071067811865476-square;
                                d=Math.Min(d,square+(minor>0?Norm(major,minor):major));
                            }
                        }
                        d*=unit;
                        if(taper>0)d+=taper*Smooth(1-along);
                        if(d>=outer)continue;
                        double edge=Clamp(outer-d)*opacity,ink=Clamp(inner-d)*opacity;
                        if(history.amount>0)
                        {
                            Rgb fill=color.Mix(sample,history.Tint(tint,y/stem));
                            grid[i].Add(edge,ink,ref fill);
                        }
                        else if(flow>0)
                        {
                            Rgb fill=color.Mix(sample,ramp*wheel.Dye(Clamp(along)));
                            grid[i].Add(edge,ink,ref fill);
                        }
                        else if(dye>0)
                        {
                            // Extend the colour ramp past the round tip instead of clipping it at the line ends.
                            Rgb fill=color.Mix(sample,dye*Smooth(stem>0 ? .34-y/stem : along+.03+1.19*pulse));
                            grid[i].Add(edge,ink,ref fill);
                        }
                        else grid[i].Add(edge,ink,ref color);
                    }
                }
            }
        }
    }
}
