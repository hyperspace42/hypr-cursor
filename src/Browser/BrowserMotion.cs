using System;

namespace Hypr
{
    // One accent at a time, independent of the pointer shape underneath it.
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
        double reopen;
        double zoomAt,zoomFrom;
        bool busy;
        internal bool closing, reversing;
        internal double openMs, openExit, turnLife, turnTail;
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

        internal void Reset() { action=WebAction.None; busy=closing=reversing=false; }
        internal static bool IsZoom(WebAction value)
        {
            return value==WebAction.ZoomIn || value==WebAction.ZoomOut || value==WebAction.ZoomReset;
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
            return from+(target-from)*(1-k)*(1+k-1.2*k*k);
        }

        internal double TabExit(double now)
        {
            double left=finish-now;
            return Math.Max(0,Math.Max(1-left/220,reopen*(left-220)/140));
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

        void StartTab(WebAction next,double now)
        {
            closing=action==WebAction.Open && next==WebAction.Close && now<finish;
            if(closing){openMs=now-start;openExit=TabExit(now);}
            bool turn=now<finish && (action==WebAction.Next && next==WebAction.Previous ||
                action==WebAction.Previous && next==WebAction.Next);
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
            if(!f.browser || !s.context || !s.enabled || s.reduced || blocked || f.panCursor ||
                f.escape || f.wheel!=0 || f.editing || f.shortcut!=null)
            {
                Reset(); return false;
            }
            if(f.taps!=0 || !BrowserInput.Enabled(action,s))action=WebAction.None;
            var next=f.web;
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
                // Resume at the radius on screen even when the previous ring is shrinking.
                if(!IsZoom(action) || now>=finish+Motion.ZoomRise)
                {
                    zoomAt=start=now;
                    zoomFrom=next==WebAction.ZoomReset?3.35:0;
                }
                else if(now>finish || next!=action)
                {
                    zoomFrom=ZoomRadius(now);zoomAt=now;
                }
                action=next; finish=now+Motion.ZoomHold;
            }
            else if(next==WebAction.Open && next==action && now<finish)
            {
                // Reopen the same bud from its current size, even halfway through release.
                reopen=TabExit(now);
                finish=Math.Max(finish,now+360);
            }
            else if(next!=WebAction.Complete && BrowserInput.Enabled(next,s))
            {
                StartTab(next,now);
                reopen=0;
                if(next==WebAction.Load)loadPhase=loadTurn=rejoin=0;
                action=next; start=now;
                finish=now+(closing?411:reversing?399:action==WebAction.Open?580:action==WebAction.Close?470:
                    action==WebAction.Load?850:FlightMs);
            }
            if(loading && action==WebAction.Load && (busy || now<finish))finish=Math.Max(start+190,now+50);
            busy=loading;
            if(now>=finish+(action==WebAction.Load?LoadExit:IsZoom(action) && action!=WebAction.ZoomReset?Motion.ZoomRise:0))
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
        bool NewTab(BrowserMotion web,double ms,double r)
        {
            double elapsed=ms,exit=web.closing?web.openExit:web.TabExit(now);
            if(web.closing)ms=web.openMs;
            double flight=Smooth(ms/205),tension=4*flight*(1-flight);
            double rest=Smooth((ms-232)/116),lift=Smooth(exit);
            double bloom=Smooth((ms-158)/108)*(1-Smooth(exit/.7));
            double scale=Smooth(ms/95)*(1-Smooth((exit-.31)/.69));
            double x=2.84*flight-.36*rest+.24*lift;
            double y=-2.34*flight-.46*tension+.36*rest-.57*lift;
            double arm=scale*(1.02-.16*rest)*bloom;
            double width=scale*(.825-.215*tension-.388*bloom);
            double tail=scale*1.12*tension*(1-bloom);
            if(web.closing)
            {
                if(scale<=0)return false;
                // Keep the original overlap when the bud hasn't yet separated from the dot.
                double core=p.diameter*.5/r;
                bool detached=Norm(x,y)-Math.Max(arm,tail*1.02)-width>core;
                double close=Ease(elapsed,0,159),run=Ease(elapsed,92,346);
                double pull=.114*Bump(elapsed,0,62,162)*scale;
                x=x*(1-run)+pull;
                y=y*(1-run)-.69*Math.Sin(Pi*run)*scale-pull;
                arm*=1-close;tail*=1-close;
                width=Lerp(width,.763*scale,close)-.35*scale*Ease(run,.61,1);
                double dye=1-Ease(run,.60,1);
                // A caret or a moving trail must keep its own silhouette under the returning bead.
                bool fuse=detached && p.tail>.99 &&
                    Norm(motion.trail[2].x-motion.point.x,motion.trail[2].y-motion.point.y)<.2;
                double contact=scale*Bump(elapsed,169,269,411);
                BeginShape(r);
                if(fuse)Dot(0,0,core*(1+.083*contact),.12*contact);
                double edge=.41*width;
                Bar(x-arm,y,x+arm,y,width,dye,.46*Math.Sin(Pi*run),edge);
                if(arm>0)Bar(x,y-arm,x,y+arm,width,dye,0,edge);
                if(tail>0)Bar(x,y,x-.86*tail,y+.53*tail,width,dye,0,edge);
                FillShape();
                return fuse;
            }
            // The neck and both arms share one outline throughout the split.
            x*=r;y*=r;arm*=r;tail*=r;width*=r;
            double e=arm+width;
            path[0].Set(x-arm,y,x+arm,y);
            path[1].Set(x,y-arm,x,y+arm);
            path[2].Set(x,y,x-.86*tail,y+.53*tail);
            Stroke(Bounds(x-e-tail,y-e,x+e,y+e+tail),tail>0?3:2,
                width,accent,Math.Min(settings.edge,.41*width),1);
            return false;
        }
        // Sample one continuous path. The trailing end catches up naturally at each turn.
        internal static void TabPoint(WebAction action,double t,out double x,out double y)
        {
            double wind=Smooth(t/.17),land=Smooth((t-.62)/.24);
            double k=Smooth((t-.12)/.56);
            x=(action==WebAction.Next?1:-1)*(-2.55-.42*wind+6.21*k-.62*land);
            y=.18*wind-2.64*Math.Sin(Pi*k)-.34*land;
        }
        internal static double TabLife(BrowserMotion web,double ms,bool tail=false)
        {
            if(web.reversing)return Lerp(tail?web.turnTail:web.turnLife,1,Ease(ms,0,85))*(1-Ease(ms,260,399));
            double t=ms/BrowserMotion.FlightMs;
            return tail?1:Smooth(t/.165)*(1-Smooth((t-.735)/.265));
        }
        void TabFlight(BrowserMotion web,double ms,double r)
        {
            double x,y;
            TabPoint(web.departure,web.Phase(ms)/BrowserMotion.FlightMs,out x,out y);
            double headX=x,headY=y,minX=x,minY=y,maxX=x,maxY=y;
            int count=web.reversing?12:4;
            double tail=BrowserMotion.TrailMs*TabLife(web,ms,true);
            for(int i=1;i<=count;i++)
            {
                double a,b;
                TabPoint(web.departure,web.Phase(ms-tail*i/count)/BrowserMotion.FlightMs,out a,out b);
                path[i-1].Set(r*x,r*y,r*a,r*b);
                minX=Math.Min(minX,a);minY=Math.Min(minY,b);
                maxX=Math.Max(maxX,a);maxY=Math.Max(maxY,b);
                x=a;y=b;
            }
            double stretch=Norm(x-headX,y-headY);
            double size=r*(.94-.29*Smooth(stretch/1.82))*TabLife(web,ms);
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
            double ms=Math.Max(0,now-web.start);
            if(web.action==WebAction.Load)
            {
                double mid,sweep,orbit,width;
                LoadArc(ms,web.finish-web.start,out mid,out sweep,out orbit,out width,web);
                double e=r*(orbit+width),edge=Math.Min(settings.edge,.15*r);
                if(sweep==0)Capsule(r*orbit*Math.Cos(mid),r*orbit*Math.Sin(mid),0,r*width,accent,edge);
                else Stroke(Bounds(-e,-e,e,e),0,r*width,accent,edge,web.rejoin>0?1:Smooth(ms/120),r*orbit,mid,sweep);
            }
            else if(BrowserMotion.IsZoom(web.action))
            {
                double orbit=r*web.ZoomRadius(now),width=.32*r*Smooth(ms/65)*Smooth(orbit/r);
                double e=orbit+width;
                Stroke(Bounds(-e,-e,e,e),0,width,accent,Math.Min(settings.edge,.44*width),1,orbit);
            }
            else if(web.action==WebAction.Open || web.action==WebAction.Close && web.closing)return NewTab(web,ms,r);
            else if(web.action==WebAction.Close)
            {
                double p=ms/470,x=3.25*r*(1-Smooth((p-.04)/.76));
                double size=.68*r*Smooth(p/.2),alpha=1-Smooth((p-.58)/.24);
                WebBead(-x,0,size,alpha);
                WebBead(x,0,size,alpha);
            }
            else TabFlight(web,ms,r);
            return false;
        }
    }
}
