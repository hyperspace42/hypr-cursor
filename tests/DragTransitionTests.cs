using System;
using System.Linq;

namespace Hypr
{
    internal static class DragTransitionTests
    {
        static unsafe void HeldStretch(Renderer renderer,string kind,int hz)
        {
            var motion=new Motion();
            var options=new Settings { diskOn=false, size=8 };
            motion.Reset(0,0);
            Func<int,byte[]> frame=deform=>{
                options.otherDeform=deform;
                var pixels=new byte[96*96*4];
                fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,96,96,384,2,motion,options,1000);
                return pixels;
            };
            for(int i=1;i<=hz;i++)
                motion.Tick(options,kind,360.0*i/hz,480.0*i/hz,true,0,0,0,1000.0*i/hz,1.0/hz);
            var still=frame(0);
            var normal=frame(100);
            var high=frame(150);
            if(still.SequenceEqual(normal) || normal.SequenceEqual(high))
                throw new InvalidOperationException("Held stretch range lost: "+kind+" at "+hz);
            motion.springValues.xy*=-1;
            if(!high.SequenceEqual(frame(150)))
                throw new InvalidOperationException("Diagonal drag tilted "+kind);
            for(int y=40;y<56;y++)
            for(int x=40;x<56;x++)
                if(still[(y*96+x)*4+3]!=high[(y*96+x)*4+3])
                    throw new InvalidOperationException("Drag moved the hotspot: "+kind);
            for(int i=1;i<=hz;i++)
                motion.Tick(options,kind,360,480,true,0,0,0,1000+1000.0*i/hz,1.0/hz);
            if(!frame(0).SequenceEqual(frame(150)))
                throw new InvalidOperationException("Held stretch did not settle: "+kind);
        }

        static void BlockedPieces(Renderer renderer)
        {
            var s=new Settings {diskOn=false};
            foreach(string kind in new[]{"grab","resize","slider","aeTrim","prRazorNA","prUIFInsert","prFistNo","prNo","prSlipNA"})
            {
                var scene=new Interactions();
                scene.Reset(new XY(),1,0);
                var normal=new Input {kind=kind,angle=Math.PI/2};
                var blocked=new Input {kind="forbidden"};
                for(int i=1;i<=200;i++)scene.Step(normal,s,i*5,.005,1);
                byte[] last=Tests.Raster(renderer,scene.motion,s,1000);
                for(int t=1;t<=560;t++)
                {
                    scene.Step(t<=270?blocked:normal,s,1000+t,.001,1);
                    if(t>7 && t<270 || t>450)continue;
                    byte[] current=Tests.Raster(renderer,scene.motion,s,1000+t);
                    int delta=0;
                    for(int i=3;i<current.Length;i+=4)delta+=Math.Abs(current[i]-last[i]);
                    if(t!=270 && delta>20*4*255)
                        throw new InvalidOperationException("Blocked shape switched abruptly: "+kind+" at "+t);
                    last=current;
                }
            }
        }

        static void BlockedShortcut(Renderer renderer)
        {
            var s=new Settings{diskOn=false};
            foreach(var command in new[]{EditGesture.SelectAll,EditGesture.Find})
            {
                var scene=new Interactions();
                scene.Reset(new XY(),1,0);
                for(int t=5;t<=1000;t+=5)
                    scene.Step(new Input{kind="text",gesture=t==800?command:EditGesture.None},s,t,.005,1);
                byte[] before=Tests.Raster(renderer,scene.motion,s,1000);
                scene.Step(new Input{kind="forbidden"},s,1001,.001,1);
                byte[] after=Tests.Raster(renderer,scene.motion,s,1001);
                int jump=0;
                for(int i=3;i<before.Length;i+=4)jump+=Math.Abs(before[i]-after[i]);
                if(jump>12*4*255)throw new InvalidOperationException("Lost the live shortcut before a blocked drag: "+command);
            }
        }

        static void GripSign(Renderer renderer)
        {
            var s=new Settings {diskOn=false,shadowOn=false,size=8,duration=400};
            foreach(string shape in new[]{"aeLayerMove","prCursorID-5"})
            foreach(string grip in new[]{"hold","move"})
            foreach(bool toGrip in new[]{true,false})
            {
                var m=new Motion();
                m.Reset(0,0);
                bool shared=false;
                for(int i=-120;i<=120;i++)
                {
                    string kind=(i<0)==toGrip?shape:grip;
                    m.Tick(s,kind,0,0,true,0,0,0,1000+i*1000d/120,1d/120);
                    var p=m.b.value;
                    if(!shared && p.reaction>.32 && p.reaction<.52 && p.cross>2.3)
                    {
                        shared=true;
                        var pixels=Tests.Raster(renderer,m,s,1000+i*1000d/120);
                        int left=0,right=0;
                        for(int y=0;y<80;y++)for(int x=0;x<32;x++)
                        {
                            left+=pixels[(80*y+x)*4+3];
                            right+=pixels[(80*y+79-x)*4+3];
                        }
                        if(left<1000 || right<1000)throw new InvalidOperationException("Grip lost a moving stroke: "+shape+" "+grip+" "+toGrip+" "+left+"/"+right);
                    }
                }
                if(!shared || (m.b.value.cross>0)!=toGrip || (m.b.value.reaction>0)==toGrip)
                    throw new InvalidOperationException("Grip did not hand off to "+shape);
            }
        }

