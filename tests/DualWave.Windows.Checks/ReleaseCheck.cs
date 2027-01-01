using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using DualWave.App;
using NAudio.CoreAudioApi;
using NAudio.Wave;

// This check never starts a mirror. Only the separately launched release EXE sends audio to B.
// Both monitors read render-loopback packets. Only signal statistics leave their RAM buffers.
internal static class ReleaseCheck
{
    private const int Rate = 48000, Step = 4, Length = 1536;
    private static readonly float[] Marker = Enumerable.Range(0,Length).Select(i =>
    {
        double t = i/(double)Rate;
        return (float)(Math.Sin(Math.PI*i/Length)*Math.Sin(2*Math.PI*(550*t+53000*t*t)));
    }).ToArray();

    private sealed class Pilot : IWaveProvider
    {
        private int frame;
        private readonly Random rng = new(841);
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate,2);
        public int Read(Span<byte> buffer)
        {
            var samples = MemoryMarshal.Cast<byte,float>(buffer);
            for (int i=0; i+1<samples.Length; i+=2)
            {
                int k = frame - Rate/3;
                float v = .00007f*(rng.NextSingle()*2-1);
                if ((uint)k<Length) v += Marker[k]*.00045f;
                samples[i]=samples[i+1]=v;
                frame = (frame+1)%Rate;
            }
            return buffer.Length;
        }
    }

    private sealed class Monitor
    {
        private const int Size=Rate*2/Step;
        private readonly float[] audio=new float[Size];
        private readonly double[] time=new double[Size], callback=new double[Size];
        public readonly List<double> Arrival=[];
        public readonly List<(double time,int length)> Pauses=[];
        private double gapStart;
        private readonly float[] template=Marker.Where((_,i)=>i%Step==0).ToArray();
        private readonly object gate=new();
        private int n, zeros, phase;
        private double last=-1e9;
        public int Gaps {get; private set;}
        public long GapFrames {get; private set;}
        public long Samples {get; private set;}
        public int Overruns {get; private set;}
        public readonly List<double> Marks=[];
        public void Add(ReadOnlySpan<byte> buffer,double ms)
        {
            double receipt=Stopwatch.GetTimestamp()*1000d/Stopwatch.Frequency;
            var data=MemoryMarshal.Cast<byte,float>(buffer);
            lock(gate)
            {
                for(int i=0;i<data.Length/2;i++)
                {
                    float sample=data[2*i];
                    Samples++;
                    if(sample==0)
                    {
                        if(zeros==0)gapStart=receipt;
                        zeros++;
                        if(zeros==240){ Gaps++; GapFrames+=240; }
                        else if(zeros>240) GapFrames++;
                    }
                    else
                    {
                        if(zeros>=240) Pauses.Add((gapStart,zeros));
                        zeros=0;
                    }
                    if(++phase<Step) continue;
                    phase=0;
                    if(n==Size){Overruns++; n=0;}
                    audio[n]=sample;
                    callback[n]=receipt+1000d*(i-data.Length/2)/Rate;
                    time[n++]=ms+1000d*i/Rate;
                }
            }
        }
        private readonly float[] work=new float[Size];
        private readonly double[] stamp=new double[Size], arrived=new double[Size];
        public void Scan()
        {
            int count;
            lock(gate)
            {
                count=n;
                if(count<template.Length)return;
                Array.Copy(audio,work,count);
                Array.Copy(time,stamp,count);
                Array.Copy(callback,arrived,count);
                int keep=template.Length-1;
                Array.Copy(audio,count-keep,audio,0,keep);
                Array.Copy(time,count-keep,time,0,keep);
                Array.Copy(callback,count-keep,callback,0,keep);
                n=keep;
            }
            float norm=Dot(template,template);
            for(int i=0;i<=count-template.Length;i++)
            {
                if(stamp[i]-last<650) continue;
                var part=work.AsSpan(i,template.Length);
                float v=Dot(template,part);
                if(v<=.000002f*norm || v*v < .29f*norm*Dot(part,part))continue;
                int best=i;
                for(int j=i+1;j<=Math.Min(i+12,count-template.Length);j++)
                {
                    float value=Dot(template,work.AsSpan(j,template.Length));
                    if(value>v){best=j;v=value;}
                }
                last=stamp[best];
                Marks.Add(last);
                Arrival.Add(arrived[best]);
            }
        }
        private static float Dot(ReadOnlySpan<float> x,ReadOnlySpan<float> y)
        {
            int i=0;
            var sum=Vector<float>.Zero;
            for(;i<=x.Length-Vector<float>.Count;i+=Vector<float>.Count)
                sum+=new Vector<float>(x[i..])*new Vector<float>(y[i..]);
            float v=Vector.Sum(sum);
            for(;i<x.Length;i++) v+=x[i]*y[i];
            return v;
        }
        public string Summary => $"marks={Marks.Count},gaps={Gaps},zeroMs={GapFrames/48d:F1},overruns={Overruns},frames={Samples}";
    }

    private static WasapiRecorder Listener(MMDevice endpoint, Monitor monitor)
    {
        var recorder = new WasapiRecorderBuilder().WithDevice(endpoint).WithLoopbackCapture()
            .WithFormat(WaveFormat.CreateIeeeFloatWaveFormat(Rate,2)).WithSharedMode().WithBufferLength(120).Build();
        recorder.DataAvailable+=(data,flags,pos,qpc)=>monitor.Add(data,qpc/10000d);
        return recorder;
    }
    public static async Task Run(string source,string dest,int seconds)
    {
        if(seconds is < 5 or > 3600)throw new ArgumentOutOfRangeException(nameof(seconds));
        using var app=Process.GetProcessesByName("DualWave").Single();
        if(app.MainModule?.FileVersionInfo.ProductVersion!="0.3.0")throw new Exception("Expected running v0.3.0");
        using var catalog=new MMDeviceEnumerator();
        using var a=catalog.GetDevice(source);
        using var b=catalog.GetDevice(dest);
        if(source==dest || Devices.Rate(a)!=Rate || Devices.Rate(b)!=Rate)throw new Exception("Need distinct 48 kHz outputs");
        var ma=new Monitor(); var mb=new Monitor();
        using var ca=Listener(a,ma); using var cb=Listener(b,mb);
        using var p=new WasapiPlayerBuilder().WithDevice(a).WithSharedMode().WithLatency(100).Build();
        p.Init(new Pilot());
        ca.StartRecording();cb.StartRecording();p.Play();
        var sw=Stopwatch.StartNew();
        Console.WriteLine($"START {DateTimeOffset.Now:O} EXE={app.Id} seconds={seconds}");
        int next=5;
        long previousB=0;
        double lastPacket=0;
        string? interrupted=null;
        double previous=app.TotalProcessorTime.TotalSeconds, previousTime=0;
        while(sw.Elapsed.TotalSeconds<seconds+2.1)
        {
            await Task.Delay(200);
            ma.Scan();mb.Scan();
            double elapsed=sw.Elapsed.TotalSeconds;
            if(mb.Samples!=previousB) { previousB=mb.Samples; lastPacket=elapsed; }
            if(app.HasExited || p.PlaybackState!=PlaybackState.Playing)
                interrupted="Application or pilot stopped";
            else if(elapsed-lastPacket>=5)
                interrupted="No B packets for five seconds";
            if(interrupted!=null) break;
            if(elapsed>=next)
            {
                if(!Devices.RouteAvailable(Devices.List(),source,dest))
                {
                    interrupted="Route changed";
                    break;
                }
                app.Refresh();
                double cpu=app.TotalProcessorTime.TotalSeconds;
                Console.WriteLine($"{elapsed:F1}s A {ma.Summary} B {mb.Summary} CPU={(cpu-previous)*100/(elapsed-previousTime)/Environment.ProcessorCount:F1}% RAM={app.WorkingSet64/1048576d:F0}MiB");
                previousTime=elapsed;previous=cpu;
                if(elapsed>=15 && mb.GapFrames>mb.Samples-Rate*5 && mb.Arrival.Count==0)
                {
                    interrupted="B is silent";
                    break;
                }
                next=next==5 ? 15 : next+15;
            }
        }
        p.Stop();
        if(interrupted!=null) Console.WriteLine($"PARTIAL {sw.Elapsed.TotalSeconds:F1}s {interrupted}");
        await Task.Delay(350);
        ca.StopRecording();cb.StopRecording();
        ma.Scan();mb.Scan();
        Console.WriteLine($"END {DateTimeOffset.Now:O} A {ma.Summary} B {mb.Summary}");
        Console.WriteLine("A " + string.Join(",",ma.Marks.Take(5)));
        Console.WriteLine("B " + string.Join(",",mb.Marks.Take(5)));
        var delays=new List<double>();
        var arrivals=new List<double>();
        int index=0;
        for(int k=0;k<ma.Marks.Count;k++)
        {
            double t=ma.Marks[k];
            while(index<mb.Marks.Count && mb.Arrival[index]<ma.Arrival[k]-100)index++;
            if(index>=mb.Marks.Count || mb.Arrival[index]-ma.Arrival[k]>500)continue;
            double arrival=mb.Arrival[index]-ma.Arrival[k];
            arrivals.Add(arrival);
            double delay=mb.Marks[index++]-t;
            delays.Add(delay);
            Console.WriteLine($"MARK {(t-ma.Marks[0])/1000:F2} {delay:F3} {arrival:F3}");
        }
        if(delays.Count==0)throw new Exception("No reliable matches");
        foreach(var monitor in new[]{ma,mb})
        {
            var gaps=monitor.Pauses.Where(g=>g.time>monitor.Arrival.First() && g.time<monitor.Arrival.Last()).ToArray();
            Console.WriteLine($"ACTIVE {(monitor==ma?"A":"B")} {gaps.Length} events {gaps.Sum(g=>g.length)/48d:F2}ms");
            foreach(var gap in gaps)Console.WriteLine($"GAP {(monitor==ma?"A":"B")} {(gap.time-ma.Arrival.First())/1000:F2} {gap.length/48d:F3}");
        }
        var host=arrivals.Order().ToArray();
        Console.WriteLine($"ARRIVAL {host.Length} mean {host.Average():F2} p05 {host[host.Length/20]:F2} median {host[host.Length/2]:F2} p95 {host[host.Length*95/100]:F2} max {host[^1]:F2} ms");
        var sorted=delays.Order().ToArray();
        Console.WriteLine($"MATCHED {delays.Count} mean {delays.Average():F2} p05 {sorted[sorted.Length/20]:F2} median {sorted[sorted.Length/2]:F2} p95 {sorted[sorted.Length*95/100]:F2} max {sorted[^1]:F2} ms");
        if(interrupted!=null) throw new InvalidOperationException(interrupted);
    }
}



