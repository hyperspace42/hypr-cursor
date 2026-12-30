using System;

namespace Hypr
{
    internal sealed class Vec
    {
        public double x, y;
        public Vec(double x = 0, double y = 0) { this.x = x; this.y = y; }
    }

    internal sealed class Springs
    {
        internal Springs Snapshot() { return (Springs)MemberwiseClone(); }
        public double press, pop, enter, pressure, xx, xy, yy;
        public double heft;
        public double pullX,pullY,brakeX,brakeY,recoil,lagX,lagY,badgeX,badgeY,haloX,haloY;
    }

    internal sealed class Pose
    {
        public double diameter, bar, ink, angle, axis, cross, grip, scrollX, scrollY, reverse;
        public double flow, typing, tail, gap, blend, reaction, heading, pickup, caretPaste, relay, gather, landing;
        public double background,orbitShift,wheelTurn,wheelSide,wheelSquash;
        public Pose Clone() { return (Pose)MemberwiseClone(); }
    }

    internal sealed class Body
    {
        public Pose value = new Pose { diameter = 6, tail = 1, gap = 3 };
        public Pose goal = new Pose(), velocity = new Pose();
        public int typing;
        public string effect = "", nextEffect = "";
        public string toolFrom;
        public double toolProgress = 1;
        internal double beadExit;
        // Retarget from the visible blend when shortcuts interrupt a transition.
        internal const int MaxSources = 24;
        internal string[] sources = new string[MaxSources];
        internal double[] weights = new double[MaxSources];
        internal double[] offsets = new double[MaxSources];
        internal double[] angles = new double[MaxSources];
        double[] weightRate = new double[MaxSources], offsetRate = new double[MaxSources];
        internal Body Snapshot()
        {
            var pose=(Body)MemberwiseClone();
            pose.value=value.Clone(); pose.goal=goal.Clone(); pose.velocity=velocity.Clone();
            pose.sources=count==0?null:(string[])sources.Clone();
            pose.weights=count==0?null:(double[])weights.Clone();
            pose.offsets=count==0?null:(double[])offsets.Clone();
            pose.angles=count==0?null:(double[])angles.Clone();
            pose.weightRate=count==0?null:(double[])weightRate.Clone();
            pose.offsetRate=count==0?null:(double[])offsetRate.Clone();
            return pose;
        }
        internal double toolScale=1, phaseSeconds;
        double coastTime;
        internal int count;
        internal double mix
        {
            get { return Ease(toolProgress); }
        }
        static double Ease(double t) { return t*t*(3-2*t); }
        internal double elasticity=.45;
        // Geometry can lead and settle past its destination. Visibility and colours never overshoot.
        internal double lead
        {
            get { return Lead(toolProgress); }
        }
        double Lead(double t)
        {
            // A single turning point with continuous acceleration and a quiet landing.
            double u=t*(1-.19*(1-t)),v=1-u;
            return 1-v*v*v*(1+3*u-(3+11*Math.Sqrt(elasticity))*u*u)-Ease(t);
        }
        double Coast(double progress)
        {
            double t=progress*phaseSeconds;
            if(t>=coastTime)return 0;
            double remaining=1-t/coastTime;
            return t*remaining*remaining;
        }
        internal void Source(int i,double progress,double amount,double delta,out double weight,out double shift)
        {
            double drift=Coast(progress),w=weights[i]+weightRate[i]*drift;
            weight=w*(1-amount);
            shift=(offsets[i]+offsetRate[i]*drift)*(1-amount-delta)-w*delta;
        }
        internal void Retarget()
        {
            double amount=mix,share=amount,turn=Renderer.ToolAngle(this,effect),total=0;
            double delta=lead,offset=delta;
            // Sample the outgoing tangent in real time, independent of the display refresh rate.
            double h=count>0?Math.Min(.0001,toolProgress*phaseSeconds):0;
            double past=h>0?Math.Max(0,toolProgress-h/phaseSeconds):toolProgress,rate=h>0?1/h:0;
            double oldMix=Ease(past),oldLead=Lead(past),oldShare=oldMix,oldOffset=oldLead;
            toolScale=.7+.3*amount;
            int n=0;
            for (int i=0;i<count;i++)
            {
                double weight,shift,before,previous;
                Source(i,toolProgress,amount,delta,out weight,out shift);
                Source(i,past,oldMix,oldLead,out before,out previous);
                if(sources[i]==effect && angles[i]==turn)
                {
                    weight+=share;shift+=offset;before+=oldShare;previous+=oldOffset;
                    share=offset=oldShare=oldOffset=0;
                }
                if(weight<.00001)continue;
                weightRate[n]=(weight-before)*rate;
                offsetRate[n]=(shift-previous)*rate;
                offsets[n]=shift;
                sources[n]=sources[i];angles[n]=angles[i];weights[n++]=weight;total+=weight;
            }
            // Keep the paint order and the direction of each partially rotated stroke.
            if(share>0)
            {
                int slot=n;
                if(n==MaxSources)
                {
                    slot=0;
                    for(int i=1;i<n;i++)if(weights[i]<weights[slot])slot=i;
                    if(weights[slot]>=share)slot=-1;
                    else
                    {
                        total-=weights[slot];
                        // Evict the weakest source without changing the order of the surviving strokes.
                        for(;slot<n-1;slot++)
                        {
                            sources[slot]=sources[slot+1]; angles[slot]=angles[slot+1];
                            weights[slot]=weights[slot+1]; offsets[slot]=offsets[slot+1];
                            weightRate[slot]=weightRate[slot+1]; offsetRate[slot]=offsetRate[slot+1];
                        }
                    }
                }
                else n++;
                if(slot>=0)
                {
                    sources[slot]=effect;angles[slot]=turn;weights[slot]=share;offsets[slot]=offset;total+=share;
                    weightRate[slot]=(share-oldShare)*rate;offsetRate[slot]=(offset-oldOffset)*rate;
                }
            }
            double sumRate=0;
            for(int i=0;i<n;i++)sumRate+=weightRate[i];
            coastTime=.054+.055*Math.Sqrt(elasticity)*Math.Sin(Math.PI*amount);
            string next=Renderer.MotionKey(nextEffect);
            string far=next=="aeTextEdit"?"aeHandPointSlider":next=="aeHandPointSlider"?"aeTextEdit":null;
            for(int i=0;i<n;i++)
            {
                weights[i]/=total;
                // Crossing both segments needs more travel time than a short reversal.
                if(far!=null && Renderer.MotionKey(sources[i])==far)toolScale+=(1.62-toolScale)*weights[i];
                weightRate[i]=(weightRate[i]-weights[i]*sumRate)/total;
                // Peak drift is 4/27 of the coast time. Keep every share nonnegative.
                if(weightRate[i]<0)coastTime=Math.Min(coastTime,-6*weights[i]/weightRate[i]);
            }
            count=n;toolFrom=effect;
            effect=nextEffect; toolProgress=0; replay=false;
        }
        public double started, fold, foldPeak, foldLength, foldSlope;
        internal double arrival, cadence, switchAt, rigidity;
        internal string lastShape;
        internal double lastAngle;
        public bool replay, clipboard, pasteFromCut, resizing;
    }

    internal sealed class Motion
    {
        public Body b = new Body();
        public Springs springValues = new Springs();
        public readonly Vec point = new Vec();
        public readonly Vec[] trail = { new Vec(), new Vec(), new Vec() };
        internal double rush, idleMs, wakeAt=-1e9, wakeX, wakeY;
        bool carrying;
        internal double relaxed, faded, deep;
        internal bool ambientOnly;
        internal BrowserMotion web=new BrowserMotion();
        internal ActionMotion actions=new ActionMotion();
        internal VolumeMotion volume;
        internal CueMotion cues;
        internal Handoff handoff;
        internal double ringAt=-1e9, ringEnd, ringSize, ringPower, ringSweep;
        internal const double ZoomHold=320,ZoomRise=160;
        internal static bool Zoom(string kind)
        {
            return kind=="prZoomIn" || kind=="prZoomOut" || kind=="aeZoomIn" || kind=="aeZoomOut";
        }
        internal static bool DragSign(string kind) { return kind=="aeLayerMove" || kind=="prCursorID-5"; }

        static bool WheelTool(string kind)
        {
            return Zoom(kind) || kind=="aeLensIn" || kind=="aeLensOut" || kind=="prLensIn" || kind=="prLensOut";
        }
        internal double undoUntil;
        internal double dragX,dragY;
        internal AdobeDrag toolDrag;
        internal double scrub;
        double scrubSpeed, scrubRate, lastScrub;
        bool numberHeld;
        internal double recoilX,recoilY;
        internal int picked=-1;
        internal double pickAt=-1e9,pickFillAt=-1e9;
        bool picking;
        internal double PickAge(double now,bool click,bool held,bool cancel)
        {
            // Reflect the drain back into the rise at the same fill level, without moving the sample deadline.
            double age=now-pickFillAt;
            if(click)
            {
                pickAt=now;
                pickFillAt=now-175*Clamp(Math.Min(age/175,(440-age)/245));
            }
            else if(cancel)
            {
                pickAt=-1e9;
                if(age<195)pickFillAt=now-440+245*Clamp(age/175);
            }
            // Hold the filled frame. A short tap still gets the full rise and release.
            else if(picking)
            {
                pickAt=Math.Max(pickAt,now-195);
                pickFillAt=Math.Max(pickFillAt,now-195);
            }
            picking=held && (click || picking && !cancel);
            return now-pickAt;
        }
        internal bool longLink;
        static readonly double[] weights = { .41, .33, .26 };
        readonly Vec[] momentum = { new Vec(), new Vec(), new Vec() };
        Springs speed = new Springs();
        double filteredX, filteredY, gain, recentTravel;
        double lastPress=double.NegativeInfinity,clickRun;
        double pressX,pressY;
        bool placed, dragging, held, wheelCatch, first = true;

