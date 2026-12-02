using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Base-camera jump scare, played every time the player strikes out on a drain QTE:
/// </summary>
public class BaseJumpScare : MonoBehaviour
{
    [Header("Hook up")]
    [SerializeField] QTEController qte;
    [Tooltip("The base (robot) camera. If another script moves it every frame, put it under an empty parent and shake the camera (the child).")]
    [SerializeField] Transform cameraToShake;
    [Tooltip("The light(s) that cut out, e.g. the base cam's spotlight. Only lights that were on get turned back on.")]
    [SerializeField] Light[] lights;
    [Tooltip("One entry per creature: its Drain Pattern, and the image that plays when the player fails that creature.")]
    [SerializeField] CreatureScare[] scares;

    [System.Serializable]
    public struct CreatureScare
    {
        [Tooltip("The creature's Drain Pattern asset (Eel, Jelly, Fish, Squid).")]
        public DrainPattern pattern;
        [Tooltip("The scare image for that creature.")]
        public Image image;
    }

    [Header("1. Light cuts out")]
    [Tooltip("Seconds after the strike-out before the light cuts, so the fail sound and bar get a moment first.")]
    [SerializeField, Min(0f)] float cutDelay = 0.3f;
    [Tooltip("Optional click / power-down sound when the light cuts out.")]
    [SerializeField] AudioClip cameraOffClip;
    [SerializeField, Range(0f, 1f)] float cameraOffVolume = 1f;
    [Tooltip("Random time (min, max seconds) the light stays off.")]
    [SerializeField] Vector2 darkWait = new Vector2(1f, 5f);

    [Header("2. What happens next")]
    [Tooltip("Chance a strike-out ends in a jump scare (0.5 = 50%).")]
    [SerializeField, Range(0f, 1f)] float scareChance = 0.5f;
    [Tooltip("When there is a scare, the chance it hits while the light is still off. Otherwise it hits after the light comes back.")]
    [SerializeField, Range(0f, 1f)] float scareInDarkChance = 0.5f;
    [Tooltip("Seconds after the light comes back on before the late scare hits.")]
    [SerializeField, Min(0f)] float lateScareDelay = 1f;

    [Header("3. Light comes back on")]
    [Tooltip("Optional sound when the light comes back on.")]
    [SerializeField] AudioClip cameraOnClip;
    [SerializeField, Range(0f, 1f)] float cameraOnVolume = 1f;

    [Header("Isopod hits the camera")]
    [SerializeField] AudioClip jumpScareClip;
    [SerializeField, Range(0f, 1f)] float jumpScareVolume = 1f;
    [Tooltip("Loops for as long as the isopod is on the lens.")]
    [SerializeField] AudioClip shakeClip;
    [SerializeField, Range(0f, 1f)] float shakeVolume = 0.8f;
    [Tooltip("How long the isopod stays on the lens.")]
    [SerializeField] float scareDuration = 1.8f;
    [Tooltip("Seconds for the image to slam in from big to normal size.")]
    [SerializeField] float popInTime = 0.08f;
    [SerializeField] float popStartScale = 1.5f;
    [Tooltip("Seconds for the isopod to fade away.")]
    [SerializeField] float fadeOutTime = 0.3f;

    [Header("Camera shake")]
    [Tooltip("How far the camera moves while shaking, in world units.")]
    [SerializeField] float shakeStrength = 0.25f;
    [SerializeField] float shakeFrequency = 25f;
    [Tooltip("Parent of all the HUD under the Canvas")]
    [SerializeField] RectTransform uiToShake;
    [Tooltip("How far the HUD moves while shaking, in pixels.")]
    [SerializeField] float uiShakePixels = 25f;
    [Tooltip("How far the HUD tilts while shaking, in degrees.")]
    [SerializeField] float uiShakeAngle = 2f;

    [Header("Wriggle (the isopod image)")]
    [Tooltip("Random twitching, in pixels.")]
    [SerializeField] float jitterPixels = 30f;
    [SerializeField] float jitterSpeed = 18f;
    [Tooltip("How far it twists side to side, in degrees.")]
    [SerializeField] float wriggleAngle = 10f;
    [Tooltip("Twists per second.")]
    [SerializeField] float wriggleSpeed = 7f;
    [Tooltip("How much it squashes and stretches as it squirms (0.08 = 8%).")]
    [SerializeField] float squirmAmount = 0.08f;
    [Tooltip("Sudden lunges toward the lens, per second.")]
    [SerializeField] float lungesPerSecond = 2.5f;
    [Tooltip("How much bigger it gets on a lunge (0.12 = 12%).")]
    [SerializeField] float lungeScale = 0.12f;

    [Header("Events")]
    [Tooltip("When the strike-out sequence starts. e.g. disable the robot's controls and the switch to top-down view.")]
    public UnityEvent onSequenceStarted;
    [Tooltip("When everything is back to normal. e.g. re-enable them.")]
    public UnityEvent onSequenceFinished;

    enum Outcome { CameraOnly, ScareInDark, ScareAfter }

    AudioSource sfx;
    AudioSource shakeSource;
    bool playing;

