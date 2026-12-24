using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Audio;

[RequireComponent(typeof(Button))]
public class ButtonClickSound : MonoBehaviour
{
    [SerializeField] private AudioClip clickSound;
    [SerializeField] private AudioMixerGroup mixerGroup;

    [Range(0f, 1f)]
    [SerializeField] private float volume = 0.8f;

    private Button button;

    private static AudioSource source;

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    private void OnEnable()
    {
        button.onClick.AddListener(Play);
    }

    private void OnDisable()
    {
        button.onClick.RemoveListener(Play);
    }

    public void Play()
    {
        if (clickSound == null)
            return;

        if (source == null)
        {
            GameObject obj = new GameObject("[UI Sound]");
            DontDestroyOnLoad(obj);

            source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        if (source.isPlaying)
            return;

        source.outputAudioMixerGroup = mixerGroup;
        source.PlayOneShot(clickSound, volume);
    }
}