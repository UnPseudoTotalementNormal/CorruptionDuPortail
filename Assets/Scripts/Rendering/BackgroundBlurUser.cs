using UnityEngine;

/// <summary>
/// On whatever shows the blurred picture of the game (Custom/UI_Blur): BackgroundCaptureFeature only makes that picture while
/// one of these is active. It was made every frame of the game for a veil seen a few seconds a night.
/// </summary>
public class BackgroundBlurUser : MonoBehaviour
{
    private static int _active;

    internal static bool Any => _active > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget() => _active = 0;

    private void OnEnable() => _active++;

    private void OnDisable() => _active--;
}
