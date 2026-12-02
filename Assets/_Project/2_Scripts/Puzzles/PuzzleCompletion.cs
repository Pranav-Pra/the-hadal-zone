using UnityEngine;

[CreateAssetMenu(fileName = "PuzzleCompletion", menuName = "Scriptable Objects/PuzzleCompletion")]
public class PuzzleCompletion : ScriptableObject
{
    [Header("Puzzle Completions")]
    public bool sonar = false;
    public bool gps = false;
    public bool blackbox = false;
}
