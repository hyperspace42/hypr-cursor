using System;

namespace Hypr
{
    // Keep the normal springs running so an unrelated input can take over immediately.
    internal struct Handoff
    {
        internal string path;
        internal double ms, phase, amount, x, y, settle;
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
                if (!shortcut && b.goal.typing > 0 && p.typing >= .8 && p.reaction < .05 &&
                    (kind == "dot" || kind == "link" || kind == "text" || kind == "paste"))
                {
                    path = kind == "link" ? "dot" : kind;
                    pasting = kind == "paste";
                    end = pasting ? 791 : kind == "text" ? 495 : 432;
                    amount = Math.Min(1, p.typing);
                }
                else if (wheel && b.nextEffect == "pan" && b.effect == "pan" && p.reaction >= .75)
                {
                    path = "pan";
                    end = 553;
                    amount = Math.Min(1, p.reaction);
                    x = sx; y = sy;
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
                bool redirect = shortcut || !keep || path == "paste" && ms > 451 && toDot != (kind == "dot");
                if (!pan && field && !b.replay && b.typing == s.typingChoice && (settle > 0 || redirect))
                {
                    settle = Math.Min(1, settle + dt / .096);
                    ms = Math.Min(end, ms + dt * 1000 / rate * (1 - settle));
                    p.typing = b.velocity.typing = p.tail = b.velocity.tail = 0;
                    if (settle >= 1) path = null;
                    return kind;
                }
                if (settle > 0) reverse = false;
                // Once the beads have settled, a new keystroke uses the current entry speed.
                if(reverse && path=="dot" && ms>=355)p.typing=b.velocity.typing=0;
                if (!keep && !reverse || b.replay || !pan && (b.typing != s.typingChoice || reverse && ms >= 355))
                {
                    path = null;
                    pasting = false;
                    return kind;
                }
                if (pan && wheel)
                {
                    double k = 1 - Math.Exp(-dt / .038);
                    x += (sx - x) * k; y += (sy - y) * k;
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
