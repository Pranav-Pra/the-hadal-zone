using UnityEngine;
using UnityEngine.InputSystem;

public class PuzzleObject : MonoBehaviour
{
    [Header("UI Elements")]
    [Tooltip("The general puzzle UI panel.")]
    [SerializeField] GameObject mainUI;
    [Tooltip("Puzzle opened at each stage. Element 0 = Sonar, 1 = GPS, 2 = third puzzle.")]
    [SerializeField] GameObject[] stagePuzzleUIs;

    [SerializeField] Transform bodyLocation;

    [Header("Stages")]
    [SerializeField] SandSiteSpawner spawner;
    [Tooltip("The SonarObject's Sprite Renderer. Its sprite changes after each finished puzzle.")]
    [SerializeField] SpriteRenderer objectRenderer;
    [Tooltip("Element 0 = at the start, 1 = after the 1st puzzle, 2 = after the 2nd puzzle.")]
    [SerializeField] Sprite[] stageSprites = new Sprite[3];
    [Tooltip("How many puzzles before the object is removed for good.")]
    [SerializeField] int totalPuzzles = 3;

    [Header("Transmissions")]
    [SerializeField] GameDirector director;

    int puzzlesFinished;
    public int PuzzlesFinished => puzzlesFinished;

    void Start()
    {
        if (!director) director = FindFirstObjectByType<GameDirector>();
        ShowStageSprite();
    }

    void Update()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Camera currentCamera = Camera.current != null ? Camera.current : Camera.main;

            if (currentCamera.name == "TopDownCam")
            {
                Ray ray = currentCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
                // Ignore triggers, so the detector box on RobotArm can't block the click
                if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.GetComponent<SpriteRenderer>() != null && hit.transform.CompareTag("PuzzleObject"))
                    {
                        mainUI.SetActive(true);
                        // CHANGED: show only the current stage's puzzle and hide all the others
                        int current = Mathf.Min(puzzlesFinished, stagePuzzleUIs.Length - 1);
                        for (int s = 0; s < stagePuzzleUIs.Length; s++)
                        {
                            if (stagePuzzleUIs[s] != null)
                                stagePuzzleUIs[s].SetActive(s == current);
                        }
                        if (director) director.OnPuzzleOpened(current);
                    }
                }
            }
        }
    }

    // Call this when any puzzle is completed
    public void PuzzleFinished()
    {
        // NEW: close the puzzle that was just finished
        int done = Mathf.Min(puzzlesFinished, stagePuzzleUIs.Length - 1);
        if (stagePuzzleUIs[done] != null) stagePuzzleUIs[done].SetActive(false);

        if (director) director.OnPuzzleCompleted(puzzlesFinished);   // 0 = Sonar just finished

        puzzlesFinished++;
        ShowStageSprite();

        if (puzzlesFinished < totalPuzzles) spawner.RespawnPuzzleObject();
        else spawner.RemovePuzzleObject();
    }

    // Puts the sprite for the current stage on the object (stays on the last one once they run out)
    void ShowStageSprite()
    {
        if (objectRenderer == null || stageSprites == null || stageSprites.Length == 0) return;
        int i = Mathf.Min(puzzlesFinished, stageSprites.Length - 1);
        if (stageSprites[i] != null) objectRenderer.sprite = stageSprites[i];
    }
}