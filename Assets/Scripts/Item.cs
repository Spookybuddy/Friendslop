using FishNet.Object;
using UnityEngine;

public class Item : Prop
{
    [Tooltip("Scriptable object")]
    public ItemObject item;
    [Tooltip("Rigidbody provided for physics. If not provided item will default to the gravity curve")]
    public Rigidbody rig;
    [Tooltip("Radius of spherecast when detecting ground collision")]
    public float sphereCastRadius = 0.2f;
    [Tooltip("Distance above ground to stop at when landing")]
    public float groundOffset = 0.2f;
    private bool isFalling;
    private float airtime;
    private const float GRAV = 10;
    private float snowDepth = 0;
    private const float SnowCarve = 50;
    public bool isThrown = false;

    // Start is called before the first frame update
    public override void Start()
    {
        itemStorage = GameObject.FindGameObjectWithTag("Finish").transform;
        worldScale = transform.localScale;
        PhysicsStart();
    }

    private void Update()
    {
        if (isHeld) return;

        if (transform.position.y < -500) Despawn();

        //Gravity curve
        if (isFalling) {
            if (Physics.SphereCast(transform.position, sphereCastRadius, Vector3.down, out RaycastHit hit, 0.1f + groundOffset * Time.deltaTime, 129)) {
                isFalling = false;
                airtime = 0;
                transform.position = hit.point + groundOffset * Vector3.up;
            } else {
                transform.position += item.gravityCurve.Evaluate(airtime) * GRAV * Time.deltaTime * Vector3.down;
                airtime += Time.deltaTime;
            }
        }

        //Stop moving
        if (rig == null) return;
        if (rig.IsSleeping()) {
            isThrown = false;
            return;
        }

        //Snow
        if (snowDepth > 0 && rig != null) {
            if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit snow, snowDepth, 512)) {
                if (snow.collider.gameObject.TryGetComponent<SnowySurface>(out SnowySurface script)) {
                    float reduce = script.Carve(snow.triangleIndex * 3, rig.velocity.magnitude * SnowCarve * Time.deltaTime * snow.barycentricCoordinate);
                    //rig.velocity = Vector3.Lerp(rig.velocity, Vector3.zero, Time.deltaTime * reduce);
                    reduce = Time.deltaTime * reduce * SnowCarve / 10;
                    rig.AddForce(-rig.velocity * reduce, ForceMode.Impulse);
                }
            }
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (rig.velocity.magnitude < 0.1f) return;
        if (!isThrown) return;
        if (collision.gameObject.CompareTag("Player")) {
            if (collision.gameObject.TryGetComponent<PlayerController>(out PlayerController player)) {
                player.KnockPlayer((player.transform.position - transform.position).normalized * Mathf.Clamp(item.weight, 0.001f, 5));
                Debug.Log("Bumped player");
            }
        }
    }

    private void PhysicsStart()
    {
        if (Physics.SphereCast(transform.position, sphereCastRadius, Vector3.down, out RaycastHit hit, groundOffset)) Gravity(false);
        else Gravity(true);
    }

    //Use item's preferred gravity style
    public void Gravity(bool on)
    {
        if (rig == null) isFalling = on;
        else if (on) rig.WakeUp();
        else rig.Sleep();
    }

    //Pass the snow data from player that grabbed it
    public override void SnowData(float depth)
    {
        snowDepth = depth;
    }

    //Hit item at specified point
    public void ApplyForce(Vector3 point, Vector3 force)
    {
        if (rig == null) return;
        rig.AddForceAtPosition(force, point, ForceMode.Impulse);
    }

    //Force at non specific point
    public void ApplyForce(Vector3 force)
    {
        if (rig == null) return;
        rig.AddForce(force, ForceMode.Impulse);
    }

    //Player grabs item
    public override bool Grab(Transform player)
    {
        bool ret = base.Grab(player);
        if (!ret) return false;

        isThrown = false;
        transform.position = player.transform.position;
        PickupServer(player.position);
        return true;
    }

    //Player drops item
    public override void Drop(Vector3 pos)
    {
        PlaceServer(pos);
    }

    //Player throws item with rig
    public override void Throw(Vector3 pos, Vector3 dir)
    {
        ThrowServer(pos, dir);
    }

    [ObserversRpc]
    public override void PickupClient(Vector3 pos)
    {
        transform.position = pos;
        float dis = Mathf.Infinity;
        Transform p = null;
        GameObject[] holders = GameObject.FindGameObjectsWithTag("Holder");
        foreach (GameObject g in holders) {
            if (Vector3.Distance(pos, g.transform.position) < dis) {
                dis = Vector3.Distance(pos, g.transform.position);
                p = g.transform;
            }
        }
        transform.SetParent(p);
        transform.localPosition = item.holdOffset;
        transform.localEulerAngles = item.holdRotation;
        transform.localScale = item.holdScale;
        if (rig != null) rig.isKinematic = true;
    }

    [ObserversRpc]
    public override void PlaceClient(Vector3 pos)
    {
        isThrown = false;
        base.Drop(pos);
        if (rig != null) rig.isKinematic = false;
        PhysicsStart();
    }

    [ObserversRpc]
    public override void ThrowClient(Vector3 pos, Vector3 dir)
    {
        //Rigless behavior just gets dropped
        if (rig == null) {
            base.Drop( pos);
            return;
        }
        isThrown = true;
        base.Throw(pos, dir);
        rig.isKinematic = false;
        ApplyForce(dir);
        Gravity(true);
    }
}