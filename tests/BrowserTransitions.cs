using System;

namespace Hypr
{
    internal static class BrowserTransitions
    {
        static void Check(bool value,string label)
        {
            if(!value)throw new InvalidOperationException("Browser transition: "+label);
        }

        internal static void Run()
        {
            var s=new Settings();
            var web=new BrowserMotion();
            var f=new Input{browser=true};
            foreach(double age in new double[]{55,225,350,490})
            {
                f.web=WebAction.Open;web.Step(f,s,0,false,false);
                double exit=web.TabExit(age);
                f.web=WebAction.Close;web.Step(f,s,age,false,false);
                Check(web.closing && web.openMs==age && web.openExit==exit,"close captures the current plus");
                f.web=WebAction.None;
                Check(!web.Step(f,s,age+411,false,false),"return settles");
            }
            f.web=WebAction.Close;web.Step(f,s,0,false,false);
            Check(!web.closing && web.finish==470,"standalone close");
            foreach(WebAction dir in new[]{WebAction.Next,WebAction.Previous})
            {
                web.Reset();
                f.web=dir;web.Step(f,s,0,false,false);
                foreach(double now in new double[]{225,254,355,670})
                {
                    double age=now-web.start,phase=web.Phase(age),tail=web.Phase(age-60.48);
                    double life=Renderer.TabLife(web,age);
                    f.web=f.web==WebAction.Next?WebAction.Previous:WebAction.Next;
                    web.Step(f,s,now,false,false);
                    Check(web.reversing && web.departure==dir && web.Phase(0)==phase &&
                        Math.Abs(web.Phase(-60.48)-tail)<1e-8 && Renderer.TabLife(web,0)==life,"continuous reversal");
                    if(now==225)Check(web.Phase(1)>225 && web.Phase(355)==0,"inertia before return");
                }
                Check(web.Phase(355)==540 && Renderer.TabLife(web,399)==0,"mirrored landing");
                f.web=WebAction.None;
                Check(!web.Step(f,s,1069,false,false),"reversal settles");
            }
        }
    }
}
