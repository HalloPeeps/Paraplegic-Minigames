using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public class EffectSystem : MonoBehaviour
{
    public static EffectSystem Instance { get; private set; }

    [Header("Restriction cards - drag your card presets here")]
    [Tooltip("The restriction cards (Blindness, Deaf, Schizophrenia, Fingerless, Scissorhands, Tourettes). Used by the test keys.")]
    [SerializeField] CardData[] restrictionCards;

    [Header("Chances")]
    [Tooltip("Scales every chance below at once. 1 is normal, 2 is twice as likely, 0.5 is half as likely, 0 turns them all off.")]
    [Min(0f)] [SerializeField] float probabilityScale = 1f;
    [Tooltip("Deaf: the chance that your music plays instead of white noise. 1000 means 1 in 1000. Rolled once when the effect starts.")]
    [Min(1)] [SerializeField] int deafMusicOneIn = 1000;
    [Tooltip("Schizophrenia: the chance of a flash EVERY FRAME. 1000 means 1 in 1000 per frame. Takes effect the next time the effect starts.")]
    [Min(1)] [SerializeField] int schizophreniaOneInFrames = 1000;
    [Tooltip("Tourettes: the shortest and longest wait, in seconds, between mouse jolts.")]
    [Min(0.05f)] [SerializeField] float joltMinSeconds = 0.5f;
    [Min(0.05f)] [SerializeField] float joltMaxSeconds = 3f;
    [Tooltip("Tourettes: how far a jolt throws the cursor, in pixels (smallest and largest).")]
    [Min(0f)] [SerializeField] float joltMinPixels = 80f;
    [Min(0f)] [SerializeField] float joltMaxPixels = 260f;

    [Header("Your media")]
    [Tooltip("Deaf: your mp3.")]
    [SerializeField] AudioClip deafMusic;
    [Tooltip("Schizophrenia: the pictures that flash. With none, it flashes plain white.")]
    [SerializeField] Sprite[] schizophreniaImages;
    [Min(0.1f)] [SerializeField] float schizophreniaFadeSeconds = 1.5f;

    [Header("Display")]
    [Tooltip("Shows a placeholder 'Lives: 4' text above the black cover, until the real lives display exists.")]
    [SerializeField] bool showLivesPlaceholder = true;
    [Tooltip("The overlay draws above everything else with a sort order lower than this.")]
    [SerializeField] int overlaySortOrder = 100;

    [Header("Testing")]
    [Tooltip("Keys 1-6 switch the restriction cards in the list above on and off, 0 clears them, Up/Down arrows double/halve the probability scale. Turn this off in the real game.")]
    [SerializeField] bool enableTestKeys = true;

    EffectManager manager;
    PointerService pointer;
    TextMeshProUGUI livesText;
    GameObject livesObject;

    bool[] testOn;
    int testClicks;
    string testTyped = "";
    GUIStyle testStyle;

    public EffectManager Manager => manager;

    public float ProbabilityScale { get => probabilityScale; set => probabilityScale = Mathf.Max(0f, value); }

    public void Apply(IEnumerable<CardData> cards) { manager.Apply(cards); }
    public void Apply(CardData card) { manager.Apply(card); }
    public void ClearAll() { manager.ClearAll(); }

    public void SetLives(int lives)
    {
        if (livesText == null) return;
        livesText.text = "Lives: " + lives;
        if (livesObject != null) livesObject.SetActive(showLivesPlaceholder);
    }

    public void HideLives()
    {
        if (livesObject != null) livesObject.SetActive(false);
    }

    void Awake()
    {
        Instance = this;

        BuildCanvas(out Image blackout, out Image flash, out RectTransform cursor, out RectTransform canvasRect);

        GetOrAdd<EffectOverlay>().Setup(blackout, flash);
        pointer = GetOrAdd<PointerService>();
        pointer.Setup(cursor, canvasRect);
        GetOrAdd<TextInputService>();
        manager = GetOrAdd<EffectManager>();

        Push();
    }

    void Start()
    {
        testOn = new bool[restrictionCards != null ? restrictionCards.Length : 0];
        if (PointerService.Instance != null) PointerService.Instance.Clicked += OnTestClicked;
        if (TextInputService.Instance != null) TextInputService.Instance.CharTyped += OnTestTyped;
    }

    void OnDestroy()
    {
        if (PointerService.Instance != null) PointerService.Instance.Clicked -= OnTestClicked;
        if (TextInputService.Instance != null) TextInputService.Instance.CharTyped -= OnTestTyped;
        if (Instance == this) Instance = null;
    }

    T GetOrAdd<T>() where T : Component
    {
        var c = GetComponent<T>();
        return c != null ? c : gameObject.AddComponent<T>();
    }

    void Push()
    {
        manager.ProbabilityScale = probabilityScale;
        manager.DeafMusic = deafMusic;
        manager.DeafMusicOneIn = deafMusicOneIn;
        manager.SchizophreniaImages = schizophreniaImages;
        manager.SchizophreniaOneInFrames = schizophreniaOneInFrames;
        manager.SchizophreniaFadeSeconds = schizophreniaFadeSeconds;
        pointer.ConfigureJolt(joltMinSeconds, joltMaxSeconds, joltMinPixels, joltMaxPixels);
    }

    void Update()
    {
        Push();
        if (enableTestKeys) HandleTestKeys();
    }

    void BuildCanvas(out Image blackout, out Image flash, out RectTransform cursor, out RectTransform canvasRect)
    {
        var canvasGo = new GameObject("EffectCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = overlaySortOrder;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        canvasRect = (RectTransform)canvasGo.transform;

        blackout = NewFullScreenImage("Blackout", canvasGo.transform, Color.black);
        flash = NewFullScreenImage("Flash", canvasGo.transform, Color.white);

        var livesGo = new GameObject("LivesHud", typeof(RectTransform));
        livesGo.transform.SetParent(canvasGo.transform, false);
        livesObject = livesGo;
        livesText = livesGo.AddComponent<TextMeshProUGUI>();
        livesText.text = "Lives: 4";
        livesText.fontSize = 48;
        livesText.color = Color.white;
        livesText.alignment = TextAlignmentOptions.TopLeft;
        livesText.raycastTarget = false;
        var livesRect = (RectTransform)livesGo.transform;
        livesRect.anchorMin = livesRect.anchorMax = new Vector2(0f, 1f);
        livesRect.pivot = new Vector2(0f, 1f);
        livesRect.anchoredPosition = new Vector2(30f, -20f);
        livesRect.sizeDelta = new Vector2(500f, 80f);
        livesGo.SetActive(false);

        var cursorGo = new GameObject("VirtualCursor", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cursorGo.transform.SetParent(canvasGo.transform, false);
        var cursorImage = cursorGo.GetComponent<Image>();
        cursorImage.sprite = MakeCursorSprite();
        cursorImage.raycastTarget = false;
        cursor = (RectTransform)cursorGo.transform;
        cursor.anchorMin = cursor.anchorMax = new Vector2(0.5f, 0.5f);
        cursor.pivot = new Vector2(0f, 1f);
        cursor.sizeDelta = new Vector2(24f, 36f);
        cursorGo.SetActive(false);
    }

    static Image NewFullScreenImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        go.SetActive(false);
        return image;
    }

    static Sprite MakeCursorSprite()
    {
        const int w = 20, h = 30;
        var poly = new[]
        {
            new Vector2(1, 1), new Vector2(1, 24), new Vector2(7, 19), new Vector2(11, 28),
            new Vector2(15, 26), new Vector2(11, 17), new Vector2(18, 17),
        };

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var c = new Color32(0, 0, 0, 0);
                if (Inside(poly, x + 0.5f, y + 0.5f))
                {
                    bool edge = !Inside(poly, x - 0.5f, y + 0.5f) || !Inside(poly, x + 1.5f, y + 0.5f)
                             || !Inside(poly, x + 0.5f, y - 0.5f) || !Inside(poly, x + 0.5f, y + 1.5f);
                    c = edge ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
                }
                pixels[(h - 1 - y) * w + x] = c;
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0f, 1f), 100f);
    }

    static bool Inside(Vector2[] p, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
        {
            if ((p[i].y > y) != (p[j].y > y) &&
                x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        }
        return inside;
    }

    void OnTestClicked(Vector2 position) { testClicks++; }

    void OnTestTyped(char c)
    {
        if (c >= '0' && c <= '9') return;
        if (c == '\b') { if (testTyped.Length > 0) testTyped = testTyped.Substring(0, testTyped.Length - 1); }
        else if (c == '\n' || c == '\r') testTyped = "";
        else testTyped += c;
    }

    void HandleTestKeys()
    {
        var kb = Keyboard.current;
        if (kb == null || restrictionCards == null) return;
        if (testOn == null || testOn.Length != restrictionCards.Length) testOn = new bool[restrictionCards.Length];

        var keys = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key };
        for (int i = 0; i < keys.Length && i < testOn.Length; i++)
        {
            if (keys[i].wasPressedThisFrame) { testOn[i] = !testOn[i]; RebuildTest(); }
        }
        if (kb.digit0Key.wasPressedThisFrame)
        {
            for (int i = 0; i < testOn.Length; i++) testOn[i] = false;
            RebuildTest();
        }

        if (kb.upArrowKey.wasPressedThisFrame) probabilityScale = Mathf.Min(1000000f, Mathf.Max(0.125f, probabilityScale) * 2f);
        if (kb.downArrowKey.wasPressedThisFrame) probabilityScale *= 0.5f;
    }

    void RebuildTest()
    {
        manager.ClearAll();
        var list = new List<CardData>();
        for (int i = 0; i < testOn.Length; i++) if (testOn[i] && restrictionCards[i] != null) list.Add(restrictionCards[i]);
        manager.Apply(list);
    }

    void OnGUI()
    {
        if (!enableTestKeys || restrictionCards == null || testOn == null) return;
        if (testStyle == null)
        {
            testStyle = new GUIStyle(GUI.skin.label) { fontSize = 24 };
            testStyle.normal.textColor = Color.white;
        }

        float y = 20f;
        for (int i = 0; i < restrictionCards.Length && i < 6; i++)
        {
            string label = restrictionCards[i] != null ? restrictionCards[i].DisplayName : "(empty)";
            string state = i < testOn.Length && testOn[i] ? "ON" : "off";
            GUI.Label(new Rect(20, y, 800, 34), (i + 1) + "  " + label + ":  " + state, testStyle);
            y += 32f;
        }
        GUI.Label(new Rect(20, y, 800, 34), "0  clear all", testStyle); y += 32f;
        GUI.Label(new Rect(20, y, 900, 34), "Up / Down arrows: probability x" + probabilityScale, testStyle); y += 32f;
        GUI.Label(new Rect(20, y, 900, 34), "Clicks counted: " + testClicks + "   (click anywhere)", testStyle); y += 32f;
        GUI.Label(new Rect(20, y, 900, 34), "Typed: " + testTyped, testStyle);
    }
}