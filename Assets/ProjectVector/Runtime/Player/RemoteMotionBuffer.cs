using System;
using System.Collections.Generic;
using UnityEngine;

// Timestamped interpolation only: never predicts a remote player through walls.
public sealed class RemoteMotionBuffer
{
    public struct Pose
    {
        public double time;
        public Vector3 position;
        public float yaw, pitch;
        public byte animation;
        public bool crouching;
    }
    readonly List<Pose> samples = new List<Pose>(32);
    double clockOffset;
    double lastArrival, jitter, interval = .05, playback = double.NegativeInfinity;
    int received;
    public double InterpolationDelay { get; private set; } = .10;
    public double ArrivalJitter => jitter;
    public int BufferUnderruns { get; private set; }
    public void Clear()
    {
        samples.Clear(); received = 0; jitter = 0; interval = .05;
        InterpolationDelay = .10; playback = double.NegativeInfinity; BufferUnderruns = 0;
    }
    public bool Push(Pose pose, double arrival)
    {
        if (!double.IsFinite(arrival) || double.IsNaN(pose.time) || double.IsInfinity(pose.time) ||
            !float.IsFinite(pose.position.x) || !float.IsFinite(pose.position.y) || !float.IsFinite(pose.position.z) ||
            !float.IsFinite(pose.yaw) || !float.IsFinite(pose.pitch)) return false;
        if (samples.Count>0 && pose.time<=samples[samples.Count-1].time) return false;
        // Large discontinuities are respawns/teleports, not a path to glide along.
        if (samples.Count>0 && (Vector3.Distance(samples[samples.Count-1].position,pose.position)>5f ||
            pose.time-samples[samples.Count-1].time>1.0)) Clear();
        if (samples.Count==0) clockOffset=arrival-pose.time;
        else
        {
            double spacing = pose.time - samples[samples.Count-1].time;
            double variation = Math.Abs((arrival - lastArrival) - spacing);
            interval += (Math.Clamp(spacing, .02, .2) - interval) * .05;
            jitter += (Math.Min(variation, .25) - jitter) * .08;
            clockOffset=Math.Min(clockOffset,arrival-pose.time);
            if (received >= 8)
            {
                double desired = Math.Clamp(interval * 2 + jitter * 2.5, .075, .2);
                // Add cover quickly on bursts; remove latency slowly as the link recovers.
                InterpolationDelay += (desired - InterpolationDelay) * (desired > InterpolationDelay ? .25 : .015);
            }
        }
        lastArrival = arrival; received++;
        samples.Add(pose);
        if(samples.Count>32) samples.RemoveAt(0);
        return true;
    }
    public bool Sample(double now, out Pose pose)
    {
        pose=default;
        if(samples.Count==0) return false;
        double time=Math.Max(playback, now-clockOffset-InterpolationDelay);
        playback=time; // Changing the delay must never play old movement backwards.
        while(samples.Count>2 && samples[1].time<=time) samples.RemoveAt(0);
        pose=samples[0];
        if(time<=pose.time) return true;
        Pose last=samples[samples.Count-1];
        if(time>=last.time) {pose=last;BufferUnderruns++;return true;} // Stall holds last known position.
        for(int i=1;i<samples.Count;i++)
        {
            if(samples[i].time<time) continue;
            var a=samples[i-1];var b=samples[i];
            float t=(float)((time-a.time)/(b.time-a.time));
            pose=a;
            pose.time=time;
            pose.position=Vector3.Lerp(a.position,b.position,t);
            pose.yaw=Mathf.LerpAngle(a.yaw,b.yaw,t);
            pose.pitch=Mathf.LerpAngle(a.pitch,b.pitch,t);
            if(t>=1f) {pose.animation=b.animation;pose.crouching=b.crouching;}
            return true;
        }
        return true;
    }
}
