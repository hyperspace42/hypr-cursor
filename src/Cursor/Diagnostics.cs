using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Hypr
{
    // Count successful overlay submissions, once per tick even with several click waves.
    internal sealed class CursorDiagnostics
    {
        internal sealed class Sample
        {
            public double fps,cpu,memory,refresh;
            public double? frameMs,p99Ms,maxMs;
            public int slowFrames;
            public bool visible,idle=true;
            internal IntPtr coveringWindow;
            public string blocker;
            readonly List<double> gaps=new List<double>(1024);
            internal double last=double.NaN;
            double total;
            int frames;

            internal void Tick(double now,bool presented,bool shown,bool quiet,double hz,bool active=true)
            {
                visible=shown;
                idle=!shown || quiet;
                if(idle || !active || hz<=0 || refresh!=hz)last=double.NaN;
                refresh=shown?hz:0;
                if(!shown || !presented)return;
                frames++;
                if(idle || !active || hz<=0)return;
                if(now>last)
                {
                    double gap=now-last;
                    gaps.Add(gap);
                    total+=gap;
                    if(gap>1500/hz)slowFrames++;
                }
                last=now;
            }

            internal void Finish(double duration,double cpuMs,int cores)
            {
                if(duration<=0)return;
                fps=1000*frames/duration;
                if(gaps.Count>0)
                {
                    gaps.Sort();
                    frameMs=total/gaps.Count;
                    p99Ms=gaps[(int)Math.Ceiling(.99*gaps.Count)-1];
                    maxMs=gaps[gaps.Count-1];
                }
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

        internal void Tick(bool presented,bool shown,bool quiet,double hz,bool active=true,IntPtr coveringWindow=default(IntPtr))
        {
            lock(gate)
            {
                current.Tick(clock.Elapsed.TotalMilliseconds,presented,shown,quiet,hz,active);
                current.coveringWindow=shown ? IntPtr.Zero : coveringWindow;
            }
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
                next.last=result.last;
                current=next;
            }
            result.Finish(now-since,cpu-lastCpu,Environment.ProcessorCount);
            if(result.coveringWindow!=IntPtr.Zero)result.blocker=SystemPolicy.ProgramName(result.coveringWindow);
            result.memory=Environment.WorkingSet/1048576.0;
            lastCpu=cpu;
            since=now;
            return result;
        }
    }
}
