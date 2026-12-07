using UnityEngine;

/// <summary>
/// Drop this on any GameObject with an <see cref="AudioSource"/> to route it to a mixer channel at runtime,
/// so the mixer asset never has to be dragged into every prefab.
/// Works even if the <see cref="AudioSettingsManager"/> appears after this component (it waits for it).
/// </summary>
[DisallowMultipleComponent]
public class AudioMixerRoute : MonoBehaviour
{
    public enum Channel { Master, Music, SFX, UI }

    [Tooltip("Which mixer group the AudioSource(s) should output to.")]
    public Channel channel = Channel.SFX;

    [Tooltip("Also route AudioSources on child objects.")]
    public bool includeChildren = false;

    private void OnEnable()
    {
        if (AudioSettingsManager.Instance != null)
            Route();
        else
            AudioSettingsManager.InstanceReady += OnManagerReady;
    }

    private void OnDisable() => AudioSettingsManager.InstanceReady -= OnManagerReady;

    private void OnManagerReady(AudioSettingsManager manager)
    {
        AudioSettingsManager.InstanceReady -= OnManagerReady;
        Route();
    }

    /// <summary>Applies the route now. Call again after adding an AudioSource at runtime.</summary>
    public void Route()
    {
        var group = AudioSettingsManager.GetGroupOrNull(channel);
        if (group == null) return;

        if (includeChildren)
        {
            foreach (AudioSource src in GetComponentsInChildren<AudioSource>(true))
                src.outputAudioMixerGroup = group;
        }
        else if (TryGetComponent(out AudioSource own))
        {
            own.outputAudioMixerGroup = group;
        }
    }
}
