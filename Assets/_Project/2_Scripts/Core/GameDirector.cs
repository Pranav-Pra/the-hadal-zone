using System.Collections;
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

    CanvasGroup boxGroup;
    bool busy;
    bool[] puzzleTutorialShown = new bool[3];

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
            "OBJECTIVE: FIND FIRST MISSING PART.");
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
                Show("OKAY", "CLICK THE AREAS WHERE PINGS APPEAR.");
                break;
            case 1:
                Show("OKAY", "ALIGN ALL THE SATELLITES BY ADJUSTING THE SLIDERS BELOW. ALL SATELLITES MUST TURN GREEN.");
                break;
            case 2:
                Show("OKAY", "CLICK TO MOVE FORWARD, PRESS E TO MOVE DOWN.");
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
                    "STATUS CHECK... MISSING PARTS (3/3).",
                    "OBJECTIVE: TBD.");
                break;
        }
    }

    // Start a message from any other script, e.g.
    // director.Show("OKAY", "PART FOUND.", "MISSING PARTS 1/3");
    // Pass null as the label to skip the button; the box then hides on its own after the last section.
    public void Show(string buttonLabel, params string[] sections)
    {
        StartCoroutine(Transmit(buttonLabel, sections));
    }

    public IEnumerator Transmit(string buttonLabel, params string[] sections)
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

        yield return WaitForButtonOrTimeout(buttonLabel, autoHideDelay);
        yield return HideBox();

        busy = false;
    }

    // Shows the button (if any) and waits until it's clicked or the time runs out
    IEnumerator WaitForButtonOrTimeout(string label, float timeout)
    {
        bool pressed = false;
        UnityAction onPress = () => pressed = true;

        if (label != null)
        {
            box.actionLabel.text = label;
            box.actionButton.onClick.AddListener(onPress);
            box.actionButton.gameObject.SetActive(true);
        }

        for (float t = 0f; t < timeout && !pressed; t += Time.deltaTime)
            yield return null;

        if (label != null)
        {
            box.actionButton.onClick.RemoveListener(onPress);
            box.actionButton.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);   // stop Space/Enter re-clicking it later
        }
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