using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class VolumeSettings : MonoBehaviour
{
    [Tooltip("Optional. Found automatically if left empty. Used to hide the button during minigames.")]
    [SerializeField] MinigameManager minigames;
    [Tooltip("Distance from the bottom-left corner of the screen, in canvas pixels.")]
    [SerializeField] Vector2 cornerOffset = new Vector2(40f, 40f);
    [Tooltip("Higher draws on top. The board is 5 and the effects are 100.")]
    [SerializeField] int sortingOrder = 50;

    GameObject buttonObject;
    GameObject panel;
    Slider videoSlider;
    Slider noiseSlider;
    TextMeshProUGUI videoValue;
    TextMeshProUGUI noiseValue;

    void Start()
    {
        if (minigames == null) minigames = FindFirstObjectByType<MinigameManager>();
        Build();
        panel.SetActive(false);
    }

    void Update()
    {
        bool hide = minigames != null && minigames.IsRunning;
        if (buttonObject.activeSelf == hide) buttonObject.SetActive(!hide);
        if (hide && panel.activeSelf) panel.SetActive(false);
    }

    void OnDisable()
    {
        GameVolume.Save();
    }

    void Toggle()
    {
        bool open = !panel.activeSelf;
        panel.SetActive(open);
        if (open)
        {
            videoSlider.SetValueWithoutNotify(GameVolume.Video);
            noiseSlider.SetValueWithoutNotify(GameVolume.Noise);
            ShowPercent(videoValue, GameVolume.Video);
            ShowPercent(noiseValue, GameVolume.Noise);
        }
        else GameVolume.Save();
    }

    static void ShowPercent(TextMeshProUGUI text, float value)
    {
        text.text = Mathf.RoundToInt(value * 100f) + "%";
    }

    void Build()
    {
        var canvasObject = new GameObject("VolumeCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var button = MakeImage("VolumeButton", canvasObject.transform, new Color(0.15f, 0.15f, 0.22f, 0.9f));
        buttonObject = button.gameObject;
        var buttonRect = button.rectTransform;
        buttonRect.anchorMin = buttonRect.anchorMax = Vector2.zero;
        buttonRect.pivot = Vector2.zero;
        buttonRect.anchoredPosition = cornerOffset;
        buttonRect.sizeDelta = new Vector2(220f, 64f);
        var buttonComponent = buttonObject.AddComponent<Button>();
        buttonComponent.targetGraphic = button;
        buttonComponent.onClick.AddListener(Toggle);
        var buttonLabel = MakeText("Label", buttonObject.transform, Vector2.zero, new Vector2(220f, 64f), 34f, TextAlignmentOptions.Center);
        buttonLabel.text = "Volume";

        var panelImage = MakeImage("VolumePanel", canvasObject.transform, new Color(0.1f, 0.1f, 0.16f, 0.96f));
        panel = panelImage.gameObject;
        var panelRect = panelImage.rectTransform;
        panelRect.anchorMin = panelRect.anchorMax = Vector2.zero;
        panelRect.pivot = Vector2.zero;
        panelRect.anchoredPosition = cornerOffset + new Vector2(0f, 84f);
        panelRect.sizeDelta = new Vector2(700f, 300f);

        var heading = MakeText("Heading", panel.transform, new Vector2(0f, 110f), new Vector2(660f, 60f), 40f, TextAlignmentOptions.Center);
        heading.text = "Volume";

        videoSlider = MakeRow(panel.transform, "Clip", "Minigame clip", 35f, out videoValue);
        noiseSlider = MakeRow(panel.transform, "Noise", "Deaf noise and song", -45f, out noiseValue);
        videoSlider.onValueChanged.AddListener(value => { GameVolume.Video = value; ShowPercent(videoValue, value); });
        noiseSlider.onValueChanged.AddListener(value => { GameVolume.Noise = value; ShowPercent(noiseValue, value); });

        var hint = MakeText("Hint", panel.transform, new Vector2(0f, -115f), new Vector2(660f, 40f), 26f, TextAlignmentOptions.Center);
        hint.text = "Saved on this device. Not available during a minigame.";
        hint.color = new Color(1f, 1f, 1f, 0.55f);
    }

    Slider MakeRow(Transform parent, string name, string label, float y, out TextMeshProUGUI valueText)
    {
        var labelText = MakeText(name + "Label", parent, new Vector2(-215f, y), new Vector2(300f, 50f), 30f, TextAlignmentOptions.MidlineLeft);
        labelText.text = label;
        var slider = MakeSlider(name + "Slider", parent, new Vector2(80f, y), new Vector2(300f, 40f));
        valueText = MakeText(name + "Value", parent, new Vector2(290f, y), new Vector2(90f, 50f), 30f, TextAlignmentOptions.MidlineRight);
        return slider;
    }

    static Slider MakeSlider(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Slider));
        root.transform.SetParent(parent, false);
        var rootRect = (RectTransform)root.transform;
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = position;
        rootRect.sizeDelta = size;

        var track = MakeImage("Track", root.transform, new Color(1f, 1f, 1f, 0.2f));
        track.rectTransform.anchorMin = new Vector2(0f, 0.35f);
        track.rectTransform.anchorMax = new Vector2(1f, 0.65f);
        track.rectTransform.offsetMin = track.rectTransform.offsetMax = Vector2.zero;

        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(root.transform, false);
        var fillAreaRect = (RectTransform)fillArea.transform;
        fillAreaRect.anchorMin = new Vector2(0f, 0.35f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.65f);
        fillAreaRect.offsetMin = new Vector2(10f, 0f);
        fillAreaRect.offsetMax = new Vector2(-10f, 0f);

        var fill = MakeImage("Fill", fillArea.transform, new Color(0.2f, 0.6f, 0.35f, 1f));
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(root.transform, false);
        var handleAreaRect = (RectTransform)handleArea.transform;
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.offsetMin = new Vector2(14f, 0f);
        handleAreaRect.offsetMax = new Vector2(-14f, 0f);

        var handle = MakeImage("Handle", handleArea.transform, Color.white);
        handle.rectTransform.anchorMin = Vector2.zero;
        handle.rectTransform.anchorMax = new Vector2(0f, 1f);
        handle.rectTransform.sizeDelta = new Vector2(28f, 0f);

        var slider = root.GetComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        return slider;
    }

    static Image MakeImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    static TextMeshProUGUI MakeText(string name, Transform parent, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var text = go.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.alignment = align;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }
}

public static class GameVolume
{
    const string VideoKey = "volume.video";
    const string NoiseKey = "volume.noise";

    static float video = -1f;
    static float noise = -1f;

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        video = -1f;
        noise = -1f;
        Changed = null;
    }

    public static float Video
    {
        get
        {
            if (video < 0f) video = PlayerPrefs.GetFloat(VideoKey, 1f);
            return video;
        }
        set
        {
            video = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VideoKey, video);
            Changed?.Invoke();
        }
    }

    public static float Noise
    {
        get
        {
            if (noise < 0f) noise = PlayerPrefs.GetFloat(NoiseKey, 1f);
            return noise;
        }
        set
        {
            noise = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(NoiseKey, noise);
            Changed?.Invoke();
        }
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }
}