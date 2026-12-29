using System;

namespace Hypr
{
    // Keep the normal springs running so an unrelated input can take over immediately.
    internal struct Handoff
    {
        internal string path;
        internal double ms, phase, amount, x, y, settle;
        internal bool toDot;
        double rate, end;
        bool pasting;

        internal string Update(Body b, Settings s, string kind, double sx, double sy, double now, double dt)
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
                if (b.goal.typing > 0 && p.typing >= .8 && p.reaction < .05 &&
                    (kind == "dot" || kind == "text" || kind == "paste"))
                {
                    path = kind;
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
                ms = settle = 0;
                phase = now;
                toDot = false;
                rate = Math.Max(.55, Math.Min(1.6, s.duration / 560));
            }
            else
            {
                bool pan = path == "pan";
                bool reverse = pan ? kind == "pan" : kind == "typing" && path != "paste";
                bool keep = pan ? wheel : path == kind ||
                    path == "paste" && (kind == "text" || kind == "dot");
                // Carry the current contour into the live spring pose when the pointer leaves a field.
                bool field = kind == "dot" || kind == "text" || kind == "link";
                bool redirect = !keep || path == "paste" && ms > 451 && toDot != (kind == "dot");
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
                ms += dt * (reverse ? -1600 : 1000) / rate;
                if (reverse)
                {
                    double k = Math.Max(0, Math.Min(1, ms / 155));
                    phase = now + (phase - now) * k;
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
                        p.diameter = caret ? 5 * Math.Sqrt(s.size / 6) : s.size;
                        p.bar = caret ? 6.8 * Math.Sqrt(s.size / 6) : 0;
                        b.velocity.bar = b.velocity.typing = b.velocity.diameter = 0;
                    }
                    path = null;
                }
            }
            return pasting ? "text" : kind;
        }
    }
}