        static double Clamp(double x, double min = 0, double max = 1) { return Math.Min(max, Math.Max(min, x)); }
        static double Smooth(double x) { return x * x * (3 - 2 * x); }
        static double Length(double x, double y) { return Math.Sqrt(x * x + y * y); }
        static double NearAxis(double target, double current)
        {
            return target + Math.Floor((current - target) / Math.PI + .5) * Math.PI;
        }

        internal void Place(double x, double y)
        {
            point.x = filteredX = x;
            point.y = filteredY = y;
            foreach (Vec p in trail) { p.x = x; p.y = y; }
            foreach (Vec v in momentum) v.x=v.y=0;
            gain = recentTravel = 0;
            lastPress=double.NegativeInfinity;
            clickRun=0;
            toolDrag=new AdobeDrag();
            scrub=scrubSpeed=scrubRate=0;
            numberHeld=false;
            speed.lagX=speed.lagY=springValues.lagX=springValues.lagY=0;
            speed.haloX=speed.haloY=springValues.haloX=springValues.haloY=0;
            speed.badgeX=speed.badgeY=springValues.badgeX=springValues.badgeY=0;
            dragging=held=wheelCatch=false;
            speed.brakeX=speed.brakeY=springValues.brakeX=springValues.brakeY=0;
            dragX=dragY=0;
            speed.pullX=speed.pullY=springValues.pullX=springValues.pullY=0;
            speed.recoil=springValues.recoil=0;
            placed = true;
        }

        public void Reset(double x, double y)
        {
            Place(x, y);
            undoUntil = 0;
            rush = idleMs = relaxed = faded = deep = 0;
            carrying=false;
            wakeAt = ringAt = -1e9; longLink = false;
            pickAt=pickFillAt=-1e9; picked=-1; picking=false;
            web.Reset();
            actions.Reset();
            volume=new VolumeMotion();
            cues=new CueMotion();
            handoff = new Handoff();
            speed = new Springs();
            springValues = new Springs();
            b = new Body();
            first = true;
        }

        internal double ReleaseWeight(double now)
        {
            return ringPower*(1-Smooth(Clamp((now-ringAt)/110)));
        }

        public void Press(double now=0)
        {
            clickRun=(.54+.46*clickRun)*Smooth(Clamp((540-(now-lastPress))/460));
            lastPress=now;
            speed.press = 32*(1-.48*clickRun); speed.pop = 0;
            ringEnd=Math.Min(ringEnd,now+116);
            springValues.recoil=speed.recoil=0;
            wheelCatch=b.value.scrollX!=0 || b.value.scrollY!=0;
            if(!wheelCatch)return;
            // A press redirects an expanding wheel stroke into the click, preserving its size.
            b.velocity.scrollX=-4*b.value.scrollX;
            b.velocity.scrollY=-4*b.value.scrollY;
        }
        // A held click recovers full weight even if it ended a rapid series.
        double ClickRun(double now) { return clickRun*Smooth(Clamp((285-(now-lastPress))/180)); }

        public void Release(Settings s,double now=0)
        {
            double bounce=Math.Pow(Clamp(s.spring/100),.55);
            double strength=1-.52*ClickRun(now);
            if (s.releaseOn && (dragX!=0 || dragY!=0))
            {
                // Deformation is attenuated at high speed, so measure the throw from pointer travel.
                double energy=recentTravel;
                double snap=(4+(5+6*energy)*bounce)*strength;
                speed.pullX=-dragX*snap; speed.pullY=-dragY*snap;
                speed.pop=(3+4*energy)*bounce*strength;
                // A flick recovers on its last axis, a slow drop on the axis of the drag.
                double blend=energy/Math.Max(.03,springValues.xx+springValues.yy);
                double xx=dragX*(1-energy)+(springValues.xx-springValues.yy)*blend;
                double xy=dragY*(1-energy)+2*springValues.xy*blend;
                double ratio=Math.Min(1,s.dotDeform*.01)/Math.Max(1,Length(xx,xy));
                recoilX=xx*ratio;recoilY=xy*ratio;
                speed.recoil=(3+4*bounce)*(.84+.52*energy)*strength;
            }
            else speed.pop=20*bounce*strength;
        }
        public void ZoomPulse(double magnitude)
        {
            double impulse=Math.Min(16,Math.Abs(magnitude)*.17);
            speed.pressure=Clamp(speed.pressure+impulse*1.6,0,32);
        }
        public void Replay() { b.replay = true; }
        internal void Wake(double dx, double dy, double now)
        {
            double length = Length(dx,dy);
            if (length == 0) return;
            wakeAt = now; wakeX = dx/length; wakeY = dy/length;
        }

        // Exact damped spring over one frame. Changing the goal preserves velocity.
        internal struct Spring
        {
            readonly double xx, xv, vx, vv;
            public readonly double phase;

            public Spring(double dt, double rate, double damping)
            {
                phase = dt * rate;
                double decay = rate * damping, w = rate * Math.Sqrt(1 - damping * damping);
                double a = Math.Exp(-decay * dt), sin = w < .0001 ? dt : Math.Sin(w * dt) / w;
                double cos = Math.Cos(w * dt);
                xx = a * (cos + decay * sin);
                xv = a * sin;
                vx = -xv * rate * rate;
                vv = a * (cos - decay * sin);
            }

            public bool Step(ref double x, ref double v, double goal, bool stopAtZero = true)
            {
                double old = x, delta = old - goal;
                if (phase == 0 || (Math.Abs(delta) < .0008 && Math.Abs(v) < .012))
                {
                    x = goal; v = 0;
                    return false;
                }
                x = goal + delta * xx + v * xv;
                v = delta * vx + v * vv;
                if (stopAtZero && goal == 0 && old * x <= 0) x = v = 0;
                return true;
            }
        }

        internal static bool Clipboard(string kind)
        {
            return kind=="copy" || kind=="paste" || kind=="cut";
        }

        internal static bool Adobe(string kind)
        {
            return kind != null && kind.Length > 2 && ((kind[0] == 'a' && kind[1] == 'e') || (kind[0] == 'p' && kind[1] == 'r'));
        }
        internal static bool AdobeText(string kind)
        {
            return kind=="aeTextEdit" || kind=="prTextEdit" || kind=="aeVerticalText" || kind=="prVerticalText" ||
                kind=="aeHorizontalText" || kind=="prHorizontalText" || kind=="aeVerticalTextBox" || kind=="prVerticalTextBox";
        }
        internal static bool Slider(string kind) { return kind=="aeHandPointSlider" || kind=="prHandPointSlider"; }
        internal static bool Horizontal(string kind) { return kind=="aeResizeHorizontal" || kind=="prResizeHorizontal"; }
        internal static bool NumberTool(string kind)
        {
            return Slider(kind) || Horizontal(kind);
        }
        static bool CaretTool(string kind,Pose p)
        {
            return p.scrollX==0 && p.scrollY==0 &&
                (NumberTool(kind) || kind=="aeHand" || kind=="prHand" || kind=="aePick" || kind=="prPick");
        }

        void Aim(Settings s, string kind, double angle, double sx, double sy)
        {
            Pose g = b.goal, v = b.value;
            double d = s.size, group = d <= 6 ? d : 6 * Math.Pow(d / 6, .4);
            bool pair = kind == "resize" || kind == "slider";
            bool cluster = kind == "move" || kind == "hold";
            bool wheel = kind == "scrollX" || kind == "scrollY";
            bool caret = kind == "text";
            bool effect = kind == "sleep" || Clipboard(kind) || kind == "middle" || kind == "pan" || kind == "right"
                || kind == "busy" || kind == "working" || kind == "longPress" || Adobe(kind);
            bool hand = kind == "grab" || kind == "grabbing";
            effect |= hand;
            b.nextEffect = hand ? "aeHand" : kind == "working" ? "busy" : effect ? kind : "";
            // A departing background cursor pulls its satellite in without lifting the center.
            if (b.nextEffect == "busy") g.background = kind == "working" ? 1 : 0;
            g.reaction = effect ? 1 : 0;
            g.gap = s.gap;
            g.tail = kind == "dot" || kind == "link" || b.nextEffect=="busy" ? 1 : 0;
            g.flow = kind == "flow" ? 1 : 0;
            g.ink = kind == "link" || kind == "longPress" && longLink ? 1 : 0;
            g.typing = kind == "typing" ? 1 : 0;
            g.diameter = g.ink > 0 ? d * s.hoverSize / 100 : caret ? 5 * Math.Sqrt(d / 6) :
                pair || cluster ? group : d;
            g.bar = caret ? 6.8 * Math.Sqrt(d / 6) : 0;
            // Choose the arc once. Residual momentum must not flip a near-right-angle turn.
            bool keepAxis = b.resizing && v.axis > 0 &&
                (g.tail > 0 || kind == "forbidden" || kind == "resize" && Math.Abs(NearAxis(angle, g.angle) - g.angle) < 1e-8);
            b.resizing = kind == "resize" || keepAxis;
            if (!keepAxis) g.angle = !pair ? 0 : v.axis > 0 || v.cross > 0 ? NearAxis(angle, v.angle) : angle;
            if (v.cross>0 && g.tail>0 || v.axis>0 && !b.resizing && (g.tail>0 || kind=="forbidden")) g.angle=v.angle;
            if (cluster && (v.axis>0 || v.cross>0)) g.angle=Math.Floor(v.angle*2/Math.PI+.5)*Math.PI/2;
            if (caret && v.axis>0) g.angle=NearAxis(Math.PI/2, v.angle);
            g.axis = pair ? (group + s.gap) / 2 : 0;
            g.cross = cluster ? (group + s.gap * .36) / Math.Sqrt(2) * (kind=="hold"?1.12:1) : 0;
            g.grip = kind == "hold" || kind == "grabbing" ? 1 : 0;
            g.scrollX = wheel ? sx : 0;
            g.scrollY = wheel ? sy : 0;
            double heading = pair ? g.angle : kind == "scrollY" || caret || kind == "paste" ?
                Math.PI / 2 : kind == "flow" ? -Math.PI / 4 : 0;
            g.heading = NearAxis(heading, v.heading);
            if (wheel && v.axis != 0) g.angle = v.angle;
        }

