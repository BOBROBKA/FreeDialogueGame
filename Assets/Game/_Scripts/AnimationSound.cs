using UnityEngine;

public class AnimationSound : MonoBehaviour
{
    [SerializeField] private AudioSource audioSource;

    public void PlaySound()
    {
        if (audioSource != null)
            audioSource.Play();
    }
}