using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Runs EndScene: types the shutdown messages, then shows the Detonate button and counts down
/// in the transmission box with a beep every second.
/// Clicking Detonate fires onDetonate; running out of time fires onShutdown.
/// Hook the entity / black screen / credits up to those events later.
/// Don't put a GameDirector in this scene, or its reboot messages will play too.
/// </summary>
public class EndDirector : MonoBehaviour
{
    [Header("Transmission box")]
    [SerializeField] TransmissionBox box;
    [Tooltip("Outermost object of the transmission box (panel, background, frame...). Leave empty to use the box itself.")]
    [SerializeField] GameObject boxRoot;
    [Tooltip("The text component inside the box that messages type into. The countdown writes straight to it so each number appears instantly. Leave empty to type each number instead.")]
    [SerializeField] TMP_Text countdownLabel;
    [Tooltip("Seconds after the scene loads before the first message.")]
    [SerializeField] float startDelay = 1.5f;
    [SerializeField] float boxFadeTime = 0.3f;

    [Header("Messages (typed in order before the countdown)")]
    [TextArea]
    [SerializeField] string[] lines =
    {
        "CORE CHARGE DEPLETED... PERMANENT SHUTDOWN IMMINENT.",
        "PAYLOAD ARMED. PRESS DETONATE NOW.",
        "WARNING: UPLINK HIJACKED...",
    };

    [Header("Countdown")]
    [SerializeField] int countdownSeconds = 10;
    [Tooltip("{0} is replaced by the seconds left.")]
    [SerializeField] string countdownFormat = "SHUTDOWN IN {0}";
    [Tooltip("Plays once every second of the countdown.")]
    [SerializeField] AudioClip beepClip;
    [SerializeField, Range(0f, 1f)] float beepVolume = 1f;
    [Tooltip("Optional sound when the timer hits 0 (a flatline, power-down...).")]
    [SerializeField] AudioClip shutdownClip;
    [SerializeField, Range(0f, 1f)] float shutdownVolume = 1f;
    [Tooltip("Box glitch at the end of the countdown, ramping up from 0 as time runs out. 0 = off.")]
    [SerializeField] float maxGlitch = 0f;

    [Header("Flashlight")]
    [Tooltip("The spotlight attached to the camera. Dims as the countdown runs.")]
    [SerializeField] Light flashlight;
    [Tooltip("Fraction of the starting brightness lost each second. 0.1 = 10% per second (dark at 0 with a 10 s timer).")]
    [SerializeField, Range(0f, 1f)] float dimPerSecond = 0.1f;
    [Tooltip("Off: drops in steps on each beep. On: fades smoothly between beeps.")]
    [SerializeField] bool smoothDim = false;

    [Header("Detonate")]
    [Tooltip("The Detonate button in the middle of the screen. Hidden until the countdown starts.")]
    [SerializeField] Button detonateButton;

    [Header("Detonate ending")]
    [SerializeField] AudioClip explosionClip;
    [SerializeField, Range(0f, 1f)] float explosionVolume = 1f;
    [Tooltip("Full-screen black image (on top of everything). Hidden at start, shown right as the explosion plays.")]
    [SerializeField] GameObject blackout;
    [Tooltip("Seconds the screen stays black before the entity is revealed.")]
    [SerializeField] float blackoutDuration = 3f;
    [Tooltip("The entity object. Hidden at start, turned on when the blackout ends.")]
    [SerializeField] GameObject entity;
    [Tooltip("The flashlight turns off when Detonate is clicked. Tick this to turn it back on (at full brightness) when the entity is revealed.")]
    [SerializeField] bool lightOnReveal = false;
    [Tooltip("The camera to tilt. Leave empty to use the Main Camera.")]
    [SerializeField] Transform cameraTransform;
    [Tooltip("Camera X rotation when the scene starts.")]
    [SerializeField] float startPitch = 0f;
    [Tooltip("Camera X rotation once the blackout ends (negative looks up).")]
    [SerializeField] float revealPitch = -25f;
    [Tooltip("Seconds of staring at the entity before the transmission comes in.")]
    [SerializeField] float sealDelay = 2f;
    [SerializeField] string sealLine = "THE SEAL HAS BEEN LIFTED...";
    [Tooltip("Seconds the seal line stays before the credits start.")]
    [SerializeField] float sealHold = 4f;

