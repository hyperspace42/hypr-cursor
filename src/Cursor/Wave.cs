using System;

namespace Hypr
{
    internal static class Wave
    {
        // Keep 40% of the average radial speed at the end of the fade.
        static double Remaining(double t)
        {
            double u=1-Clamp(t);
            return u*(.4+.6*u*u);
        }

        static double Clamp(double x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
        static double Smooth(double x) { x = Clamp(x); return x * x * (3 - 2 * x); }

        internal const double RightMs = 430;
        internal const int Capacity = 6;
        internal class Ripple
        {
            internal XY point;
            internal bool inward;
            internal string color,penBorder;
            internal double diameter,start,scale;

            internal Ripple Snapshot(XY center)
            {
                return new Ripple { point=new XY(point.x-center.x,point.y-center.y), inward=inward,
                    color=color, penBorder=penBorder, diameter=diameter, start=start, scale=scale };
            }
        }

        static double Radius(double diameter) { return Math.Min(25,Math.Max(10,diameter*1.75)); }
        internal static void Inward(double t,double diameter,out double outer,out double stroke,out double alpha,double push=0)
        {
            // Settle the outline before the last transparent frames to avoid subpixel flashes.
            double close=Smooth((t-.155)/.68);
            outer=Radius(diameter)*(1.105+.195*Smooth(t/.18)-.99*close-.165*push*(1-close));
            stroke=Math.Min(2.4,1.15+.075*diameter)*(.70+.38*Smooth(t/.29)-.50*close);
            alpha=.84*Smooth(t/.12)*(1-Smooth((t-.32)/.64));
        }

        static bool Parse(string color,out int rgb)
        {
            rgb=0;
            if (color==null || color.Length!=7 || color[0]!='#') return false;
            for(int i=1;i<7;i++)
            {
                if (!Uri.IsHexDigit(color[i])) return false;
                rgb=rgb*16+Uri.FromHex(color[i]);
            }
            return true;
        }

        internal static unsafe bool Pen(IntPtr bits,int width,int stride,double scale,double ageMs,
                                         double diameter,string color,string border,double edge)
        {
            double t=ageMs/420;
            int fill,rim;
            if(t<0 || t>=1 || bits==IntPtr.Zero || stride<4L*width || width<=0 || !(scale>0) ||
                !Parse(color,out fill) || !Parse(border,out rim))return false;
            // The vertex stays at mouse-down even while the pen pulls a tangent.
            double settle=1-Math.Exp(-7*t)*(Math.Cos(14*t)+.5*Math.Sin(14*t));
            double radius=diameter*.5*scale*(.35+.72*settle)*(1-Smooth((t-.58)/.42));
            double alpha=Smooth(t/.075)*(1-Smooth((t-.81)/.19));
            double trim=Math.Min(edge*scale,.38*radius);
            int mid=width/2, box=Math.Min(mid,(int)Math.Ceiling(radius+1));
            for(int j=mid-box;j<mid+box;j++)
            {
                byte* dst=(byte*)bits+j*stride;
                double dy=j+.5-mid;
                for(int i=mid-box;i<mid+box;i++)
                {
                    double dx=i+.5-mid,d=radius+.5-Math.Sqrt(dx*dx+dy*dy);
                    if(d<=0)continue;
                    double a=alpha*Clamp(d),ink=alpha*Clamp(d-trim),line=a-ink;
                    for(int c=0;c<3;c++)
                        dst[i*4+c]=(byte)(((fill>>(8*c))&255)*ink+((rim>>(8*c))&255)*line+.5);
                    dst[i*4+3]=(byte)(a*255+.5);
                }
            }
            return true;
        }

        internal static bool Draw(IntPtr bits,int width,int stride,Ripple wave,Ripple[] group,double now)
        {
            double age=now-wave.start, push=0, overlap=0;
            if(age<0)return false;
            foreach(Ripple other in group)
            {
                if(other==null || other==wave || other.color==null || other.penBorder!=null)continue;
                double elapsed=now-other.start, t=elapsed/(other.inward?RightMs:470);
                if(t<0 || t>=.96)continue;
                double dx=(double)other.point.x-wave.point.x, dy=(double)other.point.y-wave.point.y;
                double reach=Radius(wave.diameter)*wave.scale+Radius(other.diameter)*other.scale;
                double near=1-Smooth(Math.Sqrt(dx*dx+dy*dy)/reach);
                double fade=near*(1-Smooth((t-.32)/.64));
                // A new crest nudges the older one ahead. Opposing crests pass through each other.
                double direction=age>elapsed?1:wave.inward==other.inward?-.45:.8;
                push+=direction*fade*Smooth(Math.Min(age,elapsed)/95);
                overlap+=fade*(age>elapsed?Smooth(elapsed/65):1);
            }
            return Draw(bits,width,stride,wave.scale,age,wave.diameter,wave.inward,wave.color,
                push/Math.Sqrt(1+push*push),1/(1+.55*overlap+.13*overlap*overlap));
        }

        public static unsafe bool Draw(IntPtr bits, int width, int stride, double scale, double ageMs,
                                       double diameter, bool inward, string color,double push=0,double opacity=1)
        {
            double t = ageMs / (inward ? RightMs : 470);
            int rgb;
            if (!(t < 1) || bits == IntPtr.Zero || width <= 0 || stride < 4L * width || !(scale > 0) ||
                !Parse(color,out rgb)) return false;
            if (t <= 0 && inward) return true;

            double xScale, yScale, alpha, r, stroke;
            if (!inward)
            {
                r = Radius(diameter);
                stroke = 2;
                double left=Remaining(t);
                xScale=1.32-1.08*left+.13*push;
                yScale=1.32-1.14*left+.13*push;
                alpha=.62*left;
            }
            else
            {
                xScale = yScale = 1;
                Inward(t,diameter,out r,out stroke,out alpha,push);
                if (alpha<=0) return true;
            }

            alpha*=opacity;
            double mid = width * .5, sx = scale * xScale, sy = scale * yScale;
            double unit = 2 * sx * sy / (sx + sy);
            int from = Math.Max(0, (int)Math.Floor(mid - r * sx - 1));
            int to = width - from;
            int red = rgb >> 16, green = (rgb >> 8) & 255, blue = rgb & 255;
            for (int j = from; j < to; j++)
            {
                byte* dst = (byte*)bits + (long)j * stride + from * 4;
                double y = (j + .5 - mid) / sy;
                for (int i = from; i < to; i++, dst += 4)
                {
                    double x = (i + .5 - mid) / sx;
                    double border = (r - Math.Sqrt(x * x + y * y)) * unit + .5;
                    double coverage = Clamp(border) - Clamp(border - stroke * unit);
                    if (coverage <= 0) continue;
                    int a = (int)(coverage * alpha * 255 + .5);
                    dst[0] = (byte)((blue * a + 127) / 255);
                    dst[1] = (byte)((green * a + 127) / 255);
                    dst[2] = (byte)((red * a + 127) / 255);
                    dst[3] = (byte)a;
                }
            }
            return true;
        }

        public static unsafe void SelfTest()
        {
            double speed=3;
            for(int ms=1;ms<=470;ms++)
            {
                double next=470*(Remaining((ms-1)/470.0)-Remaining(ms/470.0));
                if(next<.39 || next>speed)throw new InvalidOperationException("Left ripple paused or accelerated");
                speed=next;
            }
            double radius,stroke,alpha;
            Inward(.29,8,out radius,out stroke,out alpha);
            if(stroke<1.6 || stroke>2)throw new InvalidOperationException("Right-click ring weight");
            const int width = 96, stride = width * 4 + 8;
            foreach (bool inward in new[] { false, true })
            {
                var buffer = new byte[width * stride];
                fixed (byte* ptr = buffer)
                {
                    if(!inward)
                    {
                        if(!Pen((IntPtr)ptr,width,stride,1.5,120,8,"#ff0000","#00ff00",1) ||
                            Pen((IntPtr)ptr,width,stride,1.5,420,8,"#ff0000","#00ff00",1))
                            throw new InvalidOperationException("Pen bead timing");
                        int red=0,green=0;
                        for(int i=0;i<buffer.Length;i+=4){green+=ptr[i+1];red+=ptr[i+2];}
                        if(red==0 || green==0)throw new InvalidOperationException("Pen fill and outline");
                        foreach(int age in new[]{40,120,240,350})
                        {
                            Array.Clear(buffer,0,buffer.Length);
                            Pen((IntPtr)ptr,width,stride,1.25,age,8,"#ff0000","#00ff00",1);
                            for(int y=0;y<width;y++)
                            for(int x=0;x<width;x++)
                            {
                                byte a=ptr[y*stride+4*x+3];
                                if(a!=ptr[x*stride+4*y+3] || a!=ptr[y*stride+4*(width-1-x)+3])
                                    throw new InvalidOperationException("Off-centre pen vertex");
                            }
                        }
                        Array.Clear(buffer,0,buffer.Length);
                    }
                    double end = inward ? RightMs : 470;
                    if (!Draw((IntPtr)ptr, width, stride, 1.5, end / 2, 8, inward, "#ff8040"))
                        throw new InvalidOperationException("Wave ended too soon");
                    int ink = 0;
                    for (int i = 0; i < buffer.Length; i += 4)
                    {
                        int a = ptr[i + 3];
                        if (ptr[i + 2] != a || ptr[i + 1] > a || ptr[i] > ptr[i + 1])
                            throw new InvalidOperationException("Wave color is not premultiplied BGRA");
                        ink += a;
                    }
                    if (ink == 0 || Draw((IntPtr)ptr, width, stride, 1.5, end, 8, inward, "#ff8040"))
                        throw new InvalidOperationException("Wave lifetime or coverage");
                    if (!inward) continue;
                    int margin = 0, peak = 255;
                    for (int age = 220; age < RightMs; age += 8)
                    {
                        Array.Clear(buffer, 0, buffer.Length);
                        Draw((IntPtr)ptr, width, stride, 1.5, age, 8, true, "#ff8040");
                        int left = width, total = 0, brightest = 0;
                        for (int i = 3; i < buffer.Length; i += 4)
                        {
                            total += ptr[i];
                            brightest = Math.Max(brightest,ptr[i]);
                            if (ptr[i] != 0) left = Math.Min(left, i % stride / 4);
                        }
                        if (left < margin || total > ink || brightest > peak)
                            throw new InvalidOperationException("Right-click wave expanded or brightened during fade");
                        margin = left; ink = total; peak = brightest;
                    }
                    if (ink!=0) throw new InvalidOperationException("Right-click wave did not fully fade");
                }
            }
        }
    }
}