        internal static unsafe void Run()
        {
            const int n=96;
            var renderer=new Renderer();
            GripSign(renderer);
            BlockedPieces(renderer);
            BlockedShortcut(renderer);
            var model=new Interactions();
            var frame=new byte[n*n*4];
            var options=new Settings { diskOn=false, size=8, prOn=false,
                color="#101010", accent="#ff4010", edge=1 };
            var input=new Input { kind="forbidden", left=true };
            foreach(bool shortcut in new[]{false,true})
            {
                options.reduced=true;
                input.kind="forbidden";
                model.Reset(input.p,1,0);
                model.Step(input,options,0,.005,1);
                options.reduced=false;
                double previous=0;
                bool detached=false;
                for(int ms=5;ms<=1500;ms+=5)
                {
                    bool blocked=ms>115 && ms<=185 || ms>800;
                    bool link=shortcut && (ms>480 && ms<=800 || ms<100);
                    input.kind=blocked?"forbidden":link?"dropLink":"prCursorID-5";
                    model.Step(input,options,ms,.005,1);
                    Array.Clear(frame,0,frame.Length);
                    fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,ms);
                    double weight=0,center=0;
                    for(int i=0;i<n*n;i++)
                    {
                        int red=frame[i*4+2]-frame[i*4];
                        weight+=red;
                        center+=red*(i%n+i/n+1-n)*.5;
                    }
                    center/=Math.Max(1,weight);
                    if(model.kind!=(blocked?"forbidden":"prCursorID-5") || frame[(n/2*n+n/2)*4+3]<250 || weight<3000 ||
                        Math.Abs(center-previous)>3)
                        throw new InvalidOperationException("Drag marker jumped or disappeared at "+ms);
                    if(ms<115 && center>1)detached=true;
                    if(ms==800 && center<18)throw new InvalidOperationException("Drag badge did not settle");
                    previous=center;
                }
                if(!detached || Math.Abs(previous)>.1)
                    throw new InvalidOperationException("No-drop slash did not leave and return to the center");
            }

            foreach(int hz in new[]{60,144,240})
            {
                model.Reset(input.p,1,0);
                for(int i=1;i<=hz;i++)model.Step(new Input{kind="forbidden"},options,1000d*i/hz,1d/hz,1);
                model.Step(new Input{kind="prRazorNA"},options,1000+1000d/hz,1d/hz,1);
                if(model.motion.b.value.reaction<.95)
                    throw new InvalidOperationException("Razor restarted on the first frame after no-drop at "+hz);
                foreach(string kind in new[]{"aeLayerMove","prCursorID-5","aeSlip","prSlip"})
                    HeldStretch(renderer,kind,hz);
                model.Reset(input.p,1,0);
                double last=0;
                for(int i=1;i<=hz*3;i++)
                {
                    double time=i*1000.0/hz;
                    bool block=time>500 && time<=1050 || time>1650 && time<=1730 || time>1810 && time<=2150;
                    input.kind=block?"forbidden":"aeLayerMove";
                    model.Step(input,options,time,1.0/hz,1);
                    if(time<420)continue;
                    Array.Clear(frame,0,frame.Length);
                    fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,time);
                    double sum=0,moment=0;
                    for(int j=0;j<n*n;j++)
                    {
                        double red=frame[j*4+2]-frame[j*4];
                        sum+=red;moment+=red*(j%n+j/n+1-n)*.5;
                    }
                    double center=moment/Math.Max(1,sum);
                    if(sum<3000 || i*1000.0/hz>450 && Math.Abs(center-last)>680.0/hz ||
                        time>970 && time<1050 && Math.Abs(center)>.15 || time>2800 && center<19)
                        throw new InvalidOperationException("Layer reorder/no-drop discontinuity at "+time+" ms, "+hz+" Hz");
                    last=center;
                }
            }

            model.Reset(input.p,1,0);
            input.kind="prCursorID-5";
            for(int ms=5;ms<=400;ms+=5)
            {
                model.Step(input,options,ms,.005,1);
                if(ms!=70 && ms!=145 && ms!=400)continue;
                Array.Clear(frame,0,frame.Length);
                fixed(byte* ptr=frame)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model.motion,options,ms);
                int left=n,right=0,top=n,bottom=0;
                for(int i=0;i<n*n;i++)
                {
                    if(frame[i*4+2]-frame[i*4]<48)continue;
                    left=Math.Min(left,i%n);right=Math.Max(right,i%n);
                    top=Math.Min(top,i/n);bottom=Math.Max(bottom,i/n);
                }
                if(left==n || ms==145 && right-left<=bottom-top || ms==400 && Math.Abs(right-left-bottom+top)>1)
                    throw new InvalidOperationException("Copy marker failed to peel, open or settle at "+ms);
            }
        }
    }
}
