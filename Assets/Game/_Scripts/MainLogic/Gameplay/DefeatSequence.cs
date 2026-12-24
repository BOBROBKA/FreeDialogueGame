using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DefeatSequence : MonoBehaviour
{
    [Header("Defeat screen")]
    [SerializeField] private GameObject defeatOverlay;
    [SerializeField] private TypewriterText defeatText;
    [SerializeField] private string menuScene = "MainMenu";
    [SerializeField] private string reason =
        "Задержан за сбыт нелегального товара";

    [Header("Audio")]
    [SerializeField] private AudioSource soundSource;
    [SerializeField] private AudioClip arrestSound;

    [Range(0f, 1f)]
    [SerializeField] private float volume = 1f;

    [SerializeField] private AudioSource existingAlarmSource;

    [Header("Timing")]
    [Min(0f)]
    [SerializeField] private float beforeSoundDelay = 0f;

    [Min(0f)]
    [SerializeField] private float shakeDuration = 1.2f;

    [Min(0f)]
    [SerializeField] private float beforeBlackDelay = 0.05f;

    [Header("Camera shake")]
    [SerializeField] private CameraController cameraController;
    [SerializeField] private Transform cameraTransform;

    [Min(0f)]
    [SerializeField] private float shakeStrength = 0.12f;

    [Header("Final impact")]
    [SerializeField] private AudioClip impactSound;

    [Range(0f, 1f)]
    [SerializeField] private float impactVolume = 1f;

    [SerializeField] private Vector2 impactOffset =
        new Vector2(0.35f, -0.25f);

    [SerializeField] private float impactRotation = -8f;

    private bool running;
    private bool blackShown;
    private bool returning;
    private bool shaking;
    private bool cameraWasEnabled;

    private Vector3 cameraOrigin;
    private Quaternion cameraOriginRotation;

    public static bool IsDefeated { get; private set; }

    private void Awake()
    {
        IsDefeated = false;

        if (defeatOverlay != null)
            defeatOverlay.SetActive(false);
    }

    public void BeginDefeat()
    {
        BeginDefeat(reason);
    }

    public void BeginDefeat(string customReason)
    {
        if (running)
            return;

        running = true;
        IsDefeated = true;

        LockInput();

        if (cameraTransform == null && cameraController != null)
            cameraTransform = cameraController.transform;

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        StartCoroutine(DefeatRoutine(
            string.IsNullOrWhiteSpace(customReason) ? reason : customReason
        ));
    }

    private IEnumerator DefeatRoutine(string customReason)
    {
        if (beforeSoundDelay > 0f)
            yield return new WaitForSecondsRealtime(beforeSoundDelay);

        float clipDuration = 0f;

        if (soundSource != null && arrestSound != null)
        {
            soundSource.PlayOneShot(arrestSound, volume);

            clipDuration = arrestSound.length /
                Mathf.Max(0.01f, Mathf.Abs(soundSource.pitch));
        }

        float actualShakeDuration = clipDuration > 0f
            ? Mathf.Min(shakeDuration, clipDuration)
            : shakeDuration;

        float delay = Mathf.Max(
            0f, clipDuration - actualShakeDuration
        );

        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        yield return ShakeCamera(actualShakeDuration);

        // Резкий финальный рывок.
        TriggerImpact();

        // Камера остаётся в смещённом положении до затемнения.
        // Минимум один кадр, чтобы рывок был виден.
        yield return new WaitForSecondsRealtime(
            Mathf.Max(0.01f, beforeBlackDelay)
        );

        if (defeatOverlay != null)
            defeatOverlay.SetActive(true);
        else
            Debug.LogError(
                "DefeatSequence: не назначен Defeat Overlay.",
                this
            );

        // Возвращаем камеру, когда она уже скрыта чёрным экраном.
        RestoreCamera();

        if (existingAlarmSource != null)
            existingAlarmSource.Stop();

        blackShown = true;

        if (defeatText != null)
            defeatText.Launch(customReason);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void TriggerImpact()
    {
        if (soundSource != null && impactSound != null)
            soundSource.PlayOneShot(impactSound, impactVolume);

        if (cameraTransform == null)
            return;

        CaptureCamera();

        cameraTransform.position = cameraOrigin +
            new Vector3(impactOffset.x, impactOffset.y, 0f);

        cameraTransform.rotation = cameraOriginRotation *
            Quaternion.Euler(0f, 0f, impactRotation);
    }

    private IEnumerator ShakeCamera(float duration)
    {
        if (duration <= 0f)
            yield break;

        if (cameraTransform == null)
        {
            yield return new WaitForSecondsRealtime(duration);
            yield break;
        }

        CaptureCamera();

        float elapsed = 0f;

        while (elapsed < duration && cameraTransform != null)
        {
            float fade = 1f -
                Mathf.Clamp01(elapsed / duration);

            Vector2 offset =
                Random.insideUnitCircle * shakeStrength * fade;

            cameraTransform.position = cameraOrigin +
                new Vector3(offset.x, offset.y, 0f);

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        RestoreCamera();
    }

    private void CaptureCamera()
    {
        cameraOrigin = cameraTransform.position;
        cameraOriginRotation = cameraTransform.rotation;

        cameraWasEnabled =
            cameraController != null &&
            cameraController.enabled;

        if (cameraController != null)
            cameraController.enabled = false;

        shaking = true;
    }

    private void RestoreCamera()
    {
        if (!shaking)
            return;

        shaking = false;

        if (cameraTransform != null)
        {
            cameraTransform.position = cameraOrigin;
            cameraTransform.rotation = cameraOriginRotation;
        }

        if (cameraController != null)
            cameraController.enabled = cameraWasEnabled;
    }

    private void LateUpdate()
    {
        if (running)
            LockInput();
    }

    private static void LockInput()
    {
        if (PlayerInput.Instance != null &&
            PlayerInput.Instance.Input != null)
        {
            PlayerInput.Instance.Input.Disable();
        }
    }

    public void ReturnToMenu()
    {
        if (!blackShown || returning)
            return;

        returning = true;

        if (SceneFlow.Instance != null)
        {
            SceneFlow.Instance.ReturnToMenu();
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(menuScene))
        {
            returning = false;
            Debug.LogError(
                $"Сцена {menuScene} отсутствует в Build Profiles."
            );
            return;
        }

        LLMClassifier classifier =
            FindFirstObjectByType<LLMClassifier>();

        if (classifier != null)
            classifier.StopSession();

        Time.timeScale = 1f;

        SceneManager.LoadSceneAsync(
            menuScene,
            LoadSceneMode.Single
        );
    }

    private void OnDisable()
    {
        RestoreCamera();
    }

    private void OnDestroy()
    {
        if (running)
            IsDefeated = false;
    }
}
