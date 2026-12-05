using System;
using System.Collections.Generic;
using UnityEngine;

public partial class NetworkManager
{
    sealed class DeathmatchMember
    {
        public uint id,life;
        public int character,kills,deaths,pistol,primary;
        public Vector3 position;
        public float yaw,respawn,protection;
        public bool alive,winner;
    }
    readonly Dictionary<uint,uint> deathmatchAppliedLives=new();
    readonly List<DeathmatchMember> deathmatchMembers=new();
    uint deathmatchRoom,deathmatchLife,deathmatchSequence;
    float deathmatchRemaining,deathmatchReceivedAt;

    void HandleDeathmatchState(byte[] body)
    {
        if(body==null || body.Length!=340 || BitConverter.ToUInt16(body,0)!=1 || body[11]!=6 || body[10]>3) return;
        uint room=BitConverter.ToUInt32(body,2),revision=BitConverter.ToUInt32(body,6);
        var state=ClientMatchContext.State;
        if(room==0) return;
        if(!state.IsDeathmatch || state.MatchId!=room)
        {
            state.BeginMatch(ClientMatchMode.Deathmatch,room);
            deathmatchAppliedLives.Clear();deathmatchMembers.Clear();deathmatchLife=deathmatchSequence=0;
        }
        if(revision<=state.Revision) return;
        var next=new List<DeathmatchMember>(6);
        for(int offset=16;offset<body.Length;offset+=54)
        {
            var member=new DeathmatchMember {
                id=BitConverter.ToUInt32(body,offset),life=BitConverter.ToUInt32(body,offset+4),
                character=BitConverter.ToInt32(body,offset+8),kills=BitConverter.ToInt32(body,offset+12),deaths=BitConverter.ToInt32(body,offset+16),
                pistol=BitConverter.ToInt32(body,offset+20),primary=BitConverter.ToInt32(body,offset+24),
                position=new Vector3(BitConverter.ToSingle(body,offset+28),BitConverter.ToSingle(body,offset+32),BitConverter.ToSingle(body,offset+36)),
                yaw=BitConverter.ToSingle(body,offset+40),respawn=BitConverter.ToSingle(body,offset+44),protection=BitConverter.ToSingle(body,offset+48),
                alive=body[offset+52]!=0,winner=body[offset+53]!=0 };
            next.Add(member);
        }
        var me=next.Find(p=>p.id==MyPlayerId);if(me==null)return;
        if(!state.ApplySnapshot(room,revision,(ClientMatchPhase)body[10],me.alive?ClientLifeState.Alive:ClientLifeState.WaitingForRespawn,true))return;
        state.ApplyConfirmedSelection(me.pistol,me.primary);
        deathmatchRoom=room;
        if(deathmatchLife!=me.life) {deathmatchLife=me.life;deathmatchSequence=0;}
        deathmatchMembers.Clear();deathmatchMembers.AddRange(next);
        deathmatchRemaining=BitConverter.ToSingle(body,12);deathmatchReceivedAt=Time.unscaledTime;
        ApplyDeathmatchActors();
    }
    public void SendDeathmatchWeaponSelection(int weapon)
    {
        if(!ClientMatchContext.CanOpenStore(false) || weapon<0 || weapon>12 || deathmatchLife==0)return;
        var request=new byte[16];BitConverter.GetBytes((ushort)16).CopyTo(request,0);BitConverter.GetBytes((ushort)441).CopyTo(request,2);
        BitConverter.GetBytes(deathmatchRoom).CopyTo(request,4);BitConverter.GetBytes(deathmatchLife).CopyTo(request,8);BitConverter.GetBytes(weapon).CopyTo(request,12);
        client.Send(request);
    }
    internal byte[] WrapDeathmatchInput(byte[] packet)
    {
        if(!ClientMatchContext.State.IsDeathmatch || packet.Length<4) return packet;
        ushort type=BitConverter.ToUInt16(packet,2);
        switch(type) {case 110:case 120:case 124:case 125:case 126:case 128:case 151:case 154:case 160:case 162:break;default:return packet;}
        if(deathmatchLife==0 || deathmatchSequence==uint.MaxValue)return null;
        var wrapped=new byte[packet.Length+16];BitConverter.GetBytes((ushort)wrapped.Length).CopyTo(wrapped,0);BitConverter.GetBytes((ushort)442).CopyTo(wrapped,2);
        BitConverter.GetBytes(deathmatchRoom).CopyTo(wrapped,4);BitConverter.GetBytes(deathmatchLife).CopyTo(wrapped,8);BitConverter.GetBytes(++deathmatchSequence).CopyTo(wrapped,12);
        packet.CopyTo(wrapped,16);return wrapped;
    }
    void ApplyDeathmatchActors()
    {
        if(!ClientMatchContext.State.IsDeathmatch)return;
        foreach(var member in deathmatchMembers)
        {
            if(member.life==0 || deathmatchAppliedLives.TryGetValue(member.id,out var applied) && applied==member.life)continue;
            var actor=FindPlayerIdentityById(member.id);if(!actor)continue;
            deathmatchAppliedLives[member.id]=member.life;
            if(ReconnectBusy)continue;
            var cc=actor.GetComponent<CharacterController>();if(cc)cc.enabled=false;
            actor.transform.SetPositionAndRotation(member.position,Quaternion.Euler(0,member.yaw,0));
            actor.GetComponent<PlayerHP>()?.SetServerHP(member.alive?100:0,0,100,0);
            if(member.alive)
            {
                actor.GetComponent<PlayerDeathController>()?.OnRespawn();
                actor.GetComponent<PlayerMovement>()?.ResetNetworkInterpolation();
                var item=actor.GetComponent<PlayerItem>();
                item?.ApplyRoundResetInventoryFromServer(-1,-1,0,0,0,-1,0,0,0,-1,0,0,0);
            }
            else actor.GetComponent<PlayerDeathController>()?.OnDead();
            if(cc)cc.enabled=member.alive;
            var spike=actor.GetComponent<PlayerSpike>();if(spike)spike.enabled=false;
            if(member.id==MyPlayerId)
            {
                SpectatorManager.Instance?.StopSpectating();
                actor.GetComponentInChildren<FPSCameraLook>(true)?.ResetLookRotation(member.yaw);
            }
        }
    }
    public List<ScoreboardMemberData> GetDeathmatchStandings()
    {
        var rows=new List<ScoreboardMemberData>(6);
        foreach(var member in deathmatchMembers)
        {
            var actor=FindPlayerIdentityById(member.id);
            rows.Add(new ScoreboardMemberData {playerId=member.id, characterId=member.character,
                nickname=actor?actor.Nickname:member.id.ToString(),kills=member.kills,deaths=member.deaths,
                hasLifeState=true,equipmentAlive=member.alive});
        }
        rows.Sort((a,b)=>a.kills!=b.kills?b.kills.CompareTo(a.kills):a.playerId.CompareTo(b.playerId));
        return rows;
    }
    public float DeathmatchSecondsRemaining => Mathf.Max(0,deathmatchRemaining-(Time.unscaledTime-deathmatchReceivedAt));
    public float DeathmatchRespawnRemaining
    { get {var me=deathmatchMembers.Find(p=>p.id==MyPlayerId);return me==null||me.alive?0:Mathf.Max(0,me.respawn-(Time.unscaledTime-deathmatchReceivedAt));} }
    void UpdateDeathmatch()
    {
        if(!ClientMatchContext.State.IsDeathmatch)return;
        ApplyDeathmatchActors();
        RoundManager.Instance?.ApplyDeathmatchPhase(ClientMatchContext.State.Phase);
        var me=deathmatchMembers.Find(p=>p.id==MyPlayerId);if(me==null)return;
        int leader=0;foreach(var p in deathmatchMembers)leader=Math.Max(leader,p.kills);
        float elapsed=Time.unscaledTime-deathmatchReceivedAt;
        TopInfoUI.Instance?.SetDeathmatch(ClientMatchContext.State.Phase,Mathf.Max(0,deathmatchRemaining-elapsed),me.kills,leader,
            me.alive?0:Mathf.Max(0,me.respawn-elapsed),Mathf.Max(0,me.protection-elapsed),me.winner);
    }
}