    [Header("Credits (after shutdown)")]
    [Tooltip("Seconds of darkness after the timer hits 0 before the credits start.")]
    [SerializeField] float creditsDelay = 7f;
    [Tooltip("Fade the box out during the darkness, then back in for the credits.")]
    [SerializeField] bool hideBoxBeforeCredits = true;
    [Tooltip("Each entry is one screen of credits, typed in order. The last one stays on screen.")]
    [TextArea(3, 10)]
    [SerializeField] string[] creditsSections =
    {
        "THE HADAL ZONE:\n\nPRANAV PRASAD (PROGRAMMER)\nJACKSON WEISSER (PROGRAMMER)\nMAYLINE BENIHYA (ARTIST)\nKATE DUFOUR (ARTIST)",
        "SONAR MUSIC FROM: SOULJAHDESHIVA (OPENGAMEART.ORG).\n\nCREDITS MUSIC FROM: COMPOSER İLKER YALÇINER (ILKERYALCINER.COM) (OPENGAMEART.ORG).",
    };
    [Tooltip("Seconds each credits screen stays up before the next one (the last one stays).")]
    [SerializeField] float creditsHold = 5f;
    [Tooltip("Turns all credits text into capitals, whatever is typed above.")]
    [SerializeField] bool forceUppercase = true;
    [SerializeField] AudioClip creditsMusic;
    [SerializeField, Range(0f, 1f)] float creditsMusicVolume = 0.8f;
    [SerializeField] bool loopCreditsMusic = true;

    [Header("Outcomes (hook these up later)")]
    [Tooltip("Player clicked Detonate in time (entity appears).")]
    public UnityEvent onDetonate;
    [Tooltip("Countdown hit 0 without Detonate (black screen, credits).")]
    public UnityEvent onShutdown;
    [Tooltip("The last credits screen has finished typing.")]
    public UnityEvent onCreditsFinished;

    public bool Detonated { get; private set; }
    public bool ShutDown { get; private set; }

    CanvasGroup boxGroup;
    AudioSource audioSource;
    AudioSource musicSource;  // separate so beeps never cut the music
    Coroutine typingNumber;   // only used when countdownLabel is empty
    bool countdownRunning;
    float startIntensity;

    void Awake()
    {
        if (flashlight != null) startIntensity = flashlight.intensity;

        if (!boxRoot) boxRoot = box.gameObject;
        boxGroup = boxRoot.GetComponent<CanvasGroup>();
        if (!boxGroup) boxGroup = boxRoot.AddComponent<CanvasGroup>();
        boxGroup.alpha = 0f;   // invisible from the very first frame

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;   // 2D, like the other UI sounds

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.spatialBlend = 0f;

        if (detonateButton != null)
        {
            detonateButton.onClick.AddListener(OnDetonateClicked);
            detonateButton.gameObject.SetActive(false);
        }

        if (blackout != null) blackout.SetActive(false);
        if (entity != null) entity.SetActive(false);

        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        SetCameraPitch(startPitch);
    }

    // Changes only the X rotation; Y and Z stay as they are
    void SetCameraPitch(float pitch)
    {
        if (cameraTransform == null) return;
        Vector3 e = cameraTransform.localEulerAngles;
        cameraTransform.localEulerAngles = new Vector3(pitch, e.y, e.z);
    }

    IEnumerator Start()
    {
        box.glitch = 0f;
        if (box.actionButton != null) box.actionButton.gameObject.SetActive(false);   // no OKAY in this scene
        boxRoot.SetActive(false);

        yield return new WaitForSeconds(startDelay);
        yield return ShowBox();

        foreach (string line in lines)
            yield return box.Type(line, -1f);   // -1 = the box's normal hold time

        yield return Countdown();
    }

    IEnumerator Countdown()
    {
        countdownRunning = true;
        if (detonateButton != null) detonateButton.gameObject.SetActive(true);

        // Each tick is scheduled from the start time, so the timer doesn't drift
        float start = Time.time;
        for (int s = countdownSeconds; s > 0; s--)
        {
            ShowCount(s);
            PlayClip(beepClip, beepVolume);
            if (!smoothDim) SetDim(countdownSeconds - s);   // full brightness on the first beep, then one step per beep

            float nextTick = start + (countdownSeconds - s + 1);
            while (Time.time < nextTick)
            {
                if (Detonated) yield break;
                if (maxGlitch > 0f)
                    box.glitch = Mathf.Lerp(0f, maxGlitch, (Time.time - start) / countdownSeconds);
                if (smoothDim) SetDim(Time.time - start);
                yield return null;
            }
        }

        if (Detonated) yield break;

        // Out of time
        countdownRunning = false;
        ShutDown = true;
        if (detonateButton != null) detonateButton.gameObject.SetActive(false);
        ShowCount(0);
        SetDim(countdownSeconds);
        PlayClip(shutdownClip, shutdownVolume);
        onShutdown?.Invoke();

        yield return Credits();
    }

