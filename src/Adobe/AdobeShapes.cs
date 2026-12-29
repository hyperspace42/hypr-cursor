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
            return kind!=null && drawings.TryGetValue(kind,out drawing)?drawing.motion:kind;
        }
        internal static bool Related(string a,string b) { return drawings[a].family==drawings[b].family; }
        static bool Conflicting(Drawing a,Drawing b)
        {
            return a.corner!=0 && a.corner==b.corner && (a.marks[a.split].orbit!=0)!=(b.marks[b.split].orbit!=0);
        }
        internal static double ToolSeconds(string a,string b,double duration)
        {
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

        // Recover the path from the visible blend so reversing or interrupting a turn keeps its pose.
        int BridgeStrokes(int last,int count,double t,double pressure,double wheel,double travel=0)
        {
            for(int i=0;i<=last;i++)
            {
                var shape=sources[i];
                var path=shape.bridge;
                if(shares[i]<=0)continue;
                double source=0,target=0,roll=0;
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
                    source+=roll*.5;target+=roll*.5;
                }
                else if(Motion.NumberTool(shape.motion) || shape.motion=="aeTextEdit")
                {
                    // Treat all three poses as one track. A third tool can interrupt either segment.
                    double rails=0,dots=0,text=0;
                    for(int k=0;k<=last;k++)
                    {
                        if(sources[k].motion=="aeHandPointSlider")rails+=shares[k];
                        if(sources[k].motion=="aeResizeHorizontal")dots+=shares[k];
                        if(sources[k].motion=="aeTextEdit")text+=shares[k];
                    }
                    if(rails+text==0)continue;
                    double delta=rails-text;
                    path=drawings[delta>0?"aeResizeHorizontal":"aeTextEdit"].bridge;
                    source=delta>0?delta:dots+2*rails;
                    target=delta>0?dots+2*text:-delta;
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
                double amount=Smooth((weight-.6)/.4)*Smooth((t-.55)/.45);
                if(amount<1)amount*=Smooth(Math.Min(source,target)/(.02*(1-amount)+.0001));
                if(amount<=0)continue;
                double mix=Clamp(target/weight);
                double frame=path.steps*(.5+Math.Sin(Math.Asin(2*mix-1)/3));
                int n=Math.Min((int)frame,path.steps-1);
                double contact=path.elastic?pressure:Lerp(Math.Max(pressure,Clamp(p.grip)),pressure,mix);
                int lanes=path.elastic?3:2;
                double spring=path.elastic?Math.Sqrt(body.elasticity):0;
                if(roll>0)
                {
                    double u=.5+Math.Sin(Math.Asin(2*Clamp(roll/weight)-1)/3);
                    roll=1-(1-u)*(1-u)*(1-u)*(1+3*u-(4+8*spring)*u*u);
                }
                // Ctrl can briefly select Ripple before Rolling Trim. Keep its badge on its own track.
                // Slip and Slide share rails. Keep one at full width while the paths overlap.
                bool railsMatch=path.from=="prSlip";
                double retain=railsMatch?1-Smooth(2*amount-1):1-amount;
                int kept=1;
                for(int k=1;k<count;k++)
                {
                    if(!strokes[k].badge || shape.trim==null)strokes[k].w*=retain;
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
                    if(k==0)
                    {
                        if(!path.elastic)m.w+=.12*wheel*mix;
                        else
                        {
                            strokes[0].x=Lerp(strokes[0].x,m.x,amount);
                            strokes[0].y=Lerp(strokes[0].y,m.y,amount);
                            strokes[0].a=Lerp(strokes[0].a,m.a,amount);
                            strokes[0].b=Lerp(strokes[0].b,m.b,amount);
                        }
                        strokes[0].w=Lerp(strokes[0].w,m.w,amount);
                    }
                    else if(m.w>0)
                    {
                        // Carry a displaced rail into the path before the tool takes over.
                        if(railsMatch)
                        {
                            if(pressure>0)StretchDrag(ref m,false,1-mix);
                            if(motion.toolDrag.origin=="prSlide")
                            {
                                m.x+=1.38*Math.Max(0,travel);
                                m.a+=1.38*Math.Min(0,travel);
                            }
                            else ShiftBead(ref m,travel,true);
                        }
                        if(path.from=="aeHandPointSlider" || path.from=="aeResizeHorizontal")
                            ShiftBead(ref m,travel,false);
                        double dots=path.from=="aeHandPointSlider"?mix:path.from=="aeResizeHorizontal"?1-mix:0;
                        if(dots>.72)AdjustBead(ref m,dots,pressure,motion.toolDrag.stride);
                        m.w*=railsMatch?Smooth(2*amount):amount;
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

        // Transfer the strain suppressed on contact to the rails, leaving the hotspot round.
        void StretchDrag(ref StrokePose bar,bool plus,double share=1)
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
        }

        static StrokePose CopyBead(double q)
        {
            return new StrokePose {x=1.84*q,y=q*(1.15-.56*Math.Sin(Pi*q)),w=.81*Smooth(q/.78),tint=Smooth(q)};
        }

        // When Windows confirms a copy, both arms grow out of the existing Ctrl-drag bead.
        double CopyBadge(ref StrokePose bar,double phase)
        {
            double q=motion.actions.badgeSource;
            if(q<=0)return 0;
            double elapsed=(now-motion.actions.badgeAt)*1.22/Clamp(settings.duration*.79,280,740);
            double join=(1-Smooth((elapsed-.15)/.4))*Smooth(phase/Math.Max(.001,elapsed));
            if(join<=0)return 0;
            var bead=CopyBead(q);
            double radius=settings.size/Math.Max(1.3,p.diameter);
            double x=Lerp(bead.x*radius,2.48,Smooth(elapsed/.56));
            double y=Lerp(bead.y*radius,2.48,Smooth(elapsed/.42));
            double dx=join*(x-(bar.x+bar.a)*.5),dy=join*(y-(bar.y+bar.b)*.5);
            bar.x+=dx;bar.a+=dx;bar.y+=dy;bar.b+=dy;
            double seed=join*(1-Smooth(phase/.37));
            bar.w=Lerp(bar.w,bead.w*radius,seed);
            bar.tint=Lerp(bar.tint,bead.tint,seed);
            return join;
        }

        void AdjustBead(ref StrokePose bead,double dots,double pressure,double stride)
        {
            double side=Math.Sign(bead.a),lead=Clamp(side*motion.scrub);
            double weight=Smooth((dots-.72)/.28)*pressure;
            bead.w*=1+.26*lead*weight;
            double gap=.30*stride*weight,pull=Smooth(stride)*lead*weight;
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
            double pick=0, slider=0, number=0, trim=0, zoom=0, spread=0;
            for(int i=0;i<=last;i++)
            {
                string tool=i==last?kind:body.sources[i];
                if(sources[i].motion=="aePick" && motion.picked>=0)pick+=shares[i];
                if(sources[i].motion=="aeHandPointSlider")slider+=shares[i];
                if(Motion.NumberTool(tool))number+=shares[i];
                if(tool=="aeTrim")trim+=shares[i];
                if(Motion.Zoom(tool))
                {
                    zoom+=shares[i];
                    if(tool=="prZoomOut" || tool=="aeZoomOut")spread+=offsets[i];
                }
            }
            // Use the visible shares, including interrupted drags, rather than restarting a clip.
            double edit=number>0 && p.bar>0 ? number*CaretShare() : 0;
            double drag=number-slider, pinch=4*slider*drag*Smooth(t+edit)*(1-edit);
            double closing=body.beadExit>=1 ? 1 : Smooth((body.beadExit-t)/(1-body.beadExit));
            closing*=Smooth(drag+trim)*(1-Smooth(edit));
            double flow=4*edit*(1-edit), spring=Math.Sqrt(body.elasticity);
            // As the button lifts, let the beads feed the rails without a second outward pull.
            double tension=pinch*pressure, pull=tension*pressure;
            double neck=.28*pinch*(1-pressure);
            double leadScale=1-number*(1-pressure);
            double recoil=.48*pull*spring*Smooth((drag-.57)/.33);
            double age=now-motion.pickAt;
            double taken=settings.reduced?0:Smooth(age/175)*(1-Smooth((age-195)/245));
            double fillSample=pick*Math.Max(Smooth(t),taken);
            double targetAngle=ToolAngle(body,kind);
            var gesture=motion.toolDrag;
            double tx=gesture.tangentX,ty=gesture.tangentY;
            double active=amount;
            if(gesture.origin!=null && gesture.origin!=kind)
            {
                active=0;
                for(int i=0;i<last;i++)if(body.sources[i]==gesture.origin)active+=shares[i];
            }
            double visible=Smooth((active-.35)/.65)*Smooth(t);
            double travel=gesture.travel*visible;
            bool stemFirst=false;
            int count=1;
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
                string tool=i==last?kind:body.sources[i];
                bool dragMark=tool=="aeLayerMove" || tool=="prCursorID-5" || shape.motion=="aeSlip" || shape.family=="edit";
                for(int k=0;k<shape.marks.Length;k++)
                {
                    Mark mark=shape.marks[k];
                    // Finish retracting the old paths before the new ones leave the core.
                    double phase=(shape.family=="resize"?Clamp(t+edit):t)*Clamp((group-.35)/.65);
                    if(mark.core)
                    {
                        double force=mark.zoom!=0 ? contact+.7*Clamp(motion.springValues.pressure) : contact;
                        strokes[0].Add(mark,phase,force,shares[i],angle,settings.spring,pressTint,last>0,
                            (group*offsets[i]-shares[i]*drift)*(shape.family=="resize"?leadScale:1),closing);
                        strokes[0].w+=.16*t*shares[i]*(1-group);
                        continue;
                    }
                    // A shared corner keeps matching strokes. Conflicting symbols take turns.
                    bool seen=false, badge=k>=shape.split;
                    double total=0,conflict=0,shift=0;
                    for(int j=0;j<=last;j++)
                    {
                        var d=sources[j];
                        if(badge && Conflicting(shape,d))conflict+=shares[j];
                        int index=badge?d.split+k-shape.split:k;
                        if(index>=d.marks.Length || d.marks[index].channel!=mark.channel)continue;
                        if(j<i){seen=true;break;}
                        total+=shares[j];
                        shift+=offsets[j];
                    }
                    if(seen || total<=0)continue;
                    if(badge)
                    {
                        double support=Math.Max(group,total);
                        double strength=Clamp(total-conflict);
                        strength+=.05*Math.Sin(2*Pi*strength);
                        double open=shape==drawings["prCursorID-5"] ? t : Clamp((t-.18)/.82);
                        phase=open*Math.Min(strength,total*support*support);
                    }
                    else phase*=Clamp(total/group);
                    if(shape.family=="pen" && (tx!=0 || ty!=0))
                    {
                        // Fold only the strokes that would cover the tangent's endpoint.
                        double overlap=badge?.707*(tx+ty):tx*Math.Sin(angle)-ty*Math.Cos(angle);
                        phase*=1-Smooth((overlap-.59)/.32);
                    }
                    if(phase<=0)continue;
                    if(shape.family=="text")stemFirst=true;
                    var stroke=new StrokePose{badge=badge};
                    stroke.pipette=mark.channel=="pick/0";
                    for(int j=i;j<=last;j++)
                    {
                        var d=sources[j];
                        int index=badge?d.split+k-shape.split:k;
                        if(index>=d.marks.Length || d.marks[index].channel!=mark.channel)continue;
                        Mark part=d.marks[index];
                        double weight=shares[j]/total;
                        stroke.Add(part,phase,contact,weight,badge?0:angle,settings.spring,pressTint,false,
                            (offsets[j]-weight*shift)*(shape.family=="resize" && !badge?leadScale:1),closing);
                    }
                    if(dragMark)StretchDrag(ref stroke,tool=="prCursorID-5");
                    if(tool=="prCursorID-5" && badge)CopyBadge(ref stroke,phase);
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
                    }
                    if(stroke.w>0 || typing>0)strokes[count++]=stroke;
                }
            }
            if(last>0)count=BridgeStrokes(last,count,t,pressure,.7*Clamp(motion.springValues.pressure),travel);
            if((tx!=0 || ty!=0) && visible>0)
            {
                double weight=visible*Norm(tx,ty),x=3.45*visible*tx,y=3.45*visible*ty;
                strokes[count++]=new StrokePose{a=x,b=y,w=.34*weight,tint=1};
                strokes[count++]=new StrokePose{x=x,y=y,a=x,b=y,w=.71*weight,tint=1};
            }
            if(zoom>.99999)
            {
                // Exchange width for reach on the same core, even if the wheel reverses midway.
                double flex=spread*Smooth(t)*Math.Sqrt(body.elasticity);
                strokes[0].w=Math.Max(.54,strokes[0].w-.84*flex);
                strokes[0].a=Math.Max(0,strokes[0].a+.45*flex);
                strokes[0].x=-strokes[0].a;
                if(Norm(ink.scrollX,ink.scrollY)>.001 && p.bar==0 && p.axis==0)
                {
                    ink.focus=Clamp(strokes[0].tint);
                    ink.reach=strokes[0].a*r;
                    Paint(2*r*strokes[0].w);
                    return;
                }
            }
            if(typing>0 && count>=3)
            {
                TypeFromTool(r,typing,t);
                for(int i=3;i<count;i++)strokes[i].w*=1-Smooth(typing/.46);
            }
            strokes[0].w+=.135*tension;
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
                brush.taper=m.taper*unit*r;
                brush.opacity=Math.Min(1,2*w*unit);
                brush.inner=brush.outer-Math.Min(settings.edge,.44*w)*unit;
                if(i==count && edit>0)
                {
                    brush.sample=accent;
                    brush.stem=p.bar+w;
                    brush.dye=Smooth(edit/.86);
                    brush.inner=brush.outer-Math.Min(settings.edge,(.44-.14*edit)*w)*unit;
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
            public double dye,pulse,stem,taper;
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
