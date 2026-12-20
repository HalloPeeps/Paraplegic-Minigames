using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[RequireComponent(typeof(RectTransform))]
public class TraceMinigame : MinigameBase
{
    [Header("The picture")]
    [Tooltip("A .txt file with the lines to trace (see the top of this script). The picture shown is drawn from these lines. Empty uses a test circle.")]
    [SerializeField] TextAsset strokeData;
    [Tooltip("The color behind the picture. Fully transparent (the default) shows the dark screen background instead of a paper.")]
    [SerializeField] Color paperColor = new Color(0f, 0f, 0f, 0f);
    [Tooltip("The biggest the drawing area can be, in canvas pixels. It also shrinks to fit the window, and the picture keeps its shape.")]
    [SerializeField] Vector2 maxPaperSize = new Vector2(1500f, 760f);

    [Header("Drawing")]
    [Tooltip("How long the player has to draw.")]
    [Min(5f)] [SerializeField] float drawSeconds = 20f;
    [Tooltip("How close (in pixels) a line has to be to the guide to count as on it.")]
    [Min(2f)] [SerializeField] float tolerance = 20f;
    [Tooltip("Distance between the invisible checkpoints along the guide. Smaller means more checkpoints, so a finer score.")]
    [Min(2f)] [SerializeField] float checkpointSpacing = 6f;
    [Tooltip("How thick the red pen is.")]
    [Min(1f)] [SerializeField] float inkThickness = 8f;
    [Tooltip("Show the checkpoints (little dots) while drawing. They always show on the review screen.")]
    [SerializeField] bool showNodesWhileDrawing = false;

    [Header("Review")]
    [Tooltip("How long the review screen stays before it continues by itself.")]
    [Min(3f)] [SerializeField] float reviewSeconds = 12f;
    [Tooltip("Ends restrictions like Blindness when the review starts, so the player can see the result.")]
    [SerializeField] bool clearRestrictionsForReview = true;

    enum Stage { Drawing, Review, Done }

    static readonly Color32 InkColor = new Color32(235, 45, 45, 255);
    static readonly Color32 GoodColor = new Color32(64, 192, 90, 255);
    static readonly Color32 BadColor = new Color32(230, 64, 64, 255);
    static readonly Color32 NodeColor = new Color32(240, 150, 25, 255);
    static readonly Color32 GuideLineColor = new Color32(185, 180, 255, 255);
    const float GuideRadius = 2.5f;
    const float DotRadius = 3f;
    const float MinPointDistance = 3f;

    Stage stage;
    float timer;
    bool penDown;
    int finalScore;
    float tracedShare;
    float onLineShare;

    RectTransform paper;
    Vector2 paperSize;
    float areaHeight;
    PaintLayer inkLayer;
    PaintLayer nodeLayer;
    PaintLayer guideLayer;
    TextMeshProUGUI titleText;
    TextMeshProUGUI infoText;
    TextMeshProUGUI buttonLabel;
    string lastLabel;

    readonly List<List<Vector2>> inkStrokes = new List<List<Vector2>>();
    readonly List<List<Color32>> inkColors = new List<List<Color32>>();
    readonly List<Vector2> nodes = new List<Vector2>();
    bool[] covered;
    int coveredCount;
    readonly List<Vector2> segmentStarts = new List<Vector2>();
    readonly List<Vector2> segmentEnds = new List<Vector2>();

    protected override void OnBegin()
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Rect area = rect.rect;
        float areaWidth = area.width > 1f ? area.width : 1920f;
        areaHeight = area.height > 1f ? area.height : 1080f;

        var lines = FitToPaper(LoadStrokes(out float aspect), aspect, areaWidth);
        BuildUi(areaWidth);
        BuildGeometry(lines);

