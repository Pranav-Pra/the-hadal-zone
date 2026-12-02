using System;
using TMPro;
using UnityEngine;

public class CoordinateDisplay : MonoBehaviour
{
    [SerializeField] PuzzleCompletion puzzleCompletion;
    [SerializeField] bool alwaysShowGPS = false;   // tick this in the intro scene

    public Transform target;
    public double baseLat = 11.3733;
    public double baseLon = 142.5917;
    public float baseDepth = 10935f;
    public double coordScale = 50.0;
    public float? DepthOverride { get; set; }
    TMP_Text label;

    void Start() => label = GetComponent<TMP_Text>();

    bool GpsUnlocked =>
        alwaysShowGPS || (puzzleCompletion != null && puzzleCompletion.gps);

    // NEW: world position -> lat/lon. Shared by the HUD and LandmineTarget so they always agree.
    public void WorldToLatLon(Vector3 p, out double lat, out double lon)
    {
        lat = baseLat + p.z * coordScale / 111320.0;
        lon = baseLon + p.x * coordScale / (111320.0 * Math.Cos(baseLat * Math.PI / 180));
    }

    // NEW: "11.37512°N  142.59301°E". monospace adds the HUD's <mspace> tags.
    public string FormatLatLon(Vector3 p, bool monospace)
    {
        WorldToLatLon(p, out double lat, out double lon);
        string a = $"{Math.Abs(lat):0.00000}";
        string b = $"{Math.Abs(lon):0.00000}";
        if (monospace)
        {
            a = $"<mspace=0.6em>{a}</mspace>";
            b = $"<mspace=0.6em>{b}</mspace>";
        }
        return $"{a}°{(lat >= 0 ? "N" : "S")}  {b}°{(lon >= 0 ? "E" : "W")}";
    }

    void Update()
    {
        Vector3 p = target.position;
        float depth = DepthOverride ?? (baseDepth - p.y * (float)coordScale);

        Transform cam = Camera.main.transform;
        float heading = cam.eulerAngles.y;
        float pitch = -Mathf.DeltaAngle(0f, cam.eulerAngles.x);

        string coords = GpsUnlocked ? FormatLatLon(p, true) : "???° ?  ???° ?";   // CHANGED: uses FormatLatLon

        label.text =
            coords + "\n" +
            $"DEPTH  <mspace=0.6em>{depth:N1}</mspace> m\n" +
            $"HDG  <mspace=0.6em>{heading:000}</mspace>°   PITCH  <mspace=0.6em>{pitch:+00;-00}</mspace>°";
    }
}