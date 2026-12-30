using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Hypr
{
    // These are overlays. A change of input language must never interrupt a typing or caret transition.
    internal struct CueMotion
    {
        internal string label,previous;
        internal SystemMotion system;
        internal int direction,origin;
        internal double roll,side,badge,spread,shownAt,openedAt;
        internal double previousAge,previousAlpha,fromTint,fromSqueeze;
        internal double fromTyping,fromBar,rollRate;
        internal bool foldText,pickup;
        double badgeRate,spreadRate,navAt,returnAt,navHeat,tagHeat;
        double startRoll,startSide,rollSpeed,sideSpeed,kick;
        const double ReturnAt=203,ExitMs=126;
        internal bool active { get { return direction!=0 || label!=null || system.active; } }

        internal double Tint(double age)
        {
            double to=label=="a"?0:1;
            if(previous==null)return to;
            double t=Math.Max(0,Math.Min(1,(age-32)/76));
            return fromTint+(to-fromTint)*t*t*(3-2*t);
        }

        internal double TextFold(double now)
        {
            double x=Math.Min(1,Math.Max(0,(now-openedAt)/96));
            return Math.Min(Math.Min(1,side),x*x*(3-2*x));
        }

        void Navigation(Input f,Settings s,double now,double bounce,bool blocked)
        {
            double sideRate=0;
            rollRate=0;
            if(!s.navigationOn || now>=returnAt+ExitMs)direction=0;
            if(direction!=0)
            {
                if(blocked)returnAt=Math.Min(returnAt,fromTyping>0?Math.Max(now,openedAt+96):now);
                double age=now-navAt,flex=bounce*(1-.65*navHeat);
                // Ease into the first turn. A reversal continues at the sampled velocity.
                double t=Math.Max(0,age-50),ease=1-Math.Exp(-t/16);
                double travel=navHeat>0?age:t-16*ease;
                roll=startRoll;rollRate=rollSpeed;
                if(travel>0)new Motion.Spring(travel*.001,29-5*flex,1-.51*flex).Step(ref roll,ref rollRate,direction,false);
                if(navHeat==0)rollRate*=ease;
                if(kick!=0)
                {
                    double p=Math.Min(1,age/130);
                    roll-=kick*16*p*p*(1-p)*(1-p);
                    rollRate-=kick*32*p*(1-p)*(1-2*p)/.130;
                }
                side=startSide;sideRate=sideSpeed;
                if(age>0)new Motion.Spring(age*.001,62,1-.27*flex).Step(ref side,ref sideRate,1);
                // Fold the moving bead back under the dot, retaining the derivative on another press.
                double u=Math.Min(1,Math.Max(0,(now-returnAt)/ExitMs)),keep=1-u*u*u*(10+u*(-15+6*u));
                sideRate=sideRate*keep-side*30*u*u*(1-u)*(1-u)*1000/ExitMs;
                side*=keep;
                if(now>=returnAt && side<=.01)direction=0;
            }
            if(direction==0)side=roll=sideRate=rollRate=fromTyping=fromBar=0;
            if(f.navigation==0 || !s.navigationOn || blocked)return;
            int next=Math.Sign(f.navigation);
            navHeat=direction==0?0:Math.Min(1,(navHeat+.52)*Math.Exp(-Math.Max(0,now-navAt-160)/340));
            kick=direction==next?.39*next*(1-.45*navHeat)*Math.Min(1,Math.Max(0,next*roll)):0;
            if(direction==0){origin=-next;roll=.93*origin;openedAt=now;foldText=false;pickup=true;}
            startRoll=roll;startSide=side;rollSpeed=rollRate;sideSpeed=sideRate;
            direction=next;
            navAt=now;returnAt=now+ReturnAt;
        }

        internal bool Step(Input f,Settings s,double now,double dt,bool blocked)
        {
            bool redraw=active;
            if(!redraw && f.navigation==0 && f.language==null && f.caps==0 && f.systemCue==SystemCue.None)return false;
            if(!s.enabled || !s.context || s.reduced)
            {
                this=new CueMotion();
                return redraw;
            }
            double bounce=Math.Sqrt(s.spring*.01);
            if(system.active || f.systemCue!=SystemCue.None)system.Step(f,s,now,dt);
            if(direction!=0 || f.navigation!=0)Navigation(f,s,now,bounce,blocked);
            if(label!=null && (now-shownAt>=960 || !(label.Length==2?s.languageOn:s.capsOn)))
            {
                label=previous=null;
                badge=badgeRate=spread=spreadRate=0;
            }
            string incoming=s.languageOn && f.language!=null?f.language:f.caps!=0 && s.capsOn?(f.caps>0?"A":"a"):null;
            if(incoming!=null)
            {
                // Capture what is actually visible, even on a second switch between two letter arrivals.
                double elapsed=now-shownAt;
                fromTint=Tint(elapsed);
                fromSqueeze=label!=null?Renderer.BadgeSqueeze(elapsed,fromSqueeze,bounce):0;
                tagHeat=label==null?0:Math.Min(1,(tagHeat+.55)*Math.Exp(-Math.Max(0,elapsed-180)/340));
                if(previous!=null && elapsed<64)
                    previousAlpha*=1-Renderer.ExitLetter(elapsed);
                else
                {
                    previous=badge>.12?label:null;
                    previousAge=elapsed;
                    previousAlpha=1;
                }
                if(previous!=null)badgeRate-=4*(1-.45*tagHeat)*Math.Min(1,badge);
                label=incoming;
                shownAt=now;
            }
            if(label!=null)
            {
                double age=now-shownAt;
                if(age>=158)previous=null;
                double flex=bounce*(1-.62*tagHeat);
                new Motion.Spring(dt,23,1-.62*flex).Step(ref badge,ref badgeRate,age<670?1:0);
                if(age>=34 || previous!=null)
                    new Motion.Spring(dt,28,1-.68*flex).Step(ref spread,ref spreadRate,label.Length==2 && age<612?1:0);
                if(age>=670 && badge<.01)label=previous=null;
            }
            return redraw || active;
        }
    }

    internal sealed unsafe partial class Renderer
    {
        static double NavigationAngle(double ride,double side)
        {
            if(Math.Abs(ride)>1)ride=Math.Sign(ride)*(1+.2*Math.Tanh((Math.Abs(ride)-1)*5));
            return Pi*.5-.34*ride-.91*ride*side;
        }

        // The second bead follows the other half of the same orbit, a little behind the leader.
        void Partner(CueMotion q,double r,out double x,out double y,out double size)
        {
            double age=now-q.openedAt,k=Clamp(q.side);
            double phase=NavigationAngle(q.roll-.014*q.rollRate,k);
            double fold=Smooth((age-152)/100),weight=Smooth(q.fromTyping/.8);
            double reach=r*(1-fold)*weight*k;
            x=reach*(-2.04*Math.Cos(phase)+.36*motion.springValues.lagX);
            y=reach*(-2.04*Math.Sin(phase)+.36*motion.springValues.lagY);
            size=r*.66*weight*Math.Sqrt((1-fold)*k);
        }

        double RollRadius(double r)
        {
            var q=motion.cues;
            double age=now-q.openedAt;
            double hold=Smooth(q.fromTyping/.86)*(1-Smooth((age-100)/74))*(q.fromBar>0?Smooth(age/53):1);
            return Lerp(r,settings.size*.5,Math.Max(hold,q.TextFold(now)));
        }

        // A page can change the tool before the beads reach their orbits. Keep their live pose.
        double DrawNavigation(CueMotion q,Springs v,double radius)
        {
            if(q.foldText)
            {
                double r=RollRadius(radius);
                var before=ink;
                ink.nav=Math.Max(.0001,q.side);
                PrepareText(r,0,0,0,0);
                for(int i=0;i<3;i+=2)
                {
                    var g=glyphs[i];
                    if(g.size>.02) Capsule(g.x*ink.ny-g.y*ink.nx,g.y*ink.ny+g.x*ink.nx,g.h,g.size,
                            normal.Mix(accent,g.tint),Math.Min(settings.edge,.46*g.size));
                }
                var core=glyphs[1];
                tr.Translate(core.x*ink.ny-core.y*ink.nx,core.y*ink.ny+core.x*ink.nx);
                double sizeAtRest=r-Join(ink.retire,r-core.size,ink.glue)*(1-Smooth(p.bar*(1-ink.nav)/r));
                tr.Scale(sizeAtRest/r,(sizeAtRest+core.h)/r);
                normal=normal.Mix(accent,core.tint);
                if(p.bar>0)
                {
                    p=p.Clone();
                    p.bar*=1-ink.nav;
                    if(q.fromTyping>0)p.bar*=Smooth((now-q.openedAt-100)/74);
                }
                ink=before;
                return r;
            }
            double dot=settings.size*.5;
            double lift=Math.Max((dot*1.65+1.6)*Smooth(Math.Max(p.typing,p.reaction)),Math.Min(dot*1.6,p.bar*.63));
            double k=q.side,theta=NavigationAngle(q.roll,k),size=dot*.74*Math.Sqrt(k);
            Capsule((Math.Cos(theta)*2.12+.288*v.lagX)*dot*k,((Math.Sin(theta)*2.12+.288*v.lagY)*dot+lift)*k,
                0,size,accent,Math.Min(settings.edge,.46*size),Smooth(k/.57));
            return radius;
        }

        // Peel a caret tip or the outer typing bead onto the roll, in the current text frame.
        void RollText(double r,double amount)
        {
            var cue=motion.cues;
            double k=Clamp(cue.side),fold=cue.TextFold(now);
            double pulse=Math.Sin(Pi*fold),join=fold+.14*pulse,kick=Math.Sqrt(body.elasticity)*pulse;
            double theta=NavigationAngle(cue.roll,k);
            double x=r*(2.12*Math.Cos(theta)+.288*motion.springValues.lagX);
            double y=r*(2.12*Math.Sin(theta)+.288*motion.springValues.lagY);
            // Exchange sides continuously. A wheel event can interrupt the roll before the beads meet.
            double age=now-cue.openedAt;
            bool orbit=cue.fromTyping>0 && age<252;
            double right=Smooth(.5+cue.roll*.8);
            Glyph leftDot=glyphs[0],rightDot=glyphs[2];
            double text=Smooth(amount/.48),reach=Lerp(k,1,text),keys=Smooth(ink.nx/.58);
            ink.nav=join-.24*kick*(1-keys);
            ink.glue=Lerp(ink.glue,0,join)+.39*r*Math.Sin(Pi*join);
            ink.retire=Lerp(ink.retire,2*r*keys,join);
            ink.rhythm=Lerp(ink.rhythm,1,join);
            double gather=orbit?Smooth((age-152)/100):0;
            double returnPulse=Math.Sin(gather*Pi)*Smooth(cue.fromTyping/.8);
            ink.glue+=.51*r*returnPulse;
            for(int i=0;i<3;i++)
            {
                var dot=glyphs[i];
                bool bead=i==1+cue.origin;
                if(i!=1)
                {
                    double pick=bead?right:1-right;
                    dot.x=Lerp(leftDot.x,rightDot.x,pick);
                    dot.y=Lerp(leftDot.y,rightDot.y,pick*(bead?Lerp(1,keys,orbit?Smooth(age/84):1):1));
                    dot.h=Lerp(leftDot.h,rightDot.h,pick);
                    dot.size=Lerp(leftDot.size,rightDot.size,pick);
                    dot.tint=Lerp(leftDot.tint,rightDot.tint,pick);
                }
                double u=bead?Lerp(1,fold,orbit?Lerp(1,text,gather):text):join;
                if(bead)u=Lerp(u,fold,keys*Smooth(1-k/.48));
                double scale=bead?.74*Lerp(Math.Sqrt(k),1,text):i==1?1:0;
                bool resting=i!=1 && !bead;
                if(resting && orbit)
                {
                    double a,b,partnerSize;
                    Partner(cue,r,out a,out b,out partnerSize);
                    // Peel the next typing bead off the returning partner, including a new word mid-roll.
                    u=Smooth((age-11)/84)*(1-gather*(1-Smooth((join-.08)/.91)));
                    dot.size*=Lerp(1,keys,gather);
                    dot.x=Lerp(dot.x,ink.ny*a+ink.nx*b,u);
                    dot.y=Lerp(dot.y,ink.ny*b-ink.nx*a,u);
                    dot.tint=Lerp(dot.tint,1-Smooth((gather-.35)/.48),u);
                    scale=partnerSize/r;
                }
                else if(resting)
                {
                    // A fresh word can begin before the roll has fully returned.
                    double gatherIn=1-Smooth((join-.08)/.91);
                    dot.x*=gatherIn;dot.y*=gatherIn;
                    dot.size*=keys;
                    u=1-gatherIn;
                }
                else
                {
                    dot.x=Lerp(dot.x,bead?(ink.ny*x+ink.nx*y)*reach:0,u);
                    dot.y=Lerp(dot.y,bead?(ink.ny*y-ink.nx*x)*reach:0,u);
                }
                dot.h*=1-u;
                dot.size=Lerp(dot.size,r*scale,u)+r*kick*(bead?-.08:i==1?.11:0);
                if(i==1)dot.size+=.095*r*returnPulse;
                if(!resting)dot.tint=Lerp(dot.tint,bead?1:0,bead?Smooth(fold*1.7):join);
                ink.boundX=Math.Max(ink.boundX,Math.Abs(dot.x)+dot.h+dot.size);
                ink.boundY=Math.Max(ink.boundY,Math.Abs(dot.y)+dot.h+dot.size);
                glyphs[i]=dot;
            }
        }

        internal static double BadgeSqueeze(double age,double carry,double flex)
        {
            return carry*(1-Smooth(age/67))+flex*(.19*Bump(age,0,56,123)-.105*Bump(age,88,149,234)+.04*Bump(age,196,255,324));
        }
        internal static double ExitLetter(double age) { return Smooth(age/54); }

        void DrawBadge(CueMotion q,Springs v,double r)
        {
            double open=q.badge,wide=q.spread,age=now-q.shownAt;
            double factor=Clamp(Math.Sqrt(r*.25),.94,1.34);
            // The label has a minimum readable size even when the pointer is tiny.
            double lag=(4.1+1.25*Smooth(wide))*factor;
            double h=7.6*open*factor,span=5.1*wide*factor;
            double flex=Math.Sqrt(settings.spring*.01);
            double x=(r+8.7*factor+lag*v.badgeX)*open+span;
            double bend=Math.Sin(Pi*Clamp(open));
            double y=-(r+8.6*factor-lag*v.badgeY)*open-3*factor*bend-1.3*r*Smooth(wide);
            double opacity=Smooth(open/.58);
            bool departing=q.previous!=null && age<64;
            string label=departing?q.previous:q.label;
            Rgb fill=baseColor.Mix(accent,q.Tint(age));
            double squash=BadgeSqueeze(age,q.fromSqueeze,flex);
            tr.Translate(x,y);
            tr.Scale(1-squash,1+squash);
            path[0].Set(-span,0,span,0);
            Stroke(Bounds(-span-h,-h,span+h,h),1,h,fill,Math.Min(settings.edge,h*.2),opacity);
            if(open<.44 || label.Length==2 && wide<.16)return;
            double size=factor*open;
            for(int i=0;i<label.Length;i++)
            {
                double letterAge=departing?q.previousAge:age;
                double t=letterAge-66-i*29;
                double exit=departing?ExitLetter(age-i*10):0;
                double reveal=Glide(t,0,92)*(departing?q.previousAlpha*(1-exit):1);
                reveal*=Smooth((open-.44)/.36);
                if(label.Length==2)reveal*=Smooth((wide-.16)/.65)*(1-Smooth((letterAge-608+i*17)/76));
                if(reveal<.01)continue;
                var mask=ReadCue(label[i]);
                double spring=flex*(.14*Bump(t,36,90,160)-.036*Bump(t,129,178,244));
                double height=(label=="a"?7:8.1)*size;
                double width=Math.Min(label.Length==2?Math.Min(7.3*size,1.48*span):8.3*size,mask.aspect*height);
                double cx=label.Length==2?(i==0?-1:1)*.81*span:0;
                double cy=size*((2.5-4.5*exit)*(1-reveal)-2.5*spring*(1-exit));
                mask.Paint(this,cx,cy,width*(.77+.23*reveal),height*(.45+.55*reveal+spring),fill,reveal);
            }
        }

        // Only the two-letter layout codes and Caps Lock symbols reach this cache.
        readonly Dictionary<char,CueGlyph> cueGlyphs=new Dictionary<char,CueGlyph>();
        CueGlyph ReadCue(char letter)
        {
            CueGlyph glyph;
            if(!cueGlyphs.TryGetValue(letter,out glyph))
                cueGlyphs[letter]=glyph=new CueGlyph(letter.ToString());
            return glyph;
        }

        sealed class CueGlyph
        {
            internal readonly double aspect;
            readonly byte[] pixels;
            readonly int w,h;
            internal CueGlyph(string label)
            {
                using(var font=new Font("Segoe UI",160,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var family=font.FontFamily)
                using(var format=StringFormat.GenericTypographic)
                using(var glyph=new GraphicsPath())
                {
                    glyph.AddString(label,family,(int)FontStyle.Bold,160,PointF.Empty,format);
                    var box=glyph.GetBounds();
                    aspect=box.Width/box.Height;
                    w=(int)Math.Ceiling(box.Width);
                    h=(int)Math.Ceiling(box.Height);
                    pixels=new byte[w*h*4];
                    using(var image=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
                    {
                        using(var g=Graphics.FromImage(image))
                        {
                            g.SmoothingMode=SmoothingMode.AntiAlias;
                            g.TranslateTransform(-box.X,-box.Y);
                            g.FillPath(Brushes.White,glyph);
                        }
                        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,image.PixelFormat);
                        try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                        finally { image.UnlockBits(data); }
                    }
                }
            }

            internal void Paint(Renderer p,double cx,double cy,double width,double height,Rgb fill,double alpha)
            {
                double x=cx-width*.5,y=cy-height*.5;
                var tile=p.Bounds(x,y,x+width,y+height);
                int n=p.samples,ink=fill.luma>140000?17:255;
                for(int j=tile.top;j<tile.bottom;j++,tile.y+=n*tile.by)
                {
                    byte* dst=p.bits+j*p.stride+tile.left*4;
                    double px=tile.x;
                    for(int i=tile.left;i<tile.right;i++,px+=n*tile.ax,dst+=4)
                    {
                        double sum=0;
                        for(int v=0;v<n;v++)
                        {
                            int row=(int)Math.Floor((tile.y+v*tile.by-y)*h/height);
                            if(row<0 || row>=h)continue;
                            for(int u=0;u<n;u++)
                            {
                                int col=(int)Math.Floor((px+u*tile.ax-x)*w/width);
                                if(col>=0 && col<w)sum+=pixels[4*(row*w+col)+3];
                            }
                        }
                        if(sum==0)continue;
                        double a=sum*p.weight*alpha/255;
                        Over(dst,ink*a,ink*a,ink*a,a);
                    }
                }
            }
        }
    }
}
