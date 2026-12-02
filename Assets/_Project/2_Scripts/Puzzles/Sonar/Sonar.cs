using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class Sonar : MonoBehaviour
{
    private bool displayingPuzzle = false;
    private bool puzzleGenerated = false;
    private bool puzzleDisplayed = false;
    private bool firstDisplay = false;
    private bool acceptingInput = false;
    private Coroutine puzzleCoroutine;
    private Quaternion initialDetectorRotation;
    private float currentDetectorAngle;
    private List<int> generatedPattern;
    private List<PatternCords> translatedPattern;
    private List<GameObject> spawnedIndicators = new List<GameObject>();
    private List<GameObject> clickedIndicators = new List<GameObject>();


    [Header("Sonar Game Object References and Values")]
    [Tooltip("The part that spins to reveal puzzle pattern.")]
    [SerializeField] GameObject detector;
    [Tooltip("How fast the detector object moves.")]
    [SerializeField] float detectorRotationSpeed = 10f;
    [Tooltip("Rescan Text Reference")]
    [SerializeField] TextMeshProUGUI rescanText;
    [Tooltip("How many Rescans are Available")]
    [SerializeField] private int rescanCount = 3;

    [Header("Sonar Effect Elements")]
    [Tooltip("ParticleSystem for displaying where to click.")]
    [SerializeField] ParticleSystem radarParticlePrefab;
    [Tooltip("Sound played when displaying pattern.")]
    [SerializeField] AudioClip radarSound;
    [Tooltip("Sound Maker")]
    [SerializeField] AudioSource radarPlayer;

    [Header("Game References")]
    [Tooltip("How many Stages of puzzle?")]
    [SerializeField] int stageCountVal = 3;
    [SerializeField] int amountVal = 5;
    [Tooltip("Reference to Scriptable Object.")]
    [SerializeField] PuzzleCompletion puzzleCompletion;

    [SerializeField] ViewSwitcher viewSwitcher;

    [SerializeField] GameObject testPrefab;
    [SerializeField] GameObject correctPrefab;
    [SerializeField] GameObject wrongPrefab;

    private int stageCount;
    private int amount;
    private GameDirector director;


    void Awake()
    {
        FindFirstObjectByType<CloseButton>().SetButton(-255f, -55f);
        director = FindFirstObjectByType<GameDirector>();
        initialDetectorRotation = detector.transform.localRotation;
        stageCount = stageCountVal;
        amount = amountVal;
    }

    void Update()
    {
        if (!firstDisplay)
        {
            puzzleCoroutine = StartCoroutine(Puzzle()); 
            firstDisplay = true;
        }

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Debug.Log($"Click. puzzleDisplayed={puzzleDisplayed}, pattern={(translatedPattern == null ? "null" : translatedPattern.Count.ToString())}");
        }


        bool messageUp = director != null && director.IsShowingMessage;
        if (puzzleDisplayed && acceptingInput && !messageUp && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            CheckMousePos(Mouse.current.position.ReadValue());
        }

        if (viewSwitcher.GetCharge() <= 0)
        {
            ResetPuzzle();
        }

    }

    private void CheckMousePos(Vector2 MousePos)
    {

        // From Unity Documentation discussing MouseClicks on Canvas
        Transform sonarTransform = detector.transform.parent;
        Vector2 localPosition;
        RectTransform sonarRect = sonarTransform as RectTransform;
        Canvas parentCanvas = sonarTransform.GetComponentInParent<Canvas>();

        Debug.Log($"parent={sonarTransform.name} isRect={sonarRect != null} canvasMode={(parentCanvas ? parentCanvas.renderMode.ToString() : "none")} screenPos={MousePos}");

        if (parentCanvas != null && parentCanvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            // Overlay canvas: world positions are screen pixels
            Vector3 localPoint = sonarTransform.InverseTransformPoint(
            new Vector3(MousePos.x, MousePos.y, sonarTransform.position.z));
            localPosition = new Vector2(localPoint.x, localPoint.y);
        }
        else if (sonarRect != null)
        {
            Canvas canvas = parentCanvas != null ? parentCanvas.rootCanvas : null;
            Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? (canvas.worldCamera != null ? canvas.worldCamera : Camera.main)
                : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    sonarRect, MousePos, eventCamera, out localPosition))
            {

                Debug.Log("EXIT: ScreenPointToLocalPointInRectangle returned false");
                return;
            }
        }
        else
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            Ray ray = camera.ScreenPointToRay(MousePos);
            Plane sonarPlane = new Plane(sonarTransform.forward, sonarTransform.position);
            if (!sonarPlane.Raycast(ray, out float distance))
            {
                return;
            }
            Vector3 localPoint = sonarTransform.InverseTransformPoint(ray.GetPoint(distance));
            localPosition = new Vector2(localPoint.x, localPoint.y);
        }
        Debug.Log($"local={localPosition} radius={localPosition.magnitude}");


        float radius = localPosition.magnitude;
        Debug.Log($"local={localPosition} radius={radius} rect={(sonarRect != null ? sonarRect.rect.size.ToString() : "n/a")}");
        if (radius <= 0f || radius > 100f)
        {
            Debug.Log("EXIT: radius out of range");
            return;
        }

        // Translate clicked location to pattern cord Struct
        int ringDistance = radius > 72.5f ? 85 : radius > 45f ? 60 : 30;
        float angle = Mathf.Atan2(localPosition.y, localPosition.x) * Mathf.Rad2Deg;
        int angleCord = Mathf.FloorToInt(Mathf.Repeat(angle - 90f + 45f, 360f) / 45f) % 8;
        PatternCords clickedCord = new PatternCords
        {
            angleCord = angleCord,
            ringDistance = ringDistance
        };

        Debug.Log($"clicked cord: angle={angleCord} ring={ringDistance}");
    foreach (var c in translatedPattern)
        Debug.Log($"  target: angle={c.angleCord} ring={c.ringDistance} clicked={c.clicked}");

        for (int i = 0; i < translatedPattern.Count; i++)
        {
            PatternCords cord = translatedPattern[i];
            if (cord.angleCord == clickedCord.angleCord &&
                cord.ringDistance == clickedCord.ringDistance && !cord.clicked)
            {
                cord.clicked = true;
                translatedPattern[i] = cord;

                float angleInRadians = (cord.angleCord * 45f - 22.5f + 90f) * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(angleInRadians), Mathf.Sin(angleInRadians), 0f) * cord.ringDistance;

                GameObject test = Instantiate(correctPrefab, detector.transform.parent);
                test.transform.localPosition = offset;
                clickedIndicators.Add(test);
                detector.transform.SetAsLastSibling();

                bool patternComplete = true;
                foreach (PatternCords patternCord in translatedPattern)
                {
                    if (!patternCord.clicked)
                    {
                        patternComplete = false;
                        break;
                    }
                }

                if (patternComplete)
                {
                    CompleteStage();
                }
                return;
            }
        }

        // No match found: remove a single charge
        viewSwitcher.RemoveCharge();
    }

    // Exits the puzzle and resets it to its initial state
    public void ResetPuzzle()
    {
        rescanCount = 3;
        rescanText.text = "Rescans: " + rescanCount;
        StopAllCoroutines();
        ClearIndicators();
        ClearClickedIndicators();
        displayingPuzzle = false;
        puzzleGenerated = false;
        puzzleDisplayed = false;
        firstDisplay = false;
        acceptingInput = false;
        currentDetectorAngle = 0f;
        detector.transform.localRotation = initialDetectorRotation;
        stageCount = stageCountVal;
        amount = amountVal;
        detector.SetActive(true);
        transform.parent.gameObject.SetActive(false);
    }

    public void Rescan()
    {
        if (firstDisplay && rescanCount > 0)
        {
            StopAllCoroutines();
            ClearIndicators();

            if (translatedPattern != null)
            {
                for (int i = 0; i < translatedPattern.Count; i++)
                {
                    PatternCords cord = translatedPattern[i];
                    cord.displayed = false;
                    translatedPattern[i] = cord;
                }
            }
            displayingPuzzle = false;
            puzzleDisplayed = false;
            acceptingInput = false;
            currentDetectorAngle = 0f;

            detector.transform.localRotation = initialDetectorRotation;

            puzzleCoroutine = StartCoroutine(Puzzle());
            rescanCount -= 1;
            rescanText.text = "Rescans: " + rescanCount;
        }
        if(rescanCount == 0)
        {
            rescanText.text = "No Rescans.";
        }
    }

    private IEnumerator Puzzle()
    {
        displayingPuzzle = true;
        int previousAngle = -1;
        while (displayingPuzzle)
        {
            if (!puzzleGenerated)
            {
                generatedPattern = GeneratePattern(amount);
                translatedPattern = TranslatePattern(generatedPattern);
                puzzleGenerated = true;
            }
            else if(!puzzleDisplayed && puzzleGenerated)
            {
                if (!detector.activeSelf)
                {
                    detector.SetActive(true);
                }
                detector.transform.Rotate(0f, 0f, -detectorRotationSpeed * Time.deltaTime);
                currentDetectorAngle += detectorRotationSpeed * Time.deltaTime;


                float detectorFacing = Mathf.Repeat(detector.transform.eulerAngles.z, 360f);
                int currentAngle = Mathf.FloorToInt(detectorFacing / 45f) % 8;

                if (currentAngle != previousAngle)
                {
                    DisplayCord(translatedPattern, currentAngle);
                }
                previousAngle = currentAngle;

                if (currentDetectorAngle >= 360f)
                {
                    puzzleDisplayed = true;
                    StartCoroutine(DeleteIndicators(2f));
                }
                
            }
            if (puzzleDisplayed)
            {
                detector.SetActive(false);
            }
            yield return null;
        }
        
    }

    // Generates patterns for the simon says like gameplay of the puzzle
    List<int> GeneratePattern(int amount)
    {
        List<int> pattern = new List<int>();
        while (pattern.Count < amount)
        {
            int number = Random.Range(1, 25);
            if (!pattern.Contains(number))
            {
                pattern.Add(number);
            }
        }
        pattern.Sort();
        return pattern;
    }

    // Creates a list translating the List of Ints to place on the sonar
    List<PatternCords> TranslatePattern(List<int> pattern)
    { 
        List<PatternCords> patternCords = new List<PatternCords>();
        foreach(int place in pattern)
        {
            int angle = (place - 1) / 3; // 0 -> 7
            int ring;
            // Outer Ring
            if(place % 3 == 1)
            {
                ring = 85;
            }
            // Middle Ring
            else if(place % 3 == 2)
            {
                ring = 60;
            }
            // Inner Ring
            else
            {
                ring = 30;
            }
            patternCords.Add(new PatternCords
            {
                angleCord = angle,
                ringDistance = ring,
                displayed = false
            });
        }
        return patternCords;
    }

    void DisplayCord(List<PatternCords> patternCord, int currentAngle)
    {
        for (int i = 0; i < patternCord.Count; i++)
        {
            PatternCords cord = patternCord[i];
            if((currentAngle + 7) % 8 == cord.angleCord && !cord.displayed)
            {
                // PatternCords is a struct, so mark the list entry before starting
                // the delayed coroutine to prevent another spawn when the sweep wraps.
                cord.displayed = true;
                patternCord[i] = cord;
                StartCoroutine(InstantiateObjects(cord));
            }
        }
    }

    private IEnumerator InstantiateObjects(PatternCords cord)
    {
        yield return new WaitForSeconds(0.25f);
        float angleInRadians = (cord.angleCord * 45f - 22.5f + 90f) * Mathf.Deg2Rad;
        Vector3 offset = new Vector3(Mathf.Cos(angleInRadians), Mathf.Sin(angleInRadians), 0f) * cord.ringDistance;

        GameObject test = Instantiate(testPrefab, detector.transform.parent);
        test.transform.localPosition = offset;
        spawnedIndicators.Add(test);
        detector.transform.SetAsLastSibling();

                /*
                // Spawn under the Visual object so the particle sits on top of the Radar piece
                ParticleSystem radarParticle = Instantiate(radarParticlePrefab, detector.transform.parent);

                radarParticle.transform.localPosition = offset;

                // Give the particle its own Canvas so it renders inside the UI hierarchy
                Canvas particleCanvas = radarParticle.gameObject.AddComponent<Canvas>();
                particleCanvas.overrideSorting = true;
                particleCanvas.sortingOrder = 10;

                radarParticle.Play(true);
                */

        radarPlayer.PlayOneShot(radarSound);
    }

    private IEnumerator DeleteIndicators(float waitTime)
    {
        yield return new WaitForSeconds(waitTime);
        ClearIndicators();
        acceptingInput = true;
    }

    private void ClearIndicators()
    {
        foreach (GameObject indicator in spawnedIndicators)
        {
            if (indicator != null)
            {
                Destroy(indicator);
            }
        }
        spawnedIndicators.Clear();
    }

    private void ClearClickedIndicators()
    {
        foreach (GameObject indicator in clickedIndicators)
        {
            if (indicator != null)
            {
                Destroy(indicator);
            }
        }
        clickedIndicators.Clear();
    }

    private void CompleteStage()
    {
        stageCount -= 1;
        if(stageCount <= 0)
        {
            CompletePuzzle();
        }
        else
        {
            amount += 2;
            ClearIndicators();
            ClearClickedIndicators();
            displayingPuzzle = false;
            puzzleGenerated = false;
            puzzleDisplayed = false;
            firstDisplay = false;
            acceptingInput = false;
            currentDetectorAngle = 0f;
            detector.transform.localRotation = initialDetectorRotation;
        }
    }

    // Updates Scriptable Object
    void CompletePuzzle()
    {
        Debug.Log("You win");
        puzzleCompletion.sonar = true;
        FindFirstObjectByType<PuzzleObject>().PuzzleFinished();
        FindFirstObjectByType<MechanicUnlock>().CheckUnlocks();
        transform.parent.gameObject.SetActive(false);
    }
}


struct PatternCords
{
    public int angleCord;
    public int ringDistance;
    public bool displayed;
    public bool clicked;
} 
