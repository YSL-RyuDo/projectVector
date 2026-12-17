using UnityEngine;
using System.Collections.Generic;
using System;
using Unity.VisualScripting;
using UnityEngine.SceneManagement;
using System.Security.Principal;
using System.Text;

// Feature-specific wire handlers. Packet layouts and public methods are unchanged.
public partial class NetworkManager
{
    public void SendPickEnter()
    {
        byte[] buffer = new byte[4];

        BitConverter.GetBytes((ushort)buffer.Length).CopyTo(buffer, 0);
        BitConverter.GetBytes((ushort)PacketType.PKT_CS_PICK_ENTER).CopyTo(buffer, 2);

        client.Send(buffer);
    }

    public void SendPickHover(int characterId)
    {
        if (ClientMatchContext.IsObserver) return;
        byte[] buffer = new byte[4 + 4];

        BitConverter.GetBytes((ushort)buffer.Length).CopyTo(buffer, 0);
        BitConverter.GetBytes((ushort)PacketType.PKT_CS_PICK_HOVER).CopyTo(buffer, 2);
        BitConverter.GetBytes(characterId).CopyTo(buffer, 4);

        client.Send(buffer);
    }

    public void SendPickLock(int characterId)
    {
        if (ClientMatchContext.IsObserver) return;
        byte[] buffer = new byte[4 + 4];

        BitConverter.GetBytes((ushort)buffer.Length).CopyTo(buffer, 0);
        BitConverter.GetBytes((ushort)PacketType.PKT_CS_PICK_LOCK).CopyTo(buffer, 2);
        BitConverter.GetBytes(characterId).CopyTo(buffer, 4);

        client.Send(buffer);
    }

    private void HandlePickState(byte[] body)
    {
        const int prefix = 44, memberBytes = 35;
        if (body == null || body.Length < prefix) return;
        bool observer = body[36] == (byte)RoomSlotTeam.Observer;
        int count = body[43];
        if (body.Length < prefix + count * memberBytes || (observer ? count != 6 : count > 3)) return;
        ClientMatchContext.IsObserver = observer;
        if (GameController.Instance != null)
        {
            GameController.Instance.EnterPickPhase();
        }

        int offset = 0;

        PickStateData state = new PickStateData();

        state.roomId = BitConverter.ToUInt32(body, offset);
        offset += 4;

        state.mapName = Packet.ReadFixedString(body, offset, 32);
        CurrentMatchMap = state.mapName;
        offset += 32;

        byte team = body[offset];
        if (team == 128 || team == 129)
        {
            // 같은 경기의 상태 재전송으로 장비 선택 등을 초기화하지 않는다.
            var match = ClientMatchContext.State;
            if (!match.IsDeathmatch || match.MatchId != state.roomId)
                match.BeginMatch(ClientMatchMode.Deathmatch, state.roomId);
            LastMatchmakingMode = 3;
            team &= 0x7f;
        }
        else
        {
            // The authoritative pick packet wins over the previous lobby selection.
            if (LastMatchmakingMode == 3) LastMatchmakingMode = 0;
            var match = ClientMatchContext.State;
            if (match.MatchId != state.roomId || match.IsDeathmatch)
                match.BeginMatch(LastMatchmakingMode == 1 ? ClientMatchMode.Ranked : ClientMatchMode.Standard, state.roomId);
        }
        state.myTeam = (RoomSlotTeam)team;
        offset += 1;

        state.firstRole = (PickRole)body[offset];
        offset += 1;

        state.secondRole = (PickRole)body[offset];
        offset += 1;

        state.remainingSeconds = BitConverter.ToUInt16(body, offset);
        offset += 2;

        state.blueScore = body[offset];
        offset += 1;

        state.redScore = body[offset];
        offset += 1;

        byte memberCount = body[offset];
        offset += 1;

        for (int i = 0; i < memberCount; i++)
        {
            PickTeamMemberData member = new PickTeamMemberData();

            member.playerId = BitConverter.ToUInt32(body, offset);
            offset += 4;

            member.nickname = Packet.ReadFixedString(body, offset, 20);
            offset += 20;

            member.slotIndex = body[offset];
            offset += 1;

            member.hoverCharacterId = BitConverter.ToInt32(body, offset);
            offset += 4;

            member.lockedCharacterId = BitConverter.ToInt32(body, offset);
            offset += 4;

            member.isLocked = body[offset] != 0;
            offset += 1;

            member.isMe = body[offset] != 0;
            offset += 1;

            if (i < memberCount)
            {
                state.members.Add(member);

                if (member.isMe)
                {
                    myPlayerId = member.playerId;
                }
            }
        }

        pickManager?.OnRecvPickState(state);
    }

