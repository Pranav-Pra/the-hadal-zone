using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

public class GameDirector : MonoBehaviour
{
    public TransmissionBox box;
    [Tooltip("Outermost object of the transmission box (panel, background, frame...). Leave empty to use the box itself.")]
    public GameObject boxRoot;
    public float startDelay = 3f;     // seconds after the scene loads before the first message
    public float boxFadeTime = 0.3f;  // how long the whole box takes to appear or disappear
    public float autoHideDelay = 5f;  // box hides this long after the last message finishes typing

    [Header("Blackbox (after the last puzzle)")]
    public LandmineTarget landmineTarget;
    [Tooltip("Sections of the blackbox recording, typed one after another. The coordinates are added automatically as the last section. Placeholder text, swap in the real script.")]
    [TextArea] public string[] blackboxLines =
    {
        "BLACKBOX UNLOCKED. PLAYING FINAL RECORDING...",
        "...DESCENT NOMINAL... DEPTH 10,9-- ... SURVEY COMPLETE.",
        "SURVEY COMPLETE. SURVEY COMPLETE. SURVEY HAS NOT BEGUN.",
        "IT HEARS THE PINGS. DO NOT COMPLETE THE DESCENT.",
    };
    [Tooltip("Text on the line above the coordinates in the last section.")]
    public string coordinatePrefix = "DELIVER PAYLOAD TO:";
    [Tooltip("TransmissionBox glitch amount while the blackbox plays. 0 = same as normal messages.")]
    public float blackboxGlitch = 0f;

    CanvasGroup boxGroup;
    bool busy;
    bool[] puzzleTutorialShown = new bool[3];
    UnityAction pendingPress;   // NEW: the OKAY listener currently attached, so it can be removed if a message is cut off
    string pinnedText;          // NEW: text that stays in the box after its message ends (the blackbox coordinates)

    // True while a message is on screen (other scripts can ignore clicks during it)
    public bool IsShowingMessage => busy;

    void Awake()
    {
        if (!boxRoot) boxRoot = box.gameObject;

        boxGroup = boxRoot.GetComponent<CanvasGroup>();
        if (!boxGroup) boxGroup = boxRoot.AddComponent<CanvasGroup>();
        boxGroup.alpha = 0f;   // invisible from the very first frame
    }

    IEnumerator Start()
    {
        // Start runs after every Awake, so the box has finished its own setup by now
        box.glitch = 0f;
        boxRoot.SetActive(false);   // whole box gone until the first message

        yield return new WaitForSeconds(startDelay);

        yield return Transmit("OKAY",
            "REBOOTING...REBOOTING...",
            "REBOOTING...SUCCESS.",
            "STATUS CHECK... MISSING PARTS (0/3).",
            "SIPHON ENOUGH CHARGE TO EXPLORE SEAFLOOR.",
            "OBJECTIVE: FIND FIRST MISSING PART AND CLICK.");
    }

    // NEW: turning this object off kills its coroutines in the middle of a message.
    // Without this, busy would stay true forever: clicks stay blocked in puzzles and
    // every later message (3/3, blackbox...) waits behind the dead one and never shows.
    void OnDisable()
    {
        if (!busy || !gameObject.scene.isLoaded) return;   // nothing to clean up, or the scene is closing
        busy = false;

        if (box != null)
        {
            if (box.actionButton != null)
            {
                if (pendingPress != null) box.actionButton.onClick.RemoveListener(pendingPress);
                box.actionButton.gameObject.SetActive(false);
            }
            box.glitch = 0f;
            box.Clear();
        }
        pendingPress = null;

        if (boxGroup != null)
        {
            boxGroup.alpha = 0f;
            boxGroup.interactable = false;
            boxGroup.blocksRaycasts = false;
        }
        if (boxRoot != null) boxRoot.SetActive(false);
    }

    // Called by PuzzleObject when a puzzle opens. 0 = Sonar, 1 = GPS, 2 = third puzzle.
    // Each puzzle's message only plays the first time it opens.
    public void OnPuzzleOpened(int stage)
    {
        if (stage < 0 || stage >= puzzleTutorialShown.Length || puzzleTutorialShown[stage]) return;
        puzzleTutorialShown[stage] = true;

        switch (stage)
        {
            case 0:
                Show("OKAY", "CLICK THE AREAS ON THE SONAR WHERE PINGS APPEAR AFTER THEY DISAPPEAR.");
                break;
            case 1:
                Show("OKAY", "ALIGN ALL THE SATELLITES BY ADJUSTING THE SLIDERS BELOW. ALL SATELLITES MUST TURN GREEN.");
                break;
            case 2:
                Show("OKAY", "CLICK TO MOVE FORWARD, PRESS Q TO MOVE UP, PRESS E TO MOVE DOWN.");
                break;
        }
    }

    // Called by PuzzleObject when a puzzle is solved. 0 = Sonar, 1 = GPS, 2 = third puzzle.
    public void OnPuzzleCompleted(int stage)
    {
        switch (stage)
        {
            case 0:
                Show("OKAY",
                    "STATUS CHECK... MISSING PARTS (1/3).",
                    "OBJECTIVE: FIND SECOND MISSING PART.");
                break;
            case 1:
                Show("OKAY",
                    "STATUS CHECK... MISSING PARTS (2/3).",
                    "OBJECTIVE: FIND THIRD MISSING PART.");
                break;
            case 2:
                Show("OKAY",
                    "STATUS CHECK... MISSING PARTS (3/3).");   // blackbox plays right after
                StartCoroutine(PlayBlackbox());
                break;
        }
    }