        static string Geometry(Pose p)
        {
            if (p.reaction > 0) return "reaction";
            if (p.bar > 0) return "text";
            if (p.typing > 0) return "typing";
            if (p.scrollX != 0 || p.scrollY != 0) return "wheel";
            if (p.cross > 0) return "cluster";
            if (p.axis > 0) return "pair";
            return p.flow > 0 ? "flow" : "";
        }

        // A bounded Hermite tangent keeps a growing shape from reversing instantly.
        static double FoldRadius(double t,double slope)
        {
            double left=1-t;
            return left*(1+t*left*(1+slope));
        }

        bool Fold(double d, Spring step,double dt)
        {
            Pose p = b.value, u = b.velocity;
            double unit = Math.Sqrt(d / 6);
            if (b.fold == 0)
            {
                double amount = Math.Max(p.typing, Math.Max(p.reaction, p.flow));
                amount = Math.Max(amount, Math.Max(p.bar / (6.8 * unit), Length(p.scrollX, p.scrollY)));
                amount = Math.Max(amount, 2 * p.axis / (p.diameter + p.gap));
                amount = Math.Max(amount, Math.Sqrt(2) * p.cross / (p.diameter + p.gap * .36));
                if(p.tail>0)amount=Math.Max(amount,p.tail*Clamp(Length(trail[2].x-point.x,trail[2].y-point.y)/d));
                b.foldPeak=Math.Max(p.blend,Clamp(amount));
                b.foldLength=1.72*Math.Sqrt(Clamp(amount,.015,1));
                double norm=p.axis*p.axis+p.cross*p.cross+p.bar*p.bar+
                    d*d*(p.typing*p.typing+p.reaction*p.reaction+p.scrollX*p.scrollX+p.scrollY*p.scrollY);
                double radial=p.axis*u.axis+p.cross*u.cross+p.bar*u.bar+
                    d*d*(p.typing*u.typing+p.reaction*u.reaction+p.scrollX*u.scrollX+p.scrollY*u.scrollY);
                b.foldSlope=Clamp(radial/Math.Max(.01,norm)*b.foldLength*dt/step.phase,-1.7,.74);
            }
            // Authored paths already ease in and out. A second easing squeezed them into a few frames.
            bool tool=p.reaction>0 && p.typing==0 && p.bar==0 && p.cross==0 && Adobe(b.effect);
            double next=tool?Clamp(1-Clamp(p.reaction)+dt/.21):Clamp(b.fold + step.phase / b.foldLength);
            double k=tool?(1-next)/p.reaction:FoldRadius(next,b.foldSlope)/FoldRadius(b.fold,b.foldSlope);
            p.bar *= k; p.axis *= k; p.cross *= k; p.grip *= k;
            p.scrollX *= k; p.scrollY *= k; p.flow *= k; p.typing *= k; p.reaction *= k; p.tail *= k;
            // If interrupted mid-fold, resume from its inward velocity, not a dead stop.
            double pace=next>=1?0:Math.Max(-.6*step.phase,(k-1)/k)/dt;
            u.bar=p.bar*pace; u.axis=p.axis*pace; u.cross=p.cross*pace; u.grip=p.grip*pace;
            u.scrollX=p.scrollX*pace; u.scrollY=p.scrollY*pace; u.flow=p.flow*pace;
            u.typing=p.typing*pace; u.reaction=p.reaction*pace; u.tail=p.tail*pace;
            if (next >= 1)
            {
                p.angle = u.angle = b.fold = 0;
                if(!tool && !Adobe(b.nextEffect))
                {
                    // Pass the closing speed to the new contour without moving the click point.
                    double carry=Math.Min(16,step.phase/dt)*.64*Math.Sqrt(b.elasticity*b.foldPeak);
                    u.bar=carry*b.goal.bar; u.axis=carry*b.goal.axis; u.cross=carry*b.goal.cross;
                    u.scrollX=carry*b.goal.scrollX; u.scrollY=carry*b.goal.scrollY;
                    u.typing=carry*b.goal.typing; u.reaction=carry*b.goal.reaction;
                }
                return false;
            }
            step.Step(ref p.diameter, ref u.diameter, Math.Max(d, 7.15 * unit));
            step.Step(ref p.heading, ref u.heading, b.goal.heading);
            p.blend = b.foldPeak - (b.foldPeak - p.blend) * k;
            u.blend = 0;
            b.fold = next;
            return true;
        }

        void OrientWheel()
        {
            Pose p=b.value;
            bool clip=b.clipboard && p.reaction>0;
            bool zoom=p.reaction>0 && (WheelTool(b.effect) || b.count!=0 && WheelTool(b.sources[0]));
            if((p.bar<=0 && p.axis<=0 && b.effect!="copy" && !clip && !zoom && p.typing<=0) || (p.scrollX==0 && p.scrollY==0))
            {
                p.wheelSide=p.wheelTurn=0;
                return;
            }
            // Keep the same end of the stroke through a perpendicular crossing.
            double delta=Math.Atan2(p.scrollY,p.scrollX)-(zoom || p.typing>0 && p.bar==0?0:clip?Math.PI/2+p.angle:p.bar>0?Math.PI/2:p.angle);
            p.wheelTurn=p.wheelSide==0 && Math.Abs(delta)<=Math.PI/2 ? delta : NearAxis(delta,p.wheelTurn);
            p.wheelSide=Math.Cos(delta-p.wheelTurn)<0?-1:1;
        }

