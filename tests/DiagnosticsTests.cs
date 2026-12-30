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
                Check(sample.slowFrames==0 && sample.p99Ms.HasValue && Math.Abs(sample.p99Ms.Value-1000.0/hz)<.0001,"position-only half ticks");
                Check(sample.cpu==6.25,"CPU divided by processor count");
            }
            var motion=new CursorDiagnostics.Sample();
            for(int i=0;i<=98;i++)motion.Tick(i*4,true,true,false,240);
            motion.Tick(399,true,true,false,240);
            motion.Tick(419,true,true,false,240);
            motion.Tick(600,false,true,false,240,false);
            motion.Tick(950,true,true,false,240);
            motion.Tick(955,true,true,true,240);
            motion.Tick(1050,true,true,false,240);
            motion.Tick(1100,true,false,false,240);
            motion.Tick(1250,true,true,false,240);
            motion.Tick(1350,true,true,false,60);
            motion.Finish(1500,0,4);
            Check(motion.p99Ms==7 && motion.maxMs==20 && motion.slowFrames==2 && motion.frameMs==4.19,
                "count active gaps only, ignoring pauses, hidden frames and rate changes");
            var next=new CursorDiagnostics.Sample {last=motion.last,refresh=motion.refresh};
            next.Tick(1370,true,true,false,60);
            next.Finish(1000,0,4);
            Check(next.maxMs==20 && next.slowFrames==0,"carry the last active frame across samples and scale the threshold to 60 Hz");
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
