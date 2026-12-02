using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Holds the spot the blackbox sends the robot to after the last puzzle.
/// </summary>
public class LandmineTarget : MonoBehaviour
{
    [SerializeField] SandSiteSpawner spawner;
    [Tooltip("The bottom-left HUD. Its lat/lon conversion is reused so the transmission matches the HUD exactly.")]
    [SerializeField] CoordinateDisplay coordinateDisplay;

    [Header("Placing")]
    [Tooltip("The landmine sprite object in the scene. Leave it turned off; it's moved here and turned on when Place is clicked.")]
    [SerializeField] GameObject landmine;
    [Tooltip("How close (world units, flat distance) the robot has to be for Place to show. 1 unit is about 0.00045° on the HUD. Keep it at or below the spawner's Site Radius so it never overlaps a sand circle.")]
    [SerializeField] float placeRadius = 3f;
    [Tooltip("Raise the landmine above the sand if its pivot is in the middle of the sprite.")]
    [SerializeField] float landmineHeightOffset = 0f;
    [Tooltip("Seconds between placing the landmine and loading the end scene.")]
    [SerializeField] float sceneLoadDelay = 3f;
    [Tooltip("Must match the scene's name exactly and be added to the Build Settings scene list.")]
    [SerializeField] string endSceneName = "EndScene";
    [Tooltip("Optional sound when the landmine is placed.")]
    [SerializeField] AudioClip placeClip;
    [SerializeField, Range(0f, 1f)] float placeVolume = 1f;

    public bool HasTarget { get; private set; }

    /// <summary>True once Place has been clicked (the button won't show again).</summary>
    public bool Placed { get; private set; }

    /// <summary>World position on the sand surface.</summary>
    public Vector3 Position { get; private set; }

    /// <summary>Lat/lon text in the same format the HUD shows (without HUD-only spacing tags).</summary>
    public string CoordinateText =>
        HasTarget && coordinateDisplay != null ? coordinateDisplay.FormatLatLon(Position, false) : "";

    AudioSource audioSource;

    void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;   // 2D, like the other UI sounds
    }

    /// <summary>Picks a new random target. Returns false if no valid spot was found.</summary>
    public bool Pick()
    {
        if (spawner == null || !spawner.TryPickFreeSpot(out Vector3 p))
        {
            Debug.LogError("[LandmineTarget] Couldn't find a spot. Check the spawner reference and its sonar settings.");
            return false;
        }

        Position = p;
        HasTarget = true;
        return true;
    }

    /// <summary>Is this world point close enough to the target to place the landmine?</summary>
    public bool CanPlaceAt(Vector3 worldPos)
    {
        if (!HasTarget || Placed) return false;
        float dx = worldPos.x - Position.x, dz = worldPos.z - Position.z;
        return dx * dx + dz * dz <= placeRadius * placeRadius;
    }

    /// <summary>Drops the landmine at the target, waits, then loads the end scene. Only works once.</summary>
    public void Place()
    {
        if (!HasTarget || Placed) return;
        Placed = true;
        StartCoroutine(PlaceRoutine());
    }

    IEnumerator PlaceRoutine()
    {
        if (landmine != null)
        {
            landmine.transform.position = Position + Vector3.up * landmineHeightOffset;
            landmine.SetActive(true);
        }
        else Debug.LogWarning("[LandmineTarget] No landmine object assigned.");

        if (placeClip != null) audioSource.PlayOneShot(placeClip, placeVolume);

        yield return new WaitForSeconds(sceneLoadDelay);
        SceneManager.LoadScene(endSceneName);
    }

    void OnDrawGizmos()
    {
        if (!HasTarget) return;
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(Position, 1f);

        // Place zone
        Vector3 prev = Position + new Vector3(placeRadius, 0f, 0f);
        for (int i = 1; i <= 48; i++)
        {
            float a = i * Mathf.PI * 2f / 48;
            Vector3 next = Position + new Vector3(Mathf.Cos(a) * placeRadius, 0f, Mathf.Sin(a) * placeRadius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}