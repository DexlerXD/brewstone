#nullable disable
﻿namespace BrewStone.Network;

public record class PlayerInfo
{
    public string Name { get; set; }
    
    public bool IsHost { get; set; }

    public PlayerInfo(string name, bool isHost)
    {
        Name = name;
        IsHost = isHost;
    }
}
