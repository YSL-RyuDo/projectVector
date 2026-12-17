using System;

public partial class NetworkManager
{
    public int[] MasteryPoints { get; private set; }
    public event Action MasteryUpdated;

    void ReceiveMastery(byte[] body)
    {
        if (body == null || body.Length != 16) return;
        var values=new int[4];
        for (int i=0;i<4;i++)
        {
            values[i]=BitConverter.ToInt32(body,i*4);
            if (values[i]<0) return;
        }
        MasteryPoints=values;
        MasteryUpdated?.Invoke();
    }
}
