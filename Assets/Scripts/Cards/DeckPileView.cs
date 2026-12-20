using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeckPileView : MonoBehaviour
{
    [Tooltip("Only used to get the card back frames. Can be empty.")]
    [SerializeField] DeckList deckList;
    [SerializeField] Image backImage;
    [SerializeField] TMP_Text countText;
    [SerializeField] float framesPerSecond = 10f;

    Sprite[] frames;

    void Awake()
    {
        if (deckList != null && deckList.CardBackFrames != null && deckList.CardBackFrames.Length > 0)
        {
            frames = deckList.CardBackFrames;
            if (backImage != null) backImage.color = Color.white;
        }
    }

    void Update()
    {
        if (frames == null || backImage == null) return;
        int i = (int)(Time.unscaledTime * framesPerSecond) % frames.Length;
        if (backImage.sprite != frames[i]) backImage.sprite = frames[i];
    }

    public void SetCount(int count)
    {
        if (countText != null) countText.text = count.ToString();
    }
}