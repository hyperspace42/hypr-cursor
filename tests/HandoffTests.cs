using System;

namespace Hypr
{
    internal static class HandoffTests
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Cursor handoff: "+detail);
        }

        internal static unsafe void Run()
        {
            var renderer=new Renderer();
            var model=new Motion();
            const int n=96;
            byte[] pixels=new byte[n*n*4];
            foreach(int style in new[]{0,1,2})
            foreach(string target in new[]{"dot","link","text","paste","scrollX","scrollY"})
            {
                var s=new Settings {diskOn=false,typingChoice=style,size=new[]{8,5,20}[style],
                    gap=new[]{3,12,1}[style],duration=new[]{560,200,1100}[style],
                    hoverSize=new[]{230,85,155}[style],reduced=true};
                bool pan=target.StartsWith("scroll",StringComparison.Ordinal);
                model.Reset(0,0);
                model.Tick(s,pan?"pan":"typing",0,0,false,0,0,0,0,.01);
                s.reduced=false;
                bool late=false;
                for(int ms=0;ms<=1500;ms+=10)
                {
                    string kind=target=="paste" && ms>=390 ? "text" : target;
                    model.Tick(s,kind,0,0,false,0,pan && target=="scrollX"?-1:0,pan?.8:0,10+ms,.01);
                    var h=model.handoff;
                    if(ms==0)Check(h.path==(pan?"pan":target=="link"?"dot":target),"start "+target);
                    if(h.path==null)break;
                    late|=h.ms>350;
                    if(ms%30!=0)continue;
                    Array.Clear(pixels,0,pixels.Length);
                    fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,n,n,n*4,1,model,s,10+ms);
                    int visible=0;
                    for(int i=3;i<pixels.Length;i+=4)if(pixels[i]>150)visible++;
                    Check(visible>=9,"empty cursor "+target);
                }
                Check(late && model.handoff.path==null,"finish "+target);
                if(target=="paste")Check(model.b.value.bar>0 && model.b.value.reaction==0,"no second paste");
            }
            var settings=new Settings {reduced=true};
            foreach(string exit in new[]{"text","link"})
            {
                settings.reduced=true;
                model.Reset(0,0);
                model.Tick(settings,"typing",0,0,false,0,0,0,0,.01);
                settings.reduced=false;
                for(int i=1;i<=29;i++)model.Tick(settings,i<14?exit:"typing",0,0,false,0,0,0,i*10,.01);
                Check(model.handoff.path==null && model.b.value.typing>.99,"resume typing from "+exit);
            }
            foreach(string path in new[]{"dot","text","paste"})
            {
                settings.reduced=true;
                model.Reset(0,0);
                model.Tick(settings,"typing",0,0,false,0,0,0,0,.005);
                settings.reduced=false;
                for(int i=1;i<=25;i++)model.Tick(settings,path,0,0,false,0,0,0,5*i,.005);
                model.Tick(settings,"link",0,0,true,0,0,0,130,.005);
                Check(model.handoff.path==path && (model.handoff.settle>0)==(path!="dot") && model.b.goal.ink==1,
                      "redirect from "+path);
                // Dot and link share a path, so the 96 ms redirect starts on entry into text.
                for(int i=27;i<=54;i++)model.Tick(settings,i<34?"link":"text",0,0,false,0,0,0,5*i,.005);
                Check(model.handoff.path==null && model.b.value.bar>0 && model.b.value.typing==0,
                      "settle into latest target "+path);
            }
            // Cross two link boundaries, the second just before the last bead lands.
            var link=new Settings {reduced=true,duration=560,hoverSize=230,diskOn=false,color="#000000",accent="#ff0000"};
            model.Reset(0,0);
            model.Tick(link,"typing",0,0,false,0,0,0,0,.005);
            link.reduced=false;
            for(int ms=5;ms<=435;ms+=5)
            {
                model.Tick(link,ms<170||ms>=380?"link":"dot",0,0,false,0,0,0,ms,.005);
                Check(model.handoff.path=="dot" && model.handoff.ms==ms-5 && model.handoff.settle==0,
                    "link boundary restarted the stagger");
                Check(model.b.value.tail==0 && model.b.velocity.tail==0,"hidden trail before the last bead lands");
            }
            Array.Clear(pixels,0,pixels.Length);
            fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,n,n,n*4,2,model,link,435);
            double diameter=model.b.value.diameter,ink=model.b.value.ink;
            int center=(n*n/2+n/2)*4;
            Check(Math.Abs(pixels[center+2]-255*ink*ink*(3-2*ink))<2,"link tint applied twice");
            double width=0;
            for(int i=0;i<n;i++)width+=pixels[(n*n/2+i)*4+3]/255.0;
            Check(Math.Abs(width-2*diameter)<.35,"link size before landing");
            model.Tick(link,"link",0,0,false,0,0,0,440,.005);
            Check(model.handoff.path==null && Math.Abs(model.b.value.diameter-diameter)<.4,"link size snapped");
            for(int ms=445;ms<=2000;ms+=5)model.Tick(link,"link",0,0,false,0,0,0,ms,.005);
            Check(model.b.value.diameter==link.size*link.hoverSize/100 && model.b.value.ink==1,"link at rest");
            foreach(int pause in new[]{85,610})
            {
                link.reduced=true;link.duration=1100;
                model.Reset(0,0);
                model.Tick(link,"typing",0,0,false,0,0,0,0,.005);
                link.reduced=false;
                for(int ms=5;ms<=pause;ms+=5)model.Tick(link,"link",0,0,false,0,0,0,ms,.005);
                double phase=model.handoff.TypingClock;
                model.Tick(link,"typing",0,0,false,0,0,0,pause+5,.005);
                if(pause==85)Check(Math.Abs(model.handoff.TypingClock-phase)<10,"resume without a phase jump");
                else Check(model.handoff.path==null && model.b.value.typing<.01,"resume after the dots have merged");
            }
            settings.reduced=true;
            model.Tick(settings,"text",0,0,false,0,0,0,300,.01);
            Check(model.handoff.path==null && model.b.value.typing==0,"reduced motion");
            model.Tick(settings,"pan",0,0,false,0,0,0,310,.01);
            settings.reduced=false;
            for(int i=1;i<=21;i++)model.Tick(settings,i<13?"scrollY":"pan",0,0,false,0,0,1,310+10*i,.01);
            Check(model.handoff.path==null && model.b.effect=="pan" && model.b.value.reaction==1 &&
                model.b.value.scrollY==0,"return to autoscroll origin");
        }
    }
}
