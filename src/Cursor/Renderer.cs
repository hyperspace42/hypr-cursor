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
        Rgb baseColor, normal, accent, disk, outline;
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
        readonly Glyph[] glyphs = new Glyph[3];

        // Per-draw additions to the shared Pose. Never mutate the spring simulation while painting.
        struct Ink
        {
            public double axis, xx, xy, yy, scrollX, scrollY;
            public double duplicate, lift, offsetX, bead, dye, neck;
            public double focus, reach;
            public double selection,all,handles,search,lens,aperture,stick;
            public double keys,reachX;
            public bool dots;
            public double clip;
            public double nx, ny, boundX, boundY, rhythm, glue, retire;
            public Contour trail;
            public ActionMotion.Sweep history;
        }
        Ink ink;

        // Catch up before pan (.75) and typing (.8) can hand off to their exit paths.
        static double FollowPair(double t) { return .2+.8*Smooth(t/.74); }

        // A switch can start before either the caret or the numeric tool has fully opened.
        double CaretShare()
        {
            return p.bar/(p.bar+Clamp(p.reaction)*6.8*Math.Sqrt(settings.size/6));
        }

        double CaretStem(ref double radius)
        {
            double pinch=ink.selection*Math.Min(1,settings.otherDeform*.01);
            radius*=1+.14*pinch;
            return Math.Max(0,p.bar)*(1-.26*pinch);
        }

        void Paint(double diameter, double press = 0)
        {
            double grip = Clamp(p.grip);
            double r = Math.Max(1, diameter * .5), stem = CaretStem(ref r);
            if(stem>0 && ink.trail.count>0)
                stem/=1+(ink.trail.endX*ink.trail.endX+ink.trail.endY*ink.trail.endY)/(2.25*r*r);
            double extent = stem / (6.8 * Math.Sqrt(settings.size / 6));
            double axis = Math.Max(0, ink.axis), cross = Math.Max(0, p.cross), span = axis + cross;
            double cos = Math.Cos(p.angle), sin = Math.Sin(p.angle);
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
            double wheel = scrolling ? 12.4 * Math.Pow(r / 3, .55) * settings.scrollSize * .01 * travel * (.86 + .34*rush) : 0;
            bool pair = scrolling && xSpan > .001 && cross == 0;
            bool writing = scrolling && (stem>0 || ink.clip>0);
            double axial=ink.clip>0 ? Smooth(1-p.angle*4/Pi) : 0;
            double pickup=Clamp(1.12*p.pickup);
            double separate=Lerp(ink.clip*(r+p.gap*.5),pickup*(r+Math.Max(1.5,p.gap*.5)),axial);
            double bar = stem*(1-Smooth(ink.clip/.78)) +
                (writing ? wheel*.5 : ink.dots ? p.typing*6.8*Math.Sqrt(settings.size/6) : 0);
            double beadY=separate+(writing?wheel*.5:0);
            // Shift the pair by half its span so the dark bead stays exactly on the hotspot.
            double shift=separate*axial, beadTint=Lerp(1,Smooth(pickup*2),axial);
            double waist=Math.Min(beadY,ink.glue*8*(1-axial*pickup)+r*axial*4*pickup*(1-pickup));
            double direct=ink.clip>0 ? Smooth(p.caretPaste) : 0;
            double slide=p.pickup*(.56+.44*p.pickup);
            double landed=direct>0 ? Smooth((slide-.84)/.16) : 0;
            double charge=direct>0 ? Smooth(ink.clip/(.8+.2*landed)) : 0;
            double unwind=landed*(1-charge);
            double cushion=1.6*r*unwind*charge*charge;
            double relief=charge*(1-.5*unwind);
            double lift=charge*(1-Smooth(slide/.83));
            double landing=-stem-1.6*r*lift+1.87*stem*slide+cushion;
            // Expand the moving band into the exact resting gradient of the caret.
            double bandY=Lerp(landing,-1.11*(stem+r),unwind);
            double dropY=Lerp(landing,bandY,.78);
            double bandWidth=Lerp(1.46*r,stem+r,unwind*(1+.5*charge));
            double top=-stem+1.24*r*lift, bottom=stem*(1-.09*lift)+cushion;
            double stemCos=cos,stemSin=sin;
            if(ink.clip>0 && writing)
            {
                double tilt=p.angle*extent/(extent+travel);
                stemCos=Math.Cos(tilt);stemSin=Math.Sin(tilt);
            }
            double sideSign=p.wheelSide==0 ? 1 : p.wheelSide;
            double turnCos=1,turnSin=0;
            double turn=p.wheelTurn;
            if(writing || pair)turn+=Math.Atan2(uy*p.scrollX-ux*p.scrollY,ux*p.scrollX+uy*p.scrollY);
            if (writing)
            {
                double bearing=turn*travel/(travel+extent+ink.clip);
                turnCos=Math.Cos(bearing);turnSin=Math.Sin(bearing);
                ux=0;uy=sideSign;
            }
            double progress = pair ? travel / (travel + xSpan / (r + p.gap * .5)) : 0;
            if (pair)
            {
                double angle = p.angle + turn * progress;
                ux = sideSign * Math.Cos(angle); uy = sideSign * Math.Sin(angle);
            }
            double gather = scrolling && !writing && !pair ? Smooth(p.tail) * (1 - depth) : 0;
            double dyePeak = 1 - Clamp(p.reverse);
            double direction = 2*dyePeak - 1;
            // Narrow the moving gradient when both sides of its peak are visible.
            double alignment = direction*direction;
            double dyeFocus = 1 + .36*(1-alignment*alignment);
            var trail=ink.trail;
            // Bend towards the moving hotspot. The signed cross product also survives a dye reversal.
            double steer=0;
            if (scrolling && trail.count>0 && !writing && !pair && settings.otherDeform>0)
            {
                double across=(uy*trail.endX-ux*trail.endY)/r;
                steer=1.28*Math.Tanh(across*1.1*settings.otherDeform*.01)*direction;
                double c=Math.Cos(steer),sine=Math.Sin(steer),tx=ux;
                ux=tx*c-uy*sine; uy=tx*sine+uy*c;
            }
            double bias = direction * (.048 + .105 * steer * steer);
            double half=pair?xSpan:ink.reach;
            if(ink.focus>0)
            {
                // Zoom out turns towards the horizontal. Zoom in gathers along the original axis.
                if(ink.reach>0)
                {
                    double angle=Math.Atan2(uy,Math.Abs(ux))*(1-ink.focus*Smooth(ink.reach/(.42*r)));
                    ux=(ux<0?-1:1)*Math.Cos(angle);uy=Math.Sin(angle);
                }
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
                bool pairExit=p.reaction>0 && (body.effect=="copy" || body.effect=="cut");
                fold=pairExit?Smooth(outwards/.9):0;
                reveal=Smooth(ink.all/.58)*Smooth(ink.handles/(pairExit?.26:.52));
                handle=Lerp(.65*dot,r,fold);
                halfHeight=Lerp(bar,1.08*dot,Smooth(ink.all))*(1-fold)*(1-.66*ink.search);
                bandHeight=.494*dot-r*Smooth(fold/.9);
                spread=ink.all*(1.5*dot+.4*p.gap)*(1-.76*ink.search);
                if(pairExit)
                {
                    double angle=body.effect=="cut"?Pi*.25*fold:0;
                    double reach=Lerp(spread,r+p.gap*.5,fold);
                    spread=reach*Math.Cos(angle);
                    splitY=reach*Math.Sin(angle);
                }
                else spread*=1-.78*outwards;
                ink.boundX=Math.Max(ink.boundX,spread+handle);
                ink.boundY=Math.Max(ink.boundY,halfHeight+handle+splitY);
            }
            double shaftRadius=.265*settings.size,innerEdge=0;
            double rimJoin=ink.keys>0?.52*r*Math.Sin(Pi*ink.search):0;
            double lensStem=ink.search>0 && bar>0 && xSpan<=.001?Smooth(ink.search/.23)*Smooth(bar/r)*
                (1-Smooth(Math.Max(Math.Max(reveal,ink.keys),Math.Max(depth,Math.Max(ink.clip,p.typing))))):0;
            if(ink.search>0)
            {
                double limit=Math.Max(ink.lens,ink.stick*Math.Sqrt(.5)+shaftRadius);
                ink.boundX=Math.Max(ink.boundX,limit);
                ink.boundY=Math.Max(ink.boundY,limit);
            }
            if((ink.clip>0 || ink.dots) && (ink.search>0 || reveal>0))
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
            if(ink.keys>0)edge=Lerp(edge,Math.Min(settings.edge,.46*glyphs[1].size)*unit,ink.keys*(1-Smooth(ink.all)));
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
            double wheelMix = Clamp(travel * 2.4 + gather), wheelTint = pair ? progress : depth * (1 - .5 * gather);
            wheelMix=Lerp(wheelMix,1,ink.focus);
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
                            double stemX=x,stemY=y,d,tint=0;
                            if(ink.clip>0) { stemX=x*stemCos-y*stemSin; stemY=x*stemSin+y*stemCos; }
                            if (!two) d = Norm(stemX, Math.Max(0, Math.Abs(stemY) - bar));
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
                            if (ink.lift != 0 || ink.offsetX != 0)
                            {
                                double incoming = Norm(x-ink.offsetX, y + ink.lift) + r - ink.bead;
                                tint = Smooth(.5 + (d - incoming) / r) * ink.dye;
                                d = Join(d, incoming, ink.neck);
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
                                d = Lerp(d,Norm(x,offset),ink.rhythm)-ink.glue;
                                tint=Lerp(tint,beadTint*Smooth(.5-(y+shift)/r*.63),ink.rhythm);
                                if (direct>0)
                                {
                                    double shaft=Norm(stemX,stemY-Clamp(stemY,top,bottom))+.09*r*relief;
                                    double bead=Norm(stemX,stemY-dropY)-.24*r*relief;
                                    double pigment=Smooth(1.45-Math.Abs(stemY-bandY)/bandWidth);
                                    d=Lerp(d,Join(shaft,bead,.84*r*relief),direct);
                                    tint=Lerp(tint,Lerp(Smooth(.34-stemY/(stem+r)),pigment,charge+unwind*(1-unwind)),direct);
                                }
                            }
                            if (ink.dots)
                            {
                                d += ink.retire;
                                for (int k = 0; k < 3; k++)
                                {
                                    Glyph dot = glyphs[k];
                                    double a = x - dot.x, b = y - dot.y;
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
                                double f = .5 + direction * (position-.5);
                                double colorAt=ink.focus>0 ? Clamp(.5+(along+.5*(back-front))/ramp) : position;
                                double pigment = 1 - Math.Abs(colorAt-dyePeak)*dyeFocus;
                                double thickness = r * depth * (1-ink.focus) * ((.23+.03*rush)*Smooth((f-.18)/.78)+.042*Smooth(1-f/.4));
                                if (writing) d -= thickness;
                                else
                                {
                                    double offset = Lerp(along-station,along*roundAxis,rounding);
                                    double stroke = Norm(side,offset) - thickness*(1-rounding);
                                    if (neck > 0) stroke = Join(stroke, Norm(side, Math.Abs(along) + split), neck);
                                    d = pair ? stroke : Lerp(d, stroke, wheelMix);
                                }
                                if (pair && ink.duplicate != 0) tint = ink.duplicate * Smooth(.5 + along * sideSign / r * .63);
                                double dye = Smooth(pigment * 1.32 - .12);
                                tint = Lerp(tint, dye, wheelTint);
                                if(ink.focus>0)tint=Lerp(tint,1,ink.focus);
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
                                double dx=Math.Abs(ax)-spread;
                                double end=Norm(dx,Math.Max(0,Math.Abs(ay+(ax<0?-splitY:splitY))-halfHeight))-handle;
                                // The flat band runs behind both handles. Only its exposed span is visible.
                                double band=Math.Max(dx,Math.Abs(ay)-bandHeight);
                                d=Lerp(d,Math.Min(end,band)+r,reveal);
                                double color=Clamp(.5+(dx+handle)*unit-edge);
                                tint=Lerp(tint,Lerp(color,ax<0?0:1,fold),reveal);
                            }
                            double rim=0;
                            if(ink.keys>0)
                            {
                                Glyph mid=glyphs[1];
                                double form=Norm(Math.Max(0,Math.Abs(ax)-ink.reachX),Math.Max(0,Math.Abs(ay-mid.y)-mid.h))-mid.size;
                                double color=mid.tint;
                                for(int k=0;k<=2;k+=2)
                                {
                                    Glyph dot=glyphs[k];
                                    double limb=Norm(ax-dot.x,Math.Max(0,Math.Abs(ay-dot.y)-dot.h))-dot.size;
                                    color=Lerp(color,dot.tint,Clamp(.5-limb*unit-edge));
                                    if(ink.search>0)rim=k==0?limb:Math.Min(rim,limb);
                                    else form=Math.Min(form,limb);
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
                                if(ink.keys>0)face=Lerp(face,Join(face,rim,rimJoin),ink.keys);
                                double along=(ax+ay)*Math.Sqrt(.5);
                                double shaft=Norm((ax-ay)*Math.Sqrt(.5),along-Clamp(along,0,ink.stick))-Math.Min(shaftRadius,ink.stick);
                                d=r+(ink.stick>0?Math.Min(face,shaft):face);
                                if(ink.aperture>0 && r+ink.aperture-radial>d)
                                {
                                    d=r+ink.aperture-radial;
                                    line=innerEdge;
                                }
                                tint=Lerp(tint,Clamp(.5-face*unit-edge),ink.search);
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

        void TypingLayout(double r, double t, double time, double blend, double xx, double xy, double yy)
        {
            double pulse = body.typing == 1 ? .245 * t : 0;
            double center = pulse>0 ? r*(1+pulse*TypingBeat(1,time,0)) : r;
            for (int i = -1; i <= 1; i++)
            {
                double beat = TypingBeat(body.typing,time,i), size = r * (1 + pulse * beat);
                double dx = i * (size + center + p.gap) * t;
                if(i==1)dx*=FollowPair(t);
                double dy = body.typing == 0 ? (1-2*beat) * r * .82 * t : 0;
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

        void WriteTransition(double r,double xx,double xy,double yy)
        {
            double full = 6.8 * Math.Sqrt(settings.size / 6);
            double amount = p.typing + p.bar / full, t = Clamp(p.typing / amount);
            double turn = Lerp(t, Smooth(t), .36) * Pi / 2;
            ink.dots = true;
            ink.nx = Math.Sin(turn); ink.ny = Math.Cos(turn);
            ink.rhythm = Smooth((t - .15) / .85);
            // Thin the entire spine between its two tips, without leaving a stump on the middle dot.
            ink.glue = .56 * r * Math.Sin(t * Pi)*Clamp(amount);
            ink.retire = 1.65 * r * Smooth((t - .12) / .61)*Clamp(amount);
            double flex=Smooth(t),lift=.12*(xx+yy);
            TypingLayout(r,1,now*.008,0,(xx+lift)*flex,xy*flex,(yy+lift)*flex);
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
            tr.Rotate(turn);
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

        void ReactionShape(double r,double pressScale)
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
                double work=Smooth(p.background), curl=work*(1-work);
                // The satellite retains its volume as it falls in. Its velocity survives a change of target.
                double carry=reduced?0:t*(1-t)*Smooth(-body.velocity.reaction*.21)*Clamp(settings.otherDeform*.01);
                double bead=t+carry;
                double span=(t+.55*carry)*r*2.52, orbit=span*(1-.25*curl), angle=reduced?.75:time*4.65;
                double ux=Math.Sin(angle-.46*curl),uy=-Math.Cos(angle-.46*curl);
                double pivot=orbit-span*.5*(1-work);
                tr.Translate(pivot*Math.Sin(angle)-orbit*ux,-pivot*Math.Cos(angle)-orbit*uy);
                double lx=motion.springValues.lagX*r*t,ly=motion.springValues.lagY*r*t;
                double inward=Math.Min(0,ux*lx+uy*ly);
                ink.offsetX=ux*(orbit-.86*inward)+lx;
                ink.lift=-(uy*(orbit-.86*inward)+ly);
                ink.boundX=Math.Abs(ink.offsetX)+r;
                ink.neck=r*bead*.97;
                ink.bead=r*bead*Lerp(.93,.65,work);
                ink.dye=bead;
                Vec end=motion.trail[2];
                double dx=end.x-motion.point.x,dy=end.y-motion.point.y;
                double alignment=(dx*ux+dy*uy)/Math.Max(r,Norm(dx,dy));
                Smear(Smooth(p.tail)*(1-.8*t*Smooth((alignment-.24)/.76)),pressScale);
                Paint(2*r*(1-.07*t*(1-work)+.38*carry*Smooth((.59-t)/.33)));
            }
            else if (body.clipboard)
            {
                ink.clip=t;
                ink.glue=.16*r*Math.Sin(Pi*t);
                ink.rhythm=Smooth(t/.94);
                tr.Rotate(p.angle);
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
                Stroke(Bounds(-extent, -extent, extent, extent), 0, stroke*.5, accent, 0, opacity, extent-stroke*.5);
                Capsule(0, 0, 0, r, normal, edge);
            }
            else if (kind == "middle" || kind == "pan")
            {
                bool pan = kind == "pan";
                double spin = reduced || pan ? 0 : Math.Exp(-time * 9.5) * Math.Cos(time * 16);
                double sweep = reduced || pan ? 1 : Smooth(time / .225);
                double reach = r * (pan ? 1.16 + 1.28 * t : 1.84 + .32 * t);
                double angle = t * (pan ? .21 : .14 + .72 * sweep), width = (pan ? .44 : .48) * r * t;
                double retreat = body.goal != null && body.goal.reaction == 0 ? 1 - t : 0;
                double extent = reach + width;
                Tile tile = Bounds(-extent, -extent, extent, extent);
                for (int i = 0; i < (pan ? 4 : 2); i++)
                {
                    double mid = pan ? i * Pi / 2 : (2 * i - 1) * Pi / 2 - 1.04 * spin - .41 * (1 - sweep) + retreat * .87;
                    double phase=pan && i%2==1 ? FollowPair(t) : 1;
                    double w=width*phase;
                    Stroke(tile, 0, w, accent, Math.Min(edge, w * .38), 1, reach, mid, angle*phase);
                }
                Capsule(0, 0, 0, r, normal, edge);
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
                double arrive = t * rise;
                ink.lift = (2 * r + Math.Min(p.gap, 1.14 * r)) * rise * (1 - fall) * (1 - Clamp(p.blend));
                ink.bead = r * arrive;
                ink.dye = arrive * (1 - Smooth(fall));
                ink.neck = r * arrive * Math.Sin(Pi * Math.Sqrt(fall));
                tr.Translate(0, .31 * ink.lift * arrive + .22 * r * bounce);
                tr.Scale(1 + .3 * bounce, 1 - .16 * bounce);
                Paint(2 * r);
            }
        }

        static string AutoOutline(int a,int b)
        {
            // Either black or white alone would erase one end of this palette on a matching background.
            if(Math.Min(a,b)<55000 && Math.Max(a,b)>210000)return "#767676";
            return a+b>=300000?"#000000":"#ffffff";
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
            this.now = now; motion = m; settings = s; body = m.b; p = body.value;
            baseColor.Set(s.color); accent.Set(s.accent); disk.Set(s.diskColor);
            // Resolve the whole outline once. The sample can be outside the chosen palette.
            string border=s.outline=="auto" ? AutoOutline(baseColor.luma,accent.luma) : s.outline;
            if(s.outline=="auto" && m.picked>=0)
            {
                int sample=Picked().luma;
                int rim=border=="#767676"?118000:border=="#ffffff"?255000:0;
                if(Math.Abs(sample-rim)<62000)
                    border=rim==118000?(sample>=118000?"#000000":"#ffffff"):"#767676";
            }
            if(s.outline=="auto" && m.picked<0 && adaptiveBorder!=null)border=adaptiveBorder;
            Border=border;
            outline.Set(border);
            opposing=border=="#767676" && s.outline=="auto";
            accent.accentShare=1;
            normal = p.ink <= 0 ? baseColor : p.ink >= 1 ? accent : baseColor.Mix(accent, Smooth(p.ink));
            tr = new Transform { a = scale, d = scale, x = width * .5, y = height * .5 };
            samples = Math.Max(1, Math.Min(4, (int)Math.Ceiling(4 / scale)));
            unit = samples * scale; weight = 1.0 / (samples * samples);
            Springs v = m.springValues;
            double wheel = Norm(p.scrollX, p.scrollY);
            double diameter = Lerp(p.diameter, s.size, Smooth(Math.Max(wheel, p.typing) / .86));
            ink = new Ink { axis = p.axis, scrollX = p.scrollX, scrollY = p.scrollY };
            double r = Math.Max(.65, diameter * .5);
            double press = Clamp(v.press, -.3, 1.22), pop = Clamp(v.pop, -.4, 1);
            double active = Clamp(Math.Max(Math.Max(p.cross, p.axis) / r,
                                  Math.Max(Math.Max(p.bar / (r * 2.4), wheel), Math.Max(p.typing, p.reaction))));
            double free = Smooth(p.tail) * (1 - Smooth(.8*active));
            if(p.bar>0)free*=1-Smooth(p.bar/(1.15*r));
            double wake=Clamp((now-m.wakeAt)/600);
            double bloom=wake>0 && wake<.64 ? Math.Pow(Math.Sin(Pi*wake/.64),2) : 0;
            if (bloom>0) normal=normal.Mix(accent,.68*bloom);
            if(m.picked>=0 && m.pickAt<=now && now-m.pickAt<440 && !s.reduced && p.reaction<=0)
                normal=normal.Mix(Picked(),1-Smooth((now-m.pickAt-195)/245));
            if (s.diskOn && s.backing>0 && m.faded<1)
            {
                bool sleeping = body.effect == "sleep";
                double breathing = sleeping && !s.reduced ? Math.Sin((now - body.started) * .00235) : 0;
                double halo = 1 - .12 * press + .14 * pop - (sleeping ? (.17 - .08 * breathing) * Clamp(p.reaction) : 0);
                Capsule(0, 0, 0, halo * (1+.24*bloom) * s.diskSize * .5, disk, 0, s.backing * .01*(1-.22*m.relaxed)*(1-m.faded));
            }
            if(s.shadowOn)
            {
                bits=foreground;
                covered=new Tile {left=width,top=height};
            }
            if(m.volume.active)VolumeAccent(m.volume,s.size*.5);
            if(m.web.action!=WebAction.None && BrowserAccent(m.web,s.size*.5))return;
            if(p.bar>0 && !s.reduced)
            {
                double overlap=Math.Max(Math.Max(p.axis/r,wheel),Math.Max(p.typing,p.reaction));
                ink.selection=(1-Smooth(2*overlap))*Smooth(p.bar/(2*r))*Clamp(press-.68*pop,-.32,1.2);
            }
            if(ActionAccent(m.actions,s.size*.5))return;
            double ringProgress=(now-m.ringAt)/440;
            if (ringProgress>=0 && ringProgress<1)
            {
                double eased=1-Math.Pow(1-ringProgress,3);
                double orbit=m.ringSize*(1+1.23*m.ringPower+1.58*eased);
                double rim=m.ringSize*m.ringPower*(.41-.19*eased);
                double e=orbit+rim,sweep=Pi*m.ringSweep;
                if(rim>0 && sweep>0)Stroke(Bounds(-e,-e,e,e),0,rim,accent,Math.Min(settings.edge,.39*rim),
                       m.ringPower*(1-Smooth(ringProgress)),orbit,sweep-Pi/2,sweep);
            }
            double tap = 1 - Clamp(Math.Max(Math.Max((p.axis + p.cross) / r,p.bar/(2.4*r)), Math.Max(wheel, p.typing)));
            if (Motion.Adobe(body.effect) || body.effect=="longPress")
                tap *= 1-Clamp(p.reaction);
            double pressScale = 1 + tap * (-.16 * press + .18 * pop);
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
            double xx = v.xx * active * strain, xy = v.xy * active * strain, yy = v.yy * active * strain;
            if (m.handoff.path != null)
            {
                DrawHandoff(m.handoff, s.size * .5, xx, xy, yy);
                return;
            }
            if(m.actions.typingTarget!=EditGesture.None)TypingShortcut(m.actions,s.size*.5,xx,xy,yy);
            if (p.reaction > 0)
            {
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
                ReactionShape(r,pressScale);
                return;
            }
            if (p.typing > 0 && ink.keys==0)
            {
                if (p.bar > 0) WriteTransition(r,xx,xy,yy);
                else if(ink.all>0 || ink.search>0)
                {
                    TypingLayout(r,Clamp(p.typing),now*.008,0,xx,xy,yy);
                    ink.dots=true;
                    ink.retire=3*r;
                    ink.ny=ink.rhythm=1;
                    ink.boundX=5*r+p.gap;
                    ink.boundY=3*r;
                    Paint(2*r);
                }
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
                ink.axis *= 1 + .18 * Math.Max(0,press) + rigid*(.52*Math.Max(0,xx+yy)+.105*deformation*spin/(spin+64));
                if(m.actions.onTrack)
                    ink.axis*=1+1.6*m.actions.slider*deformation;
                else
                {
                    ink.xx = (xx+lift+pullX*.64)*(1-rigid);
                    ink.xy = (xy+pullY*.64)*(1-rigid);
                    ink.yy = (yy+lift-pullX*.64)*(1-rigid);
                    if(p.cross>0)
                    {
                        double heft=v.heft*Math.Min(1,deformation);
                        ink.xx-=.44*heft;ink.yy+=heft;
                    }
                }
            }
            else if (wheel != 0)
            {
                double lift = .25 * (xx + yy);
                var tail=ink.trail;
                double gather=1/(1+(tail.endX*tail.endX+tail.endY*tail.endY)/(r*r*2.25));
                ink.scrollX = gather*(p.scrollX * (1 + xx + lift) + p.scrollY * xy);
                ink.scrollY = gather*(p.scrollY * (1 + yy + lift) + p.scrollX * xy);
            }
            else if (p.bar<=0) tr.Apply(1 + xx - .34 * yy, 1.34 * xy, 1.34 * xy, 1 + yy - .34 * xx);
            Paint(diameter,press);
        }
    }
}
