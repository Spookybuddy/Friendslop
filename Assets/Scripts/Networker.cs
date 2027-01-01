using UnityEngine;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Managing;
using FishNet.Transporting;
using System;

[System.Serializable]
public struct PlayerData : IEquatable<PlayerData>
{
    public int Id { get; set; } //ID number
    public string Name { get; set; } //Username
    public bool Ready { get; set; } //Dungeon generation status: Start timer when all are ready
    public bool Alive { get; set; } //Health status: Stop round when all are dead

    public PlayerData(int id, string n = "Player #X")
    {
        Id = id;
        Name = n;
        Ready = false;
        Alive = true;
    }

    public bool Equals(PlayerData other)
    {
        return Id == other.Id && Name == other.Name && Ready == other.Ready && Alive == other.Alive;
    }
}

public class Networker : NetworkBehaviour
{
    //The manager for netowkorking
    [Tooltip("The current seed.")]
    public int seed;
    [Tooltip("Dungeons available to be played.")]
    public List<Dungeon> dungeons = new List<Dungeon>();
    public byte dungeonIndex = 0;
    public Manager manager;

    public float roundDuration = 100;
    //public readonly SyncTimer syncTimer;
    public static Networker Instance { get; private set; }
    public readonly SyncList<PlayerData> ConnectedPlayers = new SyncList<PlayerData>();
    public readonly Dictionary<int, PlayerData> _localCache = new Dictionary<int, PlayerData>();

    //Events for manager to subscribe to
    public event Action<int> NameChange;
    public event Action NameUpdate;
    public event Action<bool> AllReady;
    public event Action<bool> AllDead;

    private void Awake()
    {
        Instance = this;
        ConnectedPlayers.OnChange += OnConnectedPlayersChange;
        //syncTimer.OnChange += OnTimerChange;
    }

    private void Update()
    {
        //syncTimer.Update(Time.deltaTime);
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
    }

    public override void OnStopServer()
    {
        base.OnStopServer();
        ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
    }

    //Update list of players when joining or leaving
    private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Started) {
            //Add player if not already there
            ColorDebug($"Player #{conn.ClientId} added", Color.cyan);
            ConnectedPlayers.Add(new PlayerData(conn.ClientId, $"Player #{conn.ClientId}"));
        } else if (args.ConnectionState == RemoteConnectionState.Stopped) {
            //Remove player
            int i = FindPlayer(conn);
            if (i < 0) return;
            ConnectedPlayers.RemoveAt(i);
        }
    }

    //Notify of player changes
    private void OnConnectedPlayersChange(SyncListOperation op, int index, PlayerData newItem, PlayerData oldItem, bool asServer)
    {
        if (asServer && IsClientInitialized) return;
        switch (op) {
            case SyncListOperation.Add:
                PlayerData added = ConnectedPlayers[index];
                _localCache[added.Id] = added;
                ColorDebug($"Player joined. Client ID: {added.Id}. Total: {ConnectedPlayers.Count}", Color.green);
                break;
            case SyncListOperation.Set:
                PlayerData changed = ConnectedPlayers[index];

                //Compare to cached list to find changes
                if (_localCache.TryGetValue(changed.Id, out PlayerData prev)) {
                    if (prev.Name != changed.Name) {
                        ColorDebug($"Player Name: {changed.Name}", "3355DD");
                        NameChange?.Invoke(changed.Id);
                    }

                    if (prev.Ready != changed.Ready) {
                        ColorDebug($"Player Ready: {changed.Ready}", "33DD55");
                        AllReady?.Invoke(ReadyCheck());
                    }

                    if (prev.Alive != changed.Alive) {
                        ColorDebug($"Player Alive: {changed.Alive}", "DD5555");
                        AllDead?.Invoke(AliveCheck());
                    }
                }

                //Update cache to compare
                _localCache[changed.Id] = changed;
                break;
            case SyncListOperation.RemoveAt:
                _localCache.Remove(oldItem.Id);
                ColorDebug($"Player left. Client ID: {oldItem.Id}. Total: {ConnectedPlayers.Count}", Color.magenta);
                break;
            case SyncListOperation.Clear:
                _localCache.Clear();
                break;
        }
    }

    //Timer changing
    private void OnTimerChange(SyncTimerOperation op, float prev, float next, bool asServer)
    {
        switch (op) {
            case SyncTimerOperation.Start:
                ColorDebug($"Start timer", Color.white);
                break;
            case SyncTimerOperation.Pause:
                break;
            case SyncTimerOperation.Stop:
                break;
            case SyncTimerOperation.Finished:
                break;
        }
    }

    #region Colored Debug Message
    public void ColorDebug(string msg, string hex)
    {
        if (ColorUtility.TryParseHtmlString($"#{hex}", out _)) Debug.Log($"<color=#{hex}>{msg}</color>");
    }

    public void ColorDebug(string msg, Color col)
    {
        Debug.Log($"<color=#{ColorUtility.ToHtmlStringRGB(col)}>{msg}</color>");
    }
    #endregion

    //Change a player's name
    [ServerRpc(RequireOwnership = false)]
    public void ChangePlayerName(string newName, NetworkConnection sender = null)
    {
        int i = FindPlayer(sender);
        if (i < 0) return;
        PlayerData data = ConnectedPlayers[i];
        data.Name = newName;
        ConnectedPlayers[i] = data;
    }

    //Mark player as ready or not
    [ServerRpc(RequireOwnership = false)]
    public void ChangePlayerReady(bool ready, NetworkConnection sender = null)
    {
        int i = FindPlayer(sender);
        if (i < 0) return;
        PlayerData data = ConnectedPlayers[i];
        data.Ready = ready;
        ConnectedPlayers[i] = data;
        if (IsServerInitialized && ReadyCheck()) ColorDebug($"ALL PLAYERS ARE READY!!!!!!!!!!!!!!!!!!!!!", Color.blue);
    }

    [ServerRpc(RequireOwnership = false)]
    public void DungeonDisplayServer(byte id, bool enable)
    {
        DungeonDisplayClient(id, enable);
    }

    [ObserversRpc]
    public void DungeonDisplayClient(byte id, bool e)
    {
        dungeonIndex = id;
        manager.DungeonDisplay(dungeons[dungeonIndex], e);
    }

    [ServerRpc(RequireOwnership = false)]
    public void ShareSeedServer(int seed)
    {
        ShareSeedClient(seed);
    }

    [ObserversRpc(BufferLast = true)]
    public void ShareSeedClient(int seed)
    {
        ColorDebug($"Seed: {seed}", "995512");
        manager.NextRound(seed);
    }

    //Get player Id based on client Id
    private int FindPlayer(NetworkConnection sender = null)
    {
        if (sender == null) return -1;
        return ConnectedPlayers.FindIndex(x => x.Id == sender.ClientId);
    }

    //Get player data based on client id
    public PlayerData FindPlayer(int clientId)
    {
        if (clientId < 0) return default;
        return ConnectedPlayers[ConnectedPlayers.FindIndex(x => x.Id == clientId)];
    }

    //Check all players if they are ready
    private bool ReadyCheck()
    {
        if (ConnectedPlayers.Count == 0) return false;
        for (int i = 0; i < ConnectedPlayers.Count; i++) {
            if (!ConnectedPlayers[i].Ready) return false;
        }

        //Start clock
        //if (syncTimer.Remaining <= 0) syncTimer.StartTimer(roundDuration);

        return true;
    }

    //Return true if at least one player is alive
    private bool AliveCheck()
    {
        if (ConnectedPlayers.Count == 0) return false;
        for (int i = 0; i < ConnectedPlayers.Count; i++) {
            if (ConnectedPlayers[i].Alive) return true;
        }
        return false;
    }
}