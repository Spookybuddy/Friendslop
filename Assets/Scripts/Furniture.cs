using FishNet.Object;
using UnityEngine;

public class Furniture : Prop
{
    [Header("Furniture")]
    public Decor furniture;
    public GameObject placementOutline;
    public GameObject navModifier;
    public Vector3 point;
    public bool visible;

    public override bool Grab(Transform player)
    {
        bool ret = base.Grab(player);
        if (!ret) return false;
        point = transform.position - Vector3.up * furniture.offset;
        Outline(itemStorage);
        Outline(true);
        transform.localPosition = furniture.holdOffset;
        transform.localEulerAngles = furniture.holdRotation;
        transform.localScale = furniture.holdScale;
        PickupServer(player.position);
        //navModifier.SetActive(false);
        return true;
    }

    public override void Drop(Vector3 pos)
    {
        Outline(false);
        Outline(transform);
        navModifier.SetActive(true);
        PlaceServer(point);
        //base.Drop(point);
    }

    public override void Throw(Vector3 pos, Vector3 direction)
    {
        Drop(pos);
    }

    public bool MoveOutline(RaycastHit pos)
    {
        point = pos.point + furniture.offset * Vector3.up;
        placementOutline.transform.position = point;
        return (pos.normal.y >= furniture.minYNormal) && (!pos.transform.Equals(transform));
    }

    private void Outline(Transform parent)
    {
        placementOutline.transform.SetParent(parent, true);
        placementOutline.transform.localPosition = Vector3.zero;
    }

    public void Outline(bool on)
    {
        visible = on;
        placementOutline.SetActive(on);
    }

    [ObserversRpc]
    public override void PickupClient(Vector3 pos)
    {
        navModifier.SetActive(false);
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
        transform.localPosition = furniture.holdOffset;
        transform.localEulerAngles = furniture.holdRotation;
        transform.localScale = furniture.holdScale;
    }

    [ObserversRpc]
    public override void PlaceClient(Vector3 pos)
    {
        navModifier.SetActive(true);
        base.Drop(pos);
    }
}