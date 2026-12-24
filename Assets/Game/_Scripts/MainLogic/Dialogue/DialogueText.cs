using System.Collections;
using TMPro;
using UnityEngine;

public class DialogueText : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TMP_Text text;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip typingSound;

    [Header("Typing")]
    [Min(0f)]
    [SerializeField] private float characterDelay = 0.035f;

    [Min(0f)]
    [SerializeField] private float punctuationDelay = 0.15f;

    private Coroutine typingCoroutine;
    private bool isTyping;
    private bool blockedByShutters;

    public bool IsBlockedByShutters => blockedByShutters;

    public void ShowText(string message)
    {
        if (blockedByShutters || text == null)
            return;

        StopTyping();

        text.text = message ?? string.Empty;
        text.maxVisibleCharacters = 0;
        text.ForceMeshUpdate();

        int characterCount = text.textInfo.characterCount;
        if (characterCount == 0)
            return;

        isTyping = true;
        typingCoroutine = StartCoroutine(TypeText(characterCount));
    }

    private IEnumerator TypeText(int characterCount)
    {
        for (int i = 0; i < characterCount; i++)
        {
            text.maxVisibleCharacters = i + 1;
            char currentChar = text.textInfo.characterInfo[i].character;

            if (audioSource != null && typingSound != null &&
                !char.IsWhiteSpace(currentChar))
            {
                audioSource.PlayOneShot(typingSound);
            }

            float delay = characterDelay;
            if (currentChar == '.' || currentChar == ',' ||
                currentChar == '!' || currentChar == '?')
            {
                delay += punctuationDelay;
            }

            yield return new WaitForSeconds(delay);
        }

        isTyping = false;
        typingCoroutine = null;
    }

    public void SkipText()
    {
        if (!isTyping || text == null)
            return;

        StopTyping();
        text.maxVisibleCharacters = text.textInfo.characterCount;
    }

    public void SetBlockedByShutters(bool blocked)
    {
        blockedByShutters = blocked;

        if (!blocked)
            return;

        StopTyping();

        if (text != null)
        {
            text.text = string.Empty;
            text.maxVisibleCharacters = 0;
        }
    }

    private void StopTyping()
    {
        if (typingCoroutine != null)
        {
            StopCoroutine(typingCoroutine);
            typingCoroutine = null;
        }

        isTyping = false;
    }
}
