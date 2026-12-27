using UnityEngine;

// Remap progress once for the rig and the sounds. Ammo and fire locks remain on WeaponData time.
public static class WeaponHandling
{
    public readonly struct Pattern
    {
        public readonly float release, seat, pitch, yaw, roll, reach, rock;
        public Pattern(float release, float seat, float pitch, float yaw, float roll, float reach, float rock)
        {
            this.release = release; this.seat = seat; this.pitch = pitch; this.yaw = yaw;
            this.roll = roll; this.reach = reach; this.rock = rock;
        }
        public float Phase(float t)
        {
            if (t < 0) return t;
            if (t < release) return t * .135f / release;
            if (t < seat) return Mathf.Lerp(.135f, .665f, Mathf.InverseLerp(release, seat, t));
            return Mathf.Lerp(.665f, 1, Mathf.InverseLerp(seat, 1, t));
        }
    }
    public static Pattern Get(int id) => id switch
    {
        // release, seat, elevation, yaw, cant, forward grip, magazine entry angle
        0 => new(.16f,.59f,-20,-12,-41,.02f, 4), // P92
        1 => new(.19f,.65f,-24,-7,-31,.01f, -7), // P1911
        2 => new(.155f,.73f,-6,-14,-49,.02f, 0), // R1895
        3 => new(.12f,.56f,-19,-16,-24,.056f, 7), // UZI
        4 => new(.17f,.62f,-13,-10,-33,.145f, -5), // UMP
        5 => new(.11f,.71f,-12,-9,-34,.235f, 0), // S1897
        6 => new(.20f,.72f,-10,-9,-21,.196f, -11), // AA-12
        7 => new(.16f,.69f,-9,-12,-23,.226f, -17), // Dragunov
        9 => new(.18f,.64f,-16,-10,-31,.19f, -32), // AK47
        10 => new(.21f,.55f,3,-13,-16,.184f, -8), // M249
        11 => new(.14f,.72f,6,-14,-27,.23f, 0), // Kar98
        12 => new(.23f,.61f,-7,-11,-19,.21f, -5), // AWM
        _ => new(.135f,.665f,-15,-9,-26,.177f,0) // M416
    };

    public readonly struct Cue
    {
        public readonly float time, gain;
        public readonly string sound;
        public Cue(float t, string clip, float volume = .56f) { time=t; sound=clip; gain=volume; }
    }
    // Preallocated on the player. Both cameras share this one event cursor.
    public static int Sequence(int id, int rounds, bool dry, bool reverse, Cue[] cues)
    {
        int n = 0;
        void Add(float t, string name, float gain = .56f) => cues[n++] = new Cue(t,name,gain);
        if (id == 13)
        {
            Add(.21f, reverse ? "Backhand" : "Slash", .74f);
            Add(.62f,"Cloth",.15f);
            return n;
        }
        Add(.02f,"Cloth",.17f);
        if (id == 2)
        {
            Add(.116f,"Drum"); Add(.22f,"Shell"); Add(.443f,"Drum");
            Add(.602f,"Seat"); Add(.765f,"Slide");
        }
        else if (id == 5 || id == 11)
        {
            Add(.094f,id == 5 ? "Catch" : "Bolt");
            for (int i=1; i<=rounds; i++) Add(.17f + .54f*i/rounds - .012f, "Shell",.42f);
            Add(.737f,id == 5 ? "Pump" : "Bolt"); Add(.838f,id == 5 ? "Pump" : "Lock");
        }
        else
        {
            Add(.122f, id == 10 ? "Box" : "Catch");
            Add(.195f, id == 10 ? "Belt" : "Draw", .38f);
            Add(.34f,"Cloth",.22f);
            if (id == 9 || id == 7) Add(.55f,"Catch",.44f);
            Add(.65f, id == 10 || id == 6 ? "Box" : "Seat", .72f);
            if (id == 10) { Add(.72f,"Belt"); Add(.862f,"Box"); }
            else if (id == 8) Add(.821f,"Lock",.45f);
            else if (dry || id == 9 || id == 4 || id == 12)
            {
                Add(.748f, id == 12 ? "Bolt" : "Rack");
                Add(.852f, id < 2 ? "Slide" : "Lock");
            }
            else Add(.707f,"Catch",.31f);
        }
        return n;
    }

    public sealed class Playback
    {
        readonly Cue[] events = new Cue[16];
        int length, next;
        static readonly System.Collections.Generic.Dictionary<string,AudioClip> clips = new();
        public void Begin(int id, int count, bool dry, bool reverse)
        {
            next = 0;
            length = Sequence(id,count,dry,reverse,events);
            for (int i=0; i<length; i++)
            {
                string key = events[i].sound;
                if (!clips.TryGetValue(key, out var clip) || !clip)
                    clips[key] = Resources.Load<AudioClip>("Sounds/Handling/" + key);
            }
        }
        public void Advance(float phase, Vector3 position)
        {
            while (next < length && events[next].time <= phase)
            {
                var cue = events[next++];
                if (phase - cue.time < .16f)
                    VectorSpatialSound.Play(clips[cue.sound],position,cue.gain,"WeaponVolume",2,24);
            }
        }
    }
}
