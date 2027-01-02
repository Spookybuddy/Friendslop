using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class MapMarker : MonoBehaviour
{
    [Header("World")]
    [Tooltip("Map camera.")]
    public Camera mapCam;
    [Tooltip("Map marker world object.")]
    public GameObject mapMarker;

    [Header("UI")]
    [Tooltip("The area of the map.")]
    public RawImage map;
    [Tooltip("The overlay of your drawings.")]
    public Texture2D doodles;
    [Tooltip("Map marker UI object.")]
    public Transform markerUI;
    [Tooltip("Map marker UI colored element.")]
    public Image markerColor;
    private readonly Vector3[] corners = new Vector3[4];
    private Rect area;
    [HideInInspector]
    public Vector3 prevMousePos = Vector3.forward;
    private readonly sbyte[] brushX = new sbyte[21] { 0, -1, 0, 1,  0,  -1, 0, 1, -2, -1, 1, 2, -2, 2, -2, -1,  1,  2, -1,  0,  1 };
    private readonly sbyte[] brushY = new sbyte[21] { 1,  0, 0, 0, -1,   2, 2, 2,  1,  1, 1, 1,  0, 0, -1, -1, -1, -1, -2, -2, -2 };
    private List<Vector3> mousePoints = new List<Vector3>();

    //Reset map ui
    public void UpdateMap()
    {
        map.rectTransform.GetWorldCorners(corners);
        area = new Rect(corners[0], corners[2] - corners[0]);

        for (int w = 0; w < doodles.width; w++) {
            for (int h = 0; h < doodles.height; h++) {
                doodles.SetPixel(w, h, Color.clear);
            }
        }
        doodles.Apply();
    }

    //Draw line with color, filling in gaps between previous position to prevent skipping
    public bool MapDoodle(Color marker)
    {
        if (!area.Contains(Input.mousePosition)) return false;
        MapDoodle(prevMousePos, Input.mousePosition, marker);
        prevMousePos = Input.mousePosition;
        return true;
    }

    //Coordinates scaled up to the users screen size
    public void MapDoodle(Vector3 scaleP, Vector2 scaleE, Color marker)
    {
        scaleP = new Vector3(scaleP.x * Screen.width, scaleP.y * Screen.height, scaleP.z);
        Vector3 e = new Vector3(scaleE.x * Screen.width, scaleE.y * Screen.height, 0);
        MapDoodle(scaleP, e, marker);
    }

    //Draw lines around the points
    public void MapDoodle(Vector3 prev, Vector3 end, Color marker)
    {
        mousePoints.Clear();
        mousePoints.Add(end);

        //Record lerped points between prev and current pos to fill gaps
        if (prev != Vector3.forward) {
            float dis = Mathf.RoundToInt(Vector3.Distance(prev, end));
            for (int d = 0; d < dis; d++) {
                mousePoints.Add(new Vector3(Mathf.Lerp(prev.x, end.x, d / dis), Mathf.Lerp(prev.y, end.y, d / dis), 0));
            }
        }

        //Brush size around each point
        for (int I = 0; I < mousePoints.Count; I++) {
            Vector3 point = mousePoints[I] - corners[0];
            point.x = point.x / area.width * doodles.width;
            point.y = point.y / area.height * doodles.height;
            byte a = 4;
            if (marker == Color.clear) a = 12;
            for (_ = 0; a > 0; a--) doodles.SetPixel(Mathf.Clamp((int)point.x + brushX[a], 0, doodles.width), Mathf.Clamp((int)point.y + brushY[a], 0, doodles.height), marker);
        }

        doodles.Apply();
    }

    //Move a marker on ui and in world
    public void MapMark(Color c)
    {
        if (!area.Contains(Input.mousePosition)) return;
        Vector3 point = Input.mousePosition - corners[0];
        point.x /= area.width;
        point.y /= area.height;
        mapMarker.SetActive(true);
        mapMarker.transform.position = mapCam.ViewportPointToRay(point).origin;

        markerColor.color = c;
        markerUI.gameObject.SetActive(true);
        point = Input.mousePosition - corners[0];
        point.x += Screen.width / 2 - area.width / 2;
        point.y += Screen.height / 2 - area.height / 2;
        point.z = 1;
        markerUI.position = point;
    }

    //Clear previous position
    public void StopDoodle()
    {
        prevMousePos = Vector3.forward;
    }
}