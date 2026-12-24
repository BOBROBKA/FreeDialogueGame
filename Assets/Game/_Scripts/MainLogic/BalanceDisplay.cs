using System;
using System.Collections;
using TMPro;
using UnityEngine;

public class BalanceDisplay : MonoBehaviour
{
    [SerializeField] private Bank bank;
    [SerializeField] private TMP_Text balanceText;

    [Header("Counter")]
    [Min(0.05f)] [SerializeField] private float debitDuration = 1.0f;
    [Min(0.05f)] [SerializeField] private float creditDuration = 1.0f;
    [Range(1f, 60f)] [SerializeField] private float ticksPerSecond = 30f;

    [Header("Tick sound")]
    [SerializeField] private AudioSource tickAudioSource;
    [SerializeField] private AudioClip debitTick;
    [SerializeField] private AudioClip creditTick;
    [Range(0.1f, 3f)] [SerializeField] private float debitStartPitch = 1.3f;
    [Range(0.1f, 3f)] [SerializeField] private float debitEndPitch = 0.65f;
    [Range(0.1f, 3f)] [SerializeField] private float creditStartPitch = 0.7f;
    [Range(0.1f, 3f)] [SerializeField] private float creditEndPitch = 1.6f;
    [Range(0f, 1f)] [SerializeField] private float tickVolume = 0.8f;

    private Coroutine counter;
    private int displayedBalance;
    private bool subscribed;
    public bool IsAnimating { get; private set; }

    public bool IsConfiguredFor(Bank candidate) =>
        bank != null && bank == candidate && balanceText != null;

    private void OnEnable()
    {
        if (bank == null || balanceText == null)
        {
            Debug.LogError("BalanceDisplay: назначь банк и текст.", this);
            return;
        }

        bank.BalanceChanged += ShowBalance;
        subscribed = true;
        SetNumber(bank.Balance);
    }

    private void OnDisable()
    {
        if (subscribed && bank != null)
            bank.BalanceChanged -= ShowBalance;
        subscribed = false;
        StopCounter(true);
    }

    private void SetNumber(int value)
    {
        displayedBalance = value;
        if (balanceText != null)
            balanceText.text = $"Баланс: {value}";
    }

    private void ShowBalance(int value)
    {
        if (!isActiveAndEnabled || balanceText == null)
            return;

        StopCounter(true);
        if (displayedBalance == value)
            return;

        IsAnimating = true;
        counter = StartCoroutine(AnimateBalance(displayedBalance, value));
    }

    private IEnumerator AnimateBalance(int from, int to)
    {
        bool debit = to < from;
        long distance = Math.Abs((long)to - from);
        float duration = Mathf.Max(0.05f, debit ? debitDuration : creditDuration);
        float rate = Mathf.Clamp(ticksPerSecond, 1f, 60f);
        // Для больших сумм число шагов ограничено: звук следует каждому
        // отображённому числу, но сотни звуков не звучат в один кадр.
        int steps = (int)Math.Min(distance,
            Math.Max(1L, (long)Math.Ceiling(duration * rate)));
        float delay = duration / steps;
        float startPitch = debit ? Mathf.Max(debitStartPitch, debitEndPitch)
            : Mathf.Min(creditStartPitch, creditEndPitch);
        float endPitch = debit ? Mathf.Min(debitStartPitch, debitEndPitch)
            : Mathf.Max(creditStartPitch, creditEndPitch);
        AudioClip clip = debit ? debitTick : creditTick;

        for (int step = 1; step <= steps; step++)
        {
            yield return new WaitForSecondsRealtime(delay);

            long progress = distance * step / steps;
            int value = (int)(debit ? (long)from - progress : (long)from + progress);
            SetNumber(value);

            float t = steps == 1 ? 1f : (float)(step - 1) / (steps - 1);
            PlayTick(clip, Mathf.Lerp(startPitch, endPitch, t));
        }

        IsAnimating = false;
        counter = null;
    }

    private void PlayTick(AudioClip clip, float pitch)
    {
        if (tickAudioSource == null || clip == null)
            return;

        // Один отдельный AudioSource для счётчика; короткий звук перезапускается
        // с новым pitch, не давая десяткам хвостов наложиться друг на друга.
        tickAudioSource.Stop();
        tickAudioSource.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        tickAudioSource.PlayOneShot(clip, tickVolume);
    }

    private void StopCounter(bool stopSound)
    {
        if (counter != null)
            StopCoroutine(counter);

        counter = null;
        IsAnimating = false;
        if (stopSound && tickAudioSource != null)
            tickAudioSource.Stop();
    }
}
