using UnityEngine;
using TMPro;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Managing;
using FishNet.Transporting;

public class Networker : NetworkBehaviour
{
    //The manager for netowkorking
    [Tooltip("The current seed.")]
    public int seed;
    [Tooltip("Dungeons available to be played.")]
    public List<Dungeon> dungeons = new List<Dungeon>();
    public byte dungeonIndex = 0;
    public Manager manager;
    
    public override void OnStartClient()
    {
        base.OnStartClient();

        if (!base.IsOwner) this.enabled = false;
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
    public void ShareSeedServer(int seed, float currentTime)
    {
        ShareSeedClient(seed, currentTime);
    }

    [ObserversRpc(BufferLast = true)]
    public void ShareSeedClient(int seed, float currentTime)
    {
        ColorDebug($"Seed: {seed}", "995512");
        manager.NextRound(seed, currentTime);
    }
}