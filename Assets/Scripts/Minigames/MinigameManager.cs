using System;
using UnityEngine;

public class MinigameManager : MonoBehaviour
{
    [Tooltip("Every minigame that can come up.")]
    [SerializeField] MinigameData[] library;
    [Tooltip("Where panels are spawned. Drag your Canvas here.")]
    [SerializeField] Transform panelParent;
    [Tooltip("TESTING ONLY: runs the first minigame as soon as you press Play. Turn off once the turn flow exists.")]
    [SerializeField] bool runFirstOnStart;

    public event Action<MinigameResult> MinigameFinished;

    MinigameBase current;

    public bool IsRunning => current != null;

    public int Count => library == null ? 0 : library.Length;

    void Start()
    {
        if (runFirstOnStart && Count > 0) Run(library[0]);
    }

    public MinigameData PickRandom(System.Random rng)
    {
        if (Count == 0) return null;
        return library[rng.Next(Count)];
    }

    public void RunFirst()
    {
        if (Count > 0) Run(library[0]);
    }

    public int IndexOf(MinigameData data)
    {
        if (library == null) return -1;
        for (int i = 0; i < library.Length; i++)
            if (library[i] == data) return i;
        return -1;
    }

    public MinigameData Get(int index)
    {
        return (index >= 0 && index < Count) ? library[index] : null;
    }

    public void Run(MinigameData data)
    {
        if (data == null || data.PanelPrefab == null)
        {
            Debug.LogError("MinigameManager: that minigame has no panel prefab.");
            return;
        }
        Stop();
        current = Instantiate(data.PanelPrefab, panelParent, false);
        current.Finished += OnFinished;
        current.Begin();
    }

    public void Stop()
    {
        if (current == null) return;
        current.Finished -= OnFinished;
        Destroy(current.gameObject);
        current = null;
    }

    void OnFinished(MinigameResult result)
    {
        Stop();
        Debug.Log("Minigame finished. Score " + result.score + ", failed: " + result.failed);
        MinigameFinished?.Invoke(result);
    }
}