    // Pick the landmine spot, then play the blackbox ending with its coordinates.
    // No OKAY button: the coordinates stay pinned in the box for the rest of the scene.
    IEnumerator PlayBlackbox()
    {
        if (landmineTarget == null || !landmineTarget.Pick())
        {
            Debug.LogError("[GameDirector] No landmine target, so the blackbox has no coordinates to show.");
            yield break;
        }

        var sections = new List<string>(blackboxLines);
        sections.Add(coordinatePrefix + "\n" + landmineTarget.CoordinateText);

        while (busy) yield return null;   // let the 3/3 message finish first
        box.glitch = blackboxGlitch;
        yield return TransmitPinned(sections.ToArray());   // CHANGED: no button, last section stays on screen
        box.glitch = 0f;
    }

    // Start a message from any other script, e.g.
    // director.Show("OKAY", "PART FOUND.", "MISSING PARTS 1/3");
    // Pass null as the label to skip the button; the box then hides on its own after the last section.
    public void Show(string buttonLabel, params string[] sections)
    {
        Transmit(buttonLabel, sections);
    }

    // CHANGED: these now run the message on the director itself (not on whoever called them),
    // so closing a puzzle can never kill a message halfway. Other coroutines can still wait on one:
    //     yield return director.Transmit("OKAY", "...");
    public Coroutine Transmit(string buttonLabel, params string[] sections)
        => TransmitFor(buttonLabel, autoHideDelay, sections);

    // Same as Transmit, but with its own hide delay. Pass float.PositiveInfinity
    // (with a button label) to keep the box up until the button is clicked.
    public Coroutine TransmitFor(string buttonLabel, float hideDelay, params string[] sections)
    {
        if (!isActiveAndEnabled)
        {
            Debug.LogWarning("[GameDirector] Message skipped because the director's GameObject is turned off: " +
                             string.Join(" / ", sections));
            return null;
        }
        return StartCoroutine(TransmitRoutine(buttonLabel, hideDelay, sections, false));
    }

    // NEW: types the sections with no button, then leaves the LAST section on screen for good.
    // The director stops counting it as "showing", so clicks aren't blocked and later messages still play.
    // If another message comes later, the pinned text comes back once that message is done.
    public Coroutine TransmitPinned(params string[] sections)
    {
        if (!isActiveAndEnabled)
        {
            Debug.LogWarning("[GameDirector] Pinned message skipped because the director's GameObject is turned off.");
            return null;
        }
        return StartCoroutine(TransmitRoutine(null, 0f, sections, true));
    }

    IEnumerator TransmitRoutine(string buttonLabel, float hideDelay, string[] sections, bool pin)
    {
        while (busy) yield return null;   // queue behind a message that is still showing
        busy = true;

        yield return ShowBox();

        for (int i = 0; i < sections.Length; i++)
        {
            bool last = i == sections.Length - 1;
            // The last section's timing is handled below, so it gets no extra hold time
            yield return box.Type(sections[i], last ? 0f : -1f);
        }

        if (pin)
        {
            // NEW: leave the last section up and release the director
            pinnedText = sections.Length > 0 ? sections[sections.Length - 1] : "";
            SetPinnedLook();
            busy = false;
            yield break;
        }

        yield return WaitForButtonOrTimeout(buttonLabel, hideDelay);

        // CHANGED: if something is pinned, put it back instead of hiding the box
        if (pinnedText != null)
        {
            box.Clear();
            yield return box.Type(pinnedText, 0f);
            SetPinnedLook();
        }
        else yield return HideBox();

        busy = false;
    }

    // NEW: a pinned box can't be clicked (so it never blocks UI underneath) and its static loop is off
    void SetPinnedLook()
    {
        boxGroup.interactable = false;
        boxGroup.blocksRaycasts = false;
        if (box.staticSource) box.staticSource.Stop();
    }

    // Shows the button (if any) and waits until it's clicked or the time runs out
    IEnumerator WaitForButtonOrTimeout(string label, float timeout)
    {
        bool pressed = false;
        pendingPress = () => pressed = true;   // CHANGED: stored in a field so OnDisable can remove it

        if (label != null)
        {
            box.actionLabel.text = label;
            box.actionButton.onClick.AddListener(pendingPress);
            box.actionButton.gameObject.SetActive(true);
        }

        for (float t = 0f; t < timeout && !pressed; t += Time.deltaTime)
            yield return null;

        if (label != null)
        {
            box.actionButton.onClick.RemoveListener(pendingPress);
            box.actionButton.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);   // stop Space/Enter re-clicking it later
        }
        pendingPress = null;
    }

    IEnumerator ShowBox()
    {
        boxGroup.alpha = 0f;
        boxRoot.SetActive(true);
        box.Clear();

        // Turning a GameObject off stops its AudioSource, so restart the static loop
        if (box.staticSource && !box.staticSource.isPlaying) box.staticSource.Play();

        yield return Fade(1f);
        boxGroup.interactable = true;
        boxGroup.blocksRaycasts = true;
    }

    IEnumerator HideBox()
    {
        boxGroup.interactable = false;
        boxGroup.blocksRaycasts = false;
        yield return Fade(0f);

        box.Clear();
        boxRoot.SetActive(false);   // entire box removed, not just transparent
    }

    IEnumerator Fade(float target)
    {
        float start = boxGroup.alpha;
        for (float e = 0f; e < boxFadeTime; e += Time.deltaTime)
        {
            boxGroup.alpha = Mathf.Lerp(start, target, e / boxFadeTime);
            yield return null;
        }
        boxGroup.alpha = target;
    }
}