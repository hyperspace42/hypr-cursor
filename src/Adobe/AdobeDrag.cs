using System;

namespace Hypr
{
    internal struct AdobeDrag
    {
        internal string origin;
        internal double turn, reach, tangentX, tangentY, travel;
        double angularRate, extensionRate, rateX, rateY, speed, acceleration;
        double lastX, lastY, rotation;
        internal double stride;
        double strideRate, pace, precision;

        static double Ramp(double t) { return t<=0?0:t>=1?1:t*t*(3-2*t); }

        internal void Begin(string kind)
        {
            // A second press can catch a numeric handle halfway through its release.
            this=new AdobeDrag {origin=kind,stride=this.stride,strideRate=this.strideRate};
        }

        internal bool Adjust(Settings s,bool numeric,int mode,double vx,double dt,double tempo)
        {
            if(s.reduced || !s.enabled || s.otherDeform==0)
            {
                stride=strideRate=pace=precision=0;
                return false;
            }
            if(!numeric && stride==0 && strideRate==0 && pace==0)return false;
            // Average distance before changing the spacing so tiny, discrete steps stay readable.
            pace=numeric?pace+(Math.Min(900,Math.Abs(vx))-pace)*(1-Math.Exp(-dt/.066)):0;
            if(pace<.05)pace=0;
            // Stopping a fast scrub must not look like a second, fine adjustment.
            if(vx!=0 || pace==0)precision=1-Ramp((pace-34)/70);
            double target=!numeric?0:mode!=0?mode:Ramp((pace-125)/305)-Ramp(pace/5)*precision;
            return new Motion.Spring(dt,29/tempo,.91).Step(ref stride,ref strideRate,target*Math.Min(1,s.otherDeform*.01),false)
                || pace>0 && mode==0;
        }

        internal bool Step(Settings s,string kind,bool down,bool timeline,double x,double y,double vx,double dt,double tempo)
        {
            if(origin==null)return false;
            bool rotate=kind=="aeRotate" || kind=="aeRotateCopy" || kind=="prRotate";
            bool pen=s.penOn && PointerHistory.Pen(kind);
            bool edit=kind=="aeTrim" || kind=="aeSlip" || kind=="prSlip" || kind=="prSlide" ||
                kind=="aeResizeHorizontal" && (timeline || !down);
            if(kind!=origin || !rotate && !pen && !edit || s.reduced || s.otherDeform==0 ||
                !(kind[0]=='a'?s.aeOn:s.prOn))
            {
                Begin(null);
                return false;
            }
            double strength=Math.Min(1,s.otherDeform*.01);
            if(edit)
            {
                // Filter before compressing the speed so single pixels count equally at every refresh rate.
                double target=down?Math.Max(-4,Math.Min(4,vx/350)):0;
                bool moving=new Motion.Spring(dt,37/tempo,.94).Step(ref speed,ref acceleration,target,false);
                travel=strength*Math.Tanh(speed);
                return moving;
            }
            double distance=Math.Sqrt(x*x+y*y);
            double pull=down?Math.Max(0,distance-3)/s.size:0;
            if(rotate)
            {
                // Near the press, use travel instead of a bearing. Wider arcs gradually take over.
                const double radius=128;
                if(down)
                {
                    double along=.8*(x-lastX)+.6*(y-lastY);
                    double arc=lastX*y-lastY*x;
                    rotation+=strength*(radius*along+arc)/(radius*radius+.5*(lastX*lastX+lastY*lastY+x*x+y*y));
                    lastX=x;lastY=y;
                }
                else
                {
                    if(rotation!=0)turn=Math.IEEERemainder(turn,2*Math.PI);
                    lastX=lastY=rotation=0;
                }
                var follow=new Motion.Spring(dt,(down?49:31)/tempo,.96);
                return follow.Step(ref turn,ref angularRate,rotation,false) |
                    follow.Step(ref reach,ref extensionRate,down?strength*Ramp(distance/60):0);
            }
            // Reserve reach for long pulls, keeping the handle responsive past two dot widths.
            double length=strength*1.22*Math.Tanh(pull/4.85)/Math.Max(1,distance);
            var tangent=new Motion.Spring(dt,(down?54:31)/tempo,1-(down?.34:.12)*Math.Sqrt(s.spring*.01));
            return tangent.Step(ref tangentX,ref rateX,-x*length,false) |
                tangent.Step(ref tangentY,ref rateY,-y*length,false);
        }
    }
}