        bool StepBody(Settings s, double now, double dt, Spring step, Spring wheel)
        {
            Pose p = b.value, u = b.velocity, g = b.goal;
            // Resolve the visible split, not the age of the clipboard action, before starting another shape.
            if(step.phase!=0 && (b.clipboard || b.effect=="paste") && p.typing>0 && p.reaction>0 &&
                g.reaction==0 && g.typing==0 && p.bar==0 && p.axis==0 && p.scrollX==0 && p.scrollY==0)
            {
                double sum=p.reaction+p.typing;
                bool keys=p.reaction<.44 && p.typing>.45*sum;
                double amount=keys?Math.Min(p.reaction,dt*7):-Math.Min(p.typing,dt*7);
                p.reaction-=amount; p.typing+=amount;
                if(p.typing>0 && p.reaction>0)return true;
                if(keys){p.typing=Clamp(sum);u.typing+=u.reaction;u.reaction=0;}
                else {p.reaction=Clamp(sum);u.reaction+=u.typing;u.typing=0;}
            }
            string from = Geometry(p), to = Geometry(g);
            double toolDt=now<undoUntil && (Renderer.MotionKey(b.effect).StartsWith("ae",StringComparison.Ordinal) ||
                Renderer.MotionKey(b.nextEffect).StartsWith("ae",StringComparison.Ordinal)) ? dt*1.2 : dt;
            bool soft = step.phase == 0;
            bool zooming=WheelTool(b.nextEffect);
            // Both wheel actions use one stroke. Keep the last scroll axis until zoom fully takes over.
            bool zoomStroke=!soft && p.axis==0 && p.bar==0 && p.typing==0 &&
                (from=="wheel" && zooming || from=="reaction" && WheelTool(b.effect) &&
                (to=="wheel" || zooming && (p.scrollX!=0 || p.scrollY!=0)));
            if(zoomStroke && from=="wheel"){b.effect=b.nextEffect;b.started=now;}
            if(!soft && from=="reaction" && WheelTool(b.effect) && to!="wheel" && g.reaction==0 &&
                (p.scrollX!=0 || p.scrollY!=0))
            {
                // A nearly closed lens must not squeeze a full wheel into its last few frames.
                var release=new Spring(dt,13+25*Clamp(p.reaction),.95);
                release.Step(ref p.scrollX,ref u.scrollX,0);
                release.Step(ref p.scrollY,ref u.scrollY,0);
                p.reaction=Math.Max(0,p.reaction-dt*1000/ZoomRise);
                u.reaction=0;
                return true;
            }
            if (soft || p.reaction <= 0) { b.toolFrom = null; b.toolProgress = 1; b.count=0; }
            else if (p.typing==0 && p.cross==0 && b.effect != b.nextEffect && Adobe(b.effect) && Adobe(b.nextEffect))
                b.Retarget();
            if (b.toolFrom != null)
            {
                // The drag sign owns its rails while they are still joined to the no-drop slash.
                if(actions.badgeDrag && actions.ban>0 && (b.toolFrom=="aeLayerMove" || b.toolFrom=="prCursorID-5"))
                    toolDt=0;
                b.toolProgress=Renderer.AdvanceTool(b,s.duration,toolDt);
                if (b.toolProgress == 1) { b.toolFrom = null; b.count=0; }
            }
            bool switched = (from == "typing" && b.typing != s.typingChoice) ||
                (from == "reaction" && (b.effect != b.nextEffect || b.replay));
            // Only pointer-driven shapes borrow time from a fast pass. Gesture clocks stay in real time.
            double pace=Smooth(recentTravel);
            double rigid=b.resizing?1:0;
            b.rigidity=soft || p.axis<=0 && p.cross<=0 ? rigid : rigid+(b.rigidity-rigid)*Math.Exp(-dt/.037);
            // Sample the approach once. A stationary hover must finish with the same damping.
            string shape=to=="reaction"?b.nextEffect:to=="" && g.ink>0?"link":to;
            if(b.lastShape!=shape || b.resizing && b.lastAngle!=g.angle)
            {
                b.cadence=soft || b.lastShape==null?0:Smooth(Clamp(1-(now-b.switchAt)/235));
                b.switchAt=now; b.lastShape=shape; b.lastAngle=g.angle;
                b.arrival=recentTravel;
                if(!soft && shape=="link" && p.tail>0 && !held && s.dotDeform>0 && g.diameter>p.diameter)
                    u.diameter+=s.size*3.6*Math.Sqrt(b.elasticity)*b.arrival*(1-b.cadence);
            }
            new Spring(soft?0:dt,28*(1+pace),1).Step(ref p.ink,ref u.ink,g.ink);
            if(p.ink>1){p.ink=1;u.ink=0;}
            bool parting=p.axis>0 && p.bar>0;
            if(!soft && !zoomStroke && from!="wheel" && p.reaction<=0 && p.typing<=0 && p.tail>0 && (g.reaction>0 && g.tail==0 || g.typing>0))
            {
                // Retract an existing trail before the first separate strokes replace it.
                double length=Length(trail[2].x-point.x,trail[2].y-point.y);
                u.tail=0;
                string key=Renderer.MotionKey(b.nextEffect);
                bool aeTool=key!="aeHand" && key.StartsWith("ae",StringComparison.Ordinal);
                p.tail=Clamp(p.tail-dt/(zooming ? .022 : aeTool ? .032 : Math.Min(.12,.055+.002*length)));
                if(length*Smooth(p.tail)>.15)return true;
                p.tail=0;
            }
            if (!soft && (b.nextEffect == "middle" || b.nextEffect == "pan" ||
                (to == "wheel" && from == "reaction" && (b.effect == "pan" || b.effect == "middle"))))
            {
                bool closing = from != "" && (from != to || switched);
                step = new Spring(dt, closing ? (b.effect=="pan" || b.effect=="middle" ? 26 : 17) : 46, .71);
            }
            // Choose the split axis before the beads appear. Only an interrupted gesture has a visible axis to retarget.
            bool clip = Clipboard(b.nextEffect);
            if (soft || p.reaction<=0) b.clipboard=false;
            if (!b.clipboard)
            {
                b.pasteFromCut=false;
                p.caretPaste=p.pickup=u.pickup=p.relay=u.relay=0;
                p.gather=u.gather=p.landing=u.landing=0;
            }
            if (to=="typing" && b.clipboard && (p.caretPaste==1 && b.effect=="paste" ||
                p.typing==0 && p.reaction<=.3 && p.bar>3.4*Math.Sqrt(s.size/6)))
            {
                // Drain the bead into the live caret instead of folding the whole stem into a dot.
                p.reaction=Math.Max(0,Clamp(p.reaction)-dt/.108);
                u.reaction=0;
                return true;
            }
            bool fromKeys=(from=="typing" || from=="text" && actions.typingTarget!=EditGesture.None) && b.nextEffect!="paste";
            bool selected=!soft && b.nextEffect=="paste" && actions.PasteSelection;
            if(selected)b.clipboard=true;
            else if (!soft && clip && (fromKeys || from=="text" && p.typing==0) && !parting && p.scrollX==0 && p.scrollY==0)
            {
                b.clipboard=true;
                if (b.nextEffect=="paste") p.caretPaste=1;
            }
            // Unroll the live pair into the outer typing beads. The centre splits off the dark bead.
            bool unroll=to=="typing" && from=="reaction" && (b.clipboard || b.effect=="paste");
            bool lettering=unroll || b.clipboard && (clip || to=="text" || to=="wheel");
            if (b.clipboard && !clip && to!="pair") g.angle=unroll ? Math.PI/2 : p.angle;
            if (lettering && clip)
            {
                if (p.reaction>.8 && (b.replay || b.effect!=b.nextEffect)) u.reaction=b.replay?-4:-1.6;
                if (b.effect!=b.nextEffect || b.replay)
                {
                    b.pasteFromCut=b.effect=="cut" && b.nextEffect=="paste";
                    b.started=now;
                }
                b.effect=b.nextEffect; b.replay=false;
                g.angle=b.effect=="copy" ? Math.PI/2 : b.effect=="cut" ? Math.PI/4 : 0;
                // Roll the two selection handles into beads before turning the pair upright.
                if(selected)g.angle=Math.PI*.5*(1-Smooth(Clamp((now-b.started-32)/109)));
                if (p.reaction<=0) { p.angle=g.angle; u.angle=0; }
            }
            bool sourcePair = from == "pair" || (from == "reaction" && (b.effect == "copy" || b.clipboard));
            bool targetPair = to == "pair" || (to == "reaction" && b.nextEffect == "copy");
            bool wheelKeys=(cues.direction==0 || !cues.foldText) && p.bar==0 && p.reaction<=0 && p.axis==0 && (p.typing>0 || g.typing>0) &&
                (p.scrollX!=0 || p.scrollY!=0 || to=="wheel") && (to=="wheel" || to=="typing");
            bool sweep = wheelKeys || (sourcePair || (from == "text" && !parting && p.typing == 0)) && to == "wheel" ||
                from == "wheel" && (targetPair || (to == "text" && p.axis == 0));
            bool writing = !parting && (from == "text" || from == "typing") && (to == "text" || to == "typing") &&
                (from != to || (p.typing != 0 && p.bar != 0)) && p.scrollX == 0 && p.scrollY == 0 && !switched;
            if(!soft && to=="wheel" && NumberTool(b.effect) && p.bar>0 && p.reaction>0 && p.typing==0)
            {
                // A wheel can interrupt a number as its shoulders are feeding the text stem.
                double feed=Math.Min(p.reaction,dt/.148);
                p.bar+=6.8*Math.Sqrt(s.size/6)*feed;
                p.reaction-=feed;
                u.reaction=u.bar=0;
                if(p.reaction>0)return true;
                sweep=true;
            }
            bool caretEdit=!soft && !parting && p.typing==0 &&
                (to=="text" && from=="reaction" && CaretTool(b.effect,p) ||
                 CaretTool(b.nextEffect,p) && p.bar>0 && (from=="text" || b.effect==b.nextEffect));
            if(caretEdit)
            {
                if(from=="text")b.effect=b.nextEffect;
                writing=true;
            }
            bool toolWriting=!soft && b.count==0 && (from=="reaction" && AdobeText(b.effect) &&
                (to=="typing" || (p.typing>0 && b.effect==b.nextEffect)) || from=="typing" && AdobeText(b.nextEffect));
            if(toolWriting)
            {
                if(from=="typing"){b.effect=b.nextEffect;b.started=now;}
                writing=true;
            }
            bool gripSign=!soft && p.axis==0 && b.count==0 &&
                (from=="cluster" && DragSign(b.nextEffect) || from=="reaction" && DragSign(b.effect) &&
                 (to=="cluster" || p.cross>0 && b.effect==b.nextEffect));
            if(gripSign)
            {
                if(from=="cluster"){b.effect=b.nextEffect;b.started=now;}
                writing=true;
            }
            if (writing || unroll || wheelKeys) b.typing = s.typingChoice;
            if (sweep && targetPair)
            {
                if (to == "reaction" && b.effect != "copy") { b.effect = "copy"; b.started = now; }
                if (p.axis == 0) p.angle = g.angle;
            }
            // Part the two ends of the caret along the resize axis without visiting the dot.
            bool split=(from=="text" && to=="pair" || from=="pair" && to=="text") &&
                p.typing==0 && p.scrollX==0 && p.scrollY==0 && p.cross==0;
            if(split && p.axis==0) { p.angle=NearAxis(Math.PI/2,g.angle); u.angle=0; }
            bool fan=(from=="pair" && to=="cluster" || from=="cluster" && to=="pair");
            if (!soft && from != "" && to != "" && !sweep && !writing && !lettering && !split && !fan && !zoomStroke && (from != to || switched) &&
                Fold(s.size,zooming?new Spring(dt,p.cross>0 && DragSign(b.effect)?32:60,.8):step,Zoom(b.effect)?dt*210/ZoomRise:toolDt))
                return true;

            b.fold = 0;
            if (soft || Geometry(p) == "")
            {
                b.clipboard=selected || b.nextEffect=="cut" || b.nextEffect=="copy";
                if (b.clipboard && !selected) { g.angle=b.nextEffect=="copy"?Math.PI/2:Math.PI/4; lettering=!soft; }
                b.toolFrom = null; b.toolProgress = 1; b.count=0;
                b.typing = s.typingChoice;
                if (b.effect != b.nextEffect || b.replay) b.started = now;
                b.replay = false;
                if (b.nextEffect=="busy" && b.effect!="busy") { p.background=p.orbitShift=g.background; u.background=u.orbitShift=0; }
                b.effect = b.nextEffect;
                p.angle = g.angle; u.angle = 0;
            }
            double rate = 6800 / s.duration;
            bool typing = g.typing>0 || p.typing>0 && (writing || to=="");
            Spring pen = !soft && b.effect=="busy" ? new Spring(dt,Clamp(10500/s.duration,14,26),1) :
                caretEdit ? new Spring(dt,Clamp(9300/s.duration,14,23),.82) :
                lettering ? new Spring(dt,Clamp(7900/s.duration,12.5,17),.82) :
                !soft && typing ? new Spring(dt,5100/s.duration,.86) : step;
            if(!soft && p.reaction==0 && g.reaction==0 && !typing &&
                from!="wheel" && to!="wheel" && !sweep && !lettering)
            {
                double fast=Math.Max(pace,Smooth(b.arrival));
                double swing=4*b.arrival*(1-b.arrival);
                double response=(.78+.51*swing-.54*fast)*(1-.56*b.cadence);
                pen=new Spring(dt,rate*(1+1.12*fast+.24*swing+.14*b.cadence),
                    1-Math.Min(.74,.69*Math.Pow(b.elasticity,.55)*response));
            }
            if(!soft && actions.ban>0 && (p.bar>0 || g.bar>0))
                pen=new Spring(dt,Clamp(9400/s.duration,17,28),1-.39*Math.Sqrt(b.elasticity));
            if(!soft && s.weightOn && s.otherDeform>0 && (g.cross>0 && g.grip>0 ||
                p.cross>0 && p.grip>0 && g.tail>0 && g.ink==0 && g.reaction==0))
                pen=new Spring(dt,g.grip>0?40:15,1-.45*Math.Sqrt(b.elasticity));
            if(gripSign)pen=new Spring(dt,Clamp(9200/s.duration,16,28),1-.26*Math.Sqrt(b.elasticity));
            if(!soft && actions.gesture>=EditGesture.SelectAll && (now<actions.start || p.typing>0 && !b.clipboard))
                pen=new Spring(dt,40,.75);
            if(selected || !soft && actions.Leaving(EditGesture.SelectAll) && (b.nextEffect=="copy" || b.nextEffect=="cut"))
                pen=new Spring(dt,37,.84);
            if(from!="wheel" || g.tail==0)wheelCatch=false;
            bool returning=from=="wheel" && g.tail!=0 && g.reaction==0;
            double releaseRate=Clamp(rate*1.35,13,21)+8*gain;
            double flex=Math.Sqrt(b.elasticity);
            Spring settle = !soft && returning ?
                new Spring(dt,wheelCatch?29:releaseRate,wheelCatch?.85:1-.3*flex) : wheel;
            // A direct paste travels along the caret. A preceding copy keeps its two-bead handoff.
            bool direct=p.caretPaste==1 && b.effect=="paste" && (clip || to=="text");
            if (direct)
            {
                double scale=Math.Sqrt(s.size/6);
                g.bar=6.8*scale; g.diameter=5*scale;
            }
            else if (p.caretPaste>0) p.caretPaste=Math.Max(0,p.caretPaste-dt/.14);
            // A large link can be five times the size of one handle. Brake only the shrinking diameter.
            Spring width=pen;
            if(pen.phase>0 && (p.diameter>1.5*g.diameter || -u.diameter*dt>.45*g.diameter*pen.phase))
                width=new Spring(dt,Math.Max(pen.phase/dt,-u.diameter/Math.Max(p.diameter,g.diameter)),.84);
            bool active = width.Step(ref p.diameter, ref u.diameter, g.diameter);
            active |= pen.Step(ref p.background, ref u.background, g.background);
            // Let the orbit overshoot independently of the size blend, including on a reversal.
            if(b.effect=="busy" && (p.orbitShift!=g.background || u.orbitShift!=0))
                active |= new Spring(soft?0:dt,Clamp(8800/s.duration,14,24),1-.63*flex)
                    .Step(ref p.orbitShift,ref u.orbitShift,g.background,false);
            active |= pen.Step(ref p.bar, ref u.bar, g.bar);
            bool relay=!soft && b.clipboard && b.effect=="paste" && !direct && !unroll;
            if (b.clipboard)
            {
                double age=now-b.started;
                // Run the original copy return underneath the handoff so Paste inherits its velocity.
                bool copying=b.effect=="copy" && !unroll;
                // The cut opens as the third bead joins the pair. Paste inherits both springs.
                double shear=!soft && b.effect=="cut" && clip && p.typing>0 ?
                    flex*Smooth(Clamp(p.reaction/.62))*Smooth(Clamp(p.typing/.38)) : 0;
                g.angle-=.44*shear;
                if(copying || relay || shear>0 || p.gather!=0 || p.landing!=0)
                {
                    double reach=Smooth(Clamp((age-32)/93))*(1-Smooth(Clamp((age-125)/124)));
                    double close=copying ? Smooth(Clamp((age-204)/416))-.21*flex*reach :
                        relay ? .24*Smooth(Clamp((age-204)/172))-(b.pasteFromCut?.28:.14)*flex*reach : -.44*shear;
                    double contact=age-(copying?453:365);
                    double impact=copying || relay ? flex*Smooth(Clamp(contact/92))*(1-Smooth(Clamp((contact-92)/76))) : 0;
                    active |= new Spring(dt,27,1-.56*flex).Step(ref p.gather,ref u.gather,close,false);
                    active |= new Spring(dt,32,1-.87*flex).Step(ref p.landing,ref u.landing,impact,false);
                }
                if (direct) active |= new Spring(dt,17,1-.48*flex).Step(ref p.pickup,ref u.pickup,age>=155?1:0);
                else if (relay || p.pickup!=0 || p.relay!=0)
                {
                    // Lift before moving the pivot. The accent keeps its radius through the turn.
                    // Let the pigment land as the caret grows, without pausing on a plain dot.
                    var drop=relay && to=="text" ? pen : new Spring(dt,22,.77);
                    active |= drop.Step(ref p.pickup,ref u.pickup,relay && clip?1:0);
                    active |= new Spring(dt,21,.8).Step(ref p.relay,ref u.relay,relay && age>=30?1:0);
                }
            }
            active |= p.ink != g.ink;
            Spring turn = !soft && b.resizing && from == "pair" ?
                new Spring(dt, Clamp(rate * 1.95, 16, 35), 1 - .41 * Math.Sqrt(b.elasticity)*(1-.6*b.cadence)) : pen;
            if (relay && clip) turn=new Spring(dt,17.5,b.pasteFromCut?Math.Max(.5,1-.75*flex):1-.58*flex);
            else if (!soft && b.effect=="cut" && clip) turn=new Spring(dt,22,1-.62*flex);
            active |= turn.Step(ref p.angle, ref u.angle, g.angle, false);
            active |= pen.Step(ref p.axis, ref u.axis, g.axis);
            active |= pen.Step(ref p.cross, ref u.cross, g.cross);
            active |= pen.Step(ref p.grip, ref u.grip, g.grip);
            Spring scroll = !sweep && p.bar == 0 && p.axis == 0 ? settle : pen;
            if(zoomStroke)scroll=new Spring(dt,40,.92);
            else if(!soft && to=="wheel" && !sweep && p.bar==0 && p.axis==0)
                scroll=new Spring(dt,Clamp(rate*1.48,13,23),1-.31*Math.Sqrt(b.elasticity));
            // Reverse the dye and the taper in place, keeping a continuous wheel stroke.
            if(!soft && (from=="wheel" || zoomStroke || sweep) && to=="wheel" && (g.scrollX==0 || g.scrollY==0) &&
                p.scrollX*g.scrollX+p.scrollY*g.scrollY<-.02)
            {
                p.scrollX=-p.scrollX;p.scrollY=-p.scrollY;
                u.scrollX=-u.scrollX;u.scrollY=-u.scrollY;
                p.reverse=1-p.reverse;u.reverse=-u.reverse;
            }
            active |= wheel.Step(ref p.reverse,ref u.reverse,0);
            if(returning || p.wheelSquash!=0 || u.wheelSquash!=0)
            {
                // Feed the shortening stroke into a transverse spring. Only the width can overshoot.
                double squeeze=!soft && s.otherDeform>0 && returning && !wheelCatch && !held ?
                    (Math.Max(0,-p.scrollY*u.scrollY)-Math.Max(0,-p.scrollX*u.scrollX))*1.55*flex/releaseRate : 0;
                var land=new Spring(soft || s.otherDeform==0 ? 0 : dt,1.26*releaseRate,.68-.32*flex);
                active |= land.Step(ref p.wheelSquash,ref u.wheelSquash,Clamp(squeeze,-.36,.36),false);
            }
            active |= scroll.Step(ref p.scrollX, ref u.scrollX, zoomStroke && zooming?p.scrollX:g.scrollX);
            active |= scroll.Step(ref p.scrollY, ref u.scrollY, zoomStroke && zooming?p.scrollY:g.scrollY);
            active |= pen.Step(ref p.flow, ref u.flow, g.flow);
            active |= pen.Step(ref p.typing, ref u.typing, g.typing);
            active |= wheel.Step(ref p.tail, ref u.tail, g.tail);
            active |= pen.Step(ref p.gap, ref u.gap, g.gap);
            active |= pen.Step(ref p.blend, ref u.blend, g.blend);
            if(!soft && b.effect=="busy" && g.reaction==0)
                active |= new Spring(dt,Clamp(5700/s.duration,11.5,17),.84).Step(ref p.reaction,ref u.reaction,0);
            else if(caretEdit || gripSign)
                active |= pen.Step(ref p.reaction,ref u.reaction,g.reaction);
            else if (!soft && !toolWriting && Adobe(b.effect))
            {
                // Stroke trajectories already contain acceleration, recoil and settling.
                string key=Renderer.MotionKey(b.effect);
                bool quick=WheelTool(b.effect);
                double travel=quick ? dt*1000/ZoomRise
                    : toolDt/(g.reaction==0?Clamp(s.duration*.00063,.26,.59):Clamp(s.duration*.00079,.28,.74));
                // The Windows grab cursor also uses aeHand.
                if(!quick && key!="aeHand")
                    travel*=key=="aeHandPointSlider" ? 1.55 : key.StartsWith("ae",StringComparison.Ordinal) ? 1.44 : 1.22;
                p.reaction=Clamp(p.reaction+Clamp(g.reaction-p.reaction,-travel,travel));
                u.reaction=0; active|=p.reaction!=g.reaction;
            }
            else if (direct && !clip)
            {
                // Let the renderer ease the return once, over the whole landing.
                p.reaction=Math.Max(0,Clamp(p.reaction)-dt/Clamp(s.duration*.0007,.34,.44));
                u.reaction=0; active|=p.reaction>0;
            }
            else active |= pen.Step(ref p.reaction, ref u.reaction, g.reaction);
            if(zooming && p.reaction==1)p.scrollX=p.scrollY=u.scrollX=u.scrollY=0;
            active |= pen.Step(ref p.heading, ref u.heading, g.heading);
            if (g.tail != 0 && (p.reaction > 0 && b.effect!="busy" || p.typing > 0 || handoff.path=="dot")) p.tail = u.tail = 0;
            return active || b.toolFrom != null;
        }

