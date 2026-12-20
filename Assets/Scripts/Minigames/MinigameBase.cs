using System;
using UnityEngine;
using UnityEngine.UI;

public struct MinigameResult
{
    public int score;
    public bool failed;

    public MinigameResult(int score, bool failed)
    {
        this.score = score;
        this.failed = failed;
    }
}

public abstract class MinigameBase : MonoBehaviour
{
    public event Action<MinigameResult> Finished;

    bool running;
    public bool IsRunning => running;

    public virtual int PerfectScore => 0;

    public void Begin()
    {
        gameObject.SetActive(true);
        running = true;
        OnBegin();
    }

    protected static void KeepAboveEffects(GameObject target)
    {
        var canvas = target.GetComponent<Canvas>();
        if (canvas == null) canvas = target.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 500;
        if (target.GetComponent<GraphicRaycaster>() == null) target.AddComponent<GraphicRaycaster>();
    }

    protected virtual void OnBegin() { }

    protected void Finish(int score, bool failed)
    {
        if (!running) return;
        running = false;
        Finished?.Invoke(new MinigameResult(score, failed));
    }
}