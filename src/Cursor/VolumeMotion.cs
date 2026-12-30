using System;

namespace Hypr
{
    internal struct VolumeChange
    {
        internal bool changed,muted,held;
        internal double level;
    }

    internal struct VolumeMotion
    {
        internal bool active;
        bool folding;
        internal bool presenting { get { return active && !folding; } }
        internal double inner,outer,level,mute;
        double born,last,innerRate,outerRate,levelRate,muteRate;
        VolumeChange target;

        internal bool Step(Input f,Settings s,double now,double dt,string kind,bool blocked)
        {
            if(!active && !f.volume.changed)return false;
            bool redraw=active;
            if(!s.enabled || !s.context || !s.volumeOn || s.reduced)
            {
                this=new VolumeMotion();
                return redraw;
            }
            // A held key can precede the first repeated Core Audio notification by over a second.
            if(active && !folding && f.volume.held)last=now;
            if(now-last>=980)this=new VolumeMotion();
            if(blocked || f.taps!=0 || f.middle || f.wheel!=0 || f.cancelTyping || f.editing || f.chars>0 ||
                f.shortcut!=null || kind!="dot" && kind!="link" && kind!="text")
                folding=active;
            else if(f.volume.changed)
            {
                if(!active)
                {
                    born=now;
                    level=f.volume.level;
                    mute=f.volume.muted?1:0;
                }
                else if(folding)
                {
                    // A reversal must not carry the tips through the dot.
                    innerRate=Math.Max(innerRate,-14*inner);
                    outerRate=Math.Max(outerRate,-14*outer);
                }
                target=f.volume; last=now; active=true; folding=false;
            }
            if(!active)return redraw;
            // Fold under the incoming gesture. Only a fresh notch may reopen the crests.
            if(folding)
            {
                new Motion.Spring(dt,20,.69).Step(ref outer,ref outerRate,0);
                new Motion.Spring(dt,17.5,.69).Step(ref inner,ref innerRate,0);
                // Once both crests have merged under the dot, it owns the whole silhouette.
                if(inner<.20 && outer<.12)this=new VolumeMotion();
                return true;
            }
            // A second notch changes the existing waves' reach, even halfway through release.
            var response=new Motion.Spring(dt,32,.8);
            response.Step(ref level,ref levelRate,target.level);
            response.Step(ref mute,ref muteRate,target.muted?1:0);
            var spring=new Motion.Spring(dt,31,1-.56*Math.Sqrt(s.spring*.01));
            spring.Step(ref inner,ref innerRate,now-last<780?1:0);
            spring.Step(ref outer,ref outerRate,now-born>=44 && now-last<736?1:0);
            // A notch just before the spring crosses zero must leave a valid radius.
            if(inner<0)inner=innerRate=0;
            if(outer<0)outer=outerRate=0;
            return true;
        }
    }

    internal sealed unsafe partial class Renderer
    {
        void VolumeAccent(VolumeMotion v,double r)
        {
            double level=Clamp(v.level),mute=Clamp(v.mute);
            // Both crests share a moving root. The delayed one never overtakes the first.
            double from=r*1.87*v.inner,to=from+r*1.04*Math.Sqrt(v.outer);
            if(mute>=.99)
            {
                double h=r*.37*Math.Sqrt(v.inner);
                path[0].Set(from,0,to,0);
                Stroke(Bounds(from-h,-h,to+h,h),1,h,accent,Math.Min(settings.edge,.37*h),Smooth(v.inner/.62));
                return;
            }
            for(int i=1;i>=0;i--)
            {
                double amount=i==0?v.inner:v.outer;
                if(amount<.01)continue;
                double orbit=i==0?from:to;
                double span=(.34+.53*level)*(i==0?1:.88)*Clamp(amount)*(1-mute);
                double width=r*(i==0?.39*Math.Sqrt(amount):.35*amount);
                double edge=Math.Min(settings.edge,.37*width);
                double alpha=Smooth(amount/.62);
                double e=orbit+width;
                Stroke(Bounds(-e,-e,e,e),0,width,accent,edge,alpha,orbit,0,span);
            }
            if(mute<=0 || v.outer<=0)return;
            // Join the two contracting crests into a single quiet dash.
            double bar=r*.37*mute*Math.Sqrt(v.outer);
            if(to<=from)return;
            path[0].Set(from,0,to,0);
            Stroke(Bounds(from-bar,-bar,to+bar,bar),1,bar,accent,Math.Min(settings.edge,.37*bar),mute);
        }
    }
}