        // Each section remembers a different part of a turn. Limiting the vector, rather
        // than normalizing it at rest, lets the tail unroll and reverse without a flip.
        void Follow(double length,double lag,double dt,double vx,double vy)
        {
            Vec leader = point;
            double oldX=point.x-vx*dt,oldY=point.y-vy*dt;
            double retain=length==0?0:Math.Exp(-dt/(.009+.26*lag));
            for (int i = 0; i < trail.Length; i++)
            {
                Vec dot=trail[i],v=momentum[i];
                if(length==0)v.x=v.y=0;
                else
                {
                    double response=1-Math.Exp(-dt/(lag*(i==0?.38:i==1?.95:1.88)));
                    v.x+=(vx-v.x)*response;
                    v.y+=(vy-v.y)*response;
                }
                double reach=weights[i]*length/Math.Max(220,Length(v.x,v.y));
                // Smooth a reversal in the moving frame of each segment, never at the hotspot.
                double dx=(dot.x-oldX)*retain-v.x*reach*(1-retain);
                double dy=(dot.y-oldY)*retain-v.y*reach*(1-retain);
                oldX=dot.x;oldY=dot.y;
                double limit=Math.Min(1,weights[i]*length/Math.Max(.0001,Length(dx,dy)));
                dot.x=leader.x+dx*limit;
                dot.y=leader.y+dy*limit;
                leader = dot;
            }
        }

        bool HasFollower()
        {
            if(actions.gesture==EditGesture.Save || actions.Leaving(EditGesture.Save))return true;
            if(b.nextEffect=="busy" || b.nextEffect=="paste" || Renderer.AdobeFollower(b.nextEffect))return true;
            if(b.value.reaction<=0)return false;
            if(b.effect=="busy" || b.effect=="paste" || Renderer.AdobeFollower(b.effect))return true;
            // After a retarget the outgoing badge can still be visible in the blend.
            for(int i=0;i<b.count;i++)if(Renderer.AdobeFollower(b.sources[i]))return true;
            return false;
        }

        // Positions are absolute DIPs, now is in milliseconds and dt is in seconds.
        public bool Tick(Settings s, string kind, double x, double y, bool down,
                         double angle, double sx, double sy, double now, double dt, bool timelineDrag=false,int numericMode=0,bool enterTap=false,int? numberDelta=null)
        {
            if (!placed) Place(x, y);
            if (first)
            {
                b.value.diameter = s.size; b.value.gap = s.gap;
                first = false;
            }
            dt = Clamp(dt, .001, .064);
            double vx=(x-point.x)/dt,vy=(y-point.y)/dt;
            point.x = x; point.y = y;
            if(down && !held)
            {
                pressX=x;pressY=y;
                if(kind!=toolDrag.origin)toolDrag.Begin(kind);
            }
            held=down;
            dragging=down && (dragging || Length(x-pressX,y-pressY)>4);
            if (!s.context || !s.enabled) kind = "dot";
            bool zoom=Zoom(kind);
            if (b.effect=="longPress" && kind!="longPress")
            {
                // A released ring completes independently of the shape under the pointer.
                double remaining=ringPower*(1-Smooth(Clamp((now-ringAt)/440)))*Smooth(Clamp((ringEnd-now)/116));
                if (b.value.reaction>0 && b.value.reaction>=remaining)
                {
                    ringAt=now;ringEnd=double.PositiveInfinity;
                    ringSize=b.value.diameter*.5;
                    ringPower=Clamp(b.value.reaction);
                    ringSweep=ringPower*Smooth(Clamp((now-b.started)/680));
                }
                b.effect="";
                b.value.reaction=b.velocity.reaction=b.fold=0;
            }
            if (s.reduced || !s.context || !s.enabled || !s.longPressOn) ringAt=-1e9;
            bool rolling=cues.direction!=0 && handoff.path==null && kind!="paste";
            if(cues.pickup)
            {
                cues.pickup=false;
                cues.foldText=rolling && actions.typingTarget==EditGesture.None && (b.value.typing>0 || b.value.bar>0) && b.value.reaction<=0 &&
                    b.value.axis<=0 && b.value.cross<=0 && b.value.scrollX==0 && b.value.scrollY==0;
                if(cues.foldText && b.value.typing>0)
                {
                    // The gesture owns the outgoing beads. The live target can change underneath it.
                    cues.fromTyping=Clamp(b.value.typing);
                    cues.fromBar=b.value.bar;
                    if(kind!="typing" && b.value.bar==0)b.value.typing=b.velocity.typing=0;
                }
            }
            if(rolling && !cues.foldText && kind=="typing" && actions.ban==0 && cues.TextFold(now)>=.998 && Geometry(b.value)=="")
                cues.foldText=true;
            // Only retire the hidden stem at full contact. Partial folds still own visible mass.
            if(rolling && cues.foldText && b.value.reaction<=0 && (b.goal.bar>0 || b.goal.typing>0) && (sx!=0 || sy!=0) &&
               cues.TextFold(now)>.998 && actions.ShortcutWeight(now)==0)
            {
                b.value.bar=b.velocity.bar=b.value.typing=b.velocity.typing=b.velocity.diameter=0;
                b.value.diameter=s.size;
            }
            bool retiring=actions.Leaving(EditGesture.SelectAll) || actions.Leaving(EditGesture.Find) || actions.Leaving(EditGesture.Save);
            kind = handoff.Update(b, s, kind, sx, sy, now, dt,rolling || actions.gesture>=EditGesture.SelectAll || retiring);
            // Only confirmed timeline drags and numeric presses can arm the shared horizontal pointer.
            numberHeld=down && NumberTool(kind) && (numberDelta.HasValue || numberHeld || Slider(kind) || Slider(b.nextEffect));
            bool soft = s.reduced || !s.enabled;
            bool inherit=!soft && retiring && b.value.reaction<=0 &&
                (Adobe(kind) || kind=="grab" || kind=="grabbing") && actions.YieldToTool(now,dt);
            Aim(s,inherit?(b.value.bar>0?"text":"dot"):kind,angle,sx,sy);
            // The Adobe corner sign becomes the system no-drop sign without a second launch.
            if(!soft && kind=="forbidden" && b.value.reaction>=.94 && b.count==0 && Renderer.BlockMark(b.effect))
            {
                if(actions.ban>=.99)b.value.reaction=b.velocity.reaction=0;
                else {b.nextEffect=b.effect;b.goal.reaction=1;}
            }
            // Hold the sampled stagger under the no-drop morph. At full closure both rails coincide.
            if(!soft && kind=="forbidden" && b.effect=="aeLayerMove" && b.value.reaction>0)
            {
                if(b.count>0)
                {
                    // A previous tool may still be folding when the dragged layer reaches the boundary.
                    double share=b.mix;
                    double open=Math.Min(share+.05*Math.Sin(2*Math.PI*share),share*share*share);
                    b.value.reaction=.18+Math.Max(0,b.value.reaction-.18)*open;
                    b.count=0;b.toolProgress=1;b.toolFrom=null;
                }
                if(actions.ban>=.99)b.value.reaction=0;
                else {b.nextEffect=b.effect;b.goal.reaction=b.value.reaction;}
            }
            // While the disc still covers the tool, uncover its own silhouette on the way out.
            if(!soft && Math.Max(actions.previousBan,actions.ban)>=.95 && b.value.reaction==0 && Adobe(b.nextEffect) && b.nextEffect!="prCursorID-5")
            {
                b.effect=b.nextEffect;b.value.reaction=1;b.velocity.reaction=0;
            }
            // Keep the closing track through a reversal until both paths meet again.
            if(soft || b.value.reaction<=0 || b.value.reaction>=1)b.beadExit=0;
            if(!soft && kind=="dot" && (Horizontal(b.effect) || b.effect=="aeTrim") && b.beadExit==0)
                b.beadExit=Clamp(b.value.reaction);
            double bounce = Clamp(s.spring / 100), inertia = soft ? 0 : Clamp(s.stretch / 100);
            double tempo=s.feel=="soft"?1.32:s.feel=="precise"?.67:1;
            double dot=s.dotDeform*.01;
            b.elasticity=bounce;
            double dx = x - filteredX, dy = y - filteredY, distance = Length(dx, dy);
            double amount = soft || distance < .06 ? 1 : 1 - Math.Exp(-dt / (.023*tempo));
            filteredX += amount * dx; filteredY += amount * dy;
            double pixelsPerSecond = distance * amount / dt;
            // A short window of travel rejects single-pixel jitter and decays when the pointer lands.
            recentTravel += (Clamp((pixelsPerSecond-145)/925)-recentTravel)*(1-Math.Exp(-dt/.031));
            if (soft || recentTravel<.0001) recentTravel=0;
            double goal = inertia > 0 ? Clamp(dot*Smooth(Clamp((pixelsPerSecond - (tempo<1?210:125)) / 520))) : 0;
            double prior=gain;
            gain += (goal - gain) * (1 - Math.Exp(-dt / (tempo*(goal > gain ? .055 : .042))));
            if (inertia==0 || dot==0 || (goal == 0 && gain < .002)) gain = 0;
            Follow(s.trailSize*gain,(.008+.033*inertia)*tempo,dt,vx,vy);
            // Release the outgoing tool while its geometry is still on screen.
            bool exiting=toolDrag.origin!=null && kind!=toolDrag.origin && b.value.reaction>0 &&
                (b.effect==toolDrag.origin || b.count>0);
            bool moving=toolDrag.Step(s,exiting?toolDrag.origin:kind,down && !exiting,timelineDrag,x-pressX,y-pressY,vx,dt,tempo);
            // Use relative movement only for the beads when the editor pins the screen pointer.
            double scrubVx=vx==0 && numberHeld && numberDelta.HasValue ? numberDelta.Value/dt : vx;
            moving|=toolDrag.Adjust(s,numberHeld && Horizontal(kind),kind=="aeResizeHorizontal"?numericMode:0,scrubVx,dt,tempo);
            if(!down && !moving)toolDrag.origin=null;
            bool adjust=down && (kind=="aeTrim" || Horizontal(kind) && (numberHeld || timelineDrag));
            if(soft || s.otherDeform==0) scrub=scrubSpeed=scrubRate=0;
            else if(adjust || scrubSpeed!=0 || scrub!=0 || scrubRate!=0)
            {
                // Integrate individual pixels at low speed. Shorten memory on a deliberate reversal.
                if(adjust && scrubVx!=0)lastScrub=now;
                double filter=scrubVx*scrubSpeed<0?.024:now-lastScrub>108?.014:.072;
                scrubSpeed=adjust ? Clamp(scrubSpeed+(Clamp(scrubVx,-480,480)-scrubSpeed)*(1-Math.Exp(-dt/filter)),-55,55) : 0;
                if(Math.Abs(scrubSpeed)<.02)scrubSpeed=0;
                double direction=Math.Tanh(scrubSpeed/23)*Clamp(s.otherDeform*.01,0,1.2);
                moving |= new Spring(dt,37/tempo,.92).Step(ref scrub,ref scrubRate,direction,false);
            }
            if (soft || !s.context || !s.sleepOn || !s.wakeOn) wakeAt = -1e9;
            double idle = !soft && s.context && s.sleepOn && s.idleOn ? idleMs : 0;
            double delay = 1000*s.sleepDelay;
            bool halo=IdleStage(ref relaxed, idle, .32*delay, .132*delay, dt, soft);
            halo |= IdleStage(ref faded, idle, delay+5000, 2000, dt, soft);
            bool ambient=IdleStage(ref deep, idle, delay+13000, 2000, dt, soft);
            ambient |= halo && s.diskOn && s.backing>0 || !soft && b.nextEffect=="sleep";
            moving |= now-wakeAt < 600 || now-ringAt < 440 && now<ringEnd || rush > 0;
            moving |= amount < 1 || gain > 0 || (!soft && (kind == "typing" ||
                (b.nextEffect != "" && b.nextEffect!="sleep" && (b.nextEffect=="longPress" ? now-b.started < 760 :
                    (!Adobe(b.nextEffect) && b.nextEffect != "pan") || now - b.started < 430))));

            double force = soft ? 0 : .17 * Smooth(Clamp((pixelsPerSecond - 65) / 600))*(1-.46*Smooth(recentTravel));
            double k = force / Math.Max(.001, distance * distance);
            double damping = 1 - .69 * Math.Pow(bounce, .55);
            double elapsed = soft ? 0 : dt;
            Spring step = new Spring(elapsed, 6800 / s.duration, damping);
            // A negative pressure is clipped by the brush and looks like a pause followed by a second release.
            Spring impact = !down && (NumberTool(kind) || kind=="aeTrim" || b.beadExit>0) ? new Spring(elapsed,40/tempo,1) :
                new Spring(elapsed,34/tempo,Math.Max(.54,damping));
            Spring elastic = new Spring(elapsed, 39/tempo, 1 - (tempo==1?.42:.23)*Math.Sqrt(bounce));
            Spring wheel = new Spring(elapsed, Clamp(8500 / s.duration, 11, 24), Math.Max(.48, damping));
            Springs v = springValues;
            bool pickup=kind=="hold";
            if(soft || !s.weightOn || s.otherDeform==0 || (!pickup && kind!="move" && kind!="dot" && b.value.cross<=0))
                v.heft=speed.heft=0;
            else if(pickup!=carrying || v.heft!=0 || speed.heft!=0)
            {
                if(pickup!=carrying)speed.heft=pickup?-15:5+2*recentTravel;
                // Give all four beads outward velocity before they gather back into the title-bar dot.
                if(carrying && !down && kind=="dot")
                {
                    double release=10+4*recentTravel;
                    b.velocity.cross=release*b.value.cross;
                    b.velocity.grip=release*b.value.grip;
                }
                moving |= new Spring(dt,19,1-.6*Math.Sqrt(bounce)).Step(ref v.heft,ref speed.heft,0,false);
            }
            carrying=pickup && !soft && s.weightOn && s.otherDeform>0;
            bool followBadge=!soft && s.otherDeform>0 && s.followDelay>0 && cues.label!=null;
            if(!soft && s.otherDeform>0 && s.followDelay>0 && (cues.active || volume.active || actions.duplicate>0 ||
                inertia>0 && web.HasTab || HasFollower()))
            {
                // Only secondary pieces follow this spring. Keep their travel bounded at high speeds.
                double limit=dt*460*65/s.followDelay;
                double weight=-Clamp(s.otherDeform*.01,0,1.35)*amount/Math.Sqrt(distance*distance*amount*amount+limit*limit);
                double rate=1550/(tempo*s.followDelay),followDamping=1-.34*Math.Sqrt(bounce);
                Spring follow=new Spring(dt,rate,followDamping);
                moving |= follow.Step(ref v.lagX,ref speed.lagX,dx*weight,false);
                moving |= follow.Step(ref v.lagY,ref speed.lagY,dy*weight,false);
                if(followBadge)
                {
                    var badge=new Spring(dt,rate/1.2,followDamping);
                    moving |= badge.Step(ref v.badgeX,ref speed.badgeX,dx*weight,false);
                    moving |= badge.Step(ref v.badgeY,ref speed.badgeY,dy*weight,false);
                }
            }
            else v.lagX=v.lagY=speed.lagX=speed.lagY=0;
            if(!followBadge)v.badgeX=v.badgeY=speed.badgeX=speed.badgeY=0;
            if(!soft && s.liveHalo && s.diskOn && s.backing>0 && s.followDelay>0 && dot>0 &&
                (kind=="dot" || v.haloX!=0 || v.haloY!=0))
            {
                double limit=dt*460*65/s.followDelay;
                double pull=kind=="dot"?-dot*amount/Math.Sqrt(distance*distance*amount*amount+limit*limit):0;
                var drift=new Spring(dt,1550/(tempo*s.followDelay),1-.46*Math.Sqrt(bounce));
                moving |= drift.Step(ref v.haloX,ref speed.haloX,dx*pull,false);
                moving |= drift.Step(ref v.haloY,ref speed.haloY,dy*pull,false);
            }
            else v.haloX=v.haloY=speed.haloX=speed.haloY=0;
            if(b.beadExit>0 && kind=="dot")v.pop=speed.pop=0;
            if(dragging && b.goal.tail!=0 && b.value.tail>.95)v.press=speed.press=v.pop=speed.pop=0;
            if(soft || down || dot==0 || inertia==0 || s.trailSize==0)
                v.brakeX=v.brakeY=speed.brakeX=speed.brakeY=0;
            else
            {
                double brake=(.1+.23*bounce)*Math.Max(0,(prior+gain)*.5-goal)*(tempo<1?.28:tempo>1?.75:1);
                double axis=brake/Math.Max(.04,distance*distance);
                moving |= elastic.Step(ref v.brakeX,ref speed.brakeX,(dy*dy-dx*dx)*axis,false);
                moving |= elastic.Step(ref v.brakeY,ref speed.brakeY,-2*dx*dy*axis,false);
            }
            moving |= impact.Step(ref v.press, ref speed.press, down && !(dragging && b.goal.tail!=0) ? 1-.22*ClickRun(now) : 0, false);
            moving |= wheel.Step(ref v.pop, ref speed.pop, 0, false);
            // A key tap shares the press geometry without simulating a mouse button or starting a ripple.
            if(soft || !s.context || down || (kind!="dot" && kind!="link" && kind!="text" && kind!="typing"))
                v.enter=speed.enter=0;
            else if(enterTap || v.enter!=0 || speed.enter!=0)
            {
                if(enterTap)speed.enter=55/tempo;
                moving |= new Spring(elapsed,31/tempo,1-.76*Math.Sqrt(bounce)).Step(ref v.enter,ref speed.enter,0,false);
            }
            var pressure=zoom?new Spring(elapsed,30,.8):wheel;
            moving |= pressure.Step(ref v.pressure, ref speed.pressure, 0, false);
            moving |= elastic.Step(ref v.xx, ref speed.xx, dx * dx * k, false);
            moving |= elastic.Step(ref v.xy, ref speed.xy, dx * dy * k, false);
            moving |= elastic.Step(ref v.yy, ref speed.yy, dy * dy * k, false);
            if(!soft && s.releaseOn)
            {
                var tension=new Spring(dt,down?34:26,down?.79:1-.48*Math.Sqrt(bounce));
                moving |= tension.Step(ref v.pullX,ref speed.pullX,.115*dragX,false);
                moving |= tension.Step(ref v.pullY,ref speed.pullY,.115*dragY,false);
                if(down || b.goal.tail==0)v.recoil=speed.recoil=0;
                else if(v.recoil!=0 || speed.recoil!=0)
                    moving |= new Spring(dt,27, .73-.35*Math.Sqrt(bounce)).Step(ref v.recoil,ref speed.recoil,0,false);
            }
            else v.pullX=v.pullY=speed.pullX=speed.pullY=v.recoil=speed.recoil=0;
            moving |= StepBody(s, now, dt, step, wheel);
            moving |= handoff.path != null;
            OrientWheel();
            ambientOnly=ambient && !moving;
            return moving || ambient;
        }