    // Darkness, then the credits typed in the box with music playing
    IEnumerator Credits()
    {
        float darkStart = Time.time;
        if (hideBoxBeforeCredits) yield return HideBox();
        while (Time.time < darkStart + creditsDelay) yield return null;   // 7 s total, including the fade

        if (hideBoxBeforeCredits) yield return ShowBox();
        else box.Clear();

        yield return PlayCredits();
    }

    // Shared by both endings. Expects the box to be showing already.
    IEnumerator PlayCredits()
    {
        box.glitch = 0f;   // readable credits
        if (creditsMusic != null)
        {
            musicSource.clip = creditsMusic;
            musicSource.volume = creditsMusicVolume;
            musicSource.loop = loopCreditsMusic;
            musicSource.Play();
        }

        if (box.staticSource) box.staticSource.Stop();   // just the music under the credits

        for (int i = 0; i < creditsSections.Length; i++)
        {
            string text = forceUppercase ? creditsSections[i].ToUpperInvariant() : creditsSections[i];
            yield return box.Type(text, 0f);
            if (i < creditsSections.Length - 1) yield return new WaitForSeconds(creditsHold);
        }

        onCreditsFinished?.Invoke();
    }

    void OnDetonateClicked()
    {
        if (!countdownRunning || Detonated) return;   // only counts during the countdown, and only once
        Detonated = true;
        countdownRunning = false;

        if (detonateButton != null) detonateButton.gameObject.SetActive(false);
        if (typingNumber != null) StopCoroutine(typingNumber);

        onDetonate?.Invoke();
        StartCoroutine(DetonateSequence());
    }

    // Explosion -> black screen -> entity -> "THE SEAL HAS BEEN LIFTED..." -> credits
    IEnumerator DetonateSequence()
    {
        PlayClip(explosionClip, explosionVolume);
        if (flashlight != null) flashlight.enabled = false;   // robot's light dies with the blast
        if (blackout != null) blackout.SetActive(true);
        HideBoxInstant();   // hard cut, nothing on screen but black

        yield return new WaitForSeconds(blackoutDuration);

        // Reveal: entity is just there when the black lifts
        if (flashlight != null && lightOnReveal)
        {
            flashlight.intensity = startIntensity;
            flashlight.enabled = true;
        }
        SetCameraPitch(revealPitch);   // tilt up while the screen is still black
        if (entity != null) entity.SetActive(true);
        if (blackout != null) blackout.SetActive(false);

        yield return new WaitForSeconds(sealDelay);

        yield return ShowBox();
        yield return box.Type(sealLine, 0f);
        yield return new WaitForSeconds(sealHold);

        yield return PlayCredits();
    }

    void ShowCount(int seconds)
    {
        string text = string.Format(countdownFormat, seconds);

        if (countdownLabel != null)
        {
            countdownLabel.text = text;
            return;
        }

        // Fallback: type the number. Stop the previous one first so two never type at once.
        if (typingNumber != null) StopCoroutine(typingNumber);
        box.Clear();
        typingNumber = StartCoroutine(box.Type(text, 0f));
    }

    // Brightness after this many seconds: loses dimPerSecond of the starting brightness each second, never below 0
    void SetDim(float secondsElapsed)
    {
        if (flashlight == null) return;
        flashlight.intensity = startIntensity * Mathf.Max(0f, 1f - dimPerSecond * secondsElapsed);
    }

    void PlayClip(AudioClip clip, float volume)
    {
        if (clip != null) audioSource.PlayOneShot(clip, volume);
    }

    IEnumerator ShowBox()
    {
        boxGroup.alpha = 0f;
        boxRoot.SetActive(true);
        box.Clear();

        // Turning a GameObject off stops its AudioSource, so restart the static loop
        if (box.staticSource && !box.staticSource.isPlaying) box.staticSource.Play();

        float startAlpha = boxGroup.alpha;
        for (float e = 0f; e < boxFadeTime; e += Time.deltaTime)
        {
            boxGroup.alpha = Mathf.Lerp(startAlpha, 1f, e / boxFadeTime);
            yield return null;
        }
        boxGroup.alpha = 1f;
        boxGroup.interactable = true;
        boxGroup.blocksRaycasts = true;
    }

    void HideBoxInstant()
    {
        boxGroup.alpha = 0f;
        boxGroup.interactable = false;
        boxGroup.blocksRaycasts = false;
        box.Clear();
        boxRoot.SetActive(false);
    }

    IEnumerator HideBox()
    {
        boxGroup.interactable = false;
        boxGroup.blocksRaycasts = false;

        float startAlpha = boxGroup.alpha;
        for (float e = 0f; e < boxFadeTime; e += Time.deltaTime)
        {
            boxGroup.alpha = Mathf.Lerp(startAlpha, 0f, e / boxFadeTime);
            yield return null;
        }
        boxGroup.alpha = 0f;

        box.Clear();
        boxRoot.SetActive(false);
    }
}