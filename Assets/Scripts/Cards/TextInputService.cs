using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class TextInputService : MonoBehaviour
{
    public static TextInputService Instance { get; private set; }

    public int Repeat { get; set; } = 1;

    public event Action<char> CharTyped;

    Keyboard subscribedTo;

    void Awake()
    {
        Instance = this;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == subscribedTo) return;

        if (subscribedTo != null) subscribedTo.onTextInput -= OnText;
        subscribedTo = keyboard;
        if (subscribedTo != null) subscribedTo.onTextInput += OnText;
    }

    void OnDestroy()
    {
        if (subscribedTo != null) subscribedTo.onTextInput -= OnText;
    }

    void OnText(char c)
    {
        int times = char.IsControl(c) ? 1 : Repeat;
        for (int i = 0; i < times; i++) CharTyped?.Invoke(c);
    }
}