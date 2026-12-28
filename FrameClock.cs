using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Hypr
{
    internal sealed class FrameClock : IDisposable
    {
        const uint HighResolutionTimer = 2, ModifyAndSynchronize = 0x100002;
        [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", ExactSpelling = true)]
        static extern SafeWaitHandle CreateTimer(IntPtr security, IntPtr name, uint flags, uint access);
        [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerW", ExactSpelling = true)]
        static extern SafeWaitHandle CreateLegacyTimer(IntPtr security, bool manualReset, IntPtr name);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, IntPtr callback, IntPtr context, bool resume);
        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(SafeWaitHandle handle, uint timeout);
        [DllImport("user32.dll")]
        static extern uint MsgWaitForMultipleObjectsEx(uint count,ref IntPtr handle,uint timeout,uint mask,uint flags);
        const uint RawInput=0x400, PostedMessage=8, InputAvailable=4;

        readonly SafeWaitHandle timer;
        int rate;
        long epoch, frame;
        internal bool HighResolution { get; private set; }

        internal FrameClock(bool highResolution=true)
        {
            try { if (highResolution) timer = CreateTimer(IntPtr.Zero, IntPtr.Zero, HighResolutionTimer, ModifyAndSynchronize); }
            catch (EntryPointNotFoundException) { }
            HighResolution = timer != null && !timer.IsInvalid;
            if (!HighResolution)
            {
                if (timer != null) timer.Dispose();
                timer = CreateLegacyTimer(IntPtr.Zero, false, IntPtr.Zero);
            }
        }

        internal void Wait(int hz,bool interruptible=false)
        {
            if (hz <= 0) throw new ArgumentOutOfRangeException("hz");
            long now = Stopwatch.GetTimestamp(), frequency = Stopwatch.Frequency;
            if (hz != rate) { epoch = now; frame = 0; rate = hz; }
            // Use the original timeline, skipping any expired deadlines in one step.
            long elapsed = now - epoch;
            frame = Math.Max(frame + 1, elapsed * hz / frequency + 1);
            long ticks = (frame * frequency + hz - 1) / hz - elapsed;
            // Relative one-shot timer in 100 ns units, independent of the wall clock.
            long due = -(ticks * 10000000 + frequency - 1) / frequency;
            if (!timer.IsInvalid && SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            {
                if(interruptible)
                {
                    // Idle frames may be farther apart. Wake on queued mouse input, including a click without motion.
                    IntPtr handle=timer.DangerousGetHandle();
                    uint result=MsgWaitForMultipleObjectsEx(1,ref handle,100,RawInput|PostedMessage,InputAvailable);
                    GC.KeepAlive(timer);
                    if(result==1) { rate=0; return; }
                    if(result==0)return;
                }
                else if(WaitForSingleObject(timer,100)==0)return;
            }
            HighResolution = false;
            Thread.Sleep(Math.Max(1, (int)Math.Ceiling(1000.0 * ticks / frequency)));
        }

        public void Dispose() { timer.Dispose(); }
    }
}
