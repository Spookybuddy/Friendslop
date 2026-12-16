using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Managing;
using FishNet.Transporting;
using System.Collections;
using FishNet.Object.Synchronizing;

public class PlayerController : NetworkBehaviour
{
    [Header("Camera")]
    public Transform head;
    public Transform face;
    public Camera mainCam;
    public Transform playerModel;
    public TextMeshProUGUI nametag;
    public Transform[] otherNametags;
    private const float HeadHeight = 0.625f;
    public ParticleSystem[] weathersList;
    public Material weathersMaterial;
    public Manager manager;
    public Networker networker;
    private float weatherOffset = 0;
    public GameObject eventSystem;

    [Header("Prefs")]
    public GameObject pausedScreen;
    public TMP_Dropdown resolutionDropdown;
    private Resolution[] resolutions;
    private Resolution saved;
    public TMP_Dropdown fpsDropdown;
    private readonly sbyte[] framerates = new sbyte[5] { -1, 120, 90, 60, 30};
    public Toggle vsyncToggle;
    private byte useVsync = 1;
    public UISetting fov;
    public UISetting masterVolume;
    public UISetting voiceVolume;
    public UISetting grassQuality;
    public UISetting grassLod;
    public Color playerColor = Color.clear;
    //public readonly SyncVar<Color> fur = new SyncVar<Color>();
    public string lastColor = "FFFFFF";
    public Renderer modelRenderer;

    [Header("Controls")]
    public bool ready;
    public bool paused;
    public bool interacting;
    private bool interactLocked;
    private Transform interactingWith;
    private float interactLerp = 0;
    private Interaction interact;
    private float interactInputCd = -1;
    private const float ANGLE = 57.2957795130823208768f;

    private const float jumpStartEval = 0.5f;
    private const float lookSpeed = 0.1f;
    private const float moveSpeed = 3.1f;
    private const float sprintSpeed = 1.8f;
    private const float sneakSpeed = 0.5f;
    private const float mapSpeed = 0.335f;
    private const float playerColliderRadius = 0.4f;
    private const float slopeLimit = 0.5f; //60 degrees
    private bool hasJumped;
    private bool risingJump;
    private bool wasLaunched;
    private float launchStunTime;
    private float jumpInputBuffer;
    private const float maxJumpBuffer = 0.2f;
    private bool isSprinting;
    private bool isSneaking;
    private bool mapOpen;
    private bool mapDrawing;
    private Color mapColor;
    private float airtime;
    private bool moving;
    private Vector2 movementInput;
    private Vector3 movementDir;
    private Vector3 launchVector;
    private Vector3 slopeDir;
    private Vector3 surfaceNormals = default;
    private RaycastHit wallCollision;
    public string lastSurface = "Default";
    public LayerMask groundLayers;
    private const float GravitationalForce = 9.9f;
    public AnimationCurve gravityCurve;
    [HideInInspector]
    public float snowDepth = 0;

    public bool playerReady = false;

    [Header("Inventory")]
    public Transform holdPosition;
    public byte playerStrength = 4;
    //public Transform selectionShellObject;
    //public MeshFilter selectionShellMesh;
    public GameObject interactWith;
    public byte heldItemIndex;
    public Prop[] inventory = new Prop[5];
    private bool dropping = false;
    private float throwTimer = 0;
    public float buildupRate = 2;
    public float throwThreshold = 0.25f;
    public LayerMask interactLayers;
    //public Transform interactIcon;
    private bool holdingFurniture;
    private bool validFurniture;
    public LineRenderer projectilePath;

    public RawImage testMCol;

    public NetworkObject testObject;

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

    #region Join/Disconnect
    //Client joins, startup & disable on other clients
    public override void OnStartClient()
    {
        base.OnStartClient();

        if (base.IsOwner) {
            if (manager == null) {
                manager = GameObject.FindGameObjectWithTag("GameController").GetComponent<Manager>();
                networker = manager.PlayerSetup(this);
            }
            mainCam = Camera.main;
            mainCam.transform.SetParent(face);
            mainCam.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            playerModel.gameObject.layer = 4;
            Startup();
        } else {
            //Rather than disabling it keep it for snow update?
            nametag.text = $"#{base.OwnerId}";
            GetComponent<PlayerInput>().enabled = false;
            eventSystem.SetActive(false);
            this.enabled = false;
        }
    }

    //Client quit, split camera, unload dungeon, & show ui
    public override void OnStopClient()
    {
        if (!base.IsOwner) return;
        Debug.Log($"Exit network. Return to title screen...");
        DetachCamera();
        manager.HideMainUI(true);
        if (base.IsOwner) UnloadDungeon();
        base.OnStopClient();
    }

