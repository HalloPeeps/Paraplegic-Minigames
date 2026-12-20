using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// The mouse, as the minigames should see it. Normally it just reports the real mouse. While a pointer effect
/// is active (Fingerless, Scissorhands, Tourettes) it locks the real cursor, hides it, and moves a drawn
/// "virtual cursor" instead, so it can be slowed down, sped up, jolted, or have its clicks doubled.
///
/// Minigames must read Position, IsDown and Clicked from here, not from the Mouse directly.
/// While the virtual cursor is on, normal UI hovering is switched off, and clicks are sent to UI buttons by this script.
/// Put this on an empty GameObject (for example "Services").
/// </summary>
public class PointerService : MonoBehaviour
{
    public static PointerService Instance { get; private set; }

    [Header("Virtual cursor")]
    [Tooltip("The Image drawn as the cursor while a pointer effect is on. Its pivot should be the tip (top-left).")]
    [SerializeField] RectTransform virtualCursor;
    [Tooltip("The canvas that holds the virtual cursor (your EffectCanvas).")]
    [SerializeField] RectTransform cursorCanvas;

    [Header("Tourettes jolts")]
    [SerializeField] float joltMinSeconds = 0.5f;
    [SerializeField] float joltMaxSeconds = 3f;
    [SerializeField] float joltMinPixels = 80f;
    [SerializeField] float joltMaxPixels = 260f;

    /// <summary>Cursor position in screen pixels, with (0,0) at the bottom left.</summary>
    public Vector2 Position { get; private set; }
    public bool IsDown { get; private set; }
    /// <summary>How many times each click is delivered. 1 is normal. Tourettes sets 2.</summary>
    public int ClickRepeat { get; set; } = 1;
    /// <summary>How often Tourettes jolts happen. 1 is normal, 2 is twice as often, 0 means never.</summary>
    public float JoltRate { get; set; } = 1f;
    /// <summary>Fired when the left button goes down (once per ClickRepeat).</summary>
    public event Action<Vector2> Clicked;

    float sensitivity = 1f;
    int virtualUsers;
    int joltUsers;
    bool virtualActive;
    float nextJolt;
    EventSystem eventSystem;

    void Awake()
    {
        Instance = this;
        if (virtualCursor != null) virtualCursor.gameObject.SetActive(false);
    }

    // ---------- Used by EffectSystem ----------

    public void Setup(RectTransform cursor, RectTransform canvas)
    {
        virtualCursor = cursor;
        cursorCanvas = canvas;
        if (virtualCursor != null) virtualCursor.gameObject.SetActive(virtualActive);
    }

    public void ConfigureJolt(float minSeconds, float maxSeconds, float minPixels, float maxPixels)
    {
        joltMinSeconds = Mathf.Max(0.05f, minSeconds);
        joltMaxSeconds = Mathf.Max(joltMinSeconds, maxSeconds);
        joltMinPixels = Mathf.Max(0f, minPixels);
        joltMaxPixels = Mathf.Max(joltMinPixels, maxPixels);
    }

    // ---------- Used by the effects ----------

    public void AcquireVirtual() { virtualUsers++; }

    public void ReleaseVirtual()
    {
        virtualUsers = Mathf.Max(0, virtualUsers - 1);
        if (virtualUsers == 0) sensitivity = 1f;   // clears any rounding drift
    }

    public void MultiplySensitivity(float factor) { sensitivity *= factor; }
    public void DivideSensitivity(float factor) { if (factor != 0f) sensitivity /= factor; }
    public void AddJolt() { joltUsers++; }
    public void RemoveJolt() { joltUsers = Mathf.Max(0, joltUsers - 1); }

    // ---------- Each frame ----------

    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        bool wantVirtual = virtualUsers > 0;
        if (wantVirtual && !virtualActive) EnterVirtual(mouse);
        else if (!wantVirtual && virtualActive) ExitVirtual();

        if (virtualActive)
        {
            Position += mouse.delta.ReadValue() * sensitivity;

            if (joltUsers > 0 && JoltRate > 0f && Time.unscaledTime >= nextJolt)
            {
                float angle = UnityEngine.Random.value * Mathf.PI * 2f;
                float distance = UnityEngine.Random.Range(joltMinPixels, joltMaxPixels);
                Position += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                nextJolt = Time.unscaledTime + UnityEngine.Random.Range(joltMinSeconds, joltMaxSeconds) / JoltRate;
            }

            Position = new Vector2(Mathf.Clamp(Position.x, 0f, Screen.width), Mathf.Clamp(Position.y, 0f, Screen.height));
            UpdateCursorGraphic();
        }
        else
        {
            Position = mouse.position.ReadValue();
        }

        IsDown = mouse.leftButton.isPressed;
        if (mouse.leftButton.wasPressedThisFrame)
        {
            for (int i = 0; i < ClickRepeat; i++)
            {
                Clicked?.Invoke(Position);
                if (virtualActive) ClickUiAt(Position);
            }
        }
    }

    void EnterVirtual(Mouse mouse)
    {
        virtualActive = true;
        Position = mouse.position.ReadValue();
        nextJolt = Time.unscaledTime + UnityEngine.Random.Range(joltMinSeconds, joltMaxSeconds);

        // Stop the normal UI input, because the locked real cursor would otherwise click the middle of the screen.
        if (eventSystem == null) eventSystem = FindFirstObjectByType<EventSystem>();
        if (eventSystem != null) eventSystem.enabled = false;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (virtualCursor != null) virtualCursor.gameObject.SetActive(true);
        UpdateCursorGraphic();
    }

    void ExitVirtual()
    {
        virtualActive = false;
        if (eventSystem != null) eventSystem.enabled = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (virtualCursor != null) virtualCursor.gameObject.SetActive(false);
    }

    void UpdateCursorGraphic()
    {
        if (virtualCursor == null || cursorCanvas == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(cursorCanvas, Position, null, out Vector2 local);
        virtualCursor.anchoredPosition = local;
    }

    /// <summary>Clicks whatever UI is under the virtual cursor, because the normal UI input is switched off.</summary>
    void ClickUiAt(Vector2 position)
    {
        if (eventSystem == null) return;
        var data = new PointerEventData(eventSystem)
        {
            position = position,
            button = PointerEventData.InputButton.Left,
        };
        var hits = new List<RaycastResult>();
        eventSystem.RaycastAll(data, hits);
        if (hits.Count == 0) return;

        var target = hits[0].gameObject;
        data.pointerPress = target;
        ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerClickHandler);
    }

    void OnDisable()
    {
        if (virtualActive) ExitVirtual();
    }
}
