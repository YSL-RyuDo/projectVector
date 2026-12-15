using System.IO;

public partial class NetworkManager
{
    public bool SendSurrender(uint room,byte round,byte action)
    {
        if(!IsConnected || !IsAuthenticated || ReconnectBusy || !ClientMatchContext.Presentation.ShowTeams) return false;
        using var buffer=new MemoryStream(10);
        using var w=new BinaryWriter(buffer);
        w.Write((ushort)10);
        w.Write((ushort)PacketType.PKT_CS_SURRENDER);
        w.Write(room); w.Write(round); w.Write(action);
        client.Send(buffer.ToArray());
        return true;
    }
}
