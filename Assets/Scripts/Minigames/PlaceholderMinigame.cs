using UnityEngine;
using UnityEngine.UI;

public class PlaceholderMinigame : MinigameBase
{
    [SerializeField] Button passButton;
    [SerializeField] Button failButton;

    void Awake()
    {
        if (passButton != null) passButton.onClick.AddListener(() => Finish(1, false));
        if (failButton != null) failButton.onClick.AddListener(() => Finish(0, true));
    }
}