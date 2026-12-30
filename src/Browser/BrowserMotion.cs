using System;

namespace Hypr
{
    // A player can show its pointer again before the previous hide completes.
    internal struct BrowserVideo
    {
        internal bool active,hiding,hidden;
        double at,from,velocity,tempo,bounce;

        static double Ramp(double t)
        {
            t=Math.Max(0,Math.Min(1,t));
            return t*t*(3-2*t);
        }

        double Scale(double now)
        {
            double ms=Math.Max(0,now-at);
            double coast=Math.Max(0,1-ms/86);
            double carry=velocity*ms*coast*coast*coast;
            if(hiding)
            {
                double t=ms/320,rise=Math.Sin(Math.PI*Math.Min(1,t/.42));
                return from*(1+bounce*rise*rise-Ramp((t-.12)/.88))+carry;
            }
            double age=ms/tempo;
            double lift=Ramp(age/109)*(1+bounce*(1-Ramp((age-109)/70)));
            return from+(1-from)*lift+carry;
        }

        void Turn(double now)
        {
            double size=active?Scale(now):1;
            velocity=active?(size-Scale(now-.1))/.1:0;
            from=size;at=now;
        }

        internal double Hide(double now)
        {
            if(!hiding)
            {
                Turn(now);
                bounce=active?0:.07;
                active=hiding=true;
            }
            double size=Scale(now);
            hidden=size<.003;
            return size;
        }

        internal double Reveal(double now,Settings s)
        {
            if(!active)return 1;
            if(hiding)
            {
                Turn(now);
                // Keep the hotspot visible on the first frame after a fully hidden pointer.
                double minimum=Math.Max(.28,2.4/s.size);
                if(from<minimum){from=minimum;velocity=0;}
                hiding=hidden=false;
                tempo=BrowserMotion.Tempo(s);
                bounce=.1*Math.Sqrt(s.spring*.01);
            }
            if(now-at<179*tempo)return Scale(now);
            this=new BrowserVideo();
            return 1;
        }
    }

    // Browser reactions run independently of the pointer shape underneath them.
    internal sealed class BrowserMotion
    {
        internal const double LoadExit=360;
        internal const double LoadRate=2*Math.PI/850;
        internal double loadPhase,loadTurn,rejoin;
        internal static double Glide(double phase,double end)
        {
            return LoadRate*LoadExit*(1+.21*Math.PI*Math.Sin(phase))*end*(1-.5*end);
        }
        internal WebAction action;
        internal double start,finish;
        double reopen,reopenSlope;
        double zoomAt,zoomFrom,zoomMomentum;
        bool busy;
        internal bool closing, reversing, restoring, repeating;
        internal struct Bud
        {
            public double x,y,arm,tail,width,scale,alpha,left,leftX,dye,merge,contact;
        }
        internal Bud bud,priorBud;
        internal BrowserMotion[] leaving;
        internal BrowserMotion fadingZoom;
        internal double leaveAt=double.PositiveInfinity,clearance;
        internal const double LeaveMs=112;
        internal double turnLife,turnTail,flex=1,tempo=1;
        internal WebAction departure;
        internal const double FlightMs=540, TrailMs=60.48;
        double[] trail=new double[13];
        internal BrowserMotion Snapshot()
        {
            var copy=(BrowserMotion)MemberwiseClone();
            copy.trail=(double[])trail.Clone();
            return copy;
        }
        double velocity;

        internal void Reset() { action=WebAction.None; leaving=null; fadingZoom=null; busy=closing=reversing=restoring=repeating=false; }
        internal bool Active { get { return action!=WebAction.None || leaving!=null || fadingZoom!=null; } }
        internal bool HasTab
        {
            get
            {
                if(action==WebAction.Open || action==WebAction.Close ||
                    action==WebAction.Next || action==WebAction.Previous)return true;
                if(leaving!=null)foreach(var old in leaving)if(old.HasTab)return true;
                return false;
            }
        }
        internal static bool IsZoom(WebAction value)
        {
            return value==WebAction.ZoomIn || value==WebAction.ZoomOut || value==WebAction.ZoomReset;
        }
        internal static double Tempo(Settings s)
        {
            return Math.Min(1.25,Math.Max(.75,Math.Sqrt(s.duration/400)*(s.feel=="soft"?1.15:s.feel=="precise"?.85:1)));
        }

