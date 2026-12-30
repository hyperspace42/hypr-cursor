using System;

namespace Hypr
{
    internal static class SignalTests
    {
        static void Check(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException("Input indicators: "+why);
        }

        internal static void Run()
        {
            var state=new InputWindow.Signals();
            var f=new Input {kind="dot"};
            var layout=new Settings {capsOn=false};
            state.Sample(ref f,-1,0x409,0);
            state.Read(ref f,layout,0,IntPtr.Zero);
            Check(f.language==null && f.caps==0,"first sample");
            state.Sample(ref f,-1,0x809,32);
            state.Read(ref f,layout,32,IntPtr.Zero);
            Check(f.language==null,"same language on a different layout");
            state.Mouse(0x40);
            state.Pause();
            state.Read(ref f,layout,96,IntPtr.Zero);
            Check(f.navigation==0,"no stale click on return");
            state.Sample(ref f,-1,0,97);
            state.Sample(ref f,-1,0xffff,98);
            state.Read(ref f,layout,99,IntPtr.Zero);
            Check(f.language==null,"missing or unsupported layout");
            state.Sample(ref f,-1,0x419,100);
            state.Read(ref f,layout,100,IntPtr.Zero);
            Check(f.language=="RU","layout change");
            state.Presented();
            f=new Input {kind="text",chars=1,editing=true,shortcut="paste"};
            state.Sample(ref f,1,0x409,101);
            state.Read(ref f,layout,101,IntPtr.Zero);
            Check(f.language=="EN" && f.caps==1,"independent simultaneous changes");
            state.Presented();
            f=new Input {kind="text",chars=1,editing=true,shortcut="paste"};
            for (int i=0;i<480;i++) state.Sample(ref f,1,0x409,102);
            state.Read(ref f,layout,102,IntPtr.Zero);
            Check(f.language==null && f.caps==0 && f.chars==1 && f.editing && f.shortcut=="paste","holding and typing");
            state.Sample(ref f,-1,0x419,103);
            state.Read(ref f,layout,103,IntPtr.Zero);
            Check(f.language=="RU" && f.caps==-1,"switch back");
            state.Presented();
            f=new Input();
            for (int t=110;t<=1630;t+=32)
            {
                state.Read(ref f,layout,t,IntPtr.Zero);
                state.Pause();
            }
            state.Sample(ref f,0,0x409,1640);
            state.Read(ref f,layout,1640,IntPtr.Zero);
            Check(f.language==null,"no delivery while hidden");
            state.Pause();
            f=new Input {kind="typing",left=true,wheel=120};
            state.Read(ref f,layout,1660,IntPtr.Zero);
            Check(f.language=="EN" && f.left && f.wheel==120,"switch after a long Win+Space overlay");
            f=new Input {kind="aePen"};
            state.Read(ref f,layout,1680,IntPtr.Zero);
            Check(f.language=="EN","retry after an obscured frame");
            state.Presented();
            state.Read(ref f,layout,1690,IntPtr.Zero);
            Check(f.language==null,"deliver once");
            state.Sample(ref f,0,0x419,1691);
            state.Read(ref f,layout,2510,IntPtr.Zero);
            Check(f.language==null,"ignore old hidden changes");
            state.Sample(ref f,0,0x409,2511);
            state.Read(ref f,layout,2512,IntPtr.Zero,true);
            state.Read(ref f,layout,2513,IntPtr.Zero);
            state.Sample(ref f,0,0x419,2513);
            state.Read(ref f,layout,2514,IntPtr.Zero);
            Check(f.language==null,"no replay after pausing");
            f=new Input();
            state.Sample(ref f,0,0x409,2515);
            state.Read(ref f,layout,2516,IntPtr.Zero,localPointer:true);
            Check(f.language=="EN","send to the local Studio pointer without a native frame");
            state.Read(ref f,layout,2517,IntPtr.Zero,localPointer:true);
            Check(f.language==null,"no repeat on the web pointer");
            f.kind="text";
            state.Read(ref f,layout,2518,IntPtr.Zero);
            Check(f.language==null,"leaving Studio must not replay a delivered change");
            state=new InputWindow.Signals();

            var settings=new Settings {languageOn=false,capsOn=false};
            f=new Input {taps=1,wheel=120};
            state.Mouse(0x40);
            state.Mouse(0x80);
            state.Read(ref f,settings,200,IntPtr.Zero);
            Check(f.navigation==-1 && f.taps==1 && f.wheel==120,"short back press alongside left click and wheel");
            state.Mouse(0x100);
            state.Read(ref f,settings,201,IntPtr.Zero);
            Check(f.navigation==1,"forward between keyboard samples");
            state.Mouse(0x400);
            state.Read(ref f,settings,202,IntPtr.Zero);
            Check(f.navigation==0,"no side button repeat while scrolling");
            settings.navigationOn=false;
            f=new Input();
            state.Mouse(0x40);
            state.Read(ref f,settings,203,IntPtr.Zero);
            Check(f.cancelTyping && f.navigation==0,"hidden navigation still ends a typing session");
            settings.navigationOn=true;
            f=new Input();
            state.Read(ref f,settings,204,IntPtr.Zero);
            state.Sample(ref f,1,0x419,204);
            f.kind="dot";
            state.Read(ref f,layout,205,IntPtr.Zero);
            Check(f.navigation==0 && f.language==null && f.caps==0,"no stale events after re-enable");
            state.Pause();
            state.Read(ref f,new Settings {capsOn=false},2200,IntPtr.Zero);
            state.Sample(ref f,-1,0x409,2200);
            state.Read(ref f,layout,2201,IntPtr.Zero);
            Check(f.language==null && f.caps==0,"silent baseline after a long pause");
        }
    }
}