    // Which lights were on before the cut, so only those come back
    bool[] lightWasOn;
    bool lightsOff;

    // What to put back if the sequence gets interrupted mid-shake
    bool shaking;
    Vector3 camHome;
    Vector2 uiHome;
    Image currentImg;
    Vector2 imgHome;

    public bool IsPlaying => playing;

    void Awake()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;

        shakeSource = gameObject.AddComponent<AudioSource>();
        shakeSource.playOnAwake = false;
        shakeSource.spatialBlend = 0f;
        shakeSource.loop = true;

        if (scares != null)
        {
            foreach (CreatureScare s in scares)
            {
                if (s.image == null) continue;
                s.image.raycastTarget = false;   // never blocks the Detect button
                s.image.gameObject.SetActive(false);
            }
        }
    }

    void OnEnable()
    {
        if (qte != null) qte.OnStrikeOut += HandleStrikeOut;
    }

    void OnDisable()
    {
        if (qte != null) qte.OnStrikeOut -= HandleStrikeOut;
        if (playing)
        {
            StopAllCoroutines();
            CleanUp();
        }
    }

    void HandleStrikeOut(ChargeSource source) => Trigger(source);

    /// <summary>Runs the whole thing with a random outcome, using the scare image for this creature.</summary>
    public void Trigger(ChargeSource source)
    {
        Image image = source != null ? ImageFor(source.Pattern) : null;
        if (image == null && source != null)
            Debug.LogWarning($"BaseJumpScare: no scare image set up for {source.name}'s Drain Pattern, so it can only black out", source);

        StartSequence(RollOutcome(image != null), image, source);
    }

    // Finds the scare image whose Drain Pattern matches the creature's
    Image ImageFor(DrainPattern pattern)
    {
        if (scares == null || pattern == null) return null;
        foreach (CreatureScare s in scares)
            if (s.pattern == pattern) return s.image;
        return null;
    }

    Outcome RollOutcome(bool hasImage)
    {
        if (!hasImage || Random.value >= scareChance) return Outcome.CameraOnly;
        return Random.value < scareInDarkChance ? Outcome.ScareInDark : Outcome.ScareAfter;
    }

    void StartSequence(Outcome outcome, Image image, ChargeSource source = null)
    {
        if (!playing && isActiveAndEnabled) StartCoroutine(PlaySequence(outcome, image, source));
    }

    // Right-click the component in Play mode to test. There's no clicked creature here,
    // so the tests use a random entry from Scares.
    Image RandomTestImage()
    {
        if (scares == null || scares.Length == 0) return null;
        return scares[Random.Range(0, scares.Length)].image;
    }

    [ContextMenu("Test Strike-Out (random)")]
    void TestRandom()
    {
        if (!Application.isPlaying) return;
        Image image = RandomTestImage();
        StartSequence(RollOutcome(image != null), image);
    }

    [ContextMenu("Test: Camera Only")]
    void TestCameraOnly() { if (Application.isPlaying) StartSequence(Outcome.CameraOnly, null); }

    [ContextMenu("Test: Scare In The Dark")]
    void TestScareInDark() { if (Application.isPlaying) StartSequence(Outcome.ScareInDark, RandomTestImage()); }

    [ContextMenu("Test: Scare After Camera Returns")]
    void TestScareAfter() { if (Application.isPlaying) StartSequence(Outcome.ScareAfter, RandomTestImage()); }

    IEnumerator PlaySequence(Outcome outcome, Image image, ChargeSource source)
    {
        playing = true;
        onSequenceStarted?.Invoke();

        if (cutDelay > 0f) yield return new WaitForSeconds(cutDelay);

        // 1. Light cuts out
        SetLightsOn(false);
        PlaySfx(cameraOffClip, cameraOffVolume);

        // 2. Random time in the dark, so the player can't time it
        yield return new WaitForSeconds(Random.Range(darkWait.x, darkWait.y));

        // 3a. Isopod hits while it's still dark
        if (outcome == Outcome.ScareInDark) yield return Scare(image, source);

        // Light comes back on
        SetLightsOn(true);
        PlaySfx(cameraOnClip, cameraOnVolume);

        // 3b. Isopod hits a moment after the light is back
        if (outcome == Outcome.ScareAfter)
        {
            yield return new WaitForSeconds(lateScareDelay);
            yield return Scare(image, source);
        }

        playing = false;
        onSequenceFinished?.Invoke();
    }

    // The creature slams onto the lens, wriggles, then fades away
    IEnumerator Scare(Image image, ChargeSource source)
    {
        if (image == null) yield break;

        // The creature leaves the world the moment it hits the lens
        DestroyCreature(source);

        PlaySfx(jumpScareClip, jumpScareVolume);
        if (shakeClip != null)
        {
            shakeSource.clip = shakeClip;
            shakeSource.volume = shakeVolume;
            shakeSource.Play();
        }

        SetAlpha(image, 1f);
        image.gameObject.SetActive(true);
        yield return ShakeAndWriggle(image, scareDuration, true);
        shakeSource.Stop();

        yield return ShakeAndWriggle(image, fadeOutTime, false);
        image.gameObject.SetActive(false);
        currentImg = null;
    }

    void SetLightsOn(bool on)
    {
        if (lights == null) return;

        if (!on)
        {
            if (lightsOff) return;
            lightWasOn = new bool[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lightWasOn[i] = lights[i].enabled;
                lights[i].enabled = false;
            }
            lightsOff = true;
        }
        else if (lightsOff)
        {
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null && lightWasOn[i]) lights[i].enabled = true;
            lightsOff = false;
        }
    }

    // Makes the isopod image squirm. While onLens is true the camera shakes too;
    // when it's false the image fades out instead and the camera stays still.
    IEnumerator ShakeAndWriggle(Image image, float duration, bool onLens)
    {
        RectTransform img = image.rectTransform;
        camHome = cameraToShake != null ? cameraToShake.localPosition : Vector3.zero;
        uiHome = uiToShake != null ? uiToShake.anchoredPosition : Vector2.zero;
        currentImg = image;
        imgHome = img.anchoredPosition;
        shaking = true;

        float seed = Random.value * 100f;
        float lunge = 0f;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float p = t / duration;

            // Camera + HUD shake together (same noise), strong at first, easing off a little
            if (onLens)
            {
                float k = Mathf.Lerp(1f, 0.4f, p);
                float cx = Mathf.PerlinNoise(seed, t * shakeFrequency) * 2f - 1f;
                float cy = Mathf.PerlinNoise(seed + 37f, t * shakeFrequency) * 2f - 1f;

                if (cameraToShake != null)
                    cameraToShake.localPosition = camHome + new Vector3(cx, cy, 0f) * shakeStrength * k;

                if (uiToShake != null)
                {
                    uiToShake.anchoredPosition = uiHome + new Vector2(cx, cy) * uiShakePixels * k;
                    uiToShake.localRotation = Quaternion.Euler(0f, 0f, cx * uiShakeAngle * k);
                }
            }

            // Twitchy crawling around the lens
            float jx = Mathf.PerlinNoise(seed + 11f, t * jitterSpeed) * 2f - 1f;
            float jy = Mathf.PerlinNoise(seed + 53f, t * jitterSpeed) * 2f - 1f;
            img.anchoredPosition = imgHome + new Vector2(jx, jy) * jitterPixels;

            // Twisting side to side, with some noise so it isn't a clean metronome
            float twist = Mathf.Sin(t * wriggleSpeed * Mathf.PI * 2f)
                        + (Mathf.PerlinNoise(seed + 71f, t * wriggleSpeed) * 2f - 1f) * 0.5f;
            img.localRotation = Quaternion.Euler(0f, 0f, twist * wriggleAngle);

            // Random lunges toward the lens that snap in and ease back
            if (onLens && Random.value < lungesPerSecond * Time.deltaTime) lunge = 1f;
            lunge = Mathf.MoveTowards(lunge, 0f, Time.deltaTime * 6f);

            // Squash and stretch as it squirms, on top of the slam-in and lunges
            float squirm = Mathf.Sin(t * wriggleSpeed * 1.3f * Mathf.PI * 2f) * squirmAmount;
            float pop = onLens && t < popInTime ? Mathf.Lerp(popStartScale, 1f, t / popInTime) : 1f;
            float size = pop * (1f + lunge * lungeScale);
            img.localScale = new Vector3(size * (1f + squirm), size * (1f - squirm), 1f);

            if (!onLens) SetAlpha(image, 1f - p);

            yield return null;
        }

        ResetShake();
    }

    void ResetShake()
    {
        if (!shaking) return;
        shaking = false;

        if (cameraToShake != null) cameraToShake.localPosition = camHome;
        if (uiToShake != null)
        {
            uiToShake.anchoredPosition = uiHome;
            uiToShake.localRotation = Quaternion.identity;
        }
        if (currentImg != null)
        {
            RectTransform img = currentImg.rectTransform;
            img.anchoredPosition = imgHome;
            img.localRotation = Quaternion.identity;
            img.localScale = Vector3.one;
        }
    }

    // Removes the whole creature, not just the part ChargeSource sits on.
    // CreatureSpawner drops destroyed creatures from its alive list on its own, so a new one can spawn later.
    static void DestroyCreature(ChargeSource source)
    {
        if (source == null) return;   // already gone (despawned or swam off)
        Creature creature = source.GetComponentInParent<Creature>();
        Destroy(creature != null ? creature.gameObject : source.gameObject);
    }

    // Puts everything back if the object gets disabled mid-sequence
    void CleanUp()
    {
        ResetShake();
        if (shakeSource != null) shakeSource.Stop();
        if (currentImg != null) currentImg.gameObject.SetActive(false);
        currentImg = null;
        SetLightsOn(true);
        playing = false;
        onSequenceFinished?.Invoke();
    }

    void PlaySfx(AudioClip clip, float volume)
    {
        if (clip != null) sfx.PlayOneShot(clip, volume);
    }

    static void SetAlpha(Image img, float a)
    {
        Color c = img.color;
        c.a = a;
        img.color = c;
    }
}