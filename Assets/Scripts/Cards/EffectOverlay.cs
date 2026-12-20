using System.Collections;
using UnityEngine;
using UnityEngine.UI;


public class EffectOverlay : MonoBehaviour
{
    public static EffectOverlay Instance { get; private set; }

    [SerializeField] Image blackout;
    [SerializeField] Image flash;

    Coroutine flashRoutine;

    void Awake()
    {
        Instance = this;
        if (blackout != null) blackout.gameObject.SetActive(false);
        if (flash != null) flash.gameObject.SetActive(false);
    }

    public void Setup(Image blackoutImage, Image flashImage)
    {
        blackout = blackoutImage;
        flash = flashImage;
        if (blackout != null) blackout.gameObject.SetActive(false);
        if (flash != null) flash.gameObject.SetActive(false);
    }

    public void SetBlackout(bool on)
    {
        if (blackout != null) blackout.gameObject.SetActive(on);
    }

    public void Flash(Sprite sprite, float fadeSeconds)
    {
        if (flash == null) return;
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(FlashRoutine(sprite, Mathf.Max(0.05f, fadeSeconds)));
    }

    public void ClearFlash()
    {
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = null;
        if (flash != null) flash.gameObject.SetActive(false);
    }

    IEnumerator FlashRoutine(Sprite sprite, float fadeSeconds)
    {
        flash.sprite = sprite;
        flash.preserveAspect = sprite != null;
        flash.color = Color.white;
        flash.gameObject.SetActive(true);

        float t = 0f;
        while (t < fadeSeconds)
        {
            t += Time.unscaledDeltaTime;
            var c = flash.color;
            c.a = Mathf.Clamp01(1f - t / fadeSeconds);
            flash.color = c;
            yield return null;
        }
        flash.gameObject.SetActive(false);
        flashRoutine = null;
    }
}