    private void HandlePickLockResult(byte[] body)
    {
        int offset = 0;

        byte result = body[offset];
        offset += 1;

        int characterId = BitConverter.ToInt32(body, offset);
        offset += 4;

        pickManager?.OnRecvPickLockResult(result, characterId);
    }

    private void HandlePickTimer(byte[] body)
    {
        int offset = 0;

        PickPhase phase = (PickPhase)body[offset];
        offset += 1;

        ushort remainingSeconds = BitConverter.ToUInt16(body, offset);
        offset += 2;

        Debug.Log($"[PICK TIMER] phase={phase}, remain={remainingSeconds}");

        pickManager?.OnRecvPickTimer(phase, remainingSeconds);
    }

    private void HandleMatchLoadingInfo(byte[] body)
    {
        resultMapName = null; // New match must never reuse the previous result's map.
        if (body != null && body.Length >= 4) BeginResultAppearance(BitConverter.ToUInt32(body, 0));
        if (GameController.Instance != null)
        {
            GameController.Instance.EnterLoadingPhase();
        }

        int offset = 0;

        MatchLoadingInfoData data = new MatchLoadingInfoData();

        data.roomId = BitConverter.ToUInt32(body, offset);
        offset += 4;
        if (LastMatchmakingMode == 3 && (!ClientMatchContext.State.IsDeathmatch || ClientMatchContext.State.MatchId != data.roomId))
            ClientMatchContext.State.BeginMatch(ClientMatchMode.Deathmatch, data.roomId);

        data.attackTeam = body[offset];
        offset += 1;

        data.defenseTeam = body[offset];
        offset += 1;

        byte attackCount = body[offset];
        offset += 1;

        byte defenseCount = body[offset];
        offset += 1;

        for (int i = 0; i < 3; i++)
        {
            MatchLoadingMemberData member = new MatchLoadingMemberData();

            member.playerId = BitConverter.ToUInt32(body, offset);
            offset += 4;

            member.nickname = Packet.ReadFixedString(body, offset, 20);
            offset += 20;

            member.slotIndex = body[offset];
            offset += 1;

            member.characterId = BitConverter.ToInt32(body, offset);
            offset += 4;

            member.rankImageId = BitConverter.ToInt32(body, offset);
            offset += 4;

            if (i < attackCount)
                data.attackMembers.Add(member);
        }

        for (int i = 0; i < 3; i++)
        {
            MatchLoadingMemberData member = new MatchLoadingMemberData();

            member.playerId = BitConverter.ToUInt32(body, offset);
            offset += 4;

            member.nickname = Packet.ReadFixedString(body, offset, 20);
            offset += 20;

            member.slotIndex = body[offset];
            offset += 1;

            member.characterId = BitConverter.ToInt32(body, offset);
            offset += 4;

            member.rankImageId = BitConverter.ToInt32(body, offset);
            offset += 4;

            if (i < defenseCount)
                data.defenseMembers.Add(member);
        }

        pickManager?.OnRecvMatchLoadingInfo(data);
    }

    private void HandleMatchStart(byte[] body)
    {
        if (GameController.Instance != null)
        {
            GameController.Instance.EnterLoadingPhase();
        }

        uint roomId =
            BitConverter.ToUInt32(body, 0);

        Debug.Log($"[MATCH START] roomId={roomId}");

        pickManager?.OnRecvMatchStart(roomId);
    }

}
