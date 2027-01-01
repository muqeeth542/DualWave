namespace DualWave.Core;

// Render-thread controller. All time windows use frame counts, independent of UI and wall clock.
internal sealed class ClockControl(int rate, BufferProfile profile, bool enabled)
{
    private int reserve, window, stableFrames, gapFrames;
    private double weightedMs, filteredError;
    private bool streaming;
    public int TargetMs => profile.PrefillMs + reserve;
    public int Ppm { get; private set; }
    public long Recoveries { get; private set; }

    public void Reset(bool clearReserve)
    {
        window = stableFrames = gapFrames = Ppm = 0;
        weightedMs = filteredError = 0;
        streaming = false;
        if (clearReserve) reserve = 0;
    }

    public void Observe(int available, int demand, bool ready, int added)
    {
        if (!enabled || demand == 0) return;
        if (streaming && available < demand)
        {
            Reset(false);
            gapFrames = demand - available;
            return;
        }
        if (gapFrames > 0)
        {
            // Wait for packets to return. A long idle loopback gap is not a glitch.
            if (available > 0 && gapFrames <= rate / 10)
            {
                reserve = Math.Min(reserve + 10, profile.CeilingMs - profile.PrefillMs - 20);
                Recoveries++;
                gapFrames = 0;
            }
            else if ((gapFrames += demand) > rate / 10) Reset(true);
        }
        if (!ready || available < demand) return;
        streaming = true;
        stableFrames += demand;
        if (stableFrames >= rate * 30)
        {
            reserve = Math.Max(0, reserve - 5);
            stableFrames = 0;
        }
        weightedMs += 1000.0 * (available - added) / rate * demand;
        window += demand;
        if (window < rate) return;
        double error = weightedMs / window - TargetMs;
        filteredError += .35 * (error - filteredError);
        // Ignore packet jitter. Positive correction consumes B's backlog faster.
        double excess = Math.Max(0, Math.Abs(filteredError) - 2);
        Ppm = Math.Sign(filteredError) * (int)Math.Min(1000, excess * 90);
        window = 0;
        weightedMs = 0;
    }
}
