using System;

namespace Hypr
{
    // Keep the normal springs running so an unrelated input can take over immediately.
    internal struct Handoff
    {
        internal string path;
        internal double ms, phase, amount, bearing, origin, power, bias, settle;
        internal bool toDot;
        double rate, end, resumeAt, resumePhase;
        bool pasting;

        internal double TypingClock
        {
            get
            {
                double lag=path=="text"?113:95;
                return phase+lag*(1-Math.Exp(-ms/lag));
            }
        }

        internal string Update(Body b, Settings s, string kind, double sx, double sy, double now, double dt,bool shortcut)
        {
            if (s.reduced || !s.enabled || !s.context)
            {
                this = new Handoff();
                return kind;
            }
            if (kind != "paste") pasting = false;
            Pose p = b.value;
            bool wheel = kind == "scrollX" || kind == "scrollY";
            if (path == null)
            {
                if(b.goal.typing>0 && p.typing>=.8 && p.bar>0 && p.reaction<=0 && Motion.Clipboard(kind))
                {
                    // Finish the last part of the turn before lifting or pairing the outer beads.
                    double stem=6.8*Math.Sqrt(s.size/6), finish=Math.Min(p.bar/stem,dt/.21);
                    p.bar-=stem*finish;
                    p.typing=Math.Min(1,p.typing+finish);
                    if(p.bar>.1)return "typing";
                    p.bar=b.velocity.bar=0;
                }
                // While the line is still turning into beads, reverse its own spring.
                if (!shortcut && b.goal.typing > 0 && p.typing >= .8 && p.bar<=.1 && p.reaction < .05 &&
                    (kind == "dot" || kind == "link" || kind == "text" || kind == "paste"))
                {
                    // Finish banking the wheel tips into beads before the separate typing path takes over.
                    if(Math.Abs(p.scrollX)+Math.Abs(p.scrollY)>.022)return "typing";
                    path = kind == "link" ? "dot" : kind;
                    pasting = kind == "paste";
                    if(pasting)b.replay=false;
                    end = pasting ? 791 : kind == "text" ? 495 : 432;
                    amount = Math.Min(1, p.typing);
                }
                else if (wheel && b.nextEffect == "pan" && b.effect == "pan" && p.reaction >= .75)
                {
                    path = "pan";
                    end = 553;
                    amount = Math.Min(1, p.reaction);
                    bearing = Math.Atan2(-sx,sy);
                    origin = Math.Floor(bearing/(Math.PI*.5)+.5)*Math.PI*.5;
                    power = Math.Sqrt(sx*sx+sy*sy);
                    bias = 1;
                }
                else return pasting ? "text" : kind;
                ms = settle = resumeAt = 0;
                phase = now;
                toDot = false;
                rate = Math.Max(.55, Math.Min(1.6, s.duration / 560));
            }
            else
            {
                bool pan = path == "pan";
                bool reverse = pan ? kind == "pan" : kind == "typing" && path != "paste";
                bool keep = pan ? wheel : path == kind || path == "dot" && kind == "link" ||
                    path == "paste" && (kind == "text" || kind == "dot");
                // Carry the current contour into the live spring pose when the pointer leaves a field.
                bool field = kind == "dot" || kind == "text" || kind == "link";
                bool bridge = !field && !keep && !reverse || Motion.Clipboard(kind) && !pasting ||
                    kind=="typing" && (path=="paste" || settle>0);
                // The previous command name can outlive its reaction through another typing cycle.
                if (!pan && bridge && b.replay && p.reaction==0) { b.effect=""; b.replay=false; }
                bool redirect = shortcut || !keep || path == "paste" && ms > 451 && toDot != (kind == "dot");
                if (pan && (settle>0 || !keep && !reverse))
                {
                    // The four pan marks own the visible pose. Do not expose the hidden wheel on cancellation.
                    if(settle==0)
                    {
                        b.fold=p.blend=b.velocity.blend=p.reaction=b.velocity.reaction=0;
                        p.scrollX=p.scrollY=b.velocity.scrollX=b.velocity.scrollY=0;
                    }
                    settle=Math.Min(1,settle+dt/.088);
                    ms=Math.Min(end,ms+dt*1000/rate*(1-settle));
                    if(settle==1)path=null;
                    return field || path==null ? kind : "dot";
                }
                if (!pan && !b.replay && b.typing == s.typingChoice && (bridge || field && (settle > 0 || redirect)))
                {
                    settle = Math.Min(1, settle + dt / (bridge ? .076 : .096));
                    ms = Math.Min(end, ms + dt * 1000 / rate * (1 - settle));
                    // Press deformation follows the visible handoff instead of restarting at full strength.
                    p.typing = Math.Min(p.typing,1-settle);
                    b.velocity.typing = p.tail = b.velocity.tail = 0;
                    // Finish on the visible stem or dot before the next command can split it.
                    if (bridge && settle<1) return path=="dot" || toDot ? "dot" : "text";
                    if (settle >= 1) path = null;
                    return kind;
                }
                if (settle > 0) reverse = false;
                // Once the beads have settled, a new keystroke uses the current entry speed.
                if(reverse && !pan && ms>=355)
                {
                    p.typing=b.velocity.typing=0;
                    if(path=="text")
                    {
                        double impulse=s.size*Renderer.CaretImpulse(ms);
                        p.bar=b.goal.bar+.064*impulse;
                        p.diameter=b.goal.diameter-.025*impulse;
                        b.velocity.bar=b.velocity.diameter=0;
                    }
                }
                if (!keep && !reverse || b.replay || !pan && (b.typing != s.typingChoice || reverse && ms >= 355))
                {
                    path = null;
                    pasting = false;
                    return kind;
                }
                if (pan && wheel)
                {
                    double k = 1 - Math.Exp(-dt / .038);
                    // Keep each pan mark on its original spoke when the direction crosses a diagonal.
                    double delta = Math.Atan2(-sx,sy)-bearing;
                    double sign = Math.Cos(delta)<-1e-6 ? -1 : 1;
                    double angle = bearing, reach = power, color = bias;
                    bearing += k*Math.Atan2(sign*Math.Sin(delta),sign*Math.Cos(delta));
                    power += (Math.Sqrt(sx*sx+sy*sy)-power)*k;
                    bias += (sign-bias)*(1-Math.Exp(-dt/.058));
                    if(ms+dt*1000/rate>=end && dt>0)
                    {
                        // Hand the moving wheel its visible pose and velocity, including an unfinished dye reversal.
                        p.scrollX=-sign*Math.Sin(angle)*reach; p.scrollY=sign*Math.Cos(angle)*reach;
                        p.reverse=.5*(1-sign*color);
                        b.velocity.scrollX=(-sign*Math.Sin(bearing)*power-p.scrollX)/dt;
                        b.velocity.scrollY=(sign*Math.Cos(bearing)*power-p.scrollY)/dt;
                        b.velocity.reverse=.5*sign*(color-bias)/dt;
                    }
                }
                if (path == "paste") toDot = kind == "dot";
                // Resume the running beat from its visible phase, independent of frame rate.
                if (!reverse) resumeAt=0;
                else if (!pan && resumeAt==0){resumeAt=ms;resumePhase=TypingClock;}
                ms += dt * (reverse ? -1600 : 1000) / rate;
                if (reverse && resumeAt>0)
                {
                    double k = Math.Max(0,ms/resumeAt);
                    phase += now + (resumePhase-now)*k*k*(3-2*k) - TypingClock;
                }
                if (ms <= 0 || ms >= end)
                {
                    if (pan && reverse)
                    {
                        p.scrollX = p.scrollY = b.velocity.scrollX = b.velocity.scrollY = 0;
                        b.effect = "pan";
                        b.fold = b.velocity.reaction = p.blend = b.velocity.blend = 0;
                        p.reaction = 1;
                    }
                    else if (!pan)
                    {
                        p.typing = reverse ? 1 : 0;
                        bool caret = !reverse && (kind == "text" || pasting);
                        // A link boundary can cross the pointer on the very last frame.
                        if (path != "dot" || reverse)
                        {
                            p.diameter = caret ? 5 * Math.Sqrt(s.size / 6) : s.size;
                            b.velocity.diameter = 0;
                        }
                        p.bar = caret ? 6.8 * Math.Sqrt(s.size / 6) : 0;
                        b.velocity.bar = b.velocity.typing = 0;
                    }
                    path = null;
                }
            }
            return pasting ? "text" : kind;
        }
    }
}
