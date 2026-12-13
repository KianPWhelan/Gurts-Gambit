using UnityEngine;

public class ButtonDoor : MonoBehaviour
{
    [SerializeField] private GameObject door;
    public float timer = 10f;
    MeshRenderer doorMesh;
    MeshCollider doorCollider;
    public AudioSource audioSource;
    private int buttonCount = 0;
    public bool isOpen = false;
    [SerializeField] private AudioClip clip;
    [SerializeField]
    [Range(0, 1f)] public float volume = 1f;

    private Button[] childButtons;

    public int ButtonCount => buttonCount;
    public int PressedButtonCount
    {
        get
        {
            int c = 0;
            if (childButtons == null) childButtons = GetComponentsInChildren<Button>();
            for (int i = 0; i < childButtons.Length; i++)
            {
                if (childButtons[i] != null && childButtons[i].isPressed) c++;
            }
            return c;
        }
    }

    private void Start()
    {
        if (door != null)
        {
            doorMesh = door.GetComponent<MeshRenderer>();
            doorCollider = door.GetComponent<MeshCollider>();
        }
        childButtons = GetComponentsInChildren<Button>();
        buttonCount = childButtons != null ? childButtons.Length : 0;
        audioSource = GetComponent<AudioSource>();
        RefreshDoorAudioAndVisuals();
    }

    public void CheckButtons()
    {
        if (childButtons == null) childButtons = GetComponentsInChildren<Button>();
        int counter = 0;
        for (int i = 0; i < childButtons.Length; i++)
        {
            if (childButtons[i] != null && childButtons[i].isPressed)
            {
                counter++;
            }
        }

        if (counter >= buttonCount && !isOpen)
        {
            isOpen = true;
            if (doorMesh != null) doorMesh.enabled = false;
            if (doorCollider != null) doorCollider.enabled = false;
            if (audioSource != null) audioSource.Stop();

            // Lock all buttons permanently green & stop individual timers once opened.
            for (int i = 0; i < childButtons.Length; i++)
            {
                if (childButtons[i] != null) childButtons[i].OnDoorOpenedPermanent();
            }

            AudioSettingsManager.PlayClipAtPoint(clip, transform.position, volume, AudioMixerRoute.Channel.SFX);
        }

        RefreshDoorAudioAndVisuals();
    }

    /// <summary>
    /// Returns the remaining time of any currently active sibling button so newly pressed buttons
    /// synchronize cleanly to the other pressed buttons' timer. Returns false if no sibling timer is running.
    /// </summary>
    public bool TryGetSiblingActiveTime(Button excludeButton, out float syncedRemaining)
    {
        if (childButtons == null) childButtons = GetComponentsInChildren<Button>();
        float earliest = float.MaxValue;
        bool found = false;

        for (int i = 0; i < childButtons.Length; i++)
        {
            Button b = childButtons[i];
            if (b == null || b == excludeButton) continue;
            if (b.isPressed && b.IsTimerActive && b.RemainingTime > 0f)
            {
                if (b.RemainingTime < earliest)
                {
                    earliest = b.RemainingTime;
                    found = true;
                }
            }
        }

        syncedRemaining = found ? earliest : timer;
        return found;
    }

    public void RefreshDoorAudioAndVisuals()
    {
        if (audioSource == null) return;
        if (isOpen)
        {
            if (audioSource.isPlaying) audioSource.Stop();
            return;
        }

        bool anyRunning = false;
        if (childButtons == null) childButtons = GetComponentsInChildren<Button>();
        for (int i = 0; i < childButtons.Length; i++)
        {
            Button b = childButtons[i];
            if (b != null && b.isPressed && b.IsTimerActive)
            {
                anyRunning = true;
                break;
            }
        }

        if (anyRunning && !audioSource.isPlaying) audioSource.Play();
        else if (!anyRunning && audioSource.isPlaying) audioSource.Stop();
    }

    // Legacy compatibility if anything externally calls StartTimer()
    public void StartTimer()
    {
        RefreshDoorAudioAndVisuals();
    }
}
