using UnityEngine;

public class ShutterSounds : MonoBehaviour
{
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip openSound;
    [SerializeField] private AudioClip closeSound;

    public void PlayOpenSound()
    {
        Play(openSound);
    }

    public void PlayCloseSound()
    {
        Play(closeSound);
    }

    private void Play(AudioClip clip)
    {
        if (audioSource == null || clip == null)
            return;

        audioSource.Stop();
        audioSource.clip = clip;
        audioSource.Play();
    }
}