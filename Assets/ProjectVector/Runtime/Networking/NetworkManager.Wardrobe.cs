using System;

public partial class NetworkManager
{
    int ownedColors, equippedColors;
    public bool WardrobeReady { get; private set; }
    public event Action<int,int,int> WardrobeChanged;

    public bool OwnsOutfit(int id,int style) => (uint)id < 4 && style>=1 && style<=4 &&
        (ownedColors & (1 << OutfitPalette.Index(id,style))) != 0;
    public int WearingOutfit(int id)
    {
        if ((uint)id < 4)
            for (int style=1;style<=4;style++)
                if ((equippedColors & (1 << OutfitPalette.Index(id,style))) != 0) return style;
        return 0;
    }

    void ResetWardrobe()
    {
        ownedColors = equippedColors = 0;
        WardrobeReady = false;
    }

    public void SendWardrobe(byte action,int id)
    {
        if (!IsAuthenticated || (uint)id >= 4 || action > 5) return;
        const ushort type = 342;
        client?.Send(new byte[] { 6,0,type & 255,type >> 8,action,(byte)id });
    }

    void ReceiveWardrobe(byte[] body)
    {
        if ((body.Length != 6 && body.Length != 8) || body[3] > 5 || body[4] >= 4) return;
        int owned = body[1], active = body[2];
        if (body.Length == 8) { owned |= body[6]<<8; active |= body[7]<<8; }
        if ((active & ~owned) != 0) return;
        if (body[0] == 0)
        {
            ownedColors = owned;
            equippedColors = active;
            WardrobeReady = true;
            if (lobbyPanelController) lobbyPanelController.RefreshOutfit();
        }
        WardrobeChanged?.Invoke(body[0],body[3],body[4]);
    }

    public void UpdateOutfitOwnership(VectorShopState state)
    {
        int mask = 0;
        for (int id=0;id<4;id++)
            for (int style=1;style<=4;style++)
                if (state.owned.Contains(OutfitPalette.Item(id,style))) mask |= 1 << OutfitPalette.Index(id,style);
        if (ownedColors == mask) return;
        ownedColors = mask;
        WardrobeChanged?.Invoke(0,0,0);
    }
}
