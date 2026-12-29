using System;

namespace Hypr
{
    internal struct AdobeDrag
    {
        internal string origin;
        internal double turn, reach, tangentX, tangentY, travel;
        double angularRate, extensionRate, rateX, rateY, speed, acceleration;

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
                this=new AdobeDrag();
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
            var follow=new Motion.Spring(dt,(down?61:31)/tempo,.96);
            double distance=Math.Sqrt(x*x+y*y);
            double amount=down?strength*Math.Min(1,Math.Max(0,(distance-3)/(2*s.size))):0;
            if(rotate)
            {
                // Follow the drag bearing, taking the short path across the negative X axis.
                double target=amount>0?Math.Atan2(y,x):0;
                turn=target+Math.IEEERemainder(turn-target,2*Math.PI);
                return follow.Step(ref turn,ref angularRate,target,false) |
                    follow.Step(ref reach,ref extensionRate,amount);
            }
            double length=amount/Math.Max(1,distance);
            return follow.Step(ref tangentX,ref rateX,-x*length,false) |
                follow.Step(ref tangentY,ref rateY,-y*length,false);
        }
    }
}