        static bool IdleStage(ref double value,double ms,double start,double duration,double dt,bool reduced)
        {
            double goal=Smooth(Clamp((ms-start)/duration)), previous=value;
            value=reduced ? 0 : Math.Max(goal,value-dt*5);
            return value!=previous;
        }

        public static void SelfTest()
        {
            var s = new Settings { enabled = true, context = true, reduced = false, size = 8, gap = 3,
                hoverSize = 160, stretch = 55, trailSize = 15, duration = 560, spring = 45 };
            var model = new Motion();
            model.Reset(-400, 30);
            double x = -400, now = 0, angle = -Math.PI / 4;
            bool moving = false;
            Action<string, int, double> run = (kind, frames, dx) =>
            {
                for (int i = 0; i < frames; i++)
                {
                    x += dx; now += 1000.0 / 120;
                    moving = model.Tick(s, kind, x, 30, false, angle, 0, 1, now, 1.0 / 120);
                }
            };
            run("dot", 30, .75);
            if (model.trail[2].x != x) throw new InvalidOperationException("Trail during precision motion");
            run("dot", 60, 6.25);
            if (model.point.x != x || !(Math.Abs(x - model.trail[2].x - 15) < .1))
                throw new InvalidOperationException("Incorrect hotspot or trail length");
            run("prSlipNA",1,6.25); run("middle",1,6.25);
            if(model.b.value.tail<.5 || model.b.value.reaction!=0)
                throw new InvalidOperationException("Interrupted tool cut off a moving trail");
            run("resize", 180, 0);
            angle = Math.PI / 2;
            run("resize", 1, 0);
            if (Math.Abs(model.b.value.angle - model.b.goal.angle) > Math.PI / 2)
                throw new InvalidOperationException("Long rotation on resize");
            run("scrollY", 24, 0); run("text", 20, 0); run("typing", 12, 0);
            run("paste", 60, 0);
            double start = model.b.started;
            model.Replay();
            run("paste", 60, 0);
            if (model.b.effect != "paste" || model.b.started <= start)
                throw new InvalidOperationException("Reaction did not restart");
            run("sleep", 80, 0);
            double asleep=model.b.started;
            run("sleep",240,0);
            if(model.b.effect!="sleep" || model.b.started!=asleep)
                throw new InvalidOperationException("Sleep animation restarted mid-cycle");
            run("dot", 8, 6.25);
            if (model.b.value.tail != 0) throw new InvalidOperationException("Abrupt trail on wake");
            run("dot", 240, 0);
            if (moving || model.b.value.reaction != 0 || model.trail[2].x != x)
                throw new InvalidOperationException("Motion did not settle");
            s.duration=200;
            run("typing",24,0);
            if (model.b.value.typing<.98) throw new InvalidOperationException("Slow typing entry");
            s.duration=1100;
            run("dot",24,0);
            if (model.b.value.typing<.65) throw new InvalidOperationException("Fast typing return");
            s.duration=200;
            run("typing",24,0);
            run("text",30,0);
            if (model.b.value.typing!=0 || model.b.value.bar<6) throw new InvalidOperationException("Caret return");
            s.duration=1100;
            run("typing",24,0);
            if (model.b.value.typing>.35 || model.b.value.bar<4 || model.b.fold!=0)
                throw new InvalidOperationException("Interrupted typing bridge");
            s.duration=560;
            foreach(string operation in new[]{"copy","cut","paste"})
            {
                run("text",120,0);
                run(operation,8,0);
                if (!model.b.clipboard || model.b.value.bar<=0 || model.b.value.reaction<=0 || model.b.fold!=0)
                    throw new InvalidOperationException("Caret folded on "+operation);
                double axis=operation=="copy"?Math.PI/2:operation=="cut"?Math.PI/4:0;
                if (Math.Abs(model.b.value.angle-axis)>.001 || model.b.value.reaction>.45)
                    throw new InvalidOperationException("Clipboard spun or snapped on "+operation);
                run(operation=="copy"?"paste":"copy",24,0);
                if (model.b.fold!=0 || model.b.value.reaction<.95) throw new InvalidOperationException("Clipboard retarget");
                run("text",8,0);
                if (model.b.value.bar<=0 || model.b.value.reaction<=0) throw new InvalidOperationException("Clipboard return");
                run(operation,30,0);
                run("scrollY",8,0);
                if (model.b.value.scrollY<=0 || model.b.value.reaction<=0 || model.b.fold!=0)
                    throw new InvalidOperationException("Scroll after "+operation);
            }
            run("text",120,0);
            run("copy",36,0);
            run("text",12,0);
            if (Math.Abs(model.b.value.angle-Math.PI/2)>.001 || model.b.fold!=0)
                throw new InvalidOperationException("Copy spun back into caret");
            run("text",120,0);
            double stem=model.b.value.bar;
            run("paste",18,0);
            if (model.b.value.caretPaste!=1 || model.b.value.pickup!=0 || model.b.value.bar<stem*.99)
                throw new InvalidOperationException("Paste lost the caret during lift");
            run("paste",12,0);
            if (model.b.value.pickup<=.3 || model.b.value.pickup>=.9 || model.b.value.bar<stem*.99)
                throw new InvalidOperationException("Paste skipped the stem");
            run("paste",16,0);
            if (model.b.value.pickup<.95) throw new InvalidOperationException("Paste missed the landing");
            run("text",24,0);
            if (model.b.value.reaction<.42 || model.b.value.reaction>.55 || model.b.value.bar<stem*.99)
                throw new InvalidOperationException("Paste return skipped the middle of the caret");
            run("text",36,0);
            if (model.b.value.pickup!=0 || model.b.value.caretPaste!=0) throw new InvalidOperationException("Paste bead lingered");
            run("copy",36,0); run("paste",24,0);
            if (model.b.value.caretPaste!=0 || model.b.value.pickup<.5) throw new InvalidOperationException("Copy handoff lost");
            run("middle",18,0); run("pan",54,0);
            if (model.b.effect!="pan" || model.b.value.reaction<.99)
                throw new InvalidOperationException("Autoscroll marker missing");
            for (int i=0;i<60;i++)
            {
                run(i<30?"scrollY":"pan",1,0);
                if (model.b.value.reaction>0 && model.b.value.scrollY!=0)
                    throw new InvalidOperationException("Overlapping autoscroll marker and drop");
                if (i==29 && model.b.value.scrollY<.25) throw new InvalidOperationException("Autoscroll drop missing");
            }
            run("prRazor", 180, 0);
            run("prRazorNA", 8, 0);
            foreach (string tool in new[]{"prRazor","prMultiRazor","prRazorNA"})
            {
                run(tool, 4, 0);
                if (model.b.effect != tool || model.b.toolFrom == null || model.b.fold != 0 || model.b.value.reaction != 1)
                    throw new InvalidOperationException("The blade collapsed during a modifier change");
            }
            run("prRazorNA", 60, 0);
            if (moving || model.b.toolFrom != null) throw new InvalidOperationException("Modifier did not settle");
            run("grab",180,0); run("grabbing",1,0);
            if(model.b.effect!="aeHand" || model.b.value.reaction!=1 || model.b.fold!=0)
                throw new InvalidOperationException("Grab restarted on press");
            run("aeVerticalText",180,0); run("typing",16,1);
            if(model.b.value.typing<=0 || Math.Abs(model.b.value.reaction+model.b.value.typing-1)>.01)
                throw new InvalidOperationException("Adobe typing lost the caret during entry");
            run("typing",38,0);
            double visible=model.b.value.typing;
            run("scrollY",1,0);
            if(visible<.8 || model.b.value.typing<visible-.04)
                throw new InvalidOperationException("Scroll cut off typing before the caret finished opening");
            run("scrollY",150,0); angle=-.02; run("resize",10,0);
            double turn=model.b.value.wheelTurn;
            angle=.08; run("resize",14,0);
            if(Math.Abs(turn-model.b.value.wheelTurn)>.2)
                throw new InvalidOperationException("Wheel flipped while crossing the resize axis");
            run("aeVerticalText",180,0);
            foreach (string tool in AdobeTools.tools.Keys)
            {
                run(tool,7,0);
                double weight=model.b.mix;
                for(int i=0;i<model.b.count;i++)weight+=(1-model.b.mix)*model.b.weights[i];
                if (Math.Abs(weight-1)>.00001 || model.b.effect!=tool || model.b.fold!=0 || model.b.value.reaction!=1)
                    throw new InvalidOperationException("Interrupted transition lost the tool: "+tool);
            }
            s.reduced = true;
            run("link", 1, 100);
            if (moving || model.b.value.ink != 1 || model.trail[2].x != x)
                throw new InvalidOperationException("Reduced motion failed");
            s.reduced=false;
            foreach(string feel in new[]{"elastic","soft","precise"})
            {
                s.feel=feel;
                run("dot",100,7.5);
                for(int i=1;i<=4;i++)model.Tick(s,"dot",x,30+7.5*i,false,0,0,0,now+=1000.0/120,1.0/120);
                Vec a=model.trail[0],end=model.trail[2];
                if(Math.Abs((end.x-x)*(a.y-60)-(end.y-60)*(a.x-x))<1 || Length(end.x-x,end.y-60)>s.trailSize+.01)
                    throw new InvalidOperationException("Broken turn: "+feel);
                for(int i=0;i<5;i++)model.Tick(s,"dot",x,60,false,0,0,0,now+=1000.0/120,1.0/120);
                if(Math.Abs(model.springValues.brakeX)<.001)throw new InvalidOperationException("No braking: "+feel);
                model.Press(now);
                for(int i=0;i<6;i++)model.Tick(s,"link",x,60-6*i,true,0,0,0,now+=1000.0/120,1.0/120);
                Springs v=model.springValues;
                if(v.press!=0 || v.brakeX!=0 || v.brakeY!=0)
                    throw new InvalidOperationException("Held dot distorted: "+feel);
                model.dragX=-1;
                model.Release(s,now);
                model.dragX=0;
                run("dot",5,0);
                if(v.recoil<.08 || v.recoil>.17)throw new InvalidOperationException("Drag recoil peak: "+feel);
                run("dot",15,0);
                if(v.recoil>=0 || v.recoil<-.04)throw new InvalidOperationException("Drag recoil return: "+feel);
                run("scrollY",120,0);
                model.Press(now);
                run("dot",12,0);
                if(Math.Abs(model.b.value.scrollY)>.2)throw new InvalidOperationException("Click missed wheel return");
            }
        }
    }
}
