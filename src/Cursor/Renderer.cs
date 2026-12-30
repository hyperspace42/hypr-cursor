using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Hypr
{
    // The DIB belongs to the layered window. All coordinates up to Tile are in DIP.
    internal sealed unsafe partial class Renderer
    {
        const double Pi = Math.PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Clamp(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Clamp(double x, double lo, double hi) { return x < lo ? lo : x > hi ? hi : x; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Smooth(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Norm(double x, double y) { return Math.Sqrt(x * x + y * y); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Join(double a, double b, double k)
        {
            double overlap = k - Math.Abs(a - b), min = Math.Min(a, b);
            return overlap <= 0 ? min : min - .25 * overlap * overlap / k;
        }

        struct Rgb
        {
            public int r, g, b;
            public double accentShare;
            public int luma { get { return 299*r+587*g+114*b; } }
            string hex;

            public Rgb(int r, int g, int b)
            {
                this.r = r; this.g = g; this.b = b;
                hex = null; accentShare = 0;
            }

            public void Set(string value)
            {
                if (value == hex) return;
                int n;
                if (value == null || value.Length != 7 ||
                    !int.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return;
                this = new Rgb(n >> 16, (n >> 8) & 255, n & 255);
                hex = value;
            }

            public Rgb Mix(Rgb tip, double tint)
            {
                return new Rgb((int)(Lerp(r, tip.r, tint) + .5), (int)(Lerp(g, tip.g, tint) + .5),
                               (int)(Lerp(b, tip.b, tint) + .5)) { accentShare=Lerp(accentShare,tip.accentShare,tint) };
            }
        }

        struct Transform
        {
            public double a, b, c, d, x, y;
            public void Translate(double u, double v) { x += a * u + c * v; y += b * u + d * v; }
            public void Scale(double u, double v) { a *= u; b *= u; c *= v; d *= v; }
            public void Apply(double xx, double xy, double yx, double yy)
            {
                double ax = a, bx = b;
                a = ax * xx + c * xy; b = bx * xx + d * xy;
                c = ax * yx + c * yy; d = bx * yx + d * yy;
            }
            public void Rotate(double angle)
            {
                double cos = Math.Cos(angle), sin = Math.Sin(angle);
                Apply(cos, sin, -sin, cos);
            }
        }

        struct Tile
        {
            public int left, right, top, bottom;
            public double x, y, ax, ay, bx, by;
        }

        byte* bits;
        int width, height, stride, samples;
        double now, unit, weight;
        Motion motion;
        Settings settings;
        Body body;
        Pose p;
        Transform tr;
        Rgb baseColor, normal, accent, disk, paletteRim, outline;
        internal string Border { get; private set; }
        internal string adaptiveBorder;
        bool opposing;

        // Invert the transform once, then walk the covered pixels in local shape space.
        Tile Bounds(double x0, double y0, double x1, double y1)
        {
            double w = (x1 - x0) * .5, h = (y1 - y0) * .5;
            double cx = tr.x + tr.a * (x0 + w) + tr.c * (y0 + h);
            double cy = tr.y + tr.b * (x0 + w) + tr.d * (y0 + h);
            double ex = Math.Abs(tr.a) * w + Math.Abs(tr.c) * h + 1;
            double ey = Math.Abs(tr.b) * w + Math.Abs(tr.d) * h + 1;
            Tile t = new Tile();
            t.left = Math.Max(0, (int)Math.Floor(cx - ex));
            t.right = Math.Min(width, (int)Math.Ceiling(cx + ex));
            t.top = Math.Max(0, (int)Math.Floor(cy - ey));
            t.bottom = Math.Min(height, (int)Math.Ceiling(cy + ey));
            if(settings.shadowOn)
            {
                covered.left=Math.Min(covered.left,t.left);
                covered.right=Math.Max(covered.right,t.right);
                covered.top=Math.Min(covered.top,t.top);
                covered.bottom=Math.Max(covered.bottom,t.bottom);
            }
            double inv = 1 / ((tr.a * tr.d - tr.b * tr.c) * samples);
            t.ax = tr.d * inv; t.ay = -tr.b * inv;
            t.bx = -tr.c * inv; t.by = tr.a * inv;
            double u = (t.left - tr.x) * samples + .5, v = (t.top - tr.y) * samples + .5;
            t.x = t.ax * u + t.bx * v; t.y = t.ay * u + t.by * v;
            return t;
        }

        // Source and destination are both premultiplied. Round just once per output pixel.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Over(byte* dst, double r, double g, double b, double a)
        {
            double k = 1 - a;
            dst[0] = (byte)(b + dst[0] * k + .5);
            dst[1] = (byte)(g + dst[1] * k + .5);
            dst[2] = (byte)(r + dst[2] * k + .5);
            dst[3] = (byte)(255 * a + dst[3] * k + .5);
        }

        struct Segment
        {
            public double x, y, dx, dy, inv;
            public void Set(double x0, double y0, double x1, double y1)
            {
                x = x0; y = y0; dx = x1 - x0; dy = y1 - y0;
                double d = dx * dx + dy * dy;
                inv = d > 0 ? 1 / d : 0;
            }
            public double SquaredDistance(double px,double py)
            {
                double a=px-x,b=py-y,f=Clamp((a*dx+b*dy)*inv);
                a-=f*dx;b-=f*dy;
                return a*a+b*b;
            }
        }
        readonly Segment[] path = new Segment[48];

        double PathDistance(double x,double y,int count)
        {
            double best=double.MaxValue;
            for(int i=0;i<count;i++)best=Math.Min(best,path[i].SquaredDistance(x,y));
            return Math.Sqrt(best);
        }

        // A uniform fade between black and white would vanish on the neutral outline's grey.
        double Wash(Rgb color,double radius)
        {
            double tint=color.accentShare;
            return opposing && settings.edge>0 && tint>0 && tint<1 ? 4*tint*(1-tint)*samples/(unit*Math.Max(.75,radius-.75)) : 0;
        }

        Rgb WashRow(Rgb color,double slope,int row,double offset=0)
        {
            return baseColor.Mix(accent,Clamp(color.accentShare-slope*(row+.5-tr.y-offset*unit/samples)));
        }

        // Round strokes, full circles and the two arcs of the middle button.
        void Stroke(Tile tile, int count, double r, Rgb color, double edge, double alpha,
                    double orbit = 0, double mid = 0, double sweep = Pi, double yOffset = 0)
        {
            if (r <= 0 || alpha <= 0) return;
            bool point=count==1 && path[0].inv==0;
            double cx=path[0].x,cy=path[0].y;
            double cos = Math.Cos(mid), sin = Math.Sin(mid), endX = Math.Cos(sweep), endY = Math.Sin(sweep);
            double factor = weight * Clamp(alpha), outer = r * unit + .5, inner = outer - edge * unit;
            double wash=Wash(color,r-edge);
            Rgb source=color;
            int n = samples;
            // Only pixels touching the rim of a circle need all subpixel samples.
            double half=(n-1)*.5, mx=half*(tile.ax+tile.bx)-cx, my=half*(tile.ay+tile.by)-cy;
            double margin=point ? half*unit*Math.Max(Norm(tile.ax+tile.bx,tile.ay+tile.by),
                Norm(tile.ax-tile.bx,tile.ay-tile.by)) : 0;
            double solid=n*n*factor;
            for (int j = tile.top; j < tile.bottom; j++, tile.x += n * tile.bx, tile.y += n * tile.by)
            {
                if(wash>0)color=WashRow(source,wash,j,yOffset);
                byte* dst = bits + j * stride + tile.left * 4;
                double x0 = tile.x, y0 = tile.y;
                for (int i = tile.left; i < tile.right; i++, dst += 4, x0 += n * tile.ax, y0 += n * tile.ay)
                {
                    if(point)
                    {
                        double center=Norm(x0+mx,y0+my)*unit;
                        if(center>=outer+margin)continue;
                        if(center<=inner-1-margin)
                        {
                            Over(dst,solid*color.r,solid*color.g,solid*color.b,solid);
                            continue;
                        }
                    }
                    double opacity = 0, ink = 0;
                    for (int v = 0; v < n; v++)
                    {
                        double x = x0 + v * tile.bx, y = y0 + v * tile.by;
                        for (int u = 0; u < n; u++, x += tile.ax, y += tile.ay)
                        {
                            double d;
                            if (count == 0)
                            {
                                double a = x * cos + y * sin, b = Math.Abs(y * cos - x * sin);
                                d = sweep >= Pi || a * endY >= b * endX ? Math.Abs(Norm(x, y) - orbit)
                                    : Norm(a - orbit * endX, b - orbit * endY);
                            }
                            else if(point)d=Norm(x-cx,y-cy);
                            else d=PathDistance(x,y,count);
                            double at = d * unit;
                            opacity += Clamp(outer - at);
                            ink += Clamp(inner - at);
                        }
                    }
                    if (opacity <= 0) continue;
                    double border = (opacity - ink) * factor;
                    ink *= factor;
                    Over(dst, ink * color.r + border * outline.r, ink * color.g + border * outline.g,
                        ink * color.b + border * outline.b, opacity * factor);
                }
            }
        }

        void Capsule(double x, double y, double h, double r, Rgb color, double edge = 0, double alpha = 1)
        {
            path[0].Set(x, y - h, x, y + h);
            Stroke(Bounds(x - r, y - h - r, x + r, y + h + r), 1, r, color, edge, alpha,yOffset:y);
        }

        struct Contour
        {
            public int count;
            public double minX,minY,maxX,maxY,endX,endY;
        }

        Contour Curve(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3)
        {
            // Bound the cubic chord error by a fraction of a subpixel, including tight reversals.
            double bend = Math.Max(Norm(x2 - 2 * x1 + x0, y2 - 2 * y1 + y0),
                                   Norm(x3 - 2 * x2 + x1, y3 - 2 * y2 + y1));
            int count = Math.Min(path.Length, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(bend * 3 * unit))));
            double x = x0, y = y0, minX = x, minY = y, maxX = x, maxY = y;
            for (int i = 0; i < count; i++)
            {
                double t = (i + 1.0) / count, u = 1 - t;
                double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                double nx = x0 * a + x1 * b + x2 * c + x3 * d, ny = y0 * a + y1 * b + y2 * c + y3 * d;
                path[i].Set(x, y, nx, ny);
                x = nx; y = ny;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
            }
            return new Contour {count=count,minX=minX,minY=minY,maxX=maxX,maxY=maxY,endX=x3,endY=y3};
        }

        void DrawCurve(Contour curve,double r,double edge)
        {
            Stroke(Bounds(curve.minX-r,curve.minY-r,curve.maxX+r,curve.maxY+r),curve.count,r,normal,edge,1);
        }

        struct Glyph
        {
            public double x, y, h, size, tint;
        }
        readonly Glyph[] glyphs = new Glyph[3], shortcutKeys = new Glyph[3];

        // Per-draw additions to the shared Pose. Never mutate the spring simulation while painting.
        struct Ink
        {
            public double axis, xx, xy, yy, scrollX, scrollY;
            public double duplicate, lift, offsetX, bead, dye, neck;
            public double focus, reach;
            public double selection,all,handles,search,lens,aperture,stick,gather;
            public string blockMark,dragMark;
            public double blockShare;
            public double keys,reachX;
            public bool dots;
            public double clip,clipGlue,clipRhythm;
            public double nx, ny, boundX, boundY, rhythm, glue, retire, nav;
            public Contour trail;
            public ActionMotion.Sweep history;
        }
        Ink ink;

        // Catch up before pan (.75) and typing (.8) can hand off to their exit paths.
        static double FollowPair(double t) { return .2+.8*Smooth(t/.74); }

        // A switch can start before either the caret or the numeric tool has fully opened.
        double CaretShare()
        {
            double bar=p.bar/(6.8*Math.Sqrt(settings.size/6));
            return bar/(bar+Clamp(p.reaction));
        }

        double CaretStem(ref double radius)
        {
            double pinch=ink.selection*Math.Min(1,settings.otherDeform*.01);
            radius*=1+.14*pinch;
            return Math.Max(0,p.bar)*(1-.26*pinch);
        }

        double WheelLag()
        {
            return body.velocity.reverse==0 ? 0 : body.velocity.reverse*.0014*settings.followDelay*Math.Min(1,settings.otherDeform*.01);
        }

        struct WheelColor
        {
            readonly double peak, focus, direction, width;

            public WheelColor(double bias,double rush,double reverseSpeed=0)
            {
                direction=bias;
                // Lag only the pigment. The taper stays put and a second reversal mirrors the lag.
                if(reverseSpeed!=0)bias+=.38*Math.Tanh(reverseSpeed)*(1-bias*bias);
                peak=.5+.5*bias;
                focus=1+.36*(1-bias*bias*bias*bias);
                width=.23+.03*rush;
            }
            public double Taper(double at)
            {
                double f=.5+direction*(at-.5);
                return width*Smooth((f-.18)/.78)+.042*Smooth(1-f/.4);
            }
            public double Dye(double at)
            {
                return Smooth((1-Math.Abs(at-peak)*focus)*1.32-.12);
            }
        }

        double WheelLength(double r,double travel,double rush)
        {
            return 12.4*Math.Pow(r/3,.55)*settings.scrollSize*.01*travel*(.86+.34*rush);
        }

        void ZoomAxis(ref double ux,ref double uy,double focus,double reach,double r)
        {
            // Keep the same end of the minus through a vertical wheel reversal.
            double side=p.wheelSide!=0?p.wheelSide:ux<0 || ux==0 && uy<0?-1:1;
            double angle=Math.Atan2(side*uy,side*ux);
            angle*=1-focus*Smooth(reach/(.42*r));
            ux=side*Math.Cos(angle);
            uy=side*Math.Sin(angle);
        }

        double PairAngle(double axis,double stem)
        {
            // Keep the last two caps upright even when their separation settles ahead of the turn.
            if(stem<=0 || axis<=0 || p.cross>0 || p.reaction>0)return p.angle;
            return Lerp((Math.Floor(p.angle/Pi)+.5)*Pi,p.angle,Smooth(axis/(.65*stem)));
        }

        void Paint(double diameter, double press = 0)
        {
            double grip = Clamp(p.grip);
            double r = Math.Max(1, diameter * .5), stem = CaretStem(ref r);
            if(stem>0 && ink.trail.count>0)
                stem/=1+(ink.trail.endX*ink.trail.endX+ink.trail.endY*ink.trail.endY)/(2.25*r*r);
            double extent = stem / (6.8 * Math.Sqrt(settings.size / 6));
            double axis = Math.Max(0, ink.axis), cross = Math.Max(0, p.cross), span = axis + cross;
            double tiltAxis=PairAngle(axis,stem);
            double cos = Math.Cos(tiltAxis), sin = Math.Sin(tiltAxis);
            double xx = 1 + ink.xx, xy = ink.xy, yy = 1 + ink.yy;
            double hx = span * (xx * cos + xy * sin), hy = span * (yy * sin + xy * cos);
            double second = cross>0 ? cross*FollowPair(span*Math.Sqrt(2)/(2*r+.36*p.gap)) : 0;
            double vx = second * (xy * cos - xx * sin), vy = second * (yy * cos - xy * sin);
            if(cross>0 && axis>0)
            {
                // The second pair peels away from the first two beads during resize to move.
                vx+=axis*hx/span;
                vy+=axis*hy/span;
            }
            double xSpan = Math.Max(Norm(hx, hy), Norm(vx, vy));
            bool parting=stem>0 && xSpan>.001 && cross==0 && p.reaction==0 && p.typing==0;
            double travel = Norm(ink.scrollX, ink.scrollY), depth = Clamp(travel);
            bool scrolling = travel > .001;
            double ux = scrolling ? ink.scrollX / travel : 0, uy = scrolling ? ink.scrollY / travel : 0;
            double rush = scrolling && !settings.reduced ? motion.rush : 0;
            double wheel = scrolling ? WheelLength(r,travel,rush) : 0;
            double keyFlow=ink.dots && ink.nav==0 && p.typing>0 && scrolling && stem==0 ? travel/(travel+p.typing) : 0;
            if(keyFlow>0)
            {
                double roll=p.wheelTurn*Lerp(keyFlow,Smooth(keyFlow),.38);
                ux=p.wheelSide*Math.Cos(roll);uy=p.wheelSide*Math.Sin(roll);
                double spanKeys=Norm(glyphs[2].x-glyphs[0].x,glyphs[2].y-glyphs[0].y);
                wheel=Lerp(spanKeys,wheel,Smooth((keyFlow-.34)/.66));
            }
            bool pair = scrolling && xSpan > .001 && cross == 0;
            bool writing = scrolling && (stem>0 || ink.clip>0 || ink.dots && ink.nav>0 && p.typing==0);
            double axial=ink.clip>0 ? Smooth(Math.Max(p.caretPaste,p.relay)) : 0;
            double pickup=Clamp(1.12*p.pickup);
            double separate=Lerp(ink.clip*(r+p.gap*.5),pickup*(r+Math.Max(1.5,p.gap*.5)),axial);
            if(p.relay>0)separate+=.21*r*Math.Sqrt(body.elasticity)*Math.Sin(Pi*Clamp(p.relay))*ink.clip;
            double closing=Clamp(p.gather);
            separate*=1-Clamp(p.gather,-.32,1);
            double bar = stem*(1-Smooth(ink.clip/.78)*(1-Clamp(p.relay))) +
                (writing ? wheel*.5 : ink.dots && (p.bar>0 || ink.nav>0 && ink.ny>.001) ? p.typing*6.8*Math.Sqrt(settings.size/6) : 0);
            bar=bar*(1-ink.nav)+(writing?.5*wheel*ink.nav:0);
            double beadY=separate+(writing?wheel*.5:0);
            // Shift the pair by half its span so the dark bead stays exactly on the hotspot.
            double shift=separate*axial*(1-.53*Smooth(p.relay)*pickup);
            double beadTint=Lerp(1,Smooth(pickup*2),axial)*(1-Smooth((closing-.23)/.77));
            double weld=0;
            bool pairKeys=ink.keys>0 && motion.actions.typingTarget==EditGesture.None;
            if(pairKeys)
            {
                // Use the live pivot, even if a paste is already depositing its accent.
                double flex=Math.Sqrt(body.elasticity);
                for(int i=0;i<3;i++)
                {
                    double k=Smooth(p.reaction/.78);
                    Glyph dot=glyphs[i];
                    bool lifted=i==2 && ink.clip==0;
                    if(lifted)
                    {
                        dot.x*=Math.Cos(k*Pi*.5);
                        dot.y=dot.y*(1-k)-ink.lift*Math.Sin(k*Pi*.5);
                    }
                    else
                    {
                        double reach=shift+(i==2?separate:-separate);
                        // The accent leads. The other end scoops under the centre instead of sliding through it.
                        double bow=0;
                        if(ink.clip>0)
                        {
                            k=Smooth((p.reaction-(i==1?.17:0))/(i==2?.82:i==1?.63:.86));
                            bow=4*k*(1-k)*r;
                            if(i==0)weld=bow*.62;
                        }
                        dot.x=Lerp(dot.x,reach*sin,k)+bow*(i==2?.48:i==1?.15:-.32)*flex;
                        dot.y=Lerp(dot.y,-reach*cos,k)+bow*(i==2?-.57:i==1?-.22:.50)*(.52+.48*flex);
                    }
                    dot.h*=1-k;
                    dot.size=Lerp(dot.size,lifted?ink.bead:r,k);
                    dot.tint=Lerp(dot.tint,lifted?ink.dye:i==2?beadTint:0,k);
                    glyphs[i]=dot;
                }
            }
            double waist=Math.Min(beadY,ink.clipGlue*8*(1-axial*pickup)+r*axial*4*pickup*(1-pickup));
            if(ink.clip>0 && !writing && p.caretPaste==0)
                waist=Math.Max(waist,beadY*(1-Smooth((beadY/r-.72)/.57)));
            double direct=ink.clip>0 ? Smooth(p.caretPaste) : 0;
            double shaftLength=stem*(1-ink.nav);
            double slide=p.pickup*(.56+.44*p.pickup);
            double landed=direct>0 ? Smooth((slide-.84)/.16) : 0;
            double charge=direct>0 ? Smooth(ink.clip/(.8+.2*landed)) : 0;
            double unwind=landed*(1-charge);
            double cushion=1.6*r*unwind*charge*charge;
            double relief=charge*(1-.5*unwind);
            double lift=charge*(1-Smooth(slide/.83));
            double landing=-shaftLength-1.6*r*lift+1.87*shaftLength*slide+cushion;
            // Expand the moving band into the exact resting gradient of the caret.
            double bandY=Lerp(landing,-1.11*(stem+r),unwind);
            double dropY=Lerp(landing,bandY,.78);
            double bandWidth=Lerp(1.46*r,stem+r,unwind*(1+.5*charge));
            double top=-shaftLength+1.24*r*lift, bottom=shaftLength*(1-.09*lift)+cushion;
            double stemCos=cos,stemSin=sin;
            if(ink.clip>0 && writing)
            {
                // The outgoing handles still carry the pair's angle when the stem has no height.
                double tilt=p.angle*(extent+ink.clip)/(extent+ink.clip+travel);
                stemCos=Math.Cos(tilt);stemSin=Math.Sin(tilt);
            }
            double sideSign=p.wheelSide==0 ? 1 : p.wheelSide;
            double turnCos=1,turnSin=0;
            double turn=p.wheelTurn;
            if(writing || pair)turn+=Math.Atan2(uy*p.scrollX-ux*p.scrollY,ux*p.scrollX+uy*p.scrollY);
            if (writing)
            {
                double fraction=travel/(travel+extent*(1-ink.nav)+ink.clip);
                double bearing=ink.dots?turn-p.wheelTurn*(1-fraction):turn*fraction;
                if(p.wheelSide==0)bearing=Math.Atan2(-ux,uy);
                turnCos=Math.Cos(bearing);turnSin=Math.Sin(bearing);
                ux=0;uy=sideSign;
            }
            double progress = pair ? travel / (travel + xSpan / (r + p.gap * .5)) : 0;
            if (pair)
            {
                double angle = p.angle + turn * progress;
                ux = sideSign * Math.Cos(angle); uy = sideSign * Math.Sin(angle);
            }
            double splitShare=pair?Smooth(xSpan/(.74*r)):0;
            double gather = scrolling && ink.clip<=0 ? Smooth(p.tail) * (1 - depth) * (1-splitShare) : 0;
            if(ink.dots)gather*=1-Smooth(ink.nav/.5);
            if(writing)gather*=1-Smooth(stem/r);
            double direction = 1-2*Clamp(p.reverse);
            var wheelColor=new WheelColor(direction,rush,WheelLag());
            var trail=ink.trail;
            // Bend towards the moving hotspot. The signed cross product also survives a dye reversal.
            double steer=0;
            if (scrolling && trail.count>0 && ink.clip==0 && splitShare<1 && settings.otherDeform>0)
            {
                double across=((uy*turnCos+ux*turnSin)*trail.endX-(ux*turnCos-uy*turnSin)*trail.endY)/r;
                steer=1.28*Math.Tanh(across*1.1*settings.otherDeform*.01)*direction*(1-Smooth(stem/r))*(1-splitShare);
                double c=Math.Cos(steer),sine=Math.Sin(steer);
                // Keep the steering angle as the stroke becomes a caret.
                double tx=writing?turnCos:ux,ty=writing?turnSin:uy;
                if(writing){turnCos=tx*c-ty*sine;turnSin=tx*sine+ty*c;}
                else{ux=tx*c-ty*sine;uy=tx*sine+ty*c;}
            }
            double bias = direction * (.048 + .105 * steer * steer);
            double half=pair?xSpan:ink.reach;
            if(ink.focus>0)
            {
                // Zoom out turns towards the horizontal. Zoom in gathers along the original axis.
                if(ink.reach>0)ZoomAxis(ref ux,ref uy,ink.focus,ink.reach,r);
                wheel*=1-ink.focus;
            }
            double front = wheel * (.5 + bias) + half;
            double back = wheel * (.5 - bias) + half;
            // Round off the shrinking spine before its two caps make a waist in the dot.
            double rounding=Smooth(gather*1.7)*Smooth(Math.Abs(p.wheelSquash)/.09)*(1-ink.focus);
            double roundAxis=r/(r+.5*wheel);
            double split = pair ? xSpan * (1 - Smooth(progress)) : 0;
            double neck = pair ? r * Math.Sin(Pi * Clamp(split / (1.45 * r))) : 0;
            double inkRadius = r * (1 + .26 * depth);
            double spanWheel=Math.Max(front,back);
            double ramp=Math.Max(1.45*r*ink.focus,front+back);
            double handle=0,halfHeight=0,spread=0,reveal=0,fold=0,splitY=0,bandHeight=0;
            if(ink.all>0)
            {
                // Split the stem, keeping a narrow band of selection between its two ends.
                double dot=settings.size*.5;
                // Roll each handle into its matching clipboard bead before releasing the bridge.
                double outwards=1-ink.handles;
                // A new copy can arrive halfway through the handles' return.
                double pairExit=ink.clip>0 && p.caretPaste==0 ? Smooth(p.reaction/.32) : 0;
                double opening=motion.actions.pairHandles?pairExit*(1-Smooth((ink.all-.24)/.76)):0;
                fold=pairExit*Lerp(Smooth(outwards/.9),1,opening);
                reveal=Smooth(ink.all/.58)*Smooth(ink.handles/Lerp(.52,.26,pairExit));
                handle=Lerp(.65*dot,r,fold);
                halfHeight=Lerp(bar,1.08*dot,Smooth(ink.all))*(1-fold)*(1-.66*ink.search);
                bandHeight=.494*dot-r*Smooth(fold/.9);
                spread=Lerp(ink.all,1,opening)*(1.5*dot+.4*p.gap)*(1-.76*ink.search);
                spread*=1-.78*outwards*(1-pairExit);
                if(fold>0)
                {
                    double angle=(Pi*.5-p.angle)*fold;
                    double reach=Lerp(spread,separate,fold);
                    spread=reach*Math.Cos(angle);
                    splitY=reach*Math.Sin(angle);
                }
                ink.boundX=Math.Max(ink.boundX,spread+handle);
                ink.boundY=Math.Max(ink.boundY,halfHeight+handle+splitY);
            }
            // Carry the midpoint of the handles with the paste pair as its pivot moves.
            double pivotX=sin*shift*fold,pivotY=cos*shift*fold;
            double shaftRadius=.265*settings.size,innerEdge=0;
            double retire=writing && ink.dots ? ink.retire*(1-Smooth(depth/.52)) : ink.retire;
            double rimJoin=ink.keys>0?.52*r*Math.Sin(Pi*ink.search):0;
            double lensStem=ink.search>0 && bar>0 && xSpan<=.001?Smooth(ink.search/.23)*Smooth(bar/r)*
                (1-Smooth(Math.Max(Math.Max(reveal,ink.keys),Math.Max(depth,Math.Max(ink.clip,p.typing))))):0;
            if(ink.search>0)
            {
                double limit=Math.Max(ink.lens,ink.stick*Math.Sqrt(.5)+shaftRadius);
                ink.boundX=Math.Max(ink.boundX,limit);
                ink.boundY=Math.Max(ink.boundY,limit);
            }
            // Tight bounds avoid supersampling empty space around turning beads.
            if(ink.dots || ink.keys>0)
            {
                foreach(var dot in glyphs)
                {
                    double pad=dot.size+.75*ink.glue;
                    double dx=Math.Abs(dot.x)+pad+Math.Abs(dot.h*ink.nx)+ink.reachX;
                    double dy=Math.Abs(dot.y)+pad+dot.h;
                    if(!ink.dots && (ink.clip>0 || writing))dx=dy=Norm(dx,dy);
                    ink.boundX=Math.Max(ink.boundX,dx);
                    ink.boundY=Math.Max(ink.boundY,dy);
                }
            }
            if((ink.clip>0 || ink.dots && ink.nx!=0) && (ink.search>0 || reveal>0))
                ink.boundX=ink.boundY=Norm(ink.boundX,ink.boundY);
            double ex = Math.Max(Math.Max(r + xSpan, inkRadius + Math.Abs(ux) * spanWheel), ink.boundX) + 1;
            double ey = Math.Max(Math.Max(r + xSpan + Math.Max(bar,beadY+shift), inkRadius + Math.Abs(uy) * spanWheel), ink.boundY) + 1;
            if(ink.clip>0)ex=Math.Max(ex,r+Math.Abs(sin)*stem+1);
            if(parting)ex=Math.Max(ex,r+xSpan+bar+1);
            if(direct>0)ey=Math.Max(ey,Math.Max(stem,Math.Abs(dropY))+1.6*r+1);
            if(writing)ex=Math.Max(ex,inkRadius+Math.Abs(turnSin)*(Math.Max(bar,beadY+shift)+wheel*.02)+1);
            double junction=Math.Min(r,Math.Min(wheel,1.35*Math.Abs((ux*turnCos-uy*turnSin)*trail.endY-(uy*turnCos+ux*turnSin)*trail.endX)));
            Tile tile=Bounds(Math.Min(-ex,trail.minX-r),Math.Min(-ey-Math.Max(0,ink.lift),trail.minY-r),
                             Math.Max(ex,trail.maxX+r),Math.Max(ey-Math.Min(0,ink.lift),trail.maxY+r));

            double edge = Math.Min(settings.edge, r * Lerp(.46, .3, Clamp(stem / r))) * unit;
            if(reveal>0)edge=Lerp(edge,Math.Min(settings.edge,.41*handle)*unit,reveal);
            var keys=ink.dots && ink.keys>0?shortcutKeys:glyphs;
            if(ink.keys>0)edge=Lerp(edge,Math.Min(settings.edge,.46*keys[1].size)*unit,ink.keys*(1-Smooth(ink.all)));
            if(ink.search>0)
            {
                edge=Lerp(edge,Math.Min(settings.edge,.42*shaftRadius)*unit,ink.search);
                innerEdge=Math.Min(edge,.48*ink.aperture*unit);
            }
            if(ink.focus>0)edge=Lerp(edge,Math.Min(settings.edge,.44*r)*unit,ink.focus);
            double edgeFactor = Clamp(edge);
            double fusion = xSpan < 1.45 * r ? Math.Sin(Pi * xSpan / (1.45 * r)) * r : 0;
            double seam=Math.Min(cross*1.3,Math.Max(fusion,Math.Min(axis,r)*.72));
            bool two = xSpan > .001, four = cross > .001;
            double blend = Clamp(p.blend), bx = Math.Cos(p.heading), by = Math.Sin(p.heading);
            double h2 = hx * hx + hy * hy, v2 = vx * vx + vy * vy;
            double gripTint = grip * Smooth(cross / r - .5), pairTint = Clamp(press) * Smooth(axis / r);
            double wheelMix = Lerp(Clamp(travel * 2.4 + gather),1,splitShare);
            double wheelTint = Lerp(depth*(1-.5*gather),progress,splitShare);
            if(keyFlow>0)
            {
                wheelMix=Smooth((keyFlow-.13)/.85);
                wheelTint=Smooth(keyFlow);
            }
            wheelMix=Lerp(wheelMix,1,ink.focus);
            double dash=scrolling?0:ink.reach, zoomTint=scrolling?0:ink.focus;
            if(pairKeys && reveal>0)
            {
                // Keep the returning handles above the typing beads in the combined contour.
                ink.keys*=1-reveal;
                reveal/=Math.Max(reveal,1-ink.keys);
            }
            double wash=Wash(normal,r-edge/unit);
            int n = samples;
            for (int j = tile.top; j < tile.bottom; j++, tile.x += n * tile.bx, tile.y += n * tile.by)
            {
                Rgb row=wash>0?WashRow(normal,wash,j):normal;
                byte* dst = bits + j * stride + tile.left * 4;
                double x0 = tile.x, y0 = tile.y;
                for (int i = tile.left; i < tile.right; i++, dst += 4, x0 += n * tile.ax, y0 += n * tile.ay)
                {
                    double opacity = 0, fill = 0, tip = 0;
                    for (int v = 0; v < n; v++)
                    {
                        double px = x0 + v * tile.bx, py = y0 + v * tile.by;
                        for (int u = 0; u < n; u++, px += tile.ax, py += tile.ay)
                        {
                            double x=px,y=py;
                            if(writing)
                            {
                                x=px*turnCos+py*turnSin;
                                y=py*turnCos-px*turnSin-sideSign*wheel*.02;
                            }
                            // Keep the stem upright as the two beads separate along their own axis.
                            double stemX=x,stemY=y,d,tint=zoomTint;
                            if(ink.clip>0) { stemX=x*stemCos-y*stemSin; stemY=x*stemSin+y*stemCos; }
                            if (!two) d = dash>0 ? Norm(Math.Max(0,Math.Abs(stemX)-dash),stemY) :
                                Norm(stemX, Math.Max(0, Math.Abs(stemY) - bar));
                            else if(parting)
                            {
                                tint=pairTint;
                                double along=Math.Abs(x*cos+y*sin), side=x*sin-y*cos;
                                d=Norm(side,along-Clamp(along,xSpan,xSpan+bar));
                                if(fusion>0)d=Join(d,Norm(side,along+xSpan),fusion);
                            }
                            else
                            {
                                double sum = x * x + y * y + h2, proj = 2 * Math.Abs(x * hx + y * hy);
                                d = Math.Sqrt(Math.Max(0, sum - proj));
                                if (fusion > 0) d = Join(d, Math.Sqrt(sum + proj), fusion);
                                if (four)
                                {
                                    double other = Math.Sqrt(Math.Max(0, x * x + y * y + v2 - 2 * Math.Abs(x * vx + y * vy)));
                                    tint = Lerp(pairTint,gripTint * Smooth(.5 + (d - other) / r),Smooth(cross/r));
                                    d = Join(d, other, seam);
                                }
                                else tint = ink.duplicate != 0 ? ink.duplicate * Smooth(.5 + x / r * .63) : pairTint;
                            }
                            if (bar > 0)
                            {
                                double at=stemY/(bar+r);
                                tint=Lerp(tint,Smooth(.34-at),Clamp(bar/r));
                                if(ink.history.amount>0)tint=ink.history.Tint(tint,at/.78);
                            }
                            if (ink.clip>0)
                            {
                                double offset=Math.Abs(y+shift);
                                if(offset<waist) offset=.5*(waist+offset*offset/waist);
                                offset-=beadY;
                                d = Lerp(d,Norm(x,offset),ink.clipRhythm)-ink.clipGlue;
                                tint=Lerp(tint,beadTint*Smooth(.5-(y+shift)/r*.63),ink.clipRhythm);
                                if (direct>0)
                                {
                                    double shaft=Norm(stemX,stemY-Clamp(stemY,top,bottom))+.09*r*relief;
                                    double bead=Norm(stemX,stemY-dropY)-.24*r*relief;
                                    double pigment=Smooth(1.45-Math.Abs(stemY-bandY)/bandWidth);
                                    d=Lerp(d,Join(shaft,bead,.84*r*relief),direct);
                                    double baseTint=Smooth(.34-stemY/(shaftLength+r));
                                    if(ink.dots)baseTint*=Clamp(shaftLength/r);
                                    if(ink.history.amount>0)baseTint=ink.history.Tint(baseTint,stemY/((shaftLength+r)*.78));
                                    tint=Lerp(tint,Lerp(baseTint,pigment,charge+unwind*(1-unwind)),direct);
                                }
                            }
                            if (ink.dots)
                            {
                                d += retire;
                                for (int k = 0; k < 3; k++)
                                {
                                    Glyph dot = glyphs[k];
                                    if(dot.size<=0)continue;
                                    double a = px - dot.x, b = py - dot.y;
                                    double h = Clamp(a * ink.nx + b * ink.ny, -dot.h, dot.h);
                                    double other = Norm(a - h * ink.nx, b - h * ink.ny) + r - dot.size;
                                    tint = Lerp(tint, dot.tint, Smooth(.5 + (d - other) / r) * ink.rhythm);
                                    d = Join(d, other, ink.glue);
                                }
                            }
                            if (scrolling)
                            {
                                double along = x * ux + y * uy, side = x * uy - y * ux;
                                double station = Math.Abs(along) < split ? (along < 0 ? -split : split) : Clamp(along, -back, front);
                                double position = (station + back) / Math.Max(.00001,front+back);
                                double colorAt=ink.focus>0 ? Clamp(.5+(along+.5*(back-front))/ramp) : position;
                                double thickness = r * depth * (1-ink.focus)*wheelColor.Taper(position);
                                if (writing)
                                {
                                    d-=thickness;
                                    if(rounding>0)d=Lerp(d,Norm(side,along*roundAxis),rounding);
                                    if(ink.clip==0 && !ink.dots && wheelMix<1)
                                        d=Lerp(Norm(x,Math.Max(0,Math.Abs(y)-stem)),d,wheelMix);
                                }
                                else
                                {
                                    double offset = Lerp(along-station,along*roundAxis,rounding);
                                    double stroke = Norm(side,offset) - thickness*(1-rounding);
                                    if (neck > 0) stroke = Join(stroke, Norm(side, Math.Abs(along) + split), neck);
                                    d = Lerp(d, stroke, wheelMix);
                                }
                                if (pair && ink.duplicate != 0) tint = ink.duplicate * Smooth(.5 + along * sideSign / r * .63);
                                double dye = wheelColor.Dye(colorAt);
                                tint = Lerp(tint, dye, wheelTint);
                                if(ink.focus>0)tint=Lerp(tint,1,ink.focus);
                            }
                            if (ink.lift != 0 || ink.offsetX != 0)
                            {
                                // Keep the save bead in pointer space as the next pair turns underneath.
                                double incoming = Norm((writing && ink.clip==0?px:stemX)-ink.offsetX,(writing && ink.clip==0?py:stemY)+ink.lift) + r - ink.bead;
                                tint = Lerp(tint,ink.dye,Smooth(.5 + (d - incoming) / r));
                                d = Join(d, incoming, ink.neck);
                            }
                            // Join the real trailing curve at the hotspot. Extruding the whole wheel
                            // along a second axis produced a rectangle on sideways movement.
                            if(trail.count>0)
                            {
                                double tail=PathDistance(px,py,trail.count)+xSpan;
                                if(tail<d)tint*=1-Smooth((d-tail)/r);
                                d=Join(d,tail,junction);
                            }
                            double ax=stemX,ay=stemY;
                            if(ink.dots && (reveal>0 || ink.search>0))
                            {
                                ax=px*ink.ny-py*ink.nx;
                                ay=px*ink.nx+py*ink.ny;
                            }
                            if(reveal>0)
                            {
                                double sx=ax-pivotX,sy=ay+pivotY;
                                bool left=sx*spread<sy*splitY;
                                double dx=(left?-sx:sx)-spread;
                                double end=Norm(dx,Math.Max(0,Math.Abs(sy+(left?-splitY:splitY))-halfHeight))-handle;
                                // The flat band runs behind both handles. Only its exposed span is visible.
                                double band=Math.Max(Math.Abs(sx)-spread,Math.Abs(sy)-bandHeight);
                                d=Lerp(d,Math.Min(end,band)+r,reveal);
                                double color=Clamp(.5+(dx+handle)*unit-edge);
                                tint=Lerp(tint,Lerp(color,left?0:1,fold),reveal);
                            }
                            double rim=0;
                            if(ink.keys>0)
                            {
                                Glyph mid=keys[1];
                                double form=Norm(Math.Max(0,Math.Abs(ax-mid.x)-ink.reachX),Math.Max(0,Math.Abs(ay-mid.y)-mid.h))-mid.size;
                                double color=mid.tint;
                                for(int k=0;k<=2;k+=2)
                                {
                                    Glyph dot=keys[k];
                                    double limb=Norm(ax-dot.x,Math.Max(0,Math.Abs(ay-dot.y)-dot.h))-dot.size;
                                    color=Lerp(color,dot.tint,Clamp(.5-limb*unit-edge));
                                    if(ink.search>0 && !pairKeys)rim=k==0?limb:Math.Min(rim,limb);
                                    else form=k==0 && weld>0?Join(form,limb,weld):Math.Min(form,limb);
                                }
                                d=Lerp(d,r+form,ink.keys);
                                tint=Lerp(tint,color,ink.keys);
                            }
                            double line=edge;
                            if(ink.search>0)
                            {
                                double radial=Norm(ax,ay);
                                double face=Lerp(d-r,radial-ink.lens,ink.search);
                                if(lensStem>0)face=Lerp(face,Norm(ax,Math.Max(0,Math.Abs(ay)-bar*(1-ink.search)))-
                                    Lerp(r,ink.lens,ink.search),lensStem);
                                if(ink.keys>0 && !pairKeys)face=Lerp(face,Join(face,rim,rimJoin),ink.keys);
                                double along=(ax+ay)*Math.Sqrt(.5);
                                double shaft=Norm((ax-ay)*Math.Sqrt(.5),along-Clamp(along,0,ink.stick))-Math.Min(shaftRadius,ink.stick);
                                d=r+(ink.stick>0?Math.Min(face,shaft):face);
                                tint=Lerp(tint,Clamp(.5-face*unit-edge),ink.search);
                            }
                            if(ink.aperture>0)
                            {
                                double cut=r+ink.aperture-Norm(ax,ay);
                                if(cut>d){d=cut;line=innerEdge;}
                            }
                            double coverage = (r - d) * unit + .5;
                            if (coverage <= 0) continue;
                            double trim = Clamp(1 - coverage + line) * edgeFactor;
                            if (blend > 0) tint = Lerp(tint, Smooth(.46 + .42 * (x * bx + y * by) / r), .74 * blend);
                            double alpha = Clamp(coverage), amount = alpha * (1 - trim);
                            opacity += alpha;
                            fill += amount;
                            tip += amount * tint;
                        }
                    }
                    if (opacity <= 0) continue;
                    double border = (opacity - fill) * weight;
                    fill = (fill - tip) * weight; tip *= weight;
                    Over(dst, fill * row.r + tip * accent.r + border * outline.r,
                              fill * row.g + tip * accent.g + border * outline.g,
                              fill * row.b + tip * accent.b + border * outline.b, opacity * weight);
                }
            }
        }

        static double TypingBeat(int style,double time,int i)
        {
            double wave=.5+.5*Math.Sin(time-i*1.45);
            return style==1?wave*wave:style==2?Smooth(wave):wave;
        }

        void TypingLayout(double r, double t, double time, double blend, double xx, double xy, double yy,double intensity=1)
        {
            double pulse = body.typing == 1 ? .245 * t * intensity : 0;
            double center = pulse>0 ? r*(1+pulse*TypingBeat(1,time,0)) : r;
            for (int i = -1; i <= 1; i++)
            {
                double beat = TypingBeat(body.typing,time,i), size = r * (1 + pulse * beat);
                double dx = i * (size + center + p.gap) * t;
                if(i==1)dx*=FollowPair(t);
                double dy = body.typing == 0 ? (1-2*beat) * r * .82 * t : 0;
                if(i!=0 && motion.springValues.enter!=0)
                {
                    double jump=Clamp(motion.springValues.enter,-.32,1.12)*t;
                    dx-=i*Math.Min(.76*p.gap,.66*r)*jump;
                    dy-=.32*r*jump;
                }
                glyphs[i + 1] = new Glyph {
                    x = dx * (1 + xx) + dy * xy, y = dy * (1 + yy) + dx * xy,
                    h = body.typing == 2 ? r * (.085 + 1.28 * beat) * t : 0,
                    size = size, tint = Lerp(t * beat, .52, blend)
                };
            }
        }

        // Keep the running beat. The outer beads become handles or join opposite sides of the lens.
        void TypingShortcut(ActionMotion a,double r,double xx,double xy,double yy)
        {
            double ms=now-a.typingAt,clock=a.typingAt+74*(1-Math.Exp(-ms/74));
            bool select=a.typingTarget==EditGesture.SelectAll;
            double flex=Math.Sqrt(settings.spring*.01);
            double carry=a.Sample(a.typingTarget,now).weight;
            ink.keys=carry*(1-Glide(ms,135,192));
            double lift=.12*(xx+yy);
            TypingLayout(r,a.typingAmount,clock*.008,0,xx+lift,xy,yy+lift);
            for(int i=0;i<3;i++)
            {
                Glyph dot=glyphs[i];
                double delay=i==2?17:0,k=Glide(ms,delay,140+delay);
                dot.y*=1-k;
                if(i==1)
                {
                    dot.h*=1-k;
                    dot.tint*=1-k;
                    dot.size=Lerp(dot.size,(select?.494:1)*r,k);
                    ink.reachX=select?(1.006*r+.4*p.gap)*Glide(ms,9,148):0;
                }
                else
                {
                    double size=select?.65:.56;
                    double reach=select?1.5*r+.4*p.gap:1.28*r;
                    double spring=Bump(ms,45+delay,128+delay,218+delay)*flex;
                    dot.x=Lerp(dot.x,(i-1)*reach*(1+(select?.19:.08)*spring),k);
                    dot.h=Lerp(dot.h,select?r*(1.08+.13*spring):0,k);
                    dot.size=Lerp(dot.size,r*size,k);
                    dot.tint=Lerp(dot.tint,1,k);
                }
                ink.boundX=Math.Max(ink.boundX,Math.Abs(dot.x)+dot.size);
                ink.boundY=Math.Max(ink.boundY,Math.Abs(dot.y)+dot.h+dot.size);
                glyphs[i]=dot;
            }
        }

        void TypingDots(double r, double xx, double xy, double yy)
        {
            double lift = .12 * (xx + yy);
            TypingLayout(r, Clamp(p.typing), settings.reduced ? 1.5 : now * .008, .31 * Clamp(p.blend), xx + lift, xy, yy + lift);
            // A shared contour keeps coincident beads from painting the same antialiased edge three times.
            double travel=Norm(p.scrollX,p.scrollY);
            if(travel>.001)
            {
                // Both outer beads bank onto the wheel axis. The leading end takes the colour with it.
                double flow=travel/(travel+p.typing), mass=Clamp(travel+p.typing);
                double half=.5*WheelLength(r,mass,motion.rush), speed=Math.Sqrt(body.elasticity);
                double angle=p.wheelTurn;
                ink.glue=r*.93*Math.Sin(Pi*flow)*mass;
                for(int i=0;i<3;i++)
                {
                    double head=i==1?0:(i-1)*p.wheelSide>0?1-Clamp(p.reverse):Clamp(p.reverse);
                    double wind=Lerp(flow,Smooth(flow),.38)+.028*(2*head-1)*Math.Sin(Pi*flow);
                    double turn=angle*(wind+.062*speed*Math.Sin(Pi*wind));
                    var bead=glyphs[i];
                    double reach=bead.x+(i-1)*half*flow*(1+.17*speed*Math.Sin(Pi*wind));
                    double height=bead.y*(1-wind);
                    bead.x=reach*Math.Cos(turn)-height*Math.Sin(turn);
                    bead.y=reach*Math.Sin(turn)+height*Math.Cos(turn);
                    bead.h*=1-wind;
                    bead.tint=Lerp(bead.tint,head,wind);
                    glyphs[i]=bead;
                }
            }
            if(p.typing<1 || travel>.001 || ink.keys>0 || ink.all>0 || ink.search>0 || motion.actions.Leaving(EditGesture.Save) || motion.actions.History)
            {
                ink.dots=true;
                ink.retire=3*r;
                ink.ny=ink.rhythm=1;
                Paint(2*r);
                return;
            }
            double edge = Math.Min(r * .46, settings.edge);
            for (int pass = edge > 0 ? 0 : 1; pass < 2; pass++)
            {
                foreach (Glyph dot in glyphs)
                {
                    Rgb color = pass == 0 ? outline : normal.Mix(accent, dot.tint);
                    Capsule(dot.x, dot.y, dot.h, dot.size - (pass == 0 ? 0 : edge), color);
                }
            }
        }

        double PrepareText(double r,double xx,double xy,double yy,double transfer)
        {
            double full = 6.8 * Math.Sqrt(settings.size / 6);
            double carry=ink.nav>0 && motion.cues.fromTyping>0 ? 1-Smooth((now-motion.cues.openedAt-100)/74) : 0;
            double typing=Lerp(p.typing,motion.cues.fromTyping,carry);
            double amount=typing+Lerp(p.bar,motion.cues.fromBar,carry)/full;
            double live=p.typing+p.bar/full,t=live>0?Clamp(p.typing/live):0;
            if(carry>0)t=Lerp(t,motion.cues.fromTyping/(motion.cues.fromTyping+motion.cues.fromBar/full),carry);
            double turn = Lerp(t, Smooth(t), .36) * Pi / 2;
            ink.dots = true;
            ink.nx = Math.Sin(turn); ink.ny = Math.Cos(turn);
            ink.rhythm = Smooth((t - .15) / .85);
            // Thin the entire spine between its two tips, without leaving a stump on the middle dot.
            ink.glue = .56 * r * Math.Sin(t * Pi)*Clamp(amount);
            ink.retire = 1.65 * r * Smooth((t - .12) / .61)*Clamp(amount);
            double flex=Smooth(t),lift=.12*(xx+yy);
            TypingLayout(r,1,now*.008,0,(xx+lift)*flex,xy*flex,(yy+lift)*flex,Clamp(amount));
            tr.Apply(1+(xx-.34*yy)*(1-flex),1.34*xy*(1-flex),1.34*xy*(1-flex),1+(yy-.34*xx)*(1-flex));
            for (int i = 0; i < 3; i++)
            {
                Glyph dot = glyphs[i];
                double tip = (i - 1) * full * (1-.26*ink.selection*Math.Min(1,settings.otherDeform*.01));
                double arrive=i==2 ? t*FollowPair(t) : t;
                double end=i==2 ? dot.x*FollowPair(amount) : dot.x;
                double along = Lerp(tip, end, Smooth(arrive)) * Clamp(amount);
                double across = dot.y * ink.rhythm * Clamp(amount);
                dot.x = ink.nx * across; dot.y = -along + ink.ny * across; dot.h *= ink.rhythm*Clamp(amount);
                dot.tint*=Clamp(amount);
                dot.size = Lerp(r * .92, dot.size, Smooth(t/.68));
                ink.boundX = Math.Max(ink.boundX, Math.Abs(dot.x) + dot.h + dot.size);
                ink.boundY = Math.Max(ink.boundY, Math.Abs(dot.y) + dot.h + dot.size);
                glyphs[i] = dot;
            }
            if(ink.nav>0)RollText(r,amount*(1-transfer));
            return turn;
        }

        void WriteTransition(double r,double xx,double xy,double yy,double free=0,double pressScale=1)
        {
            double transfer=Smooth(p.reaction/.48);
            double turn=PrepareText(r,xx,xy,yy,transfer);
            if(p.reaction>0)
            {
                // Keep the side beads in screen space while the clipboard turns underneath.
                double axis=body.clipboard?p.angle:0;
                double c=Math.Cos(turn-axis),s=Math.Sin(turn-axis);
                for(int i=0;i<3;i++)
                {
                    var dot=glyphs[i];
                    glyphs[i].x=dot.x*c-dot.y*s;glyphs[i].y=dot.x*s+dot.y*c;
                }
                glyphs[1].size*=1-Smooth((transfer-.66)/.34);
                ink.nx=Math.Sin(axis);ink.ny=Math.Cos(axis);
                ink.nav*=1-transfer;ink.glue*=1-transfer;
                ink.retire*=(1-transfer)/(1+42*p.reaction);
                ReactionShape(r,1);
                return;
            }
            // The beads turn into the caret in local space. The wheel axis stays in screen space.
            ink.scrollX=ink.ny*p.scrollX+ink.nx*p.scrollY;
            ink.scrollY=ink.ny*p.scrollY-ink.nx*p.scrollX;
            if(ink.offsetX!=0 || ink.lift!=0)
            {
                // A fading save bead stays in screen space while the typing axis rotates.
                double offset=ink.offsetX;
                ink.offsetX=offset*ink.ny-ink.lift*ink.nx;
                ink.lift=offset*ink.nx+ink.lift*ink.ny;
            }
            tr.Rotate(turn);
            if(free>0)Smear(free,pressScale);
            Paint(2 * r);
        }

        void Smear(double free,double pressScale)
        {
            if(free<=0)return;
            Vec a=motion.trail[0], b=motion.trail[1], end=motion.trail[2], origin=motion.point;
            double x=(end.x-origin.x)*free,y=(end.y-origin.y)*free;
            if(x*x+y*y<.0025)return;
            // Deform the cross section, keeping all control points on the actual mouse path.
            double ax=(a.x-origin.x)*free,ay=(a.y-origin.y)*free;
            double bx=(b.x-origin.x)*free,by=(b.y-origin.y)*free;
            double k=unit/samples*pressScale/(tr.a*tr.d-tr.b*tr.c);
            ink.trail=Curve(0,0,(tr.d*ax-tr.c*ay)*k,(tr.a*ay-tr.b*ax)*k,
                (tr.d*bx-tr.c*by)*k,(tr.a*by-tr.b*bx)*k,(tr.d*x-tr.c*y)*k,(tr.a*y-tr.b*x)*k);
        }

        static double RingStep(double seconds,double frequency,double decay)
        {
            if(seconds<=0)return 0;
            double phase=frequency*seconds;
            return 1-Math.Exp(-decay*seconds)*(Math.Cos(phase)+decay/frequency*Math.Sin(phase));
        }

        void ReactionShape(double r,double pressScale,double trailRoom=1)
        {
            string kind = String.IsNullOrEmpty(body.effect) ? body.nextEffect : body.effect;
            bool reduced = settings.reduced;
            double time = reduced ? .26 : Math.Max(0, (now - body.started) / 1000);
            double t = Clamp(p.reaction), rise = Smooth(time / .3);
            double fall = Smooth((time-.24)/.46), contact = Clamp((time - .5) / .52);
            double bounce = t * Math.Sin(contact * Pi * 3) * Math.Exp(-4.3 * contact);
            double edge = Math.Min(r * .46, settings.edge);
            if (Motion.Adobe(kind))
            {
                // The incoming tool has its own expansion. Do not multiply a residual link overshoot.
                if(r>settings.size*.5)r=Lerp(r,settings.size*.5,Smooth(t/.84));
                AdobeShape(kind, r, t);
                return;
            }
            if (kind == "longPress")
            {
                double growth = reduced ? .78 : Smooth(time/.68);
                double orbit = r*(1+1.23*t), width=.41*r*t;
                double sweep=Pi*growth*t, e=orbit+width;
                Stroke(Bounds(-e,-e,e,e),0,width,accent,Math.Min(edge,.39*width),t,orbit,sweep-Pi/2,sweep);
                Capsule(0,0,0,r,normal,edge);
            }
            else if (kind == "busy")
            {
                // Keep the drop in screen space while the orbit and the satellite's lag move independently.
                double work=Clamp(p.background), shift=p.orbitShift-work;
                double lead=shift/Math.Sqrt(1+6*shift*shift);
                // The satellite retains its volume as it falls in. Its velocity survives a change of target.
                double carry=reduced?0:t*(1-t)*Smooth(-body.velocity.reaction*.21)*Clamp(settings.otherDeform*.01);
                double bead=t+carry;
                double span=(t+.55*carry)*r*2.52, orbit=span*(1+.19*lead), angle=reduced?.75:time*4.65;
                double turn=angle+.85*work*(1-work)+.42*lead;
                double ux=Math.Sin(turn),uy=-Math.Cos(turn);
                double pivot=span*(.5+.5*work+.7*lead);
                tr.Translate(pivot*Math.Sin(angle)-orbit*ux,-pivot*Math.Cos(angle)-orbit*uy);
                double lx=motion.springValues.lagX*r*t,ly=motion.springValues.lagY*r*t;
                double inward=Math.Min(0,ux*lx+uy*ly);
                // The saving bead can become the busy satellite before it reaches the centre.
                double join=ink.bead>0?Smooth(t/.48):1;
                ink.offsetX=Lerp(ink.offsetX,ux*(orbit-.86*inward)+lx,join);
                ink.lift=Lerp(ink.lift,-(uy*(orbit-.86*inward)+ly),join);
                ink.boundX=Math.Abs(ink.offsetX)+r;
                ink.neck=Lerp(ink.neck,r*bead*.97,join);
                ink.bead=Lerp(ink.bead,r*bead*Lerp(.93,.83,work),join);
                ink.dye=Lerp(ink.dye,bead,join);
                Vec end=motion.trail[2];
                double dx=end.x-motion.point.x,dy=end.y-motion.point.y;
                double alignment=(dx*ux+dy*uy)/Math.Max(r,Norm(dx,dy));
                Smear(trailRoom*Smooth(p.tail)*(1-.8*t*Smooth((alignment-.24)/.76)),pressScale);
                Paint(2*r*(1-.07*t*(1-work)+.38*carry*Smooth((.59-t)/.33)));
            }
            else if (body.clipboard)
            {
                if(p.typing>0)t=Clamp(t+p.typing);
                ink.clip=t;
                double deposit=Clamp(p.relay)*(1-Clamp(p.pickup));
                ink.clipGlue=.16*r*Math.Sin(Pi*t)*(1-deposit)*(1-Smooth(p.gather));
                ink.clipRhythm=Smooth(t/.94)*(1-deposit*Smooth((1-t)/.52));
                tr.Rotate(p.angle);
                double squeeze=.17*t*p.landing;
                tr.Scale(1+squeeze,1-.77*squeeze);
                Paint(2*r);
            }
            else if (kind == "copy")
            {
                ink.axis += (r + p.gap * .5) * Clamp(p.reaction, 0, 1.1) * (1 - fall);
                ink.duplicate = t * (1 - Smooth(fall));
                tr.Scale(1 - .16 * bounce, 1 + .3 * bounce);
                Paint(2 * r);
            }
            else if (kind == "right")
            {
                double extent,stroke,opacity;
                Wave.Inward(reduced ? .32 : time*1000/Wave.RightMs,2*r,out extent,out stroke,out opacity);
                opacity*=Smooth(t/.24)*(1-Smooth(motion.actions.ban/.56));
                Stroke(Bounds(-extent, -extent, extent, extent), 0, stroke*.5, accent, 0, opacity, extent-stroke*.5);
                Capsule(0, 0, 0, r, normal, edge);
            }
            else if (kind == "middle")
            {
                if(reduced)time=.155;
                double amount=(1-Smooth((time-.52)/.13))*(body.nextEffect=="middle" && !body.replay?1:t);
                double open=(RingStep(time,20,17)-RingStep(time-.192,21,13))*amount;
                double hole=(RingStep(time-.027,20,19)-RingStep(time-.19,20,17))*amount;
                // Cut the opening into the live shape so a returning shortcut can finish merging.
                double radius=r*(1+open*(open>0?.94:.3025));
                double room=radius-Math.Min(settings.edge,.46*radius)-.8;
                ink.aperture=Math.Max(ink.aperture,Math.Min(1.16*r*hole,room));
                normal=normal.Mix(accent,Clamp(open));
                Paint(2*radius);
            }
            else if (kind == "pan")
            {
                double reach=r*(1.16+1.28*t),angle=.21*t,width=.44*r*t;
                double extent=reach+width;
                Tile tile=Bounds(-extent,-extent,extent,extent);
                for(int i=0;i<4;i++)
                {
                    double phase=i%2==1?FollowPair(t):1,w=width*phase;
                    Stroke(tile,0,w,accent,Math.Min(edge,w*.38),1,reach,i*Pi/2,angle*phase);
                }
                if(ink.all>0 || ink.search>0 || ink.lift!=0)Paint(2*r);
                else Capsule(0,0,0,r,normal,edge);
            }
            else if (kind == "sleep")
            {
                double phase = time * 2.35, breath = Math.Sin(phase), rock = Math.Sin(phase * .5);
                double arc=t*(1-motion.deep);
                double span = r * arc * (1.48 + .21 * breath), sag = r * arc * (.88 - .23 * breath);
                double width = r * (1 - arc * (.30 + .065 * breath) - motion.deep*t*(.29-.085*breath));
                tr.Rotate(.18 * arc * rock);
                DrawCurve(Curve(-span,-sag*.5,-span/3,sag*5/6,(span+.001)/3,sag*5/6,span+.001,-sag*.5),
                          width,Math.Min(edge,width*.44));
            }
            else
            {
                double arrive = Clamp(t+p.typing) * rise;
                double spring=Math.Sqrt(body.elasticity);
                double pop=1+.22*spring*Bump(time,.115,.252,.407);
                double lift = (2 * r + Math.Min(p.gap, 1.14 * r)) * rise * pop * (1 - fall) * (1 - Clamp(p.blend));
                double share=1-Smooth(ink.offsetX/(.32*r))*(1-Smooth(t));
                if(ink.offsetX>0)
                    share=Lerp(share,1,Smooth(time/.096)*(1-Smooth(motion.actions.Sample(EditGesture.Save,now).age/96)));
                double lag=.38*r*arrive*(1-fall)*share;
                ink.offsetX=ink.offsetX*(1-share)+lag*motion.springValues.lagX;
                ink.lift=Lerp(ink.lift,lift,share)-lag*motion.springValues.lagY;
                ink.bead=Lerp(ink.bead,r*arrive,share);
                ink.boundX=Math.Max(ink.boundX,Math.Abs(ink.offsetX)+ink.bead);
                ink.dye=Lerp(ink.dye,arrive*(1-Smooth(fall)),share);
                ink.neck=Lerp(ink.neck,r*arrive*Math.Sin(Pi*Math.Sqrt(fall)),share);
                double anchor=Smooth(ink.all/.58)*Smooth(ink.handles/.52);
                tr.Translate(0,(.31 * lift * arrive * (1-ink.keys) + .22 * r * bounce)*(1-anchor));
                tr.Scale(1 + .56 * spring * bounce, 1 - .36 * spring * bounce);
                Paint(2 * r);
            }
        }

        static string AutoOutline(int a,int b)
        {
            // Either black or white alone would erase one end of this palette on a matching background.
            if(Math.Min(a,b)<55000 && Math.Max(a,b)>210000)return "#767676";
            return a+b>=300000?"#000000":"#ffffff";
        }

        double SampleShare(double released)
        {
            if(p.reaction<=0)return released;
            double share=PointerHistory.Picker(body.effect)?body.mix:0;
            for(int i=0;i<body.count;i++)
            {
                if(!PointerHistory.Picker(body.sources[i]))continue;
                double weight,shift;
                body.Source(i,body.toolProgress,body.mix,0,out weight,out shift);
                share+=weight;
            }
            return Lerp(released,Clamp(share),Smooth(p.reaction));
        }

        public void Draw(IntPtr bits, int width, int height, int stride, double scale, Motion m, Settings s, double now)
        {
            if (bits == IntPtr.Zero || width <= 0 || height <= 0 || stride < width * 4 || !(scale > 0)) return;
            this.bits = (byte*)bits; this.width = width; this.height = height; this.stride = stride;
            if(!s.shadowOn)DrawPointer(scale,m,s,now,this.bits);
            else DrawShadowed(scale,m,s,now);
        }

        void DrawPointer(double scale,Motion m,Settings s,double now,byte* foreground)
        {
            tr = new Transform { a = scale, d = scale, x = width * .5, y = height * .5 };
            var origin=tr;
            DrawShape(scale,m,s,now,foreground);
            if(ink.gather>0)
            {
                tr=origin;
                p=body.value;
                NoDrop(s.size*.5,m.actions.ban,ink.gather);
            }
            if(m.cues.label==null || m.cues.badge<.02)return;
            // The input indicator belongs to the hotspot, independent of every tool's transform.
            tr=origin;
            DrawBadge(m.cues,m.springValues,s.size*.5);
        }

        void DrawShape(double scale,Motion m,Settings s,double now,byte* foreground)
        {
            this.now = now; motion = m; settings = s; body = m.b; p = body.value;
            baseColor.Set(s.color); accent.Set(s.accent); disk.Set(s.diskColor);
            // Resolve the whole outline once. The sample can be outside the chosen palette.
            bool automatic=s.outline=="auto";
            string border=automatic ? adaptiveBorder ?? AutoOutline(baseColor.luma,accent.luma) : s.outline;
            paletteRim.Set(border);
            outline=paletteRim;
            opposing=automatic && border=="#767676";
            double released=m.picked>=0 && m.pickAt<=now && p.bar==0 && !s.reduced ? 1-Smooth((now-m.pickAt-195)/245) : 0;
            if(automatic && m.picked>=0)
            {
                // A moving sample must not switch the whole rim from black to white on a single grey level.
                double gap=Math.Abs(Picked().luma-outline.luma);
                double cover=1-Smooth((gap-26000)/46000);
                int contrast=opposing && adaptiveBorder==null ? (baseColor.luma<128000 ? 255 : 0) : 118;
                double sampleMix=cover*SampleShare(released);
                if(sampleMix>=1)border=contrast==118?"#767676":contrast==255?"#ffffff":"#000000";
                if(sampleMix>0)outline=outline.Mix(new Rgb(contrast,contrast,contrast),sampleMix);
            }
            Border=border;
            accent.accentShare=1;
            normal = p.ink <= 0 ? baseColor : p.ink >= 1 ? accent : baseColor.Mix(accent, Smooth(p.ink));
            samples = Math.Max(1, Math.Min(4, (int)Math.Ceiling(4 / scale)));
            unit = samples * scale; weight = 1.0 / (samples * samples);
            Springs v = m.springValues;
            double wheel = Norm(p.scrollX, p.scrollY);
            double diameter = Lerp(p.diameter, s.size, Smooth(Math.Max(wheel, p.typing) / .86));
            ink = new Ink { axis = p.axis, scrollX = p.scrollX, scrollY = p.scrollY };
            double r = Math.Max(.65, diameter * .5);
            double enter=Clamp(v.enter,-.32,1.12)*(1-Clamp(p.typing));
            double press=Clamp(v.press+Math.Max(0,enter),-.3,1.22), pop=Clamp(v.pop+Math.Max(0,-enter),-.4,1);
            double active = Clamp(Math.Max(Math.Max(p.cross, p.axis) / r,
                                  Math.Max(Math.Max(p.bar / (r * 2.4), wheel), Math.Max(p.typing, p.reaction))));
            double free = Smooth(p.tail) * (1 - Smooth(.8*active));
            if(p.bar>0)free*=1-Smooth(p.bar/(1.15*r));
            // Shorten the trail as the badge opens, without resetting its velocity on release.
            double nearby=Math.Max(m.actions.duplicate,Math.Max(m.volume.inner,m.cues.side));
            nearby=Math.Max(nearby,m.cues.system.lead);
            double detail=Math.Max(nearby,m.cues.badge),trailRoom=1;
            if(free>0 && detail>.15)
            {
                Vec end=m.trail[2];
                double dx=end.x-m.point.x,dy=end.y-m.point.y;
                double room=r*(.33+.32*Smooth(m.cues.badge)*(1-Smooth(nearby)));
                trailRoom=Lerp(1,room/Math.Sqrt(room*room+dx*dx+dy*dy),Smooth((detail-.15)/.56));
                free*=trailRoom;
            }
            double wake=Clamp((now-m.wakeAt)/600);
            double bloom=wake>0 && wake<.64 ? Math.Pow(Math.Sin(Pi*wake/.64),2) : 0;
            if (bloom>0) normal=normal.Mix(accent,.68*bloom);
            if(released>0 && p.reaction<=0)normal=normal.Mix(Picked(),released);
            if (s.diskOn && s.backing>0 && m.faded<1)
            {
                bool sleeping = body.effect == "sleep";
                double breathing = sleeping && !s.reduced ? Math.Sin((now - body.started) * .00235) : 0;
                double halo = 1 - .12 * press + .14 * pop - (sleeping ? (.17 - .08 * breathing) * Clamp(p.reaction) : 0);
                var anchor=tr;
                if(s.liveHalo && !s.reduced && (v.haloX!=0 || v.haloY!=0))
                {
                    double lag=Norm(v.haloX,v.haloY);
                    double drift=lag/Math.Sqrt(1+lag*lag)*free*(1-Clamp(p.ink));
                    double angle=Math.Atan2(v.haloY,v.haloX);
                    tr.Rotate(angle);
                    tr.Translate(.16*s.diskSize*drift,0);
                    tr.Scale(1+.25*drift,1-.13*drift);
                }
                Capsule(0, 0, 0, halo * (1+.24*bloom) * s.diskSize * .5, disk, 0, s.backing * .01*(1-.22*m.relaxed)*(1-m.faded));
                tr=anchor;
            }
            if(s.shadowOn)
            {
                bits=foreground;
                covered=new Tile {left=width,top=height};
            }
            bool detach=false;
            if(m.cues.direction!=0 && (m.cues.side>.01 || m.cues.fromTyping>0))
            {
                // A new shortcut inherits the visible fold until the side bead has returned.
                if(m.cues.foldText && (p.reaction<=0 || body.clipboard || body.effect=="paste") &&
                   (wheel==0 || p.reaction>0 || m.cues.fromTyping>0 || p.bar>0 && m.actions.ShortcutWeight(now)>0) && (p.axis<=0 || p.bar>0 && p.typing==0) && p.cross<=0 &&
                   m.handoff.path==null && m.actions.typingTarget==EditGesture.None)
                    ink.nav=Math.Max(.0001,m.cues.side);
                else if(m.cues.foldText)detach=true;
                else DrawNavigation(m.cues,v,r);
            }
            if(m.cues.system.active)DrawSystemCue(m.cues.system,v,s.size*.5);
            if(m.volume.active)
            {
                var anchor=tr;
                double volumeLag=.21*s.size*Clamp(m.volume.inner);
                tr.Translate(volumeLag*Math.Max(-.53,v.lagX),volumeLag*v.lagY);
                VolumeAccent(m.volume,s.size*.5);
                tr=anchor;
            }
            if(m.web.Active && BrowserAccent(m.web,s.size*.5))return;
            double landed=m.handoff.path=="text"?Smooth((m.handoff.ms-180)/175)*(1-Smooth(m.handoff.settle)):0;
            if(p.bar>0 && !s.reduced)
            {
                double overlap=Math.Max(Math.Max(p.axis/r,wheel),Math.Max(p.typing,p.reaction));
                ink.selection=Lerp((1-Smooth(2*overlap))*Smooth(p.bar/(2*r)),1,landed)*Clamp(press-.68*pop,-.32,1.2);
                if(m.cues.direction!=0 && m.cues.foldText)ink.selection*=1-m.cues.TextFold(now);
            }
            double ringProgress=(now-m.ringAt)/440;
            if (ringProgress>=0 && ringProgress<1 && now<m.ringEnd)
            {
                double eased=1-Math.Pow(1-ringProgress,3);
                double orbit=m.ringSize*(1+1.23*m.ringPower+1.58*eased);
                double rim=m.ringSize*m.ringPower*(.41-.19*eased);
                double e=orbit+rim,sweep=Pi*m.ringSweep;
                if(rim>0 && sweep>0)Stroke(Bounds(-e,-e,e,e),0,rim,accent,Math.Min(settings.edge,.39*rim),
                       m.ringPower*(1-Smooth(ringProgress))*Smooth((m.ringEnd-now)/116),orbit,sweep-Pi/2,sweep);
            }
            if(m.actions.ban>0 && m.actions.badgeDrag && p.reaction>0)
            {
                string mark=body.count==0?body.effect:body.sources[0];
                if(mark=="aeLayerMove" || mark=="prCursorID-5")ink.dragMark=mark;
            }
            if(m.actions.ban>0 && m.actions.ban<.92 && ink.dragMark==null)
            {
                // A retarget can leave the caret, handles and resize axis visible together.
                double mixed=p.cross>0?Math.Max(Math.Min(p.axis+p.cross,p.bar),Math.Min(p.axis,p.cross))/r:0;
                double mass=Math.Max(Math.Max(mixed,Math.Max(wheel,p.typing)),Math.Max(p.reaction,m.actions.duplicate));
                mass=Math.Max(mass,Math.Max(Math.Max(m.cues.foldText?m.cues.side:0,m.cues.fromTyping),m.actions.ShortcutWeight(now)));
                if(ringProgress>=0 && ringProgress<1 && now<m.ringEnd)
                    mass=Math.Max(mass,m.ringPower*(1-Smooth(ringProgress))*Smooth((m.ringEnd-now)/116));
                mass=Math.Max(mass,Math.Max(Clamp(p.blend),Math.Max(bloom,Math.Abs(v.heft))));
                if(p.axis>0 && p.bar==0)mass=Math.Max(mass,Math.Abs(body.velocity.angle)*.012*Clamp(p.axis/r));
                if(m.handoff.path!=null)mass=1;
                if(free>0)mass=Math.Max(mass,free*Norm(m.trail[2].x-m.point.x,m.trail[2].y-m.point.y)/r);
                double closed=m.actions.ban/.92;
                ink.gather=Smooth(mass/(.095+.14*closed))*(1-closed);
                if(p.reaction>0)
                {
                    // A third tool can arrive while a corner sign is still travelling.
                    double share=BlockMark(body.effect)?body.mix:0;
                    string mark=body.effect;
                    for(int i=0;i<body.count;i++)
                    {
                        if(!BlockMark(body.sources[i]))continue;
                        double portion,shift;
                        body.Source(i,body.toolProgress,body.mix,body.lead,out portion,out shift);
                        if(portion>share){share=portion;mark=body.sources[i];}
                    }
                    ink.blockShare=Smooth((share*p.reaction-.44)/.5);
                    ink.blockShare*=Math.Max(Smooth(m.actions.ban/.15),Smooth((share*p.reaction-.9)/.1));
                    if(ink.blockShare>0)ink.blockMark=mark;
                }
                if(ink.gather>0)
                {
                    double size=body.effect=="right" && p.reaction>0?1:1-.42*closed*closed;
                    tr.Scale(size,size);
                }
            }
            if(ActionAccent(m.actions,s.size*.5))return;
            double tap = 1 - Clamp(Math.Max(Math.Max((p.axis + p.cross) / r,p.bar/(2.4*r)), Math.Max(wheel, p.typing)));
            if(m.handoff.path!=null)tap*=Smooth(Math.Max(m.handoff.settle,(m.handoff.ms-155)/195));
            if (Motion.Adobe(body.effect) || body.effect=="longPress")
                tap *= 1-Clamp(p.reaction);
            tap*=1-m.ReleaseWeight(now);
            double pressScale = 1 + tap * (1-landed) * (-.16 * press + .18 * pop);
            tr.Scale(pressScale, pressScale);
            double contact=Smooth(p.tail)*(1-active);
            double deformation=s.otherDeform*.01;
            // Fade out directional strain on contact. Keep slider travel on its own axis.
            double strain=deformation*(1-Smooth(2*press));
            if(p.wheelSquash!=0 && contact>0)
            {
                double squeeze=p.wheelSquash*contact*Math.Min(1,strain);
                double squeezeScale=squeeze>0?1+squeeze:1/(1-squeeze);
                tr.Scale(squeezeScale,1/squeezeScale);
            }
            double pullX=v.pullX*strain,pullY=v.pullY*strain,stretch=Norm(pullX,pullY);
            if(stretch>.18)
            {
                double limit=(.18+.12*Math.Tanh((stretch-.18)/.12))/stretch;
                pullX*=limit;pullY*=limit;
            }
            // Braking deforms the free dot, never the hotspot of a held drag.
            if (contact>0 && (v.brakeX!=0 || v.brakeY!=0 || v.recoil!=0))
            {
                double x=v.brakeX-m.recoilX*v.recoil,y=v.brakeY-m.recoilY*v.recoil;
                double k=contact/Math.Sqrt(1+(x*x+y*y)/.0529);
                tr.Apply(1+k*x,k*y,k*y,1-k*x);
            }
            if (wake>=0 && wake<1)
            {
                double impulse=.54*Math.Sin(2.5*Pi*wake)*Math.Pow(1-wake,1.55);
                double x=m.wakeX,y=m.wakeY;
                tr.Scale(1+.28*bloom,1+.28*bloom);
                tr.Apply(1+impulse*(x*x-.48*y*y),1.48*impulse*x*y,1.48*impulse*x*y,1+impulse*(y*y-.48*x*x));
            }
            if (p.blend > 0 && m.handoff.path == null)
            {
                double bend = .19 * Clamp(p.blend) * (1 - .64 * active);
                tr.Rotate(p.heading); tr.Scale(1 + bend, 1 - .23 * bend); tr.Rotate(-p.heading);
            }
            // Give the detached bead the same press and bend as the folded version on the previous frame.
            if(detach)
            {
                r=DrawNavigation(m.cues,v,r);
                diameter=2*r;
            }
            double xx = v.xx * active * strain, xy = v.xy * active * strain, yy = v.yy * active * strain;
            if (m.handoff.path != null)
            {
                DrawHandoff(m.handoff, s.size * .5, xx, xy, yy);
                return;
            }
            if (ink.nav>0)
            {
                WriteTransition(RollRadius(r),xx,xy,yy,p.typing==0?free:0,pressScale);
                return;
            }
            if(m.actions.typingTarget!=EditGesture.None)TypingShortcut(m.actions,s.size*.5,xx,xy,yy);
            else if((body.clipboard || body.effect=="paste") && p.typing>0 && p.reaction>0 && p.reaction<.88)
            {
                // The two outer typing beads become the clipboard pair, absorbing the centre bead.
                if(p.bar>0 && body.goal.typing>0)
                {
                    // A third action can leave the typing beads partway through the caret turn.
                    var saved=ink;
                    var basis=tr;
                    PrepareText(r,xx,xy,yy,0);
                    for(int i=0;i<3;i++)
                    {
                        var g=glyphs[i];
                        glyphs[i].x=g.x*ink.ny-g.y*ink.nx;
                        glyphs[i].y=g.y*ink.ny+g.x*ink.nx;
                    }
                    tr=basis;
                    ink=saved;
                }
                else TypingLayout(r,Clamp(p.typing+p.reaction),now*.008,0,xx,xy,yy);
                ink.keys=Math.Min(Smooth(p.typing/(.44*(p.typing+p.reaction))),1-Smooth((p.reaction-.52)/.36));
                // The raster bounds rotate with the clipboard axis, the typing beads stay upright.
            }
            if (p.reaction > 0)
            {
                if(m.actions.duplicate>0 && body.count==0 && body.effect!="prCursorID-5" && (Motion.Adobe(body.effect) || body.effect=="busy"))
                {
                    var copy=CopyBead(m.actions.duplicate);
                    double dot=s.size*.5;
                    Capsule(dot*copy.x,dot*copy.y,0,dot*copy.w,normal.Mix(accent,copy.tint),Math.Min(s.edge,.46*dot*copy.w));
                }
                if(body.effect=="longPress" || body.effect=="busy")xx=xy=yy=0;
                else if(Motion.Adobe(body.effect))
                {
                    double flex=.68;
                    if(p.bar>0 && Motion.NumberTool(body.effect))flex*=1-Smooth(CaretShare());
                    if(p.typing>0)flex*=1-Smooth(p.typing/(p.typing+p.reaction));
                    xx*=flex;xy*=flex;yy*=flex;
                    if(body.effect=="aeLayerMove" || body.effect=="prCursorID-5" ||
                        body.effect=="aeSlip" || body.effect=="prSlip" || body.effect=="prSlipNA" ||
                        body.effect=="prSlide" || body.effect=="prSlideNA") xy=0;
                    if(body.effect=="aeHand" || body.effect=="prHand" || body.effect=="prFist")
                    {
                        xx+=pullX*.54;yy-=pullX*.54;
                    }
                }
                tr.Apply(1 + xx - .34 * yy, 1.34 * xy, 1.34 * xy, 1 + yy - .34 * xx);
                ReactionShape(r,pressScale,trailRoom);
                return;
            }
            if (p.typing > 0 && (ink.keys==0 || body.goal.typing>0))
            {
                if(ink.keys>0)Array.Copy(glyphs,shortcutKeys,3);
                if (p.bar > 0) WriteTransition(r,xx,xy,yy);
                else TypingDots(r, xx, xy, yy);
                return;
            }
            diameter = Math.Max(2, diameter);
            Smear(free,pressScale);
            if (active < .001 && p.blend == 0 && ink.lift==0 && ink.all==0 && ink.search==0 && ink.keys==0)
            {
                double edge=Math.Min(settings.edge,diameter*.23);
                if(ink.trail.count==0)Capsule(0,0,0,diameter*.5,normal,edge);
                else DrawCurve(ink.trail,diameter*.5,edge);
                return;
            }
            if (p.axis != 0 || p.cross != 0)
            {
                // Ease from an aligned resize pair into freely moving beads.
                double rigid=body.rigidity, spin=body.velocity.angle*body.velocity.angle;
                double lift = .18 * (xx + yy);
                // Widen the spacing under load without rotating a held pair or changing bead size.
                double tension=.75*Clamp(press)*(v.xx+v.yy)*deformation;
                if(p.cross>0 && !settings.weightOn)tension*=1-Clamp(p.grip);
                ink.xx=ink.yy=tension;
                ink.axis *= 1 + .18 * Math.Max(0,press) + rigid*(.52*Math.Max(0,xx+yy)+.105*deformation*spin/(spin+64));
                if(m.actions.onTrack || m.actions.slider>0)
                    ink.axis*=1+1.6*m.actions.slider*deformation;
                else
                {
                    ink.xx += (xx+lift+pullX*.64)*(1-rigid);
                    ink.xy = (xy+pullY*.64)*(1-rigid);
                    ink.yy += (yy+lift-pullX*.64)*(1-rigid);
                }
                if(p.cross>0)
                {
                    double heft=v.heft*Math.Min(1,deformation);
                    ink.xx-=.44*heft;ink.yy+=heft;
                }
            }
            if (wheel != 0)
            {
                double lift = .25 * (xx + yy);
                var tail=ink.trail;
                double gather=1/(1+(tail.endX*tail.endX+tail.endY*tail.endY)/(r*r*2.25));
                double align=Smooth(p.axis/(.74*r));
                ink.scrollX = Lerp(gather*(p.scrollX * (1 + xx + lift) + p.scrollY * xy),p.scrollX,align);
                ink.scrollY = Lerp(gather*(p.scrollY * (1 + yy + lift) + p.scrollX * xy),p.scrollY,align);
            }
            else if (p.bar<=0 && p.axis==0 && p.cross==0) tr.Apply(1 + xx - .34 * yy, 1.34 * xy, 1.34 * xy, 1 + yy - .34 * xx);
            Paint(diameter,press);
        }
    }
}
