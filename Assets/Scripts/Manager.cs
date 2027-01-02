using System.Collections;
using System.Text.RegularExpressions;
using FishNet.Managing;
using FishNet.Transporting;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class Manager : MonoBehaviour
{
    [Tooltip("Is in a game?")]
    public bool roundStarted = false;
    [Tooltip("Is a dungeon being generated?")]
    public bool generating = false;
    [Tooltip("Dungeon generation script object.")]
    public DungeonGeneration generation;
    [Tooltip("Fog material to be updated.")]
    public Material fogMaterial;
    [Tooltip("Grass materials, with 0 being grass in the hub, and 1 being set from the dungeon.")]
    public Material[] grassMaterials = new Material[2];
    [Tooltip("Time elapsed from the day.")]
    public float gameTime = 0;
    public TextMeshProUGUI timer;
    public Transform daylight;

    [HideInInspector]
    public PlayerController player;
    [Tooltip("The server manager.")]
    public Networker manager;
    [Tooltip("Network manager for joining.")]
    public NetworkManager network;
    private LocalConnectionState _serverState = LocalConnectionState.Stopped;
    private LocalConnectionState _clientState = LocalConnectionState.Stopped;
    [Tooltip("Main Menu UI")]
    public GameObject MainUI;
    [Tooltip("Game Menu UI")]
    public GameObject GameUI;

    [Header("Interaction Objects")]
    [Tooltip("Dungeon selection canvas.")]
    public GameObject dungeonSelectObject;
    [Tooltip("Dungeon text display.")]
    public TextMeshProUGUI dungeonInfo;
    [Tooltip("Player color image.")]
    public GameObject colorPickerObject;
    [Tooltip("Player's current color selected.")]
    public RawImage colorDisplay;
    private Color colorPicked;
    [Tooltip("Player's map.")]
    public MapMarker playerMap;
    [Tooltip("Name input field")]
    public TextMeshProUGUI inputName;

    [Header("In game debug log display")]
    [Tooltip("On screen debug log.")]
    public TextMeshProUGUI logger;
    private static readonly Regex ColorTagRegex = new Regex(@"<color=(#[0-9a-fA-F]{6,8})>", RegexOptions.IgnoreCase);

    #region Game Debugger
    private void Awake()
    {
        Application.logMessageReceived += PrintToScreen;
    }

    //Show the debug logs on screen, up to 10 lines
    private void PrintToScreen(string message, string stackTrace, LogType type)
    {
        Match match = ColorTagRegex.Match(message);
        string hex = type switch {
            LogType.Log => "FFFFFF",
            LogType.Warning => "DDDD33",
            LogType.Error => "DD3333",
            _ => "FFFFFF"
        };
        //If already contains color info, use that
        if (match.Success) logger.text += $"\n{message}";
        else logger.text += $"\n<color=#{hex}>{message}</color>";
        string[] split = logger.text.Split('\n', System.StringSplitOptions.RemoveEmptyEntries);
        if (split.Length > 10) {
            logger.text = "";
            for (byte b = 0; b < split.Length - 2; b++) {
                split[b] = split[b + 1];
                logger.text += $"\n{split[b]}";
            }
        }
    }

    private void OnApplicationQuit()
    {
        Application.logMessageReceived -= PrintToScreen;
    }
    #endregion

    private void Start()
    {
        if (network != null) {
            network.ServerManager.OnServerConnectionState += ServerManager_OnServerConnectionState;
            network.ClientManager.OnClientConnectionState += ClientManager_OnClientConnectionState;
        }
    }

    private void Update()
    {
        if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.T)) logger.gameObject.SetActive(!logger.gameObject.activeSelf);

        if (player == null) return;

        if (roundStarted) {
            gameTime += Time.deltaTime;
            float tim = gameTime * 1.25f;
            timer.text = $"{string.Format("{0:00}", (Mathf.Floor(tim / 60) + 9) % 13 + Mathf.Floor(tim / 780))}:{string.Format("{0:00}", tim % 60)}\n({string.Format("{0:000.0}", gameTime)})";
            float ang = 0.027777778f * tim * (Mathf.Pow((9 - tim * 0.016666667f) / 9, 2) + 0.95f);
            daylight.eulerAngles = Vector3.right * Mathf.Clamp(ang * 10 - 45, -45, 200);
        }

        //Once dungeon is generated, update clientside visuals & notify networker, which will start game once all players have generated
        if (generating) {
            if (generation.dungeonGenerated) {
                generating = false;
                SetFog(generation.dungeon.atmospheres[generation.atmoID].fog);
                player.SetSnowDepth(generation.snowRayLength);
                player.Weather(generation.dungeon.atmospheres[generation.atmoID].weather);
                player.DungeonGenerated();
            }
        }

        //Color picker
        if (colorPickerObject.activeSelf) {
            if (Physics.Raycast(player.head.position, player.head.forward, out RaycastHit picker, 5, 32)) {
                Texture2D tex = picker.transform.GetComponent<Renderer>().material.mainTexture as Texture2D;
                colorPicked = tex.GetPixelBilinear(picker.textureCoord.x, picker.textureCoord.y);
                colorDisplay.color = colorPicked;
            }
        }

        //Map marker
        if (playerMap.gameObject.activeSelf) {

        }
    }

    private void OnDestroy()
    {
        if (network == null) return;

        network.ServerManager.OnServerConnectionState -= ServerManager_OnServerConnectionState;
        network.ClientManager.OnClientConnectionState -= ClientManager_OnClientConnectionState;
    }

    public void CloseApp()
    {
        Application.Quit();
    }

    #region Server Joining
    private void ClientManager_OnClientConnectionState(ClientConnectionStateArgs obj)
    {
        _clientState = obj.ConnectionState;
    }

    private void ServerManager_OnServerConnectionState(ServerConnectionStateArgs obj)
    {
        _serverState = obj.ConnectionState;
    }

    public void StartServer(bool stop = false)
    {
        if (network == null) return;
        if (stop) {
            StartClient(true);
            network.ServerManager.StopConnection(true);
        } else {
            network.ServerManager.StartConnection();
            StartClient();
        }
    }

    public void StartClient(bool stop = false)
    {
        if (network == null) return;
        if (stop) {
            Networker.Instance.AllReady -= Started;
            network.ClientManager.StopConnection();
        } else {
            network.ClientManager.StartConnection();
            StartCoroutine(NetworkerInitialization());
        }
        HideMainUI(stop);
    }

    public void HideMainUI(bool hide)
    {
        MainUI.SetActive(hide);
        GameUI.SetActive(!hide);
    }
    #endregion

    [ContextMenu("Generate")]
    public void ContextGenerate()
    {
        Embark();
    }

    public void NextRound(int seed, float time = 0)
    {
        if (generating) return;
        generating = true;
        generation.dungeon = manager.dungeons[manager.dungeonIndex];
        generation.seed = seed;
        generation.Routine();
        grassMaterials[1] = generation.GetGrassMat();
        SetGrass();
    }

    //Delete that shit
    public void Clear()
    {
        Debug.LogError($"Manager wiped");
        generation.ClearDungeon();
        generating = false;
    }

    //Change the fog settings
    public void SetFog(FogSettings settings)
    {
        fogMaterial.SetColor("_Colour", settings.Color);
        fogMaterial.SetFloat("_Density", settings.Density);
        fogMaterial.SetFloat("_Raymarch_Distance", settings.Distance);
        fogMaterial.SetFloat("_Raymarch_Distance_Bias", settings.Blend);
    }

    //Reset fog settings
    public void ClearFog()
    {
        fogMaterial.SetColor("_Colour", Color.clear);
        fogMaterial.SetFloat("_Density", 1);
        fogMaterial.SetFloat("_Raymarch_Distance", 50);
        fogMaterial.SetFloat("_Raymarch_Distance_Bias", 0.5f);
    }

    //Update the grass settings for current grass loaded
    public void SetGrass()
    {
        for (byte i = 0; i < grassMaterials.Length; i++) {
            if (grassMaterials[i] == null) continue;
            grassMaterials[i].SetFloat("_BladeSegments", player.grassQuality.value);
            grassMaterials[i].SetFloat("_GrassLODFade", player.grassLod.value * 0.1f);
            grassMaterials[i].SetFloat("_FrustrumCull", player.fov.value * 0.05f + 2);
        }
    }

    public void Embark()
    {
        if (player.interacting) player.FreePlayer();

        //Cannot generate when already generated
        if (generating || generation.dungeonGenerated) return;
        generation.seed = (int)Random.Range(-2147483648, 2147483647f);
        manager.ShareSeedServer(generation.seed);
        ToggleDungeonSelect(false);
    }

    public void ToggleDungeonSelect(bool toggle)
    {
        manager.DungeonDisplayServer(manager.dungeonIndex, toggle);
        dungeonSelectObject.SetActive(toggle);
    }

    public void NextDungeon(int dir)
    {
        if (manager.dungeons.Count <= 1) manager.DungeonDisplayServer(manager.dungeonIndex, true);
        else manager.DungeonDisplayServer((byte)((manager.dungeonIndex + dir + manager.dungeons.Count) % manager.dungeons.Count), true);
    }

    public void DungeonDisplay(Dungeon dung, bool status)
    {
        dungeonInfo.text = $"{dung.name}\n\n{dung.description}";
        dungeonSelectObject.SetActive(dung != null && status);
    }

    public bool ToggleMap(bool close = false)
    {
        if (close) {
            playerMap.gameObject.SetActive(false);
            return true;
        }
        if (!generation.dungeonGenerated) return false;
        playerMap.gameObject.SetActive(!playerMap.gameObject.activeSelf);
        return true;
    }

    public void ToggleColorPicker(bool toggle)
    {
        colorPickerObject.SetActive(toggle);
    }

    //Set player color
    public void SelectColor()
    {
        player.ChangeColor(colorPicked);
    }

    //Simple player enter their own name
    public void InputName(string input)
    {
        input = input.Trim();
        if (input != "") PlayerPrefs.SetString("Username", input);
    }

    public Manager PlayerSetup(PlayerController p)
    {
        player = p;
        return this;
    }

    //Delay until initialized
    private IEnumerator NetworkerInitialization()
    {
        yield return new WaitUntil(() => Networker.Instance != null);
        yield return new WaitUntil(() => Networker.Instance.IsClientInitialized);
        Networker.Instance.AllReady += Started;
    }

    private void Started(bool go)
    {
        roundStarted = go;
    }
}