using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class CardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [Header("Parts of the prefab")]
    [Tooltip("The Image on the root of the card. Only visible on placeholder cards.")]
    [SerializeField] Image frame;
    [Tooltip("The placeholder face (typed name and text). Hidden whenever real art is shown.")]
    [SerializeField] GameObject faceRoot;
    [SerializeField] TMP_Text nameText;
    [SerializeField] TMP_Text descriptionText;
    [Tooltip("Full-card Image that shows the real face art.")]
    [SerializeField] Image fullArtImage;
    [SerializeField] GameObject backRoot;
    [SerializeField] Image backImage;

    [Header("Placeholder colors (used only when there is no art)")]
    [SerializeField] bool tintFrame = true;
    [SerializeField] Color strategicColor = new Color32(0xC0, 0xB8, 0xF0, 255);
    [SerializeField] Color restrictionColor = new Color32(0xF0, 0xB8, 0xC0, 255);
    [SerializeField] Color plainBackFrameColor = new Color32(0xC0, 0xB8, 0xF0, 255);

    [Header("Animation")]
    [Tooltip("Hand-drawn boil speed. 8 to 12 looks right.")]
    [SerializeField] float framesPerSecond = 10f;

    [Header("Motion")]
    [Tooltip("Higher = snappier.")]
    [SerializeField] float moveSpeed = 14f;

    public CardData Data { get; private set; }
    public bool FaceUp { get; private set; }
    public bool Interactable { get; set; } = true;

    public Vector2 TargetPosition { get; set; }
    public float TargetScale { get; set; } = 1f;

    public bool Sideways { get; set; }

    public event Action<CardView> Clicked;
    public event Action<CardView, bool> HoverChanged;

    RectTransform rt;
    Sprite[] backFrames;
    Sprite[] animFrames;
    Image animTarget;
    int frameOffset;

    void Awake()
    {
        rt = (RectTransform)transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        frameOffset = UnityEngine.Random.Range(0, 1000);
    }

    void Update()
    {
        float t = 1f - Mathf.Exp(-moveSpeed * Time.unscaledDeltaTime);
        rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, TargetPosition, t);
        float s = Mathf.Lerp(rt.localScale.x, TargetScale, t);
        rt.localScale = new Vector3(s, s, 1f);

        float z = Mathf.LerpAngle(rt.localEulerAngles.z, Sideways ? -90f : 0f, t);
        rt.localRotation = Quaternion.Euler(0f, 0f, z);

        ShowCurrentFrame();
    }

    void ShowCurrentFrame()
    {
        if (animFrames == null || animFrames.Length == 0 || animTarget == null) return;
        int i = ((int)(Time.unscaledTime * framesPerSecond) + frameOffset) % animFrames.Length;
        if (animTarget.sprite != animFrames[i]) animTarget.sprite = animFrames[i];
    }

    public void SnapToTarget()
    {
        rt.anchoredPosition = TargetPosition;
        rt.localScale = new Vector3(TargetScale, TargetScale, 1f);
    }

    public void Setup(CardData data, Sprite[] backArt, bool faceUp)
    {
        Data = data;
        backFrames = backArt;
        FaceUp = faceUp;
        Refresh();
    }

    public void SetData(CardData data)
    {
        Data = data;
        Refresh();
    }

    public void SetFaceUp(bool faceUp)
    {
        FaceUp = faceUp;
        Refresh();
    }

    void Refresh()
    {
        bool showFace = FaceUp && Data != null;
        bool faceArt = showFace && Data.HasFaceArt;
        bool backArt = !showFace && backFrames != null && backFrames.Length > 0;

        if (faceRoot != null) faceRoot.SetActive(showFace && !faceArt);
        if (fullArtImage != null) fullArtImage.gameObject.SetActive(faceArt);
        if (backRoot != null) backRoot.SetActive(!showFace);

        animFrames = null;
        animTarget = null;

        if (faceArt)
        {
            if (frame != null) frame.color = Color.clear;
            animFrames = Data.FaceFrames;
            animTarget = fullArtImage;
        }
        else if (showFace)
        {
            if (frame != null && tintFrame) frame.color = Data.IsRestriction ? restrictionColor : strategicColor;
            if (nameText != null) nameText.text = Data.DisplayName;
            if (descriptionText != null) descriptionText.text = Data.Description;
        }
        else if (backArt)
        {
            if (frame != null) frame.color = Color.clear;
            if (backImage != null) backImage.color = Color.white;
            animFrames = backFrames;
            animTarget = backImage;
        }
        else
        {
            if (frame != null) frame.color = plainBackFrameColor;
        }

        ShowCurrentFrame();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Interactable) HoverChanged?.Invoke(this, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HoverChanged?.Invoke(this, false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (Interactable) Clicked?.Invoke(this);
    }
}