using System;
using System.Runtime.CompilerServices;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        static double Ease(double t, double start, double end)
        {
            double u = Clamp((t - start) / (end - start));
            return u*u*u*(10 + u*(6*u - 15));
        }

        static double Glide(double t, double a, double b)
        {
            return .67 * Smooth((t-a)/(b-a)) + .33 * Ease(t,a,b);
        }

        static double Bump(double t, double a, double b, double c)
        {
            return Ease(t,a,b) * (1-Ease(t,b,c));
        }

        static double Cubic(double v, double a, double b, double c, double d)
        {
            double u=1-v;
            return u*u*u*a + 3*u*u*v*b + 3*u*v*v*c + v*v*v*d;
        }

        // Strokes share one contour. Coordinates are in resting dot radii.
        struct Part
        {
            internal Segment axis;
            internal double width, edge, dye, merge, orbit, ex, ey;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal double Distance(double x, double y)
            {
                if (orbit != 0)
                {
                    double d=x*axis.dx+y*axis.dy, q=Math.Abs(y*axis.dx-x*axis.dy);
                    return (d*ey>=q*ex ? Math.Abs(Norm(x,y)-orbit) : Norm(d-orbit*ex,q-orbit*ey))-width;
                }
                x-=axis.x; y-=axis.y;
                double f=Clamp((x*axis.dx+y*axis.dy)*axis.inv);
                return Norm(x-axis.dx*f,y-axis.dy*f)-width;
            }
        }

        struct Shape
        {
            public int count;
            public double r, edge, extent;
            public double oval, rx, ry, transfer, tx, ty, shade;
            public double stem, stemR, gradient, hot, heat, span, toDot;
            public double flowMix, flow, power, gradientMix, bias;
            public double returnMix, returnStem, returnRadius, returnAngle;
        }
        readonly Part[] parts = new Part[5];
        Shape shape;

        void BeginShape(double r)
        {
            shape=new Shape {r=r, edge=settings.edge/r};
        }

        void Bar(double ax,double ay,double bx,double by,double w,double dye,double merge=0,double edge=1)
        {
            if(w<=0)return;
            Part part=new Part {width=w, dye=dye, merge=merge, edge=Math.Min(shape.edge,Math.Min(edge,.44*w))};
            part.axis.Set(ax,ay,bx,by);
            parts[shape.count++]=part;
            double far=Math.Max(Math.Max(Math.Abs(ax),Math.Abs(ay)), Math.Max(Math.Abs(bx),Math.Abs(by)));
            shape.extent=Math.Max(shape.extent,far+w+merge*.25);
        }

        void Dot(double x, double y, double w, double dye, double merge=0)
        {
            Bar(x,y,x,y,w,dye,merge);
        }

        void Arc(double orbit,double mid,double angle,double w,double dye,double merge,double edge)
        {
            Part part=new Part {width=w, dye=dye, merge=merge, edge=Math.Min(shape.edge,edge),
                orbit=orbit, ex=Math.Cos(angle), ey=Math.Sin(angle)};
            part.axis.dx=Math.Cos(mid); part.axis.dy=Math.Sin(mid);
            parts[shape.count++]=part;
            shape.extent=Math.Max(shape.extent,orbit+w+merge*.25);
        }

        void FillShape()
        {
            if(shape.count==0)return;
            double r=shape.r, units=unit*r;
            double e=(shape.extent+.25)*r;
            Tile tile=Bounds(-e,-e,e,e);
            int n=samples;
            double bias=shape.bias;
            var wheelColor=new WheelColor(bias,0);
            double lo=shape.flow*(.048*bias-.5), hi=lo+shape.flow;
            double radius=shape.returnRadius,stem=shape.returnStem;
            double ca=Math.Cos(shape.returnAngle),sa=Math.Sin(shape.returnAngle);
            double tint=radius>0?Clamp(stem/radius):0;
            double edge=Math.Min(shape.edge,radius*Lerp(.46,.3,tint));
            for(int j=tile.top;j<tile.bottom;j++,tile.x+=n*tile.bx,tile.y+=n*tile.by)
            {
                byte* dst=bits+j*stride+tile.left*4;
                double x0=tile.x,y0=tile.y;
                for(int i=tile.left;i<tile.right;i++,dst+=4,x0+=n*tile.ax,y0+=n*tile.ay)
                {
                    double alpha=0,paint=0,color=0;
                    for(int v=0;v<n;v++)for(int u=0;u<n;u++)
                    {
                        double x=(x0+u*tile.ax+v*tile.bx)/r, y=(y0+u*tile.ay+v*tile.by)/r;
                        double d=parts[0].Distance(x,y), dye=parts[0].dye, trim=parts[0].edge;
                        for(int h=1;h<shape.count;h++)
                        {
                            double b=parts[h].Distance(x,y), k=parts[h].merge;
                            if(d+k+.22<b)continue;
                            double mix=k>0 ? Smooth(.5+(d-b)/(k+.4)) : b<d ? 1 : 0;
                            dye=Lerp(dye,parts[h].dye,mix);
                            trim=Lerp(trim,parts[h].edge,mix);
                            d=Join(d,b,k);
                        }
                        if(shape.oval>0)
                        {
                            double nx=x/shape.rx, ny=y/shape.ry;
                            double k=Norm(nx,ny);
                            double sd=k==0 ? -Math.Min(shape.rx,shape.ry) : k*(k-1)/Norm(nx/shape.rx,ny/shape.ry);
                            d=Lerp(d,sd,shape.oval);
                        }
                        if(shape.gradientMix>0 || shape.flowMix>0)
                        {
                            double tip=Clamp(y,lo,hi), z=(tip-lo)/shape.flow;
                            double extra=Clamp(shape.power)*wheelColor.Taper(z);
                            d=Lerp(d,Norm(x,y-tip)-1-extra,shape.flowMix);
                            dye=Lerp(dye,wheelColor.Dye(z)*Clamp(shape.power),shape.gradientMix);
                            trim=Lerp(trim,Math.Min(.46,shape.edge),shape.flowMix);
                        }
                        double targetY=y;
                        if(shape.returnMix>0)
                        {
                            targetY=x*sa+y*ca;
                            d=Lerp(d,Norm(x*ca-y*sa,Math.Max(0,Math.Abs(targetY)-stem))-radius,shape.returnMix);
                        }
                        double outer=Clamp(.5-units*d);
                        if(outer==0)continue;
                        if(shape.transfer>0)dye=Lerp(dye,Smooth(shape.shade+x*shape.tx-y*shape.ty),shape.transfer);
                        if(shape.gradient>0)
                        {
                            double shaft=Smooth(.34-y/(shape.stem+shape.stemR));
                            if(ink.history.amount>0)shaft=ink.history.Tint(shaft,y/((shape.stem+shape.stemR)*.78));
                            if(shape.heat>0)shaft=Lerp(shaft,Smooth(1.43-Math.Abs(y-shape.hot)/shape.span),shape.heat);
                            dye=Lerp(dye,shaft*(1-shape.toDot),shape.gradient);
                            trim=Lerp(trim,Math.Min(shape.edge,Lerp(.3*shape.stemR,.46,shape.toDot)),shape.gradient);
                        }
                        if(shape.returnMix>0)
                        {
                            double shaft=Smooth(.34-targetY/(stem+radius));
                            if(ink.history.amount>0)shaft=ink.history.Tint(shaft,targetY/((stem+radius)*.78));
                            dye=Lerp(dye,tint*shaft,shape.returnMix);
                            trim=Lerp(trim,edge,shape.returnMix);
                        }
                        double inner=Clamp(.5-units*(d+trim));
                        paint+=inner; alpha+=outer; color+=dye*inner;
                    }
                    if(alpha<=0)continue;
                    double key=(alpha-paint)*weight;
                    paint=(paint-color)*weight; color*=weight;
                    Over(dst,normal.r*paint+accent.r*color+outline.r*key,
                        normal.g*paint+accent.g*color+outline.g*key,
                        normal.b*paint+accent.b*color+outline.b*key,alpha*weight);
                }
            }
        }

        void DrawHandoff(Handoff h,double r,double xx,double xy,double yy)
        {
            BeginShape(r);
            double t=h.ms;
            double pinch=ink.selection*Math.Min(1,settings.otherDeform*.01);
            if(h.path=="pan")PanDrop(h,r);
            else
            {
                double ratio=Math.Sqrt(settings.size/6)/r;
                shape.stem=6.8*ratio*(1-.26*pinch); shape.stemR=2.5*ratio*(1+.14*pinch);
                double phase=.008*h.TypingClock;
                double lift=.12*(xx+yy);
                TypingLayout(r,Lerp(h.amount,1,Glide(t,0,120)),phase,0,xx+lift,xy,yy+lift);
                // Fold the running typing style into the same three moving beads.
                double settle=1-Glide(t,0,190);
                for(int i=0;i<3;i++)
                {
                    glyphs[i].x/=r; glyphs[i].y/=r;
                    glyphs[i].h*=settle/r;
                    glyphs[i].size=Lerp(1,glyphs[i].size/r,settle);
                }
                Glyph center=glyphs[1];
                center.y*=1-(h.path=="text"?Glide(t,0,182):Ease(t,0,155));
                if(h.path=="text")TypingCaret(t,center);
                else if(h.path=="paste")TypingPaste(t,center,h.toDot);
                else TypingRest(t,center);
            }
            if(h.settle>0)
            {
                shape.returnMix=h.path=="pan"?Smooth((h.settle-.27)/.73):Smooth(h.settle);
                shape.returnStem=p.bar*(1-.26*pinch)/r;
                shape.returnRadius=Math.Max(1,p.diameter*.5)*(1+.14*pinch)/r;
                shape.extent=Math.Max(shape.extent,shape.returnStem+shape.returnRadius);
                tr.Apply(1+(xx-.34*yy)*shape.returnMix,1.34*xy*shape.returnMix,
                    1.34*xy*shape.returnMix,1+(yy-.34*xx)*shape.returnMix);
            }
            FillShape();
        }

        void TypingRest(double t,Glyph center)
        {
            double hit=Bump(t,165,251,352)+.65*Bump(t,255,324,432);
            double h=.16*hit+center.h, y=glyphs[1].y*(1-Ease(t,0,185));
            double tint=center.tint*(1-Ease(t,30,394))+.12*hit;
            double growth=(p.diameter/settings.size-1)*Glide(t,120,405);
            Bar(0,y-h,0,y+h,center.size+growth-.025*hit,tint);
            for(int i=-1;i<=1;i+=2)
            {
                Glyph dot=glyphs[i+1];
                double delay=i==1 ? 0 : 85;
                double k=Ease(t,delay+30,delay+304), arc=Math.Sin(Pi*k);
                double x=dot.x*(1-k);
                double dy=dot.y*(1-Ease(t,0,229+delay))-i*.52*arc;
                double w=dot.size-.46*Ease(k,.19,1);
                Bar(x,dy-dot.h,x-i*.14*arc,dy+dot.h,w,Lerp(dot.tint,tint,Ease(k,.21,.76)),.56*arc);
            }
        }

        internal static double CaretImpulse(double t) { return Bump(t,162,315,495); }

        void TypingCaret(double t,Glyph center)
        {
            double growth=Glide(t,92,375), impulse=CaretImpulse(t);
            double w=Lerp(center.size,shape.stemR,growth)+.035*Bump(t,62,174,268)-.025*impulse;
            double reach=shape.stem*growth+.128*impulse+center.h;
            double tint=center.tint*(1-Glide(t,77,327));
            Bar(0,center.y-reach,0,center.y+reach,w,tint);
            double gap=2+p.gap/shape.r;
            double q=Glide(t,0,302), pull=Bump(t,29,149,262);
            for(int i=-1;i<=1;i+=2)
            {
                Glyph dot=glyphs[i+1];
                double x=dot.x*(1-q)+i*.014*Bump(t,0,41,98);
                double y=dot.y*(1-Glide(t,0,188));
                Bar(x,y-dot.h,x*(1-.23*pull),y*(1-.22*pull)+dot.h,dot.size-.54*Glide(t,64,289),
                    Lerp(dot.tint,tint,Glide(t,117,239)),1.02*pull);
            }
            // One horizontal oval takes the remaining width into the height of the caret.
            shape.oval=Glide(t,110,184)*(1-Glide(t,221,311));
            shape.rx=Lerp(gap+1,shape.stemR,Glide(t,-13,291));
            shape.ry=Lerp(1.04,shape.stemR+shape.stem,Glide(t,104,371))+.11*impulse;
            shape.extent=Math.Max(shape.extent,Math.Max(shape.rx,shape.ry));
            shape.transfer=Glide(t,45,147);
            double turn=Glide(t,94,292);
            shape.tx=.66*(1-turn)/Math.Max(1.09,gap*(1-Glide(t,14,290)));
            shape.ty=Lerp(.081,1/(shape.stem+shape.stemR),turn)+.161*Bump(t,90,201,304);
            shape.shade=.50-.16*turn;
            shape.gradient=Glide(t,269,363);
        }

        void TypingPaste(double t,Glyph center,bool toDot)
        {
            double stem=shape.stem;
            double warp=Ease(t,0,264), recover=Ease(t,451,791);
            double top=-stem*warp+.61*Bump(t,0,228,470);
            double cushion=.28*Bump(t,359,465,611);
            double bottom=stem*Ease(t,25,287)+cushion;
            shape.toDot=toDot?recover:0;
            double stay=1-shape.toDot;
            Bar(0,center.y+top*stay-center.h,0,center.y+bottom*stay+center.h,
                Lerp(center.size,shape.stemR,warp)-.04*Bump(t,194,365,539)+(1-shape.stemR)*shape.toDot,
                center.tint*(1-Ease(t,25,287)));
            Glyph low=glyphs[0],high=glyphs[2];
            double fold=Ease(t,10,295);
            double lx=Cubic(fold,low.x,low.x*.982,-.63,0);
            double ly=Cubic(fold,low.y,.784*stem,1.182*stem,stem)*stay;
            Bar(lx,ly-low.h,lx,ly+low.h,low.size-.49*fold,low.tint*(1-fold),.56*Math.Sin(Pi*fold));
            double climb=Ease(t,0,274),down=Ease(t,202,480);
            double x=Cubic(climb,high.x,high.x*.873,.75,0);
            double y=Cubic(climb,high.y,-stem-.68,-stem-1.32,-stem-.83)+down*(2*stem+.83);
            double size=high.size-.102*Ease(t,0,201)-.49*Ease(t,413,728);
            double at=(y+cushion)*stay;
            Bar(x,at-high.h,x,at+high.h,size,Lerp(high.tint,1,Ease(t,0,114)),.64*Bump(t,184,418,662));
            shape.gradient=Ease(t,134,241);
            shape.heat=1-recover;
            shape.span=1.41+1.26*recover;
            shape.hot=Lerp(at,-stem-.37,recover);
        }

        void PanDrop(Handoff h,double r)
        {
            double t=h.ms;
            double angle=shape.returnAngle=h.bearing;
            tr.Rotate(angle);
            // Start the four marks on the nearest cardinal axes even during diagonal travel.
            double align=(h.origin-angle)*(1-Glide(t,0,253));
            shape.bias=h.bias;
            double power=shape.power=Clamp(h.power,.1,1.22);
            double length=WheelLength(r,power,0)/r;
            double reach=.65*Glide(t,93,393);
            Bar(0,-reach,0,reach,1,0);
            double side=Glide(t,0,274), front=Glide(t,87,388);
            double start=1.16+1.28*h.amount;
            double tuck=1-Smooth(h.settle/.79),trail=1-Smooth((h.settle-.10)/.82);
            for(int i=-1;i<=1;i+=2)
            {
                Arc(tuck*Lerp(start,.32,side),(i==1?0:Pi)+align,.21*h.amount*(1-side),(.44-.102*side)*h.amount,
                    1-Glide(t,76,237),.6*Bump(t,27,135,275),.1672);
                double tip=length*(.5+.048*i*h.bias);
                Arc(trail*Lerp(start,tip,front),i*Pi/2+align,.21*h.amount*(1-front),
                    Lerp(.44*h.amount,1.0445+.0805*i*h.bias,front),1-(.5-.5*i*h.bias)*Glide(t,161,357),
                    .67*Bump(t,102,238,394),Lerp(.1672,shape.edge,front));
            }
            shape.gradientMix=Glide(t,158,406);
            shape.flowMix=Glide(t,224,425);
            shape.flow=length*(1+.044*Bump(t,232,373,553));
            shape.extent=Math.Max(shape.extent,shape.flow*.548+1.26);
        }
    }
}
