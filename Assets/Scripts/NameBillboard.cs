using UnityEngine;

public class NameBillboard : MonoBehaviour
{
    //Rotate to face camera
    void LateUpdate()
    {
        if (Camera.main == null) return;
        transform.LookAt(new Vector3(Camera.main.transform.position.x, transform.position.y, Camera.main.transform.position.z));
    }
}