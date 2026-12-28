using System;

namespace Hypr
{
    // One accent at a time, independent of the pointer shape underneath it.
    internal sealed class BrowserMotion
    {
        internal const double LoadExit=360;
        internal WebAction action;
        internal double start,finish;
        double reopen;
        double zoomAt,zoomFrom;
        bool busy;

        internal void Reset() { action=WebAction.None; busy=false; }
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

        internal bool Step(Input f,Settings s,double now,bool loading,bool blocked)
        {
            if(!f.browser || !s.context || !s.enabled || s.reduced || blocked || f.panCursor ||
                f.escape || f.wheel!=0 || f.editing || f.shortcut!=null)
            {
                Reset(); return false;
            }
            if(f.taps!=0 || !BrowserInput.Enabled(action,s))action=WebAction.None;
            var next=f.web;
            if(loading && !busy && next==WebAction.None && action==WebAction.None)next=WebAction.Load;
            if(next==WebAction.Load && action!=WebAction.None && action!=WebAction.Load)next=WebAction.None;
            // F5 and the browser's reload notification can describe the same navigation.
            if(next==WebAction.Load && action==WebAction.Load && now<finish)
            {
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
                reopen=0;
                action=next; start=now;
                finish=now+(action==WebAction.Open?580:action==WebAction.Close?470:action==WebAction.Load?850:540);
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
        void NewTab(double ms,double exit,double r)
        {
            double flight=Smooth(ms/205),tension=4*flight*(1-flight);
            double rest=Smooth((ms-232)/116),lift=Smooth(exit);
            double bloom=Smooth((ms-158)/108)*(1-Smooth(exit/.7));
            double scale=r*Smooth(ms/95)*(1-Smooth((exit-.31)/.69));
            double x=r*(2.84*flight-.36*rest+.24*lift);
            double y=r*(-2.34*flight-.46*tension+.36*rest-.57*lift);
            double arm=scale*(1.02-.16*rest)*bloom;
            double width=scale*(.825-.215*tension-.388*bloom);
            double tail=scale*1.12*tension*(1-bloom),e=arm+width;
            // The neck and both arms share one outline throughout the split.
            path[0].Set(x-arm,y,x+arm,y);
            path[1].Set(x,y-arm,x,y+arm);
            path[2].Set(x,y,x-.86*tail,y+.53*tail);
            Stroke(Bounds(x-e-tail,y-e,x+e,y+e+tail),tail>0?3:2,
                width,accent,Math.Min(settings.edge,.41*width),1);
        }
        // Sample one continuous path. The trailing end catches up naturally at each turn.
        internal static void TabPoint(WebAction action,double t,out double x,out double y)
        {
            double wind=Smooth(t/.17),land=Smooth((t-.62)/.24);
            double k=Smooth((t-.12)/.56);
            x=(action==WebAction.Next?1:-1)*(-2.55-.42*wind+6.21*k-.62*land);
            y=.18*wind-2.64*Math.Sin(Pi*k)-.34*land;
        }
        void TabFlight(WebAction action,double t,double r)
        {
            double x,y;
            TabPoint(action,t,out x,out y);
            double headX=x,headY=y,minX=x,minY=y,maxX=x,maxY=y;
            const int count=4;
            for(int i=1;i<=count;i++)
            {
                double a,b;
                TabPoint(action,t-.112*i/count,out a,out b);
                path[i-1].Set(r*x,r*y,r*a,r*b);
                minX=Math.Min(minX,a);minY=Math.Min(minY,b);
                maxX=Math.Max(maxX,a);maxY=Math.Max(maxY,b);
                x=a;y=b;
            }
            double stretch=Norm(x-headX,y-headY);
            double size=r*(.94-.29*Smooth(stretch/1.82))*Smooth(t/.165)*(1-Smooth((t-.735)/.265));
            Stroke(Bounds(minX*r-size,minY*r-size,maxX*r+size,maxY*r+size),count,
                size,accent,Math.Min(settings.edge,.41*size),1);
        }
        internal static void LoadArc(double ms,double duration,out double mid,out double sweep,out double orbit,out double width)
        {
            double speed=2*Pi/850,spin=Math.Min(ms,duration)*speed;
            double end=Clamp((ms-duration)/BrowserMotion.LoadExit);
            // Keep the leading tip's velocity while the tail catches it, then tuck the bead into the dot.
            double span=Pi*(.43-.21*Math.Cos(spin));
            double glide=speed*BrowserMotion.LoadExit*(1+.21*Pi*Math.Sin(spin))*end*(1-.5*end);
            sweep=span*(1-Smooth(end/.69));
            mid=spin-Pi/2+glide+span-sweep;
            orbit=2.12*(1-Smooth((end-.58)/.42));
            width=.38+.14*Smooth((end-.38)/.31);
        }
        void BrowserAccent(BrowserMotion web,double r)
        {
            double ms=Math.Max(0,now-web.start);
            if(web.action==WebAction.Load)
            {
                double mid,sweep,orbit,width;
                LoadArc(ms,web.finish-web.start,out mid,out sweep,out orbit,out width);
                double e=r*(orbit+width),edge=Math.Min(settings.edge,.15*r);
                if(sweep==0)Capsule(r*orbit*Math.Cos(mid),r*orbit*Math.Sin(mid),0,r*width,accent,edge);
                else Stroke(Bounds(-e,-e,e,e),0,r*width,accent,edge,Smooth(ms/120),r*orbit,mid,sweep);
            }
            else if(BrowserMotion.IsZoom(web.action))
            {
                double orbit=r*web.ZoomRadius(now),width=.32*r*Smooth(ms/65)*Smooth(orbit/r);
                double e=orbit+width;
                Stroke(Bounds(-e,-e,e,e),0,width,accent,Math.Min(settings.edge,.44*width),1,orbit);
            }
            else if(web.action==WebAction.Open)NewTab(ms,web.TabExit(now),r);
            else if(web.action==WebAction.Close)
            {
                double p=ms/470,x=3.25*r*(1-Smooth((p-.04)/.76));
                double size=.68*r*Smooth(p/.2),alpha=1-Smooth((p-.58)/.24);
                WebBead(-x,0,size,alpha);
                WebBead(x,0,size,alpha);
            }
            else TabFlight(web.action,ms/(web.finish-web.start),r);
        }
    }
}