        internal double ZoomRadius(double now)
        {
            bool reset=action==WebAction.ZoomReset;
            bool closing=!reset && now>=finish;
            double elapsed=now-(closing?finish:zoomAt);
            double t=Math.Max(0,Math.Min(1,elapsed/Motion.ZoomRise));
            double k=closing||reset?t:1-t;
            double target=reset?zoomFrom:action==WebAction.ZoomIn?3.5:1.46;
            double from=closing||reset?0:zoomFrom;
            double radius=from+(target-from)*(1-k)*(1+k-1.2*k*k);
            return Math.Max(0,radius+(closing?0:zoomMomentum*t*(1-t)*(1-t)*(1-t)));
        }

        internal double ZoomInk(double now)
        {
            return Math.Min((now-start)/65,1-(now-leaveAt)/Motion.ZoomRise);
        }
        double ZoomEnd { get { return (action==WebAction.ZoomReset?zoomAt:finish)+Motion.ZoomRise; } }

        internal double TabExit(double now)
        {
            double left=finish-now;
            double t=Math.Max(0,Math.Min(1,(360-left)/140));
            double resume=(reopen*(1+2*t)+reopenSlope*t)*(1-t)*(1-t);
            return Math.Max(0,Math.Max(1-left/220,resume));
        }

        // Keep the original arc and run its clock backwards with the incoming velocity.
        internal double Phase(double ms)
        {
            if(!reversing)return ms;
            if(ms<0)
            {
                double i=Math.Min(12,-ms*12/TrailMs);
                int k=Math.Min(11,(int)i);
                return trail[k]+(i-k)*(trail[k+1]-trail[k]);
            }
            double v=Math.Min(1,ms/355),u=1-v;
            double end=action==departure?FlightMs:0;
            double control=end==0?75:FlightMs-75;
            return u*u*(u*trail[0]+v*(3*trail[0]+355*velocity))+v*v*(3*u*control+v*end);
        }

        // An unrelated shortcut can start immediately while the old accent completes its stroke.
        void Release(double now)
        {
            if(action==WebAction.None)return;
            // Keep the remaining strokes immutable for cursor history and back-to-back switches.
            var old=Snapshot();
            old.leaveAt=now;
            old.leaving=null;
            old.fadingZoom=null;
            if(IsZoom(action))
            {
                // A shrinking ring retains its clock. A larger one needs its own radial return.
                if(action!=WebAction.ZoomReset && now<finish)
                {
                    old.zoomFrom=ZoomRadius(now);
                    old.zoomMomentum=Motion.ZoomRise*(old.zoomFrom-ZoomRadius(now-.1))/.1;
                    old.zoomAt=now;
                    old.action=WebAction.ZoomReset;
                }
                if(now<old.ZoomEnd)fadingZoom=old;
                return;
            }
            int count=leaving==null?0:leaving.Length;
            while(count>0 && now-leaving[count-1].leaveAt>=LeaveMs)count--;
            var pending=new BrowserMotion[1+count];
            pending[0]=old;
            if(count>0)Array.Copy(leaving,0,pending,1,count);
            leaving=pending;
        }

        internal double LeaveClock(double now) { return leaveAt+56*(1-Math.Exp((leaveAt-now)/56)); }
        internal double Remaining(double now)
        {
            double t=Math.Max(0,Math.Min(1,(now-leaveAt)/LeaveMs));
            return 1-t*t*(3-2*t);
        }

        void StartTab(WebAction next,double now)
        {
            bool close=action==WebAction.Open && next==WebAction.Close && now<finish;
            bool restore=action==WebAction.Close && next==WebAction.Open && now<finish;
            bool repeat=action==WebAction.Close && next==action && !closing && now<finish;
            bool turn=now<finish && (action==WebAction.Next && next==WebAction.Previous ||
                action==WebAction.Previous && next==WebAction.Next);
            if(close || restore || repeat)
            {
                var previous=Renderer.TabBud(this,now-1);
                bud=Renderer.TabBud(this,now);
                priorBud=previous;
                if(close)clearance=Math.Sqrt(bud.x*bud.x+bud.y*bud.y)-Math.Max(bud.arm,bud.tail*1.02)-bud.width;
            }
            else if(!turn)Release(now);
            closing=close;
            restoring=restore;
            repeating=repeat;
            if(turn)
            {
                double ms=now-start;
                double speed=(Phase(ms)-Phase(ms-.1))/.1;
                turnLife=Renderer.TabLife(this,ms);
                turnTail=Renderer.TabLife(this,ms,true);
                // Retain the last 60 ms even if the user reverses again mid-turn.
                for(int i=12;i>=0;i--)trail[i]=Phase(ms-TrailMs*i/12);
                velocity=speed;
            }
            else departure=next;
            reversing=turn;
        }

        internal bool Step(Input f,Settings s,double now,bool loading,bool blocked)
        {
            if(!f.browser || !s.context || !s.enabled || s.reduced)
            {
                Reset(); return false;
            }
            if(leaving!=null && now-leaving[0].leaveAt>=LeaveMs)leaving=null;
            if(fadingZoom!=null && (now>=fadingZoom.ZoomEnd || !s.browserZoomOn))fadingZoom=null;
            if(action!=WebAction.None && !BrowserInput.Enabled(action,s))action=WebAction.None;
            bool interrupt=blocked || f.wheel!=0 || f.editing || f.chars>0 || f.shortcut!=null ||
                f.panCursor || f.escape || f.middle || (f.taps&4)!=0;
            if(f.taps!=0 || interrupt)
            {
                Release(now);
                action=WebAction.None;
                busy=loading;
                if(interrupt)return false;
            }
            var next=f.web;
            // Share the launch until the first tail has cleared the departure point.
            if(next==action && (next==WebAction.Next || next==WebAction.Previous) &&
                now-start<.165*FlightMs+TrailMs)next=WebAction.None;
            if(next!=WebAction.None)
            {
                flex=Math.Sqrt(s.spring/45);
                tempo=Tempo(s);
            }
            if(loading && !busy && next==WebAction.None && (action==WebAction.None || action==WebAction.Load))
                next=WebAction.Load;
            if(next==WebAction.Load && action!=WebAction.None && action!=WebAction.Load)next=WebAction.None;
            // F5 and the browser's reload notification can describe the same navigation.
            if(next==WebAction.Load && action==WebAction.Load && now<finish+LoadExit)
            {
                if(now>finish)
                {
                    // Reopen the remaining arc in place and keep spinning forward.
                    loadPhase+=(finish-start)*LoadRate;
                    rejoin=(now-finish)/LoadExit;
                    loadTurn+=Glide(loadPhase,rejoin);
                    start=now;
                }
                finish=now+850;
                next=WebAction.None;
            }
            if(next==WebAction.Complete || busy && !loading)
            {
                if(action==WebAction.Load)finish=Math.Min(finish,Math.Max(start+190,now));
            }
            if(IsZoom(next) && s.browserZoomOn)
            {
                if(!IsZoom(action))Release(now);
                var source=IsZoom(action) && now<ZoomEnd?this:fadingZoom;
                fadingZoom=null;
                if(source==null)
                {
                    zoomAt=start=now;
                    zoomFrom=next==WebAction.ZoomReset?3.35:0;
                    zoomMomentum=0;
                }
                else if(source!=this || now>finish || next!=action)
                {
                    double radius=source.ZoomRadius(now),last=source.ZoomRadius(now-.1);
                    double slope=next==WebAction.ZoomReset?0:.8*((next==WebAction.ZoomIn?3.5:1.46)-radius);
                    zoomMomentum=Motion.ZoomRise*(radius-last)/.1-slope;
                    if(source!=this)start=now-65*source.ZoomInk(now);
                    zoomFrom=radius;zoomAt=now;
                }
                action=next; finish=now+Motion.ZoomHold;
            }
            else if(next==WebAction.Open && next==action && now<finish)
            {
                // Reopen the same bud from its current size, even halfway through release.
                double exit=TabExit(now);
                reopenSlope=Math.Max(-3*exit,Math.Min(3*(1-exit),140*(exit-TabExit(now-.1))/.1));
                reopen=exit;
                finish=Math.Max(finish,now+360);
            }
            else if(next!=WebAction.Complete && BrowserInput.Enabled(next,s))
            {
                StartTab(next,now);
                reopen=reopenSlope=0;
                if(next==WebAction.Load)loadPhase=loadTurn=rejoin=0;
                action=next; start=now;
                finish=now+(closing?411:reversing?399:action==WebAction.Open?580:action==WebAction.Close?470:
                    action==WebAction.Load?850:FlightMs);
            }
            if(loading && action==WebAction.Load && (busy || now<finish))finish=Math.Max(start+190,now+50);
            busy=loading;
            if(now>=(IsZoom(action)?ZoomEnd:finish+(action==WebAction.Load?LoadExit:0)))
                action=WebAction.None;
            return action!=WebAction.None;
        }
    }

    internal sealed unsafe partial class Renderer
    {
        void WebBead(double x,double y,double radius,double opacity)
        {
            if(radius>0 && opacity>0)
                Capsule(x,y,0,radius,accent,Math.Min(settings.edge,.44*radius),opacity);
        }
        static BrowserMotion.Bud BlendBud(BrowserMotion.Bud a,BrowserMotion.Bud b,double t)
        {
            if(t==0)return a;
            if(t==1)return b;
            return new BrowserMotion.Bud {
                x=Lerp(a.x,b.x,t),y=Lerp(a.y,b.y,t),arm=Lerp(a.arm,b.arm,t),tail=Lerp(a.tail,b.tail,t),
                width=Lerp(a.width,b.width,t),scale=Lerp(a.scale,b.scale,t),alpha=Lerp(a.alpha,b.alpha,t),
                left=Lerp(a.left,b.left,t),leftX=Lerp(a.leftX,b.leftX,t),dye=Lerp(a.dye,b.dye,t),
                merge=Lerp(a.merge,b.merge,t),contact=Lerp(a.contact,b.contact,t)
            };
        }

        internal static BrowserMotion.Bud TabBud(BrowserMotion web,double now)
        {
            double ms=Math.Max(0,now-web.start);
            // Keep the incoming tangent for the first few frames of a shortcut reversal.
            var bud=web.bud;
            if(web.closing || web.restoring || web.repeating)
            {
                double carry=22*web.tempo;
                bud=BlendBud(bud,web.priorBud,-carry*(1-Math.Exp(-ms/carry)));
                bud.width=Clamp(bud.width);
                bud.scale=Clamp(bud.scale);
                bud.arm=Math.Max(0,bud.arm);
                bud.tail=Math.Max(0,bud.tail);
                bud.alpha=Clamp(bud.alpha);
                bud.dye=Clamp(bud.dye);
                bud.merge=Clamp(bud.merge);
                bud.contact=Math.Max(0,bud.contact);
            }
            if(web.closing)
            {
                double close=Ease(ms,0,159),run=Ease(ms,92,346);
                double pull=.114*Bump(ms,0,62,162)*bud.scale*web.flex;
                bud.x=bud.x*(1-run)+pull;
                bud.y=bud.y*(1-run)-.69*Math.Sin(Pi*run)*bud.scale-pull;
                bud.arm*=1-close;bud.tail*=1-close;
                bud.width=Lerp(bud.width,.763*bud.scale,close)-.35*bud.scale*Ease(run,.61,1);
                bud.alpha=Lerp(bud.alpha,1,Ease(ms,0,85));
                bud.dye*=1-Ease(run,.60,1);
                bud.merge=bud.merge*(1-close)+.46*Math.Sin(Pi*run);
                bud.contact=bud.contact*(1-close)+bud.scale*Bump(ms,169,269,411)*web.flex;
                bud.left*=1-close;
                return bud;
            }
            if(web.action==WebAction.Close)
            {
                double t=ms/470,x=3.25*(1-Smooth((t-.04)/.76));
                double size=.68*Smooth(t/.2);
                var pair=new BrowserMotion.Bud{x=x,leftX=-x,width=size,left=size,scale=1,
                    alpha=1-Smooth((t-.58)/.24),dye=1};
                return web.repeating?BlendBud(bud,pair,Ease(ms,0,139*web.tempo)):pair;
            }
            double exit=web.TabExit(now);
            if(web.restoring)ms+=100;
            double flight=Smooth(ms/205),tension=4*flight*(1-flight);
            double rest=Smooth((ms-232)/116),lift=Smooth(exit);
            double bloom=Smooth((ms-158)/108)*(1-Smooth(exit/.7));
            double scale=Smooth(ms/95)*(1-Smooth((exit-.31)/.69));
            var plus=new BrowserMotion.Bud {
                x=2.84*flight-.36*rest+.24*lift,y=-2.34*flight-.46*tension+.36*rest-.57*lift,
                arm=scale*(1.02-.16*rest)*bloom,width=scale*(.825-.215*tension-.388*bloom),
                tail=scale*1.12*tension*(1-bloom),scale=scale,dye=1,alpha=1
            };
            if(!web.restoring)return plus;
            double duration=web.bud.merge>0 || web.bud.contact>0?136:191;
            var restored=BlendBud(bud,plus,Ease(ms-100,0,duration*web.tempo));
            restored.alpha=Lerp(bud.alpha,1,Smooth((ms-100)/65));
            return restored;
        }

        bool NewTab(BrowserMotion web,double at,double r,double keep,double lag)
        {
            var b=TabBud(web,at);
            double x=b.x,y=b.y,arm=b.arm*keep*keep,tail=b.tail*keep,width=b.width*keep;
            double reach=Smooth(Norm(x,y)/2.5)*lag;
            x+=motion.springValues.lagX*reach;
            y+=motion.springValues.lagY*reach;
            if(b.left>0)
            {
                double follow=Smooth(Math.Abs(b.leftX)/2.5)*lag;
                WebBead(r*(b.leftX+motion.springValues.lagX*follow),r*motion.springValues.lagY*follow,
                    r*b.left*keep,b.alpha);
            }
            if(web.action==WebAction.Close && !web.closing)
            {
                WebBead(r*x,r*y,r*width,b.alpha);
                return false;
            }
            if(width<=0)return false;
            if(b.contact>0 || b.merge>0)
            {
                double core=p.diameter*.5/r;
                if(web.restoring)b.dye=Lerp(b.dye,1,Smooth((at-web.start)/70)*Smooth((Norm(x,y)-.55)/.8));
                // A caret or a moving trail must keep its own silhouette under the returning bead.
                bool fuse=web.clearance>core && (p.tail>.99 || p.reaction>0 && p.reaction<.06 && p.bar==0 && p.typing==0) &&
                    Norm(motion.trail[2].x-motion.point.x,motion.trail[2].y-motion.point.y)<.2;
                BeginShape(r);
                if(fuse)Dot(0,0,core*(1+.083*b.contact*keep),.12*b.contact*keep);
                double edge=.41*width;
                Bar(x-arm,y,x+arm,y,width,b.dye,b.merge*keep,edge);
                if(arm>0)Bar(x,y-arm,x,y+arm,width,b.dye,0,edge);
                if(tail>0)Bar(x,y,x-.86*tail,y+.53*tail,width,b.dye,0,edge);
                FillShape();
                return fuse;
            }
            // The neck and both arms share one outline throughout the split.
            x*=r;y*=r;arm*=r;tail*=r;width*=r;
            double e=arm+width;
            path[0].Set(x-arm,y,x+arm,y);
            path[1].Set(x,y-arm,x,y+arm);
            path[2].Set(x,y,x-.86*tail,y+.53*tail);
            double rim=web.restoring?.41+.03*(1-Smooth((at-web.start)/104)):.41;
            Stroke(Bounds(x-e-tail,y-e,x+e,y+e+tail),tail>0?3:2,
                width,accent,Math.Min(settings.edge,rim*width),b.alpha);
            return false;
        }

        // Sample one continuous path. The trailing end catches up naturally at each turn.
        internal static void TabPoint(WebAction action,double t,out double x,out double y,double flex=1)
        {
            double wind=Smooth(t/.17),land=Smooth((t-.62)/.24);
            double k=Smooth((t-.12)/.56);
            x=(action==WebAction.Next?1:-1)*(-2.55+5.17*k+flex*(.42*(k-wind)+.62*(k-land)));
            y=-.16*k-2.64*Math.Sin(Pi*k)+flex*(.18*(wind-k)+.34*(k-land));
        }
        internal static double TabLife(BrowserMotion web,double ms,bool tail=false)
        {
            if(web.reversing)return Lerp(tail?web.turnTail:web.turnLife,1,Ease(ms,0,85))*(1-Ease(ms,260,399));
            double t=ms/BrowserMotion.FlightMs;
            return tail?1:Smooth(t/.165)*(1-Smooth((t-.735)/.265));
        }
        void TabFlight(BrowserMotion web,double ms,double r,double keep)
        {
            double x,y;
            TabPoint(web.departure,web.Phase(ms)/BrowserMotion.FlightMs,out x,out y,web.flex);
            double headX=x,headY=y,minX=x,minY=y,maxX=x,maxY=y;
            int count=r*unit<=6*samples?4:12;
            double tail=BrowserMotion.TrailMs*TabLife(web,ms,true)*keep*Clamp(settings.stretch/50);
            for(int i=1;i<=count;i++)
            {
                double a,b;
                TabPoint(web.departure,web.Phase(ms-tail*i/count)/BrowserMotion.FlightMs,out a,out b,web.flex);
                path[i-1].Set(r*x,r*y,r*a,r*b);
                minX=Math.Min(minX,a);minY=Math.Min(minY,b);
                maxX=Math.Max(maxX,a);maxY=Math.Max(maxY,b);
                x=a;y=b;
            }
            double stretch=Norm(x-headX,y-headY);
            double size=r*(.94-.29*Smooth(stretch/1.82))*TabLife(web,ms)*keep;
            Stroke(Bounds(minX*r-size,minY*r-size,maxX*r+size,maxY*r+size),count,
                size,accent,Math.Min(settings.edge,.41*size),1);
        }
        internal static void LoadArc(double ms,double duration,out double mid,out double sweep,out double orbit,out double width,
            BrowserMotion web=null)
        {
            double spin=Math.Min(ms,duration)*BrowserMotion.LoadRate+(web==null?0:web.loadPhase);
            double end=Clamp((ms-duration)/BrowserMotion.LoadExit);
            // Let the tail catch the moving tip before bringing the bead into the dot.
            double span=Pi*(.43-.21*Math.Cos(spin));
            double glide=BrowserMotion.Glide(spin,end)+(web==null?0:web.loadTurn);
            if(web!=null && ms<180)end=Math.Max(end,web.rejoin*(1-Smooth(ms/180)));
            sweep=span*(1-Smooth(end/.69));
            mid=spin-Pi/2+glide+span-sweep;
            orbit=2.12*(1-Smooth((end-.58)/.42));
            width=.38+.14*Smooth((end-.38)/.31);
        }
        bool BrowserAccent(BrowserMotion web,double r)
        {
            // Keep the ring behind the beads even when a shortcut reclaims a shrinking ring.
            var ring=BrowserMotion.IsZoom(web.action)?web:web.fadingZoom;
            if(ring!=null)
            {
                double orbit=r*ring.ZoomRadius(now),width=.32*r*Smooth(ring.ZoomInk(now))*Smooth(orbit/r);
                double e=orbit+width;
                Stroke(Bounds(-e,-e,e,e),0,width,accent,Math.Min(settings.edge,.44*width),1,orbit);
            }
            double lag=.22*Clamp(settings.stretch/50);
            bool fused=false;
            if(web.leaving!=null)for(int i=web.leaving.Length-1;i>=0;i--)
            {
                var old=web.leaving[i];
                if(now-old.leaveAt>=BrowserMotion.LeaveMs || !BrowserInput.Enabled(old.action,settings))continue;
                fused|=WebStroke(old,old.LeaveClock(now),r,old.Remaining(now),lag);
            }
            return web.action!=WebAction.None && ring!=web && WebStroke(web,now,r,1,lag) || fused;
        }
        bool WebStroke(BrowserMotion web,double at,double r,double keep,double lag)
        {
            double ms=Math.Max(0,at-web.start);
            if(web.action==WebAction.Load)
            {
                double mid,sweep,orbit,width;
                LoadArc(ms,web.finish-web.start,out mid,out sweep,out orbit,out width,web);
                mid+=sweep*(1-keep*keep);sweep*=keep*keep;
                orbit*=Smooth(keep/.56);width*=keep;
                double e=r*(orbit+width),edge=Math.Min(settings.edge,.15*r*keep);
                if(sweep==0)Capsule(r*orbit*Math.Cos(mid),r*orbit*Math.Sin(mid),0,r*width,accent,edge);
                else Stroke(Bounds(-e,-e,e,e),0,r*width,accent,edge,web.rejoin>0?1:Smooth(ms/120),r*orbit,mid,sweep);
            }
            else if(web.action==WebAction.Open || web.action==WebAction.Close)return NewTab(web,at,r,keep,lag);
            else
            {
                var anchor=tr;
                tr.Translate(lag*r*motion.springValues.lagX,lag*r*motion.springValues.lagY);
                TabFlight(web,ms,r,keep);
                tr=anchor;
            }
            return false;
        }
    }
}
