using System;

namespace Hypr
{
    internal static class DiagnosticsTests
    {
        static void Check(bool ok,string why)
        {
            if(!ok)throw new InvalidOperationException("Diagnostics: "+why);
        }

        internal static void Run()
        {
            foreach(int hz in new[]{60,144,240})
            {
                var sample=new CursorDiagnostics.Sample();
                for(int i=0;i<hz*2;i++)
                    sample.Tick(i*500.0/hz,i%2==0,true,false,hz);
                sample.Finish(1000,250,4);
                Check(sample.fps==hz && sample.visible && !sample.idle && sample.refresh==hz,"exclude empty ticks");
                Check(sample.frameMs.HasValue && Math.Abs(sample.frameMs.Value-1000.0/hz)<.0001,"interval");
                Check(sample.cpu==6.25,"CPU divided by processor count");
            }
            var sparse=new CursorDiagnostics.Sample();
            sparse.Tick(250,true,true,true,240);
            sparse.Tick(500,true,false,false,240);
            sparse.Finish(1250,0,8);
            Check(sparse.fps==.8 && sparse.frameMs==null && !sparse.visible && sparse.idle,"hidden or single frame");
            var meter=new CursorDiagnostics();
            meter.Tick(true,true,false,239.98);
            var first=meter.Read();
            meter.Tick(false,true,true,239.98);
            var second=meter.Read();
            Check(!first.idle && second.idle && second.fps==0 && second.frameMs==null,"independent samples");
            Check(second.refresh==239.98 && second.memory>0 && second.cpu>=0 && second.cpu<=100,"process counters");
        }
    }
}
