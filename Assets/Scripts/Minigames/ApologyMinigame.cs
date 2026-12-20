using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

[RequireComponent(typeof(RectTransform))]
public class ApologyMinigame : MinigameBase
{
    [Header("The clip")]
    [Tooltip("File name inside Assets/StreamingAssets. Cut it to the length you want and speed it up BEFORE importing.")]
    [SerializeField] string clipFileName = "apology.mp4";
    [Tooltip("If the clip has not loaded after this many seconds, the player goes straight to typing.")]
    [Min(1f)] [SerializeField] float prepareTimeoutSeconds = 15f;

    [Header("Typing")]
    [Tooltip("How long the player has to type before it is handed in automatically.")]
    [Min(5f)] [SerializeField] float typeSeconds = 45f;
    [Min(20)] [SerializeField] int maxCharacters = 700;

    [Header("Review")]
    [Tooltip("How long the review screen stays before it continues by itself.")]
    [Min(3f)] [SerializeField] float reviewSeconds = 25f;
    [Tooltip("Ends restrictions like Blindness when the review starts, so the player can actually read it.")]
    [SerializeField] bool clearRestrictionsForReview = true;

    [Header("What was said")]
    [Tooltip("The words spoken in the clip. Capitals and punctuation don't matter. This is what answers are scored against.")]
    [TextArea(6, 14)] [SerializeField] string answerKey = "";

    [Header("Your own UI (optional)")]
    [Tooltip("Assign all of the required ones below to use UI you built by hand. Leave them empty and the script builds a plain screen itself.")]
    [SerializeField] TextMeshProUGUI titleText;
    [Tooltip("Required for hand-built UI. Shows the countdown and the score.")]
    [SerializeField] TextMeshProUGUI infoText;
    [Tooltip("Required for hand-built UI. A Raw Image the clip is drawn on.")]
    [SerializeField] RawImage videoImage;
    [Tooltip("Optional. Whatever should hide together with the clip (a frame, a TV border). Defaults to the Raw Image itself.")]
    [SerializeField] GameObject videoFrame;
    [Tooltip("Required for hand-built UI. Everything that should only show while typing (the text box and its background).")]
    [SerializeField] GameObject typingBox;
    [Tooltip("Required for hand-built UI. The text that shows what the player typed.")]
    [SerializeField] TextMeshProUGUI typedText;
    [Tooltip("Optional. Grey hint text that is hidden once the player types.")]
    [SerializeField] TextMeshProUGUI placeholderText;
    [Tooltip("Required for hand-built UI. The hand-in button. It says Continue during the review.")]
    [SerializeField] Button doneButton;

    [Header("Review screen (optional for hand-built UI)")]
    [Tooltip("Assign all three of these to get a review screen. Leave any empty and the review is skipped.")]
    [SerializeField] GameObject reviewBox;
    [Tooltip("Shows what the player typed, with right words green and wrong ones red.")]
    [SerializeField] TextMeshProUGUI reviewTypedText;
    [Tooltip("Shows the answer, with the words the player got green and the ones they missed red.")]
    [SerializeField] TextMeshProUGUI reviewAnswerText;

    enum Stage { Loading, Watching, Typing, Review, Done }

    const string GoodColor = "#7CE08A";
    const string BadColor = "#FF7A7A";

    Stage stage;
    float timer;
    float watchElapsed;
    float backspaceHeld;
    float nextBackspaceRepeat;
    int finalScore;
    int perfect;
    string lastLabel;
    readonly StringBuilder typed = new StringBuilder();

    VideoPlayer video;
    RenderTexture videoTexture;
    TMP_Text doneLabel;
    bool subscribedToText;

    bool HasReview => reviewBox != null && reviewTypedText != null && reviewAnswerText != null;

    public override int PerfectScore => SplitWords(answerKey).Count;

    protected override void OnBegin()
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        perfect = PerfectScore;
        if (perfect == 0) Debug.LogWarning("ApologyMinigame: the answer key is empty, so every score will be 0.");

        bool manual = titleText != null && infoText != null && videoImage != null && typingBox != null && typedText != null && doneButton != null;
        if (!manual)
        {
            if (titleText != null || videoImage != null || typedText != null)
                Debug.LogWarning("ApologyMinigame: some of the hand-built UI slots are empty, so the plain built-in screen is used instead.");
            BuildUi();
        }
        if (videoFrame == null) videoFrame = videoImage.gameObject;
        doneLabel = doneButton.GetComponentInChildren<TMP_Text>(true);
        KeepAboveEffects(doneButton.gameObject);
        doneButton.onClick.RemoveListener(OnButton);
        doneButton.onClick.AddListener(OnButton);
        typed.Clear();
        stage = Stage.Loading;
        timer = 0f;
        watchElapsed = 0f;
        lastLabel = null;

        if (TextInputService.Instance != null)
        {
            TextInputService.Instance.CharTyped += OnChar;
            subscribedToText = true;
        }
        else Debug.LogWarning("ApologyMinigame: there is no TextInputService in the scene, so nothing can be typed.");

        StartVideo();
        RefreshUi();
    }

    void StartVideo()
    {
        videoTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32);
        videoImage.texture = videoTexture;

        var go = new GameObject("VideoPlayer", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        video = go.AddComponent<VideoPlayer>();
        video.playOnAwake = false;
        video.isLooping = false;
        video.source = VideoSource.Url;
        video.url = Application.streamingAssetsPath + "/" + clipFileName;
        video.audioOutputMode = VideoAudioOutputMode.Direct;
        video.renderMode = VideoRenderMode.RenderTexture;
        video.targetTexture = videoTexture;

        video.prepareCompleted += OnPrepared;
        video.loopPointReached += OnClipEnded;
        video.errorReceived += OnVideoError;
        video.Prepare();
    }

    void OnPrepared(VideoPlayer source)
    {
        if (stage != Stage.Loading) return;
        stage = Stage.Watching;
        watchElapsed = 0f;
        ApplyVideoVolume();
        video.Play();
    }

    void ApplyVideoVolume()
    {
        if (video == null) return;
        for (ushort track = 0; track < video.audioTrackCount; track++)
            video.SetDirectAudioVolume(track, GameVolume.Video);
    }

    void OnClipEnded(VideoPlayer source)
    {
        if (stage == Stage.Watching) EnterTyping();
    }

    void OnVideoError(VideoPlayer source, string message)
    {
        Debug.LogError("ApologyMinigame: the clip could not be played (" + message + "). Is '" + clipFileName + "' in Assets/StreamingAssets?");
        if (stage == Stage.Loading || stage == Stage.Watching) EnterTyping();
    }

    void EnterTyping()
    {
        if (stage == Stage.Typing || stage == Stage.Review || stage == Stage.Done) return;
        stage = Stage.Typing;
        timer = typeSeconds;
        if (video != null) video.Stop();
        RefreshUi();
    }

    void Update()
    {
        if (!IsRunning) return;

        switch (stage)
        {
            case Stage.Loading:
                timer += Time.deltaTime;
                if (timer > prepareTimeoutSeconds)
                {
                    Debug.LogWarning("ApologyMinigame: the clip took too long to load, skipping to typing.");
                    EnterTyping();
                }
                break;

            case Stage.Watching:
                watchElapsed += Time.deltaTime;
                if (video != null && video.length > 0 && watchElapsed > video.length + 5.0) EnterTyping();
                break;

            case Stage.Typing:
                timer -= Time.deltaTime;
                HandleBackspace();
                if (timer <= 0f) Submit();
                break;

            case Stage.Review:
                timer -= Time.deltaTime;
                if (timer <= 0f) FinishNow();
                break;
        }

        RefreshUi();
    }

    void HandleBackspace()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        var key = keyboard.backspaceKey;
        if (key.wasPressedThisFrame)
        {
            Backspace();
            backspaceHeld = 0f;
            nextBackspaceRepeat = 0.4f;
        }
        else if (key.isPressed)
        {
            backspaceHeld += Time.deltaTime;
            if (backspaceHeld >= nextBackspaceRepeat)
            {
                Backspace();
                nextBackspaceRepeat = backspaceHeld + 0.04f;
            }
        }
    }

    void Backspace()
    {
        if (typed.Length > 0) typed.Length--;
    }

    void OnChar(char c)
    {
        if (stage != Stage.Typing) return;
        if (char.IsControl(c) || c == '<' || c == '>') return;
        if (typed.Length >= maxCharacters) return;
        typed.Append(c);
    }

    void OnButton()
    {
        if (stage == Stage.Typing) Submit();
        else if (stage == Stage.Review) FinishNow();
    }

    void Submit()
    {
        if (stage != Stage.Typing) return;

        if (subscribedToText && TextInputService.Instance != null) TextInputService.Instance.CharTyped -= OnChar;
        subscribedToText = false;
        if (video != null) video.Stop();

        var typedWords = SplitWords(typed.ToString());
        var keyWords = SplitWords(answerKey);
        int cap = Mathf.CeilToInt(keyWords.Count * 1.5f);
        if (typedWords.Count > cap) typedWords.RemoveRange(cap, typedWords.Count - cap);

        var typedHit = new bool[typedWords.Count];
        var keyHit = new bool[keyWords.Count];
        finalScore = Align(typedWords, keyWords, typedHit, keyHit);

        if (!HasReview)
        {
            FinishNow();
            return;
        }

        reviewTypedText.text = "<b>What you typed</b>\n\n" + (typed.Length == 0
            ? "<alpha=#80>(nothing typed)"
            : Colorize(Tokenize(typed.ToString()), typedHit));
        reviewAnswerText.text = "<b>What was said</b>\n\n" + Colorize(Tokenize(answerKey), keyHit);

        if (clearRestrictionsForReview && EffectSystem.Instance != null) EffectSystem.Instance.ClearAll();

        stage = Stage.Review;
        timer = reviewSeconds;
        RefreshUi();
    }

    void FinishNow()
    {
        if (stage == Stage.Done) return;
        if (stage != Stage.Review) finalScore = Score(typed.ToString(), answerKey);
        stage = Stage.Done;

        if (subscribedToText && TextInputService.Instance != null) TextInputService.Instance.CharTyped -= OnChar;
        subscribedToText = false;
        if (video != null) video.Stop();

        Finish(finalScore, false);
    }

    void OnDestroy()
    {
        if (subscribedToText && TextInputService.Instance != null) TextInputService.Instance.CharTyped -= OnChar;
        if (video != null) video.Stop();
        if (videoTexture != null)
        {
            videoTexture.Release();
            Destroy(videoTexture);
        }
    }

    struct Segment
    {
        public string text;
        public string norm;
    }

    static List<Segment> Tokenize(string text)
    {
        var segments = new List<Segment>();
        if (string.IsNullOrEmpty(text)) return segments;

        var between = new StringBuilder();
        var run = new StringBuilder();
        var norm = new StringBuilder();

        void EndRun()
        {
            if (run.Length == 0) return;
            if (norm.Length > 0)
            {
                if (between.Length > 0)
                {
                    segments.Add(new Segment { text = between.ToString(), norm = null });
                    between.Length = 0;
                }
                segments.Add(new Segment { text = run.ToString(), norm = norm.ToString() });
            }
            else between.Append(run);
            run.Length = 0;
            norm.Length = 0;
        }

        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c) || c == '\'' || c == '’')
            {
                run.Append(c);
                if (char.IsLetterOrDigit(c)) norm.Append(char.ToLowerInvariant(c));
            }
            else
            {
                EndRun();
                between.Append(c);
            }
        }
        EndRun();
        if (between.Length > 0) segments.Add(new Segment { text = between.ToString(), norm = null });
        return segments;
    }

    public static List<string> SplitWords(string text)
    {
        var words = new List<string>();
        foreach (var segment in Tokenize(text))
            if (segment.norm != null) words.Add(segment.norm);
        return words;
    }

    static int Align(List<string> a, List<string> b, bool[] aHit, bool[] bHit)
    {
        int n = a.Count;
        int m = b.Count;
        var table = new int[n + 1, m + 1];
        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                if (a[i - 1] == b[j - 1]) table[i, j] = table[i - 1, j - 1] + 1;
                else table[i, j] = Mathf.Max(table[i - 1, j], table[i, j - 1]);
            }
        }

        if (aHit != null && bHit != null)
        {
            int x = n;
            int y = m;
            while (x > 0 && y > 0)
            {
                if (a[x - 1] == b[y - 1])
                {
                    aHit[x - 1] = true;
                    bHit[y - 1] = true;
                    x--;
                    y--;
                }
                else if (table[x - 1, y] >= table[x, y - 1]) x--;
                else y--;
            }
        }
        return table[n, m];
    }

    public static int Score(string typedText, string key)
    {
        var a = SplitWords(typedText);
        var b = SplitWords(key);
        if (a.Count == 0 || b.Count == 0) return 0;

        int cap = Mathf.CeilToInt(b.Count * 1.5f);
        if (a.Count > cap) a.RemoveRange(cap, a.Count - cap);
        return Align(a, b, null, null);
    }

    static string Colorize(List<Segment> segments, bool[] hit)
    {
        var sb = new StringBuilder();
        int word = 0;
        foreach (var segment in segments)
        {
            if (segment.norm == null)
            {
                sb.Append(segment.text);
                continue;
            }
            bool good = word < hit.Length && hit[word];
            sb.Append("<color=").Append(good ? GoodColor : BadColor).Append('>').Append(segment.text).Append("</color>");
            word++;
        }
        return sb.ToString();
    }

    void SetButtonLabel(string label)
    {
        if (doneLabel == null || lastLabel == label) return;
        lastLabel = label;
        doneLabel.text = label;
    }

    void RefreshUi()
    {
        bool typing = stage == Stage.Typing;
        bool review = stage == Stage.Review;
        videoFrame.SetActive(stage == Stage.Loading || stage == Stage.Watching);
        typingBox.SetActive(typing);
        if (reviewBox != null) reviewBox.SetActive(review);
        doneButton.gameObject.SetActive(typing || review);

        switch (stage)
        {
            case Stage.Loading:
                titleText.text = "Get ready";
                infoText.text = "Loading the clip...";
                break;

            case Stage.Watching:
                titleText.text = "Watch and listen. You only see it once.";
                float left = video != null && video.length > 0 ? Mathf.Max(0f, (float)(video.length - video.time)) : 0f;
                infoText.text = left > 0f ? Mathf.CeilToInt(left) + "s left" : "";
                break;

            case Stage.Typing:
                titleText.text = "Type what you remember, in order.";
                infoText.text = Mathf.CeilToInt(Mathf.Max(0f, timer)) + "s left";
                bool caret = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0;
                typedText.text = typed.ToString() + (caret ? "|" : "<alpha=#00>|");
                if (placeholderText != null) placeholderText.gameObject.SetActive(typed.Length == 0);
                SetButtonLabel("Done");
                break;

            case Stage.Review:
                titleText.text = "Here is how you did";
                infoText.text = "Score: " + finalScore + " of " + perfect + "     Green = counted, red = wrong or missed     Continuing in " + Mathf.CeilToInt(Mathf.Max(0f, timer)) + "s";
                SetButtonLabel("Continue");
                break;

            case Stage.Done:
                titleText.text = "Handed in";
                infoText.text = "";
                break;
        }
    }

    void BuildUi()
    {
        var background = NewImage("Background", transform, new Color(0.07f, 0.07f, 0.11f, 1f));
        Stretch(background.rectTransform);

        titleText = NewText("Title", transform, new Vector2(0f, 475f), new Vector2(1700f, 80f), 52f, TextAlignmentOptions.Center);
        infoText = NewText("Info", transform, new Vector2(0f, 405f), new Vector2(1700f, 60f), 36f, TextAlignmentOptions.Center);
        infoText.color = new Color(1f, 1f, 1f, 0.7f);

        videoFrame = new GameObject("VideoFrame", typeof(RectTransform));
        videoFrame.transform.SetParent(transform, false);
        var frameRect = (RectTransform)videoFrame.transform;
        frameRect.sizeDelta = new Vector2(1280f, 720f);
        frameRect.anchoredPosition = new Vector2(0f, -10f);
        var raw = new GameObject("Picture", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
        raw.transform.SetParent(videoFrame.transform, false);
        raw.color = Color.white;
        raw.raycastTarget = false;
        Stretch(raw.rectTransform);
        videoImage = raw;

        var box = NewImage("TypingBox", transform, new Color(0.13f, 0.13f, 0.2f, 1f));
        typingBox = box.gameObject;
        box.rectTransform.sizeDelta = new Vector2(1500f, 600f);
        box.rectTransform.anchoredPosition = new Vector2(0f, 0f);

        typedText = NewText("Typed", box.transform, Vector2.zero, Vector2.zero, 36f, TextAlignmentOptions.TopLeft);
        Stretch(typedText.rectTransform);
        typedText.rectTransform.offsetMin = new Vector2(30f, 30f);
        typedText.rectTransform.offsetMax = new Vector2(-30f, -30f);

        placeholderText = NewText("Placeholder", box.transform, Vector2.zero, Vector2.zero, 36f, TextAlignmentOptions.TopLeft);
        Stretch(placeholderText.rectTransform);
        placeholderText.rectTransform.offsetMin = new Vector2(30f, 30f);
        placeholderText.rectTransform.offsetMax = new Vector2(-30f, -30f);
        placeholderText.color = new Color(1f, 1f, 1f, 0.35f);
        placeholderText.text = "Start typing here...";

        var review = new GameObject("ReviewBox", typeof(RectTransform));
        review.transform.SetParent(transform, false);
        var reviewRect = (RectTransform)review.transform;
        reviewRect.sizeDelta = new Vector2(1740f, 620f);
        reviewRect.anchoredPosition = new Vector2(0f, -10f);
        reviewBox = review;
        reviewTypedText = MakeReviewColumn(review.transform, "Typed", -435f);
        reviewAnswerText = MakeReviewColumn(review.transform, "Answer", 435f);

        var button = NewImage("DoneButton", transform, new Color(0.2f, 0.6f, 0.35f, 1f));
        button.rectTransform.sizeDelta = new Vector2(380f, 100f);
        button.rectTransform.anchoredPosition = new Vector2(0f, -420f);
        var buttonComponent = button.gameObject.AddComponent<Button>();
        buttonComponent.targetGraphic = button;
        doneButton = buttonComponent;
        var label = NewText("Label", button.transform, Vector2.zero, Vector2.zero, 48f, TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        label.text = "Done";
    }

    TextMeshProUGUI MakeReviewColumn(Transform parent, string name, float x)
    {
        var panel = NewImage(name + "Panel", parent, new Color(0.13f, 0.13f, 0.2f, 1f));
        panel.rectTransform.sizeDelta = new Vector2(850f, 620f);
        panel.rectTransform.anchoredPosition = new Vector2(x, 0f);

        var text = NewText(name + "Text", panel.transform, Vector2.zero, Vector2.zero, 32f, TextAlignmentOptions.TopLeft);
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(28f, 28f);
        text.rectTransform.offsetMax = new Vector2(-28f, -28f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 18f;
        text.fontSizeMax = 34f;
        return text;
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    static TextMeshProUGUI NewText(string name, Transform parent, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions align)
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

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}