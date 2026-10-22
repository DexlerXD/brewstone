#nullable disable
using Godot;
using System.Collections.Generic;

namespace BrewStone.Network;

public partial class NetworkManager : Node
{
    public const string DEFAULT_SERVER_IP = "127.0.0.1"; //localhost

	// All players on the server, where the key is their unique id.
	public Dictionary<long, PlayerInfo> Players { get; private set; } = new();

	private PlayerInfo localInfo = new("ROma", false);

	public override void _Ready()
	{
        // Subscribe to events
        GetNode<Button>("/root/Main/UI/Connect").Pressed += Connect;
		GetNode<Button>("/root/Main/UI/Host").Pressed += Host;

        Multiplayer.PeerConnected += PeerConnected;
		Multiplayer.ConnectedToServer += OnConnected;
	}

    public void Connect()
	{
		var peer = new ENetMultiplayerPeer();

		var error = peer.CreateClient(DEFAULT_SERVER_IP, 7890);

		if (error == Error.CantConnect)
			return;

		Multiplayer.MultiplayerPeer = peer;
	}
	
	public void Host()
	{
		var peer = new ENetMultiplayerPeer();
		var error = peer.CreateServer(7890, 2);

		if (error == Error.CantCreate)
			return;

		localInfo.IsHost = true;
		Multiplayer.MultiplayerPeer = peer;
	}

	// This called when other peer connected to server,
	// so all clients can send them their data (synchronize).
    private void PeerConnected(long id)
	{
		// Serialization pogU
		var args = new Variant[] { localInfo.Name, localInfo.IsHost };
		RpcId(id, nameof(RegisterPlayerInLobby), args);
	}

	private void OnConnected()
	{
        var id = Multiplayer.GetUniqueId();
        Players.Add(id, localInfo);
        GD.Print($"Local player connected! {Players[id]}");
    }

    [Rpc(mode: MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    public void RegisterPlayerInLobby(string name, bool isServer)
    {
        var id = Multiplayer.GetRemoteSenderId();
        // Deserialization pogU
        var playerInfo = new PlayerInfo(name, isServer);
        Players.Add(id, playerInfo);
		GD.Print($"Player connected! {Players[id]}");
    }
}
