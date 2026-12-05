#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CombatPerformanceVerification
{
    static void Check(bool value,string error) { if (!value) throw new Exception(error); }
    public static void Run()
    {
        var report = new StringBuilder();
        MultiplayerMotionVerification.Run();
        ShotConsistencyVerification.Run();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        // Overflow must still resolve the closest wall, independent of physics result order.
        for (int i=0;i<300;i++) {
            var wall=new GameObject("DenseWall"+i);wall.transform.position=new Vector3(0,0,1+i*.1f);
            wall.AddComponent<BoxCollider>().size=new Vector3(1,1,.01f);
        }
        Check(WeaponShotTrace.FirstHit(new Ray(Vector3.zero,Vector3.forward),100,~0,null,null,out var hit) && hit.distance < 1,"Dense query skipped nearest wall");
        for(int i=0;i<50;i++) WeaponShotTrace.FirstHit(new Ray(Vector3.zero,Vector3.forward),100,~0,null,null,out _);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) WeaponShotTrace.FirstHit(new Ray(Vector3.zero,Vector3.forward),100,~0,null,null,out _);
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(allocated < 4096,"Warm collision queries still allocate: "+allocated);
        report.AppendLine("PASS 300 overlapping ray candidates, closest wall, 1000 warm queries allocated="+allocated);
        var buffer=new RemoteMotionBuffer();
        for(int i=0;i<120;i++) buffer.Push(new RemoteMotionBuffer.Pose {time=i*.05,position=new Vector3(i*.02f,0,0)},i*.05+.08+(i%4==0?.12:0));
        Check(buffer.InterpolationDelay>.1 && buffer.InterpolationDelay<=.2,"Jitter did not adapt within bounds");
        report.AppendLine("PASS adaptive jitter buffer delay="+buffer.InterpolationDelay);
        Check(!MatchPresentationPolicy.Deathmatch.TeamVoice && !MatchPresentationPolicy.Deathmatch.ShowTeamEquipment && MatchPresentationPolicy.Deathmatch.ParticipantCount==6,"FFA policy leak");
        Check(MatchPresentationPolicy.Teams.TeamVoice && MatchPresentationPolicy.Teams.ShowTeams,"Team presentation regression");
        var mode = new ClientMatchState();
        Check(MatchPresentationPolicy.Resolve(mode,3,true).FreeForAll,"Pending DM presentation");
        mode.BeginMatch(ClientMatchMode.Standard,42);
        Check(MatchPresentationPolicy.Resolve(mode,3,true).ShowTeams,"Previous DM selection leaks into normal match");
        mode.BeginMatch(ClientMatchMode.Deathmatch,43);
        Check(MatchPresentationPolicy.Resolve(mode,0,true).FreeForAll,"Authoritative DM mode ignored");
        var bank=Resources.Load<FootstepSoundBank>("VectorFootsteps");Check(bank,"Missing real sound bank");
        foreach(FootstepSurfaceKind kind in Enum.GetValues(typeof(FootstepSurfaceKind)))
            Check(bank.Clips(kind).Length>=4 && Array.TrueForAll(bank.Clips(kind),c=>c && c.samples>0),"Empty surface sound bank "+kind);
        report.AppendLine("PASS five populated footstep surface banks and team/FFA presentation policy");
        File.WriteAllText(Path.Combine(Path.GetTempPath(),"VectorCombatPerformanceVerification.txt"),report.ToString());
        Debug.Log("COMBAT_PERFORMANCE_VERIFY_PASS\n"+report);
    }
}
#endif
