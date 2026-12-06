using BTD_Mod_Helper.Api.Components;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MainMenuCleanup.UI;

/// <summary>
/// What happens when you try to remove Mods in edit mode: the button shakes its head (a rotation wiggle, so it
/// doesn't fight the bottom row layout, which only moves things sideways), flashes red, and a message floats up
/// from it.
/// </summary>
internal static class ModsDenied
{
    private const float WiggleTime = 0.55f;
    private const float WiggleDegrees = 14f;
    private const float WiggleSpeed = 48f;
    private const float MessageTime = 1.6f;
    private const float MessageRise = 170f;

    private static readonly Color Flash = new(1f, 0.25f, 0.25f, 1f);
    private static readonly Color MessageColor = new(1f, 0.35f, 0.3f, 1f);

    private static Transform visual;
    private static Image image;
    private static Color imageColor;
    private static ModHelperText message;
    private static Vector3 messageStart;
    private static float startTime = -1;

    internal static void Play(GameObject mods)
    {
        Stop();

        var button = mods.GetComponentInChildren<Button>();
        if (button == null) return;
        visual = button.transform;
        image = button.GetComponent<Image>();
        if (image != null) imageColor = image.color;
        startTime = Time.unscaledTime;
    }

    internal static void Update(RectTransform overlay)
    {
        if (startTime < 0) return;
        if (visual == null)
        {
            Stop();
            return;
        }

        var t = Time.unscaledTime - startTime;

        // Head shake + red flash, both easing out.
        if (t < WiggleTime)
        {
            var strength = 1 - t / WiggleTime;
            visual.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * WiggleSpeed) * WiggleDegrees * strength);
            if (image != null) image.color = Color.Lerp(imageColor, Flash, strength);
        }
        else
        {
            visual.localRotation = Quaternion.identity;
            if (image != null) image.color = imageColor;
        }

        // The message floats up from the button and fades out over its last half second.
        if (overlay != null)
        {
            if (message == null)
            {
                message = ModHelperText.Create(new Info("ModsDeniedMessage", 1100, 140), "Mods can't be removed!", 64);
                message.transform.SetParent(overlay, false);
                message.Text.color = MessageColor;
                messageStart = overlay.InverseTransformPoint(visual.position);
            }

            var progress = Mathf.Clamp01(t / MessageTime);
            message.RectTransform.localPosition = messageStart + new Vector3(0, 120 + MessageRise * progress, 0);
            var alpha = Mathf.Clamp01((MessageTime - t) / 0.5f);
            message.Text.color = MessageColor with {a = alpha};
        }

        if (t >= Mathf.Max(WiggleTime, MessageTime)) Stop();
    }

    internal static void Stop()
    {
        if (visual != null) visual.localRotation = Quaternion.identity;
        if (image != null) image.color = imageColor;
        if (message != null) Object.Destroy(message.gameObject);
        visual = null;
        image = null;
        message = null;
        startTime = -1;
    }
}