        stage = Stage.Drawing;
        timer = drawSeconds;
        penDown = false;
        lastLabel = null;
        RefreshUi();
    }

    List<List<Vector2>> LoadStrokes(out float aspect)
    {
        aspect = 16f / 9f;
        List<List<Vector2>> strokes = strokeData != null ? ParseStrokes(strokeData.text, ref aspect) : new List<List<Vector2>>();
        if (strokes.Count == 0)
        {
            aspect = 1f;
            if (strokeData != null) Debug.LogWarning("TraceMinigame: the Stroke Data file has no usable lines, so a test circle is used.");
            else Debug.LogWarning("TraceMinigame: there is no Stroke Data, so a test circle is used.");
            strokes.Add(TestCircle());
        }
        return strokes;
    }

    static List<Vector2> TestCircle()
    {
        var points = new List<Vector2>();
        const int count = 64;
        for (int i = 0; i <= count; i++)
        {
            float angle = i / (float)count * Mathf.PI * 2f;
            points.Add(new Vector2(0.5f + 0.38f * Mathf.Cos(angle), 0.5f + 0.4f * Mathf.Sin(angle)));
        }
        return points;
    }

    static List<List<Vector2>> ParseStrokes(string text, ref float aspect)
    {
        var strokes = new List<List<Vector2>>();
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            if (line.StartsWith("aspect", StringComparison.OrdinalIgnoreCase))
            {
                string[] words = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1 && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && parsed > 0.05f)
                    aspect = parsed;
                continue;
            }

            var points = new List<Vector2>();
            foreach (string pair in line.Split(new[] { ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = pair.Split(',');
                if (parts.Length != 2) continue;
                if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                    points.Add(new Vector2(x, y));
            }
            if (points.Count >= 2) strokes.Add(points);
        }
        return strokes;
    }

    float PaperTop => areaHeight * 0.5f - 190f;
    float PaperBottom => -areaHeight * 0.5f + 135f;

    List<List<Vector2>> FitToPaper(List<List<Vector2>> strokes, float aspect, float areaWidth)
    {
        const float border = 24f;
        float minU = float.MaxValue, minV = float.MaxValue, maxU = float.MinValue, maxV = float.MinValue;
        foreach (var stroke in strokes)
        {
            foreach (var p in stroke)
            {
                float u = p.x * aspect;
                if (u < minU) minU = u;
                if (u > maxU) maxU = u;
                if (p.y < minV) minV = p.y;
                if (p.y > maxV) maxV = p.y;
            }
        }

        float width = Mathf.Max(0.001f, maxU - minU);
        float height = Mathf.Max(0.001f, maxV - minV);
        float roomWidth = Mathf.Max(100f, Mathf.Min(maxPaperSize.x, areaWidth - 60f) - border * 2f);
        float roomHeight = Mathf.Max(100f, Mathf.Min(maxPaperSize.y, areaHeight - 325f) - border * 2f);
        float scale = Mathf.Min(roomWidth / width, roomHeight / height);
        paperSize = new Vector2(width * scale + border * 2f, height * scale + border * 2f);

        float centerU = (minU + maxU) * 0.5f;
        float centerV = (minV + maxV) * 0.5f;
        var lines = new List<List<Vector2>>(strokes.Count);
        foreach (var stroke in strokes)
        {
            var line = new List<Vector2>(stroke.Count);
            foreach (var p in stroke)
                line.Add(new Vector2((p.x * aspect - centerU) * scale, -(p.y - centerV) * scale));
            lines.Add(line);
        }
        return lines;
    }

    void BuildGeometry(List<List<Vector2>> lines)
    {
        nodes.Clear();
        segmentStarts.Clear();
        segmentEnds.Clear();

        foreach (var line in lines)
        {
            for (int i = 1; i < line.Count; i++)
            {
                segmentStarts.Add(line[i - 1]);
                segmentEnds.Add(line[i]);
                guideLayer.Segment(line[i - 1], line[i], GuideRadius, GuideLineColor);
            }
            SpaceNodesAlong(line);
        }
        guideLayer.Apply();

        covered = new bool[nodes.Count];
        coveredCount = 0;
        if (showNodesWhileDrawing)
            foreach (var node in nodes) nodeLayer.Disc(node, DotRadius, NodeColor);
        nodeLayer.Apply();
    }

    void SpaceNodesAlong(List<Vector2> line)
    {
        nodes.Add(line[0]);
        float sinceLast = 0f;
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 a = line[i - 1];
            Vector2 b = line[i];
            float length = (b - a).magnitude;
            if (length <= 0f) continue;

            float next = checkpointSpacing - sinceLast;
            while (next <= length)
            {
                nodes.Add(Vector2.Lerp(a, b, next / length));
                next += checkpointSpacing;
            }
            sinceLast = length - (next - checkpointSpacing);
        }
    }

    void Update()
    {
        if (!IsRunning) return;

        if (stage == Stage.Drawing)
        {
            timer -= Time.deltaTime;
            if (ReadPointer(out Vector2 screen, out bool down)) HandlePointer(screen, down);
            if (timer <= 0f) Submit();
        }
        else if (stage == Stage.Review)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f) FinishNow();
        }

        RefreshUi();
        inkLayer.Apply();
        nodeLayer.Apply();
    }

    static bool ReadPointer(out Vector2 screen, out bool down)
    {
        var service = PointerService.Instance;
        if (service != null)
        {
            screen = service.Position;
            down = service.IsDown;
            return true;
        }

        var mouse = Mouse.current;
        if (mouse == null)
        {
            screen = Vector2.zero;
            down = false;
            return false;
        }
        screen = mouse.position.ReadValue();
        down = mouse.leftButton.isPressed;
        return true;
    }

    void HandlePointer(Vector2 screen, bool down)
    {
        var canvas = GetComponentInParent<Canvas>();
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

        bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(paper, screen, camera, out Vector2 local)
                      && paper.rect.Contains(local);

        if (!down || !inside)
        {
            penDown = false;
            return;
        }

        float radius = inkThickness * 0.5f;

        if (!penDown)
        {
            penDown = true;
            inkStrokes.Add(new List<Vector2> { local });
            inkColors.Add(new List<Color32> { InkColor });
            inkLayer.Disc(local, radius, InkColor);
            MarkNear(local);
            return;
        }

        var points = inkStrokes[inkStrokes.Count - 1];
        var colors = inkColors[inkColors.Count - 1];
        Vector2 last = points[points.Count - 1];
        if ((local - last).sqrMagnitude < MinPointDistance * MinPointDistance) return;

        inkLayer.Segment(last, local, radius, InkColor);
        MarkAlong(last, local);
        points.Add(local);
        colors.Add(InkColor);
    }

    void MarkAlong(Vector2 from, Vector2 to)
    {
        float distance = (to - from).magnitude;
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance / (tolerance * 0.5f)));
        for (int i = 1; i <= steps; i++) MarkNear(Vector2.Lerp(from, to, i / (float)steps));
    }

    void MarkNear(Vector2 point)
    {
        float limit = tolerance * tolerance;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (covered[i] || (nodes[i] - point).sqrMagnitude > limit) continue;
            covered[i] = true;
            coveredCount++;
            if (showNodesWhileDrawing) nodeLayer.Disc(nodes[i], DotRadius, GoodColor);
        }
    }

    void Submit()
    {
        if (stage != Stage.Drawing) return;
        penDown = false;

        tracedShare = nodes.Count > 0 ? coveredCount / (float)nodes.Count : 0f;
        onLineShare = MeasureInk();
        finalScore = Mathf.RoundToInt(100f * tracedShare * onLineShare);

        PaintReview();

        if (clearRestrictionsForReview && EffectSystem.Instance != null) EffectSystem.Instance.ClearAll();

        stage = Stage.Review;
        timer = reviewSeconds;
        RefreshUi();
    }

    void PaintReview()
    {
        float radius = inkThickness * 0.5f;
        inkLayer.Clear();
        for (int s = 0; s < inkStrokes.Count; s++)
        {
            var points = inkStrokes[s];
            var colors = inkColors[s];
            if (points.Count == 1) inkLayer.Disc(points[0], radius, colors[0]);
            for (int i = 1; i < points.Count; i++) inkLayer.Segment(points[i - 1], points[i], radius, colors[i]);
        }

        nodeLayer.Clear();
        for (int i = 0; i < nodes.Count; i++) nodeLayer.Disc(nodes[i], DotRadius, covered[i] ? GoodColor : NodeColor);

        inkLayer.Apply();
        nodeLayer.Apply();
    }

    float MeasureInk()
    {
        int totalSamples = 0;
        int onSamples = 0;

        for (int s = 0; s < inkStrokes.Count; s++)
        {
            var points = inkStrokes[s];
            var colors = inkColors[s];

            if (points.Count == 1)
            {
                bool on = NearGuide(points[0]);
                totalSamples++;
                if (on) onSamples++;
                colors[0] = on ? GoodColor : BadColor;
                continue;
            }

            for (int i = 1; i < points.Count; i++)
            {
                float length = (points[i] - points[i - 1]).magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / 4f));
                int segmentOn = 0;
                for (int k = 1; k <= steps; k++)
                    if (NearGuide(Vector2.Lerp(points[i - 1], points[i], k / (float)steps))) segmentOn++;

                totalSamples += steps;
                onSamples += segmentOn;
                colors[i] = segmentOn * 2 >= steps ? GoodColor : BadColor;
                if (i == 1) colors[0] = colors[1];
            }
        }
        return totalSamples > 0 ? onSamples / (float)totalSamples : 0f;
    }

    bool NearGuide(Vector2 point)
    {
        float limit = tolerance * tolerance;
        for (int i = 0; i < segmentStarts.Count; i++)
            if (DistanceSquaredToSegment(point, segmentStarts[i], segmentEnds[i]) <= limit) return true;
        return false;
    }

    static float DistanceSquaredToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.sqrMagnitude;
        float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSquared) : 0f;
        return (p - (a + ab * t)).sqrMagnitude;
    }

    void OnButton()
    {
        if (stage == Stage.Drawing) Submit();
        else if (stage == Stage.Review) FinishNow();
    }

    void FinishNow()
    {
        if (stage == Stage.Done) return;
        stage = Stage.Done;
        Finish(finalScore, false);
    }

    void OnDestroy()
    {
        if (inkLayer != null) inkLayer.Destroy();
        if (nodeLayer != null) nodeLayer.Destroy();
        if (guideLayer != null) guideLayer.Destroy();
    }

    void RefreshUi()
    {
        switch (stage)
        {
            case Stage.Drawing:
                titleText.text = "Trace the shape!";
                float traced = nodes.Count > 0 ? coveredCount / (float)nodes.Count : 0f;
                infoText.text = Mathf.CeilToInt(Mathf.Max(0f, timer)) + "s left     " + Mathf.RoundToInt(traced * 100f) + "% traced";
                SetButtonLabel("Done");
                break;

            case Stage.Review:
                titleText.text = "Here is how you did";
                infoText.text = "Traced " + Mathf.RoundToInt(tracedShare * 100f) + "%     On the line " + Mathf.RoundToInt(onLineShare * 100f) + "%     Score " + finalScore;
                SetButtonLabel("Continue (" + Mathf.CeilToInt(Mathf.Max(0f, timer)) + ")");
                break;

            case Stage.Done:
                titleText.text = "Handed in";
                infoText.text = "";
                break;
        }
    }

    void SetButtonLabel(string label)
    {
        if (lastLabel == label) return;
        lastLabel = label;
        buttonLabel.text = label;
    }

    void BuildUi(float areaWidth)
    {
        float textWidth = Mathf.Max(400f, areaWidth - 40f);

        var background = NewImage("Background", transform, new Color(0.07f, 0.07f, 0.11f, 1f));
        Stretch(background.rectTransform);

        titleText = NewText("Title", transform, new Vector2(0f, areaHeight * 0.5f - 65f), new Vector2(textWidth, 80f), 52f, TextAlignmentOptions.Center);
        infoText = NewText("Info", transform, new Vector2(0f, areaHeight * 0.5f - 140f), new Vector2(textWidth, 60f), 36f, TextAlignmentOptions.Center);
        infoText.color = new Color(1f, 1f, 1f, 0.7f);

        var paperImage = NewImage("Paper", transform, paperColor);
        paper = paperImage.rectTransform;
        paper.sizeDelta = paperSize;
        paper.anchoredPosition = new Vector2(0f, (PaperTop + PaperBottom) * 0.5f);

        int textureWidth = Mathf.Max(16, Mathf.RoundToInt(paperSize.x));
        int textureHeight = Mathf.Max(16, Mathf.RoundToInt(paperSize.y));
        guideLayer = NewLayer("GuideLines", textureWidth, textureHeight, GuideLineColor);
        inkLayer = NewLayer("Ink", textureWidth, textureHeight, InkColor);
        nodeLayer = NewLayer("Nodes", textureWidth, textureHeight, NodeColor);

        var button = NewImage("DoneButton", transform, new Color(0.2f, 0.6f, 0.35f, 1f));
        button.rectTransform.sizeDelta = new Vector2(380f, 90f);
        button.rectTransform.anchoredPosition = new Vector2(0f, -areaHeight * 0.5f + 70f);
        var buttonComponent = button.gameObject.AddComponent<Button>();
        buttonComponent.targetGraphic = button;
        buttonComponent.onClick.AddListener(OnButton);
        buttonLabel = NewText("Label", button.transform, Vector2.zero, Vector2.zero, 44f, TextAlignmentOptions.Center);
        Stretch(buttonLabel.rectTransform);
        KeepAboveEffects(button.gameObject);
    }

    PaintLayer NewLayer(string name, int width, int height, Color32 edgeColor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        go.transform.SetParent(paper, false);
        Stretch((RectTransform)go.transform);
        var raw = go.GetComponent<RawImage>();
        raw.raycastTarget = false;
        return new PaintLayer(raw, width, height, edgeColor);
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

    sealed class PaintLayer
    {
        readonly Texture2D texture;
        readonly Color32[] pixels;
        readonly Color32 clearColor;
        readonly int width;
        readonly int height;
        int minX, minY, maxX, maxY;
        bool dirty;

        public PaintLayer(RawImage target, int width, int height, Color32 edgeColor)
        {
            this.width = width;
            this.height = height;
            clearColor = new Color32(edgeColor.r, edgeColor.g, edgeColor.b, 0);
            pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clearColor;

            texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply(false);

            target.texture = texture;
            target.color = Color.white;
            ResetDirty();
        }

        public void Clear()
        {
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clearColor;
            MarkDirty(0, 0, width - 1, height - 1);
        }

        public void Disc(Vector2 center, float radius, Color32 color)
        {
            float cx = center.x + width * 0.5f;
            float cy = center.y + height * 0.5f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - radius - 1f));
            int x1 = Mathf.Min(width - 1, Mathf.CeilToInt(cx + radius + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - radius - 1f));
            int y1 = Mathf.Min(height - 1, Mathf.CeilToInt(cy + radius + 1f));
            if (x0 > x1 || y0 > y1) return;

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float cover = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    if (cover <= 0f) continue;

                    byte alpha = (byte)Mathf.RoundToInt(cover * color.a);
                    int index = y * width + x;
                    if (alpha >= pixels[index].a) pixels[index] = new Color32(color.r, color.g, color.b, alpha);
                }
            }
            MarkDirty(x0, y0, x1, y1);
        }

        public void Segment(Vector2 a, Vector2 b, float radius, Color32 color)
        {
            float length = (b - a).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(1f, radius * 0.5f)));
            for (int i = 0; i <= steps; i++) Disc(Vector2.Lerp(a, b, i / (float)steps), radius, color);
        }

        public void Apply()
        {
            if (!dirty) return;

            int blockWidth = maxX - minX + 1;
            int blockHeight = maxY - minY + 1;
            if (blockWidth * blockHeight > pixels.Length / 4)
            {
                texture.SetPixels32(pixels);
            }
            else
            {
                var block = new Color32[blockWidth * blockHeight];
                for (int y = 0; y < blockHeight; y++)
                    Array.Copy(pixels, (minY + y) * width + minX, block, y * blockWidth, blockWidth);
                texture.SetPixels32(minX, minY, blockWidth, blockHeight, block);
            }
            texture.Apply(false);
            ResetDirty();
        }

        public void Destroy()
        {
            if (texture != null) UnityEngine.Object.Destroy(texture);
        }

        void MarkDirty(int x0, int y0, int x1, int y1)
        {
            if (!dirty)
            {
                minX = x0; minY = y0; maxX = x1; maxY = y1;
                dirty = true;
                return;
            }
            if (x0 < minX) minX = x0;
            if (y0 < minY) minY = y0;
            if (x1 > maxX) maxX = x1;
            if (y1 > maxY) maxY = y1;
        }

        void ResetDirty()
        {
            dirty = false;
            minX = width; minY = height; maxX = -1; maxY = -1;
        }
    }
}