    //Server closed, split camera before
    public override void OnStopServer()
    {
        Debug.Log($"Server closed. Return to title screen...");
        DetachCamera();
        base.OnStopServer();
    }

    //Grab new player nametag for previous players
    public override void OnSpawnServer(NetworkConnection connection)
    {
        base.OnSpawnServer(connection);
        if (base.IsOwner) ChangeColorServer(playerColor);
        //ColorDebug($"SPAWN SERVER {base.OwnerId}", Color.green);
        StartCoroutine(WaitForJoin());
    }

    public override void OnDespawnServer(NetworkConnection connection)
    {
        base.OnDespawnServer(connection);
    }

    //Waits 1/10th second to grab all other player nametags after a player joins
    private IEnumerator WaitForJoin()
    {
        yield return new WaitForSeconds(0.5f);
        GameObject[] others = GameObject.FindGameObjectsWithTag("Player");
        otherNametags = new Transform[others.Length];
        for (byte p = 0; p < others.Length; p++) {
            if (others[p].TryGetComponent<PlayerController>(out PlayerController player)) {
                if (player.Equals(this)) continue;
                otherNametags[player.OwnerId] = player.nametag.transform.parent;
            }
        }
    }

    //Load in the player settings from player prefs
    private void Startup()
    {
        Cursor.lockState = CursorLockMode.Locked;
        nametag.enabled = false;

        //Load up fps settings
        int fps = ReadPref("Framerate");
        fpsDropdown.value = (fps < 0 ? 0 : fps);

        //Load up vsync settings
        int v = ReadPref("Vsync");
        if (v != 0) VSync(1);
        else {
            vsyncToggle.isOn = false;
            VSync(0);
        }

        //Load up fov settings
        InitSlider(fov, "FOV", 60);
        mainCam.fieldOfView = fov.value;

        //Load up resolution settings
        resolutions = Screen.resolutions;
        List<string> list = new List<string>();
        for (int i = 0; i < resolutions.Length; i++) list.Insert(0, resolutions[i].ToString());
        resolutionDropdown.AddOptions(list);
        double hertz = ReadResolution();
        for (int i = 0; i < resolutions.Length; i++) {
            if (resolutions[i].Equals(saved) || (resolutions[i].width.Equals(saved.width) && resolutions[i].height.Equals(saved.height) && resolutions[i].refreshRateRatio.value.Equals(hertz))) {
                resolutionDropdown.value = resolutions.Length - 1 - i;
                break;
            }
        }

        //Load up volume settings
        InitSlider(masterVolume, "Master", 50);
        InitSlider(voiceVolume, "Voices", 50);

        //Load up grass settings
        InitSlider(grassQuality, "GrassQlt", 3);
        InitSlider(grassLod, "GrassLod", 200);
        ChangeGQ();
        ChangeGL();

        //Load up player color & outfit
        if (PlayerPrefs.HasKey("Color")) lastColor = PlayerPrefs.GetString("Color");
        if (ColorUtility.TryParseHtmlString($"#{lastColor}", out Color c)) {
            playerColor = c;
            ChangeColorServer(c);
        }
    }

    //Split cam before destruction
    private void OnDestroy()
    {
        DetachCamera();
    }

    //Detaches camera from player
    public void DetachCamera()
    {
        if (mainCam == null) return;
        mainCam.transform.parent = null;
        mainCam.transform.SetPositionAndRotation(Vector3.up * 3, Quaternion.identity);
        Weather(Weathers.None);
        manager.ClearFog();
    }

    //Return to main menu
    public void ExitGame()
    {
        if (!paused) return;

        if (base.OwnerId == 0) manager.StartServer(true);
        else manager.StartClient(true);
    }
    #endregion

    //Find the managers & sync colors
    private void Awake()
    {
        if (manager == null) {
            manager = GameObject.FindGameObjectWithTag("GameController").GetComponent<Manager>();
            networker = manager.PlayerSetup(this);
        }

        //Tell all other players to send in their colors & nametags
        GameObject[] others = GameObject.FindGameObjectsWithTag("Player");
        otherNametags = new Transform[others.Length];
        for (byte p = 0; p < others.Length; p++) {
            if (others[p].TryGetComponent<PlayerController>(out PlayerController player)) {
                if (player.Equals(this)) continue;
                if (player.playerColor != Color.clear) player.ChangeColorServer(player.playerColor);
                otherNametags[player.OwnerId] = player.nametag.transform.parent;
            }
        }
    }

    public void Update()
    {
        if (mapDrawing && IsOwner) {
            Vector3 p = manager.playerMap.prevMousePos;
            if (manager.playerMap.MapDoodle(mapColor)) {
                p = new Vector3(p.x / Screen.width, p.y / Screen.height, p.z);
                ServerMap(p, new Vector3(Input.mousePosition.x / Screen.width, Input.mousePosition.y / Screen.height, 0), mapColor);
            }
        }

        //Snow non owner
        if (!base.IsOwner) {
            if (snowDepth > 0) {
                if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit snow, snowDepth, 512)) {
                    if (snow.collider.gameObject.TryGetComponent<SnowySurface>(out SnowySurface script)) {
                        script.Carve(snow.triangleIndex * 3, 90 * Time.deltaTime * snow.barycentricCoordinate);
                    }
                }
            }
            return;
        }

        //Other player nametags face camera
        Vector3 flatPos = new Vector3(transform.position.x, 0, transform.position.z);
        for (byte n = 0; n < otherNametags.Length; n++) {
            if (n == base.OwnerId) continue;
            if (otherNametags[n] != null) otherNametags[n].LookAt(flatPos + Vector3.Scale(otherNametags[n].position, Vector3.up), Vector3.up);
        }

        //Separate interpretation when interacting
        if (interacting) {
            InteractionCycle();
            return;
        }

        //Launch stun
        if (launchStunTime > 0) launchStunTime -= Time.deltaTime;

        //Rising jump logic
        if (risingJump) {
            Vector3 up = GravitationalForce * gravityCurve.Evaluate(airtime) * Time.deltaTime * Vector3.up;
            if (Physics.SphereCast(transform.position, playerColliderRadius, Vector3.up, out RaycastHit roof, 1 + playerColliderRadius, groundLayers)) {
                //if (launchVector.magnitude > 0.1f) up += CollisionCheck(Vector3.ProjectOnPlane(movementDir.normalized, roof.normal) * airtime);
                up += CollisionCheck(Vector3.ProjectOnPlane(Vector3.up, roof.normal) * airtime);
                airtime *= 0.8f;
            }
            transform.position += up;
            airtime -= Time.deltaTime;
            if (airtime <= 0) {
                risingJump = false;
                airtime = 0.01f;
            }
        } else {
            //Gravity logic
            float mov = GravitationalForce * Mathf.Pow(gravityCurve.Evaluate(airtime), 2) * Time.deltaTime;
            if (Physics.SphereCast(transform.position, playerColliderRadius, Vector3.down, out RaycastHit floor, Mathf.Max(mov, 1 - playerColliderRadius), groundLayers)) {
                float dis = Vector3.Distance(floor.point, transform.position - (Vector3.up * Mathf.Max(mov, 1 - playerColliderRadius)));
                surfaceNormals = floor.normal;
                /* Sliding down slopes while standing still doesnt make much sense
                if (surfaceNormals.y < 1) {
                    //Slide down a surface
                    slopeDir = Time.deltaTime * Vector3.ProjectOnPlane(Vector3.down, surfaceNormals);
                    if (!moving && slopeDir.y < 0) transform.position += (1 - surfaceNormals.y) * Friction() * slopeDir;
                } else slopeDir = default;
                */
                if (surfaceNormals.y > slopeLimit) {
                    //Surface you can stand on
                    transform.position = new Vector3(transform.position.x, floor.point.y + Mathf.Clamp01(transform.position.y - floor.point.y) + Mathf.Clamp(playerColliderRadius - 0.01f - dis, 0, playerColliderRadius), transform.position.z);
                    hasJumped = false;
                    if (launchStunTime <= 0) wasLaunched = false;
                    airtime = 0;
                    jumpInputBuffer = Mathf.Clamp(jumpInputBuffer + Time.deltaTime, 0, maxJumpBuffer);

                    //Get tag
                    lastSurface = floor.collider.tag;
                } else {
                    //Normals of the surface are too steep: Start sliding & cant jump off it
                    if (jumpInputBuffer > 0) jumpInputBuffer -= Time.deltaTime * (isSprinting ? sprintSpeed : 1);
                    else {
                        jumpInputBuffer = 0;
                        hasJumped = true;
                        slopeDir = Time.deltaTime * Vector3.ProjectOnPlane(Vector3.down, surfaceNormals);
                    }
                    airtime = Mathf.Clamp(airtime + Time.deltaTime, 0.001f, 3);
                    transform.position += (2.5f + gravityCurve.Evaluate(airtime) - surfaceNormals.y) * Friction(floor.collider.tag) * slopeDir;
                }
            } else {
                if (jumpInputBuffer > 0) jumpInputBuffer -= Time.deltaTime * (isSprinting ? sprintSpeed : 1);
                else {
                    hasJumped = true;
                    jumpInputBuffer = 0;
                    slopeDir = default;
                }
                transform.position += mov * Vector3.down;
                airtime = Mathf.Clamp(airtime + Time.deltaTime, 0.001f, 3);
            }
        }

        //Movement logic
        if (moving || wasLaunched) {
            float moveMulti = moveSpeed * Time.deltaTime;
            moveMulti *= (isSprinting ? sprintSpeed : isSneaking ? sneakSpeed : 1);
            moveMulti *= (mapOpen ? mapSpeed : 1);
            moveMulti *= (dropping ? 0.75f : 1);

            //Snow
            if (snowDepth > 0) {
                if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit snow, snowDepth, 512)) {
                    if (snow.collider.gameObject.TryGetComponent<SnowySurface>(out SnowySurface script)) {
                        moveMulti *= Mathf.Clamp(1 - script.Carve(snow.triangleIndex * 3, 90 * Time.deltaTime * snow.barycentricCoordinate), 0.5f, 0.9f) + 0.1f;
                    }
                }
            }

            movementDir = transform.forward * (movementInput.y * moveMulti) + transform.right * (movementInput.x * moveMulti);
            if (wasLaunched) movementDir = launchVector;
            movementDir = CollisionCheck(movementDir, wasLaunched);
            //transform.position += CollisionCheck(movementDir, wasLaunched);
            float dot = Vector3.Dot(transform.right, movementDir.normalized);
            if (dot > 0.1f || dot < -0.1f) ScrollWeather(dot * movementDir.magnitude * moveSpeed * 2.5f);
            transform.position += movementDir;
        }

        //Pause cant input
        if (paused) return;

        //Looking at raycast
        if (Physics.SphereCast(head.position, 0.05f, head.forward, out RaycastHit interact, 2.95f, interactLayers)) {
            //if (!interactIcon.gameObject.activeSelf) interactIcon.gameObject.SetActive(true);
            if (interactWith == null || interactWith != interact.collider.gameObject) interactWith = interact.collider.gameObject;
            /*if (interact.collider.gameObject.TryGetComponent<MeshFilter>(out MeshFilter m)) {
                if (selectionShellMesh.mesh != m.mesh) {
                    selectionShellMesh.mesh = m.mesh;
                    selectionShellObject.SetParent(interact.collider.transform, false);
                }
            }
            */
            //interactIcon.position = interact.point;
        } else {
            //if (interactIcon.gameObject.activeSelf) interactIcon.gameObject.SetActive(false);
            if (interactWith != null) interactWith = null;
            //if (selectionShellMesh.mesh != null) selectionShellMesh.mesh = null;
        }

        //Furniture placement raycast
        if (holdingFurniture) {
            Furniture decor = inventory[heldItemIndex].GetComponent<Furniture>();
            if (Physics.Raycast(head.position, head.forward, out RaycastHit place, 5, groundLayers)) {
                validFurniture = decor.MoveOutline(place);
                if (validFurniture) {
                    if (!decor.visible) decor.Outline(true);
                } else if (decor.visible) decor.Outline(false);
            } else if (decor.visible) {
                decor.Outline(false);
            }
        }

        //Throwing
        if (dropping && !holdingFurniture) {
            throwTimer = Mathf.Clamp(throwTimer + Time.deltaTime * buildupRate, 0, buildupRate * 2);
            if (throwTimer > throwThreshold) {
                Vector3 dir = playerStrength * throwTimer * head.forward;
                Vector3[] points = new Vector3[1024];
                points[0] = transform.position + transform.forward;
                for (short t = 1; t < points.Length; t++) {
                    points[t] = new Vector3(dir.x * t * 0.1f, dir.y * t * 0.1f - Mathf.Pow(t * 0.1f, 2), dir.z * t * 0.1f) + points[0];
                    if (Physics.Linecast(points[t - 1], points[t], out RaycastHit hit)) {
                        for (int z = t + 1; z < points.Length; z++) points[z] = hit.point;
                        break;
                    }
                }
                projectilePath.SetPositions(points);
                projectilePath.enabled = true;
            }
        }

        //Crouch head move
        if (isSneaking) {
            if (head.localPosition.y > 0.05f) head.localPosition = Vector3.Lerp(head.localPosition, Vector3.zero, Time.deltaTime * 30);
            else if (head.localPosition != Vector3.zero) head.localPosition = Vector3.zero;
        } else {
            if (head.localPosition.y < HeadHeight - 0.05f) head.localPosition = Vector3.Lerp(head.localPosition, Vector3.up * HeadHeight, Time.deltaTime * 30);
            else if (head.localPosition != Vector3.up * HeadHeight) head.localPosition = Vector3.up * HeadHeight;
        }
    }

    //When interacting inputs are interpreted differently
    private void InteractionCycle()
    {
        if (interactingWith != null) {
            Interpolate(interactingWith, interactLerp);
            if (interact.snapIntoPlace && interactLerp > 0) interactLerp = Mathf.Max(interactLerp - Time.deltaTime * 2, 0);
            interactInputCd -= Time.deltaTime;
        }
    }

    #region Movement
    //Return multiplicitive value for how much a player slides on specific tagged surfaces
    private float Friction(string tag = default)
    {
        return tag switch {
            "Snowy" => 2,
            _ => 1.5f,
        };
    }

    //The multi raycast collision check
    private Vector3 CollisionCheck(Vector3 inVector, bool checkA = false)
    {
        if (Physics.SphereCast(transform.position + Vector3.down * 0.3f, playerColliderRadius, inVector, out wallCollision, Mathf.Max(inVector.magnitude - playerColliderRadius, 0.1f), groundLayers)) Debug.DrawLine(wallCollision.point, transform.position, Color.blue);
        else if (Physics.SphereCast(transform.position + Vector3.up * 0.3f, playerColliderRadius, inVector, out wallCollision, Mathf.Max(inVector.magnitude - playerColliderRadius, 0.1f), groundLayers)) Debug.DrawLine(wallCollision.point, transform.position, Color.red);
        else if (checkA) return inVector;
        //else return Vector3.ProjectOnPlane(inVector, surfaceNormals) + Friction() * Mathf.Pow(1.5f - surfaceNormals.y, 2) * slopeDir;
        else return Vector3.ProjectOnPlane(inVector, surfaceNormals) + Mathf.Pow(1.5f - surfaceNormals.y, 2) * slopeDir;

        PropCollisionCheck(wallCollision, inVector);

        //When collide, raycast again with new projection before moving
        if (wallCollision.normal.y <= slopeLimit) wallCollision.normal = new Vector3(wallCollision.normal.x, 0, wallCollision.normal.z);
        Vector3 newMov = Vector3.ProjectOnPlane(inVector, wallCollision.normal);
        if (Physics.SphereCast(transform.position + Vector3.down * 0.3f, playerColliderRadius, newMov, out RaycastHit wall, Mathf.Max(newMov.magnitude - playerColliderRadius, 0.1f), groundLayers)) return PropCollisionCheck(wall, newMov);
        else if (Physics.SphereCast(transform.position + Vector3.up * 0.3f, playerColliderRadius, newMov, out RaycastHit wall2, Mathf.Max(newMov.magnitude - playerColliderRadius, 0.1f), groundLayers)) return PropCollisionCheck(wall2, newMov);
        else return newMov;
    }

    //Apply movement into any props
    private Vector3 PropCollisionCheck(RaycastHit hit, Vector3 inVector)
    {
        //Prop interaction
        if (hit.collider.gameObject.TryGetComponent<Item>(out Item kicked)) {
            if (kicked.item.weight < playerStrength) {
                kicked.ApplyForce(wallCollision.point, inVector * playerStrength);
                return inVector * (1 - kicked.item.weight / (float)playerStrength);
            } else return default;
        }
        return default;
    }

    //Launch player in given direction
    public void LaunchPlayer(Vector3 direction = default)
    {
        if (direction == default) direction = Random.onUnitSphere * 0.1f;
        Debug.DrawRay(transform.position, direction, Color.cyan, 1.5f);
        hasJumped = true;
        risingJump = true;
        wasLaunched = true;
        launchVector = direction;
        launchVector.y = Mathf.Max(launchVector.y, 0.1f);
        launchStunTime = Mathf.Clamp(launchVector.magnitude, 0.8f, 1.8f);
        airtime = launchVector.y;
    }

    //Bump player with less stun & not prevent jump
    public void KnockPlayer(Vector3 direction = default)
    {
        if (direction == default) direction = Random.onUnitSphere * 0.1f;
        Debug.DrawRay(transform.position, direction, Color.green, 1.5f);
        wasLaunched = true;
        launchVector = direction / (2 * playerStrength + 5);
        launchVector.y = Mathf.Clamp01(Mathf.Abs(launchVector.y)) + 0.002f;
        launchStunTime = Mathf.Clamp01(launchVector.magnitude / 2) + 0.1f;
        Debug.Log($"Stun {launchStunTime}sec");
    }
    #endregion

    #region Interaction
    //Hide and activate the model of the held item
    private bool UpdateItemHeld(byte index)
    {
        if (inventory[heldItemIndex] != null) inventory[heldItemIndex].gameObject.SetActive(false);
        heldItemIndex = index;
        if (inventory[heldItemIndex] != null) inventory[heldItemIndex].gameObject.SetActive(true);
        CancelDrop();
        return true;
    }

    //Changed item while charging drop resets drop time
    private void CancelDrop()
    {
        dropping = false;
        throwTimer = 0;
    }

    //Move player to interaction position
    public bool LockIntoPlace(Interaction I, Transform position)
    {
        if (paused) return false;
        interact = I;
        interactLocked = I.lockPlayer;
        interacting = true;
        interactingWith = position;
        interactLerp = I.playerForce;
        return true;
    }

    //Player can stop interacting
    public void FreePlayer(float sec = 0)
    {
        interacting = false;
        interactLocked = false;
        interactingWith = null;
        interactInputCd = -1;
        if (interact != null) {
            interact.Drop(default);
            interact = null;
        }
    }

    //Move & rotate player
    private void Interpolate(Transform target, float t)
    {
        if (t == 0) return;

        //Pos
        transform.position = Vector3.Lerp(transform.position, target.position, t);

        //Yaw
        Vector2 flat = new Vector2(target.forward.x, target.forward.z).normalized;
        Vector2 xing = new Vector2(target.right.x, target.right.z).normalized;
        Vector2 look = new Vector2(transform.forward.x, transform.forward.z);
        float dot = 1 - Vector2.Dot(look, flat);
        sbyte sign = (sbyte)-Mathf.Sign(Vector2.Dot(look, xing));
        if (dot > 0.001f) transform.Rotate(Vector3.up, t * Time.deltaTime * 360 * dot * sign);

        //Pitch
        dot = 0;
        if (target.forward.y != 0) dot = -Mathf.Asin(target.forward.y) * ANGLE;
        head.localEulerAngles = new Vector3(Mathf.LerpAngle(head.localEulerAngles.x, dot, t * Time.deltaTime * 5), 0);
    }
    #endregion

    //Remove the generated dungeon
    public void UnloadDungeon()
    {
        manager.Clear();
    }

    //Get/Set weather to/from manager
    public void Weather(Weathers weather)
    {
        for (byte b = 1; b <= weathersList.Length; b++) weathersList[b - 1].gameObject.SetActive(b == (byte)weather);
        weathersMaterial.SetInt("_ID", (byte)weather);
    }

    //Scroll the weather shader to give the illusion of it being in world space
    private void ScrollWeather(float add)
    {
        weatherOffset += add;
        weathersMaterial.SetFloat("_XOffset", weatherOffset);
    }

    //Update snow check length based on chunks' max depth
    public void SetSnowDepth(float depth)
    {
        if (depth <= 0) snowDepth = 0;
        else snowDepth = depth + 0.1f + playerColliderRadius;
    }

    //Clear map previous position
    private void DoneDoodling()
    {
        mapDrawing = false;
        manager.playerMap.StopDoodle();
    }

    //Pass updated texture
    [ServerRpc]
    private void ServerMap(Vector3 prev, Vector3 end, Color col)
    {
        ClientMap(prev, end, col);
    }

    [ObserversRpc]
    public void ClientMap(Vector3 prev, Vector2 end, Color col)
    {
        manager.playerMap.MapDoodle(prev, end, col);
    }

    //Player is ready
    public void DungeonGenerated()
    {
        Debug.Log("player dungeon ready");
        ready = true;
    }

    #region Settings

    #region Visuals
    //Change the resolutions
    public void ChangeResolution()
    {
        int id = resolutions.Length - 1 - resolutionDropdown.value;
        Screen.SetResolution(resolutions[id].width, resolutions[id].height, Screen.fullScreenMode, resolutions[id].refreshRateRatio);
        SetResolution(resolutions[id]);
    }

    //Set framerate
    public void ChangeFrameRate()
    {
        Frames(fpsDropdown.value);
    }

    //Save the set frames
    private void Frames(int index)
    {
        fpsDropdown.value = index;
        Application.targetFrameRate = framerates[index];
        SetPref("Framerate", index);
    }

    //Toggle vsync
    public void ToggleVsync()
    {
        useVsync = (byte)((useVsync + 1) % 2);
        VSync(useVsync);
    }

    //Set the vsync
    private void VSync(byte sync)
    {
        useVsync = sync;
        QualitySettings.vSyncCount = sync;
        SetPref("Vsync", sync);
    }

    //Set fov
    public void ChangeFOV()
    {
        fov.value = Mathf.RoundToInt(fov.slider.value);
        mainCam.fieldOfView = fov.value;
        SetSlider(fov, "FOV");
        manager.SetGrass();
    }
    #endregion

    #region Audio
    //Set all volume
    public void ChangeVolume()
    {
        masterVolume.value = Mathf.RoundToInt(masterVolume.slider.value);
        SetSlider(masterVolume, "Master");
    }

    //Set voice volume
    public void ChangeVoices()
    {
        voiceVolume.value = Mathf.RoundToInt(voiceVolume.slider.value);
        SetSlider(voiceVolume, "Voices");
    }
    #endregion

    #region Grass
    //Set grass quality
    public void ChangeGQ()
    {
        grassQuality.value = Mathf.RoundToInt(grassQuality.slider.value);
        SetSlider(grassQuality, "GrassQlt");
        grassQuality.text.text = "Grass Quality" + grassQuality.value switch {
            4 => ": High",
            3 => ": Medium",
            2 => ": Decent",
            1 => ": Low",
            _ => ""
        };
        manager.SetGrass();
    }

    //Set grass lod
    public void ChangeGL()
    {
        grassLod.value = Mathf.RoundToInt(grassLod.slider.value);
        SetSlider(grassLod, "GrassLod");
        grassLod.text.text = $"Grass Detail: {grassLod.value / 10.0f}m";
        manager.SetGrass();
    }
    #endregion

    #region Color
    //Color is the only setting that has to be synced across players
    //Set player color
    public void ChangeColor(Color input)
    {
        lastColor = ColorUtility.ToHtmlStringRGB(input);
        playerColor = input;
        //GetComponent<Renderer>().material.color = playerColor;
        SetPref("Color", lastColor);
        ChangeColorServer(playerColor);
    }

    //Change player color to passed color
    [ServerRpc]
    public void ChangeColorServer(Color c)
    {
        ChangeColorClient(c);
    }

    //Set material color clientside
    [ObserversRpc]
    public void ChangeColorClient(Color c)
    {
        modelRenderer.material.color = c * 1.41421f;
    }
    #endregion

    #region UI & saving
    //Update a slider
    private void SetSlider(UISetting settings, string key)
    {
        settings.slider.value = settings.value;
        settings.text.text = $"{key}: {settings.value}";
        SetPref(key, settings.value);
    }

    //Initialize ui settings
    private void InitSlider(UISetting settings, string key, int value)
    {
        settings.value = ReadPref(key);
        if (settings.value < 0) settings.value = value;
        SetSlider(settings, key);
    }

    //Returns value of key
    private int ReadPref(string key)
    {
        if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetInt(key);
        return -1;
    }

    //Save value of key
    private void SetPref(string key, int value)
    {
        PlayerPrefs.SetInt(key, value);
    }

    //Save string of key
    private void SetPref(string key, string value)
    {
        PlayerPrefs.SetString(key, value);
    }

    //Gets player's saved resolution
    private double ReadResolution()
    {
        if (PlayerPrefs.HasKey("Resolution")) {
            string[] values = PlayerPrefs.GetString("Resolution").Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            saved = new Resolution();
            saved.width = int.Parse(values[0]);
            saved.height = int.Parse(values[1]);
            return double.Parse(values[2]);
        } else saved = Screen.currentResolution;
        return -1;
    }

    //Saves resolution as WIDTH, HEIGHT, HZ
    private void SetResolution(Resolution current)
    {
        PlayerPrefs.SetString("Resolution", $"{current.width}, {current.height}, {current.refreshRateRatio.value}");
    }
    #endregion

    #endregion

    #region Controls
    //Set pause to given state
    public void Pause(bool state)
    {
        if (interacting) {
            FreePlayer();
            return;
        }
        if (mapOpen) {
            manager.ToggleMap(true);
            mapOpen = false;
        }
        paused = !paused;
        pausedScreen.SetActive(paused);
        //paused = state;
        Cursor.lockState = (CursorLockMode)(paused ? 0 : 1);
    }

    //Map toggle
    public void MapToggle(InputAction.CallbackContext ctx)
    {
        if (paused || interacting || interactLocked) return;
        if (ctx.started) {
            if (manager.ToggleMap()) {
                mapOpen = !mapOpen;
                if (mapOpen) Cursor.lockState = CursorLockMode.Confined;
                else Cursor.lockState = CursorLockMode.Locked;
            }
        }
    }

    //Look rotate body and head
    public void CameraMovement(InputAction.CallbackContext ctx)
    {
        if (paused) return;
        if (interactLocked) return;
        float x = ctx.ReadValue<Vector2>().x * lookSpeed;
        transform.Rotate(x * Vector3.up);
        ScrollWeather(x);
        head.localEulerAngles = new Vector3(head.localEulerAngles.x - ctx.ReadValue<Vector2>().y * lookSpeed, 0);
    }

    //Movement input
    public void Movement(InputAction.CallbackContext ctx)
    {
        if (paused) {
            moving = false;
            return;
        }
        if (interacting) {
            if (interactInputCd > 0) return;
            interact.MoveInput(ctx.ReadValue<Vector2>());
            moving = false;
            return;
        }
        if (ctx.started) moving = true;
        movementInput = ctx.ReadValue<Vector2>();
        if (ctx.canceled) moving = false;
    }

    //Jump input
    public void Jump(InputAction.CallbackContext ctx)
    {
        if (paused) return;

        if (mapOpen) {
            if (ctx.started) {
                manager.playerMap.MapMark();
                hasJumped = true;
            }
            return;
        }

        if (interacting) {
            if (ctx.started) {
                interact.JumpInput();
                hasJumped = true;
            }
        } else if (!hasJumped) {
            risingJump = true;
            hasJumped = true;
            airtime = jumpStartEval;
        }
    }

    //Run input
    public void Sprint(InputAction.CallbackContext ctx)
    {
        if (interacting) return;
        isSneaking = false;
        if (ctx.started) isSprinting = true;
        if (ctx.canceled) isSprinting = false;
    }
    
    //Sneak input - Sync up player squash
    public void Sneak(InputAction.CallbackContext ctx)
    {
        if (interacting) {
            if (ctx.started) FreePlayer();
            return;
        }
        isSprinting = false;
        if (ctx.started) isSneaking = true;
        if (ctx.canceled) isSneaking = false;
        ServerCrouch(isSneaking);
    }

    //Tell server that player is crouching
    [ServerRpc]
    public void ServerCrouch(bool crouching)
    {
        ClientCrouch(crouching);
    }

    //Update player model to squish when crouching
    [ObserversRpc]
    public void ClientCrouch(bool crouching)
    {
        if (crouching) {
            playerModel.localScale = new Vector3(0.9f, 0.9f, 0.5f);
            playerModel.localPosition = Vector3.down * 0.4f;
        } else {
            playerModel.localScale = Vector3.one * 0.9f;
            playerModel.localPosition = Vector3.zero;
        }
    }

    //Grab input
    public void Grab(InputAction.CallbackContext ctx)
    {
        if (paused) return;

        //Map interaction
        if (mapOpen) {
            mapColor = playerColor;
            //testMCol.color = mapColor;
            if (ctx.started) mapDrawing = true;
            if (ctx.canceled) DoneDoodling();
            return;
        }

        if (ctx.started) {
            if (interactWith != null) {
                //Check if player can actually hold an item
                bool grab = false;
                if (holdingFurniture) return;
                if (inventory[heldItemIndex] != null) {
                    for (byte i = 0; i < inventory.Length; i++) {
                        if (inventory[(heldItemIndex + i + inventory.Length) % inventory.Length] != null) continue;
                        grab = UpdateItemHeld((byte)((heldItemIndex + i + inventory.Length) % inventory.Length));
                        break;
                    }
                } else grab = true;

                //Grab item
                if (grab) {
                    if (interactWith.TryGetComponent<Prop>(out Prop script)) {
                        if (script.Grab(holdPosition)) {
                            inventory[heldItemIndex] = script;
                            if (script.TryGetComponent<Furniture>(out _)) holdingFurniture = true;
                        }
                    }
                }
            }
        }
    }

    //Drop input
    public void Drop(InputAction.CallbackContext ctx)
    {
        if (paused) return;

        //Map erase
        if (mapOpen) {
            mapColor = Color.clear;
            if (ctx.started) mapDrawing = true;
            if (ctx.canceled) DoneDoodling();
            return;
        }

        //If holding item, start building throw charge to be applied on release of button
        if (ctx.started && inventory[heldItemIndex] != null) dropping = true;
        if (ctx.canceled && dropping && inventory[heldItemIndex] != null) {
            if (holdingFurniture && !validFurniture) {
                CancelDrop();
                return;
            }
            inventory[heldItemIndex].SnowData(snowDepth - playerColliderRadius);
            if (throwTimer > throwThreshold) {
                inventory[heldItemIndex].Throw(transform.position + transform.forward, playerStrength * throwTimer * head.forward);
                projectilePath.enabled = false;
            }
            else inventory[heldItemIndex].Drop(transform.position + transform.forward);
            inventory[heldItemIndex] = null;
            holdingFurniture = false;
            CancelDrop();
        }
    }

    //Scroll inventory
    public void Scroll(InputAction.CallbackContext ctx)
    {
        if (holdingFurniture) return;
        sbyte scroll = (sbyte)(Mathf.Clamp(ctx.ReadValue<Vector2>().y, -1, 1));
        UpdateItemHeld((byte)((scroll + inventory.Length + heldItemIndex) % inventory.Length));
    }

    //Hotkey
    public void Hotkey(InputAction.CallbackContext ctx)
    {
        if (holdingFurniture) return;
        Vector3 input = ctx.ReadValue<Vector3>();
        for (byte i = 0; i < 5; i++) {
            //check signs of x y z silly
            if (Mathf.Sign(0.5f - i % 2) * input[i / 2] > 0) {
                UpdateItemHeld(i);
                return;
            }
        }
    }

    public void Spawner(InputAction.CallbackContext ctx)
    {
        if (ctx.started) SpawnServer();
    }

    [ServerRpc]
    public void SpawnServer()
    {
        NetworkObject obj = Instantiate(testObject, transform.position, transform.rotation);
        Spawn(obj);
    }
    #endregion
}

[System.Serializable]
public struct UISetting
{
    public Slider slider;
    public TextMeshProUGUI text;
    public int value;
}