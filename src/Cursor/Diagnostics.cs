using System;
using System.Diagnostics;

namespace Hypr
{
    // Count successful overlay submissions, once per tick even with several click waves.
    internal sealed class CursorDiagnostics
    {
        internal sealed class Sample
        {
            public double fps,cpu,memory,refresh;
            public double? frameMs;
            public bool visible,idle=true;
            double first,last;
            int frames;

            internal void Tick(double now,bool presented,bool shown,bool quiet,double hz)
            {
                visible=shown;
                idle=!shown || quiet;
                refresh=shown?hz:0;
                if(!shown || !presented)return;
                if(frames++==0)first=now;
                last=now;
            }

            internal void Finish(double duration,double cpuMs,int cores)
            {
                if(duration<=0)return;
                fps=1000*frames/duration;
                if(frames>1)frameMs=(last-first)/(frames-1);
                cpu=Math.Min(100,100*Math.Max(0,cpuMs)/(duration*cores));
            }
        }

        static double ProcessTime()
        {
            using(var app=Process.GetCurrentProcess())return app.TotalProcessorTime.TotalMilliseconds;
        }

        readonly object gate=new object();
        double lastCpu=ProcessTime(),since;
        readonly Stopwatch clock=Stopwatch.StartNew();
        Sample current=new Sample();

        internal void Tick(bool presented,bool shown,bool quiet,double hz)
        {
            lock(gate)current.Tick(clock.Elapsed.TotalMilliseconds,presented,shown,quiet,hz);
        }

        // The UI polls process counters outside the lock so it never stalls the render thread.
        internal Sample Read()
        {
            double cpu=ProcessTime();
            var next=new Sample();
            Sample result;
            double now;
            lock(gate)
            {
                now=clock.Elapsed.TotalMilliseconds;
                result=current;
                next.visible=result.visible; next.idle=result.idle; next.refresh=result.refresh;
                current=next;
            }
            result.Finish(now-since,cpu-lastCpu,Environment.ProcessorCount);
            result.memory=Environment.WorkingSet/1048576.0;
            lastCpu=cpu;
            since=now;
            return result;
        }
    }
}
