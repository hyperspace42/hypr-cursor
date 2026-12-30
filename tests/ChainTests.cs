using System;

namespace Hypr
{
    internal static class ChainTests
    {
        internal static void Run()
        {
            foreach(int rate in new[]{60,144,240})
                foreach(string kind in new[]{"dot","text","typing"})
                    foreach(int gap in new[]{80,120,410,550,650})
                        foreach(string command in new[]{"copy","cut","select"})
                            Check(rate,kind,gap,command);
            foreach(int rate in new[]{60,144,240})Check(rate,"link",550,"select");
            Check(240,"text",820,"select");
        }

        static void Check(int rate,string kind,int gap,string command)
        {
            var s=new Settings {diskOn=false,typingChoice=rate==60?0:rate==144?1:2};
            var model=new Interactions();
            model.Reset(new XY(),1,0);
            var m=model.motion;
            var b=m.b;
            double dt=1.0/rate,now=0;
            var f=new Input {kind=kind=="typing"?"text":kind};
            Action<int> wait=ms=>{
                double end=now+ms;
                while(now<end)
                {
                    double next=Math.Min(end,now+dt*1000);
                    model.Step(f,s,next,(next-now)*.001,1);
                    now=next;
                }
            };
            string label=kind+" "+command+" "+rate+" Hz "+gap+" ms ";
            Action<bool,string> expect=(ok,where)=>{
                if(!ok)throw new InvalidOperationException(label+where);
            };
            f.chars=kind=="typing"?4:0;
            wait(900);
            f.chars=0;
            if(command=="copy")
            {
                model.Step(new Input {kind=f.kind,gesture=EditGesture.SelectAll},s,now,.001,1);
                wait(gap);
                expect(m.actions.gesture==EditGesture.SelectAll,"selection lost");
            }
            bool select=command=="select";
            model.Step(select?new Input {kind=f.kind,gesture=EditGesture.SelectAll}:
                new Input {kind=f.kind,shortcut=command},s,now,.001,1);
            wait(gap);
            expect(select?m.actions.gesture==EditGesture.SelectAll:b.clipboard && b.value.reaction>(gap==80?.2:.4),"source vanished");
            if(command=="copy" && gap==120)expect(b.value.gather<-.02,"copy lost its outward spring");
            if(command=="copy" && gap==410)expect(b.value.gather>.1 && b.velocity.gather>0,"copy did not start returning");
            if(command=="cut" && kind=="typing" && gap==120)
                expect(b.value.gather<-.06 && b.value.angle<.74,"typing beads did not swing into the cut");
            bool retired=select && gap==820;
            double angle=select && !retired?Math.PI/2:b.value.angle;
            var renderer=new Renderer();
            var before=Tests.Raster(renderer,m,s,now);
            model.Step(new Input {kind=f.kind,shortcut="paste"},s,now,.001,1);
            expect(b.fold==0 && b.effect=="paste" && Math.Abs(b.value.angle-angle)<.01,"paste jumped");
            var after=Tests.Raster(renderer,m,s,now);
            int area=0,delta=0;
            for(int i=0;i<before.Length;i++)
            {
                area+=before[i];
                delta+=Math.Abs(before[i]-after[i]);
            }
            expect(area>0 && delta<area/8,"shape changed on keydown");
            wait(90);
            if(retired)
            {
                expect(b.value.caretPaste==1,"retired handles replaced regular caret paste");
                return;
            }
            if(select)expect(b.clipboard && b.value.caretPaste==0 && b.value.angle>1.3,"paste did not inherit both handles");
            expect(b.value.angle>0 && b.value.angle<angle && b.value.pickup>.4 && b.value.relay>.1,"missing arc");
            wait(160);
            if(command=="cut" && gap==410)
                expect(b.value.angle<-.04 && b.value.gather<-.06,"cut lost momentum during paste");
            expect(b.value.relay>.9 && b.value.pickup>.85,"lost leading bead");
            wait(115);
            expect(b.value.pickup>.95,"bead fell before the exit began");
            wait(90);
            if(f.kind=="text")
                expect(b.value.bar>0 && b.value.pickup+b.value.bar/8>.92,"missing return to the caret");
            wait(1100);
            expect(b.value.reaction==0 && !b.clipboard && b.value.relay==0 && b.value.pickup==0 &&
                b.value.gather==0 && b.value.landing==0 && !b.pasteFromCut,"residual motion");
        }
    }
}
