using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Постоянный объект загрузки, отдельный от Canvas главного меню.
public class SceneFlow : MonoBehaviour
{
    public static SceneFlow Instance { get; private set; }
    public static bool BlocksGameplay => Instance != null && Instance.busy;

    [Header("Scene names (Build Profiles)")]
    [SerializeField] private string menuScene = "MainMenu";
    [SerializeField] private string gameScene = "SampleScene";

    [Header("Persistent loading Canvas")]
    [SerializeField] private GameObject loadingOverlay;
    [SerializeField] private TMP_Text statusText;

    [Header("Readiness")]
    [Min(1f)] [SerializeField] private float llmReadyTimeout = 150f;
    [Min(1f)] [SerializeField] private float llmWarmupTimeout = 135f;
    [Min(0f)] [SerializeField] private float failureMessageDuration = 3f;

    private bool busy;
    private GameObject loadingHost;
    private Canvas loadingCanvas;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // После возврата новый Menu создаёт свой экземпляр. Если его
            // LoadingOverlay — соседний объект, скрываем и его, но не меню.
            if (loadingOverlay != null && loadingOverlay != gameObject &&
                loadingOverlay != Instance.loadingOverlay &&
                !transform.IsChildOf(loadingOverlay.transform))
                loadingOverlay.SetActive(false);

            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // DontDestroyOnLoad работает только на корневых GameObject.
        if (loadingOverlay == gameObject ||
            loadingOverlay != null && transform.IsChildOf(loadingOverlay.transform))
        {
            Debug.LogError("SceneFlow: Loading Overlay должен быть отдельным Canvas или Panel, не содержащим сам SceneFlow.", this);
            loadingOverlay = null;
        }

        transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        PreparePersistentOverlay();
        SetOverlay(false);
    }

    private void PreparePersistentOverlay()
    {
        if (loadingOverlay == null)
            return;

        if (statusText != null && statusText.gameObject != loadingOverlay &&
            !statusText.transform.IsChildOf(loadingOverlay.transform))
            Debug.LogWarning("SceneFlow: Status Text должен находиться внутри Loading Overlay, иначе текст выгрузится вместе с меню.", this);

        // Независимый корневой Screen Space Overlay Canvas: он не
        // зависит от камеры Menu и не выгружается при активации Game.
        loadingCanvas = loadingOverlay.GetComponent<Canvas>();
        if (loadingCanvas != null)
        {
            loadingHost = loadingOverlay;
            loadingHost.transform.SetParent(null, false);
        }
        else
        {
            // В Inspector можно передать обычную Panel внутри Canvas меню.
            // Перемещаем только эту панель, а не весь Canvas/кнопки меню.
            RectTransform panel = loadingOverlay.GetComponent<RectTransform>();
            if (panel == null)
            {
                Debug.LogError("SceneFlow: Loading Overlay должен быть Canvas или UI Panel с RectTransform.", this);
                return;
            }

            CanvasScaler previousScaler = loadingOverlay.GetComponentInParent<CanvasScaler>(true);
            loadingHost = new GameObject("[PERSISTENT LOADING CANVAS]",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            loadingCanvas = loadingHost.GetComponent<Canvas>();
            CanvasScaler scaler = loadingHost.GetComponent<CanvasScaler>();
            if (previousScaler != null)
                CopyScaler(previousScaler, scaler);

            panel.SetParent(loadingHost.transform, false);
            panel.localScale = Vector3.one;
            panel.localRotation = Quaternion.identity;
            Stretch(panel);

            // Вложенные Canvas не должны перекрывать порядок своего
            // постоянного корневого Canvas собственной сортировкой.
            foreach (Canvas nestedCanvas in loadingOverlay.GetComponentsInChildren<Canvas>(true))
                nestedCanvas.overrideSorting = false;
        }

        loadingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        loadingCanvas.worldCamera = null;
        loadingCanvas.sortingOrder = 32767;
        loadingCanvas.targetDisplay = 0;
        loadingCanvas.enabled = true;
        if (loadingHost.GetComponent<GraphicRaycaster>() == null)
            loadingHost.AddComponent<GraphicRaycaster>();

        // Даже если у авторского LoadingOverlay прозрачный фон, игровая
        // сцена не будет просвечивать. Существующий дизайн остаётся сверху.
        var backdrop = new GameObject("[Loading Backdrop]",
            typeof(RectTransform), typeof(UnityEngine.UI.Image));
        var rect = (RectTransform)backdrop.transform;
        rect.SetParent(loadingHost.transform, false);
        rect.SetAsFirstSibling();
        Stretch(rect);
        Image image = backdrop.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = true;

        CanvasGroup group = loadingHost.GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.alpha = 1f;
            group.blocksRaycasts = true;
        }

        DontDestroyOnLoad(loadingHost);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void CopyScaler(CanvasScaler source, CanvasScaler target)
    {
        target.uiScaleMode = source.uiScaleMode;
        target.referenceResolution = source.referenceResolution;
        target.screenMatchMode = source.screenMatchMode;
        target.matchWidthOrHeight = source.matchWidthOrHeight;
        target.scaleFactor = source.scaleFactor;
        target.referencePixelsPerUnit = source.referencePixelsPerUnit;
        target.physicalUnit = source.physicalUnit;
        target.fallbackScreenDPI = source.fallbackScreenDPI;
        target.defaultSpriteDPI = source.defaultSpriteDPI;
        target.dynamicPixelsPerUnit = source.dynamicPixelsPerUnit;
    }

    public void StartGame()
    {
        if (busy)
            return;
        if (loadingOverlay == null || loadingHost == null || loadingCanvas == null)
        {
            Debug.LogError("SceneFlow: назначь отдельный Loading Overlay — Canvas или полноэкранную UI Panel.", this);
            return;
        }
        if (!Application.CanStreamedLevelBeLoaded(gameScene))
        {
            Debug.LogError($"SceneFlow: сцена {gameScene} не включена в Build Profiles.");
            return;
        }

        StartCoroutine(StartGameRoutine());
    }

    public void ReturnToMenu()
    {
        if (busy)
            return;
        if (!Application.CanStreamedLevelBeLoaded(menuScene))
        {
            Debug.LogError($"SceneFlow: сцена {menuScene} не включена в Build Profiles.");
            return;
        }

        StartCoroutine(ReturnToMenuRoutine());
    }

    private IEnumerator StartGameRoutine()
    {
        busy = true;
        Time.timeScale = 1f;
        Debug.Log($"[LLM][SceneFlow] Start game: menu={menuScene}; game={gameScene}; " +
            $"ready timeout={llmReadyTimeout}s; warmup timeout={llmWarmupTimeout}s", this);
        SetOverlay(true, "Загрузка игры…");
        LockPlayerInput();
        yield return null; // даём Canvas отрисоваться до запуска сцены

        AsyncOperation operation = SceneManager.LoadSceneAsync(gameScene, LoadSceneMode.Single);
        // Не устанавливаем allowSceneActivation=false: LLM запускается в Awake игры.
        if (operation == null)
        {
            yield return FailAndReturn("Не удалось загрузить сцену игры.");
            yield break;
        }

        while (!operation.isDone)
        {
            if (statusText != null)
                statusText.text = $"Загрузка сцены: {Mathf.RoundToInt(operation.progress / 0.9f * 100f)}%";
            LockPlayerInput();
            yield return null;
        }

        Debug.Log($"[LLM][SceneFlow] Game scene activated: {SceneManager.GetActiveScene().name}", this);
        SetOverlay(true, "Загрузка языковой модели…");
        float start = Time.realtimeSinceStartup;
        float warmupStarted = -1f;
        LLMClassifier classifier = null;
        float lastLogged = -10f;

        while (true)
        {
            if (classifier == null)
            {
                classifier = FindFirstObjectByType<LLMClassifier>();
                if (classifier != null)
                    Debug.Log("[LLM][SceneFlow] LLMClassifier found; awaiting readiness.", this);
            }

            float elapsed = Time.realtimeSinceStartup - start;
            if (elapsed - lastLogged >= 5f)
            {
                Debug.Log($"[LLM][SceneFlow] Waiting {elapsed:F1}s; found={classifier != null}; " +
                    $"ready={classifier != null && classifier.IsReady}; " +
                    $"finished={classifier != null && classifier.InitializationFinished}; " +
                    $"warming={classifier != null && classifier.IsWarmingUp}", this);
                lastLogged = elapsed;
            }

            LockPlayerInput();
            if (classifier != null && classifier.IsReady)
            {
                Debug.Log($"[LLM][SceneFlow] Ready; opening game after {elapsed:F2}s.", this);
                busy = false;
                SetOverlay(false);
                RestoreGameplayInput();
                yield break;
            }

            if (classifier != null && classifier.InitializationFinished)
            {
                string error = classifier.InitializationError;
                yield return FailAndReturn(string.IsNullOrWhiteSpace(error)
                    ? "Не удалось запустить языковую модель." : error);
                yield break;
            }

            float now = Time.realtimeSinceStartup;
            if (classifier != null && classifier.IsWarmingUp)
            {
                if (warmupStarted < 0f)
                {
                    warmupStarted = now;
                    SetOverlay(true, "Прогрев языковой модели…");
                }

                // Для загрузки весов и первого inference отдельные таймауты.
                // Не отнимаем у прогрева время, потраченное на запуск сервера.
                if (now - warmupStarted >= llmWarmupTimeout)
                {
                    yield return FailAndReturn("Превышено время прогрева модели.");
                    yield break;
                }
            }
            else if (now - start >= llmReadyTimeout)
            {
                yield return FailAndReturn("Превышено время ожидания модели.");
                yield break;
            }

            yield return null;
        }
    }

    private IEnumerator FailAndReturn(string reason)
    {
        Debug.LogError($"[LLM][SceneFlow] Failing and returning: {reason}", this);
        SetOverlay(true, reason + "\nВозврат в главное меню…");
        if (failureMessageDuration > 0f)
            yield return new WaitForSecondsRealtime(failureMessageDuration);

        if (!Application.CanStreamedLevelBeLoaded(menuScene))
        {
            SetOverlay(true, reason + "\nДобавь сцену меню в Build Profiles.");
            busy = false;
            yield break;
        }

        yield return ReturnToMenuRoutine();
    }

    private IEnumerator ReturnToMenuRoutine()
    {
        busy = true;
        Time.timeScale = 1f;
        SetOverlay(true, "Возврат в главное меню…");
        LockPlayerInput();
        yield return null;

        // Сначала останавливаем текущую модель, затем выгружаем Game.
        LLMClassifier classifier = FindFirstObjectByType<LLMClassifier>();
        if (classifier != null)
            classifier.StopSession();

        AsyncOperation operation = SceneManager.LoadSceneAsync(menuScene, LoadSceneMode.Single);
        if (operation == null)
        {
            Debug.LogError("SceneFlow: не удалось открыть главное меню.");
            SetOverlay(false);
            busy = false;
            yield break;
        }

        yield return operation;
        // PlayerInput — постоянный игровой объект. На меню его карты не нужны,
        // сценовый EventSystem меню работает на своём UI Input Module.
        LockPlayerInput();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        busy = false;
        SetOverlay(false);
    }

    private void LateUpdate()
    {
        // Пока загрузка/прогрев не завершены, не позволяем другим
        // сценовым callbacks скрыть наш независимый экран загрузки.
        if (busy)
            EnsureOverlayVisible();

        // DialogueInputField и другие callbacks иногда включают карты.
        if (busy || SceneManager.GetActiveScene().name == menuScene)
            LockPlayerInput();
    }

    private void SetOverlay(bool show, string message = null)
    {
        if (show)
            EnsureOverlayVisible();
        else if (loadingHost != null)
            loadingHost.SetActive(false);

        if (statusText != null && message != null)
            statusText.text = message;
    }

    private void EnsureOverlayVisible()
    {
        if (loadingHost == null || loadingOverlay == null || loadingCanvas == null)
            return;

        if (!loadingHost.activeSelf)
            loadingHost.SetActive(true);
        if (!loadingOverlay.activeSelf)
            loadingOverlay.SetActive(true);
        if (!loadingCanvas.enabled)
            loadingCanvas.enabled = true;
    }

    private static void LockPlayerInput()
    {
        if (PlayerInput.Instance != null && PlayerInput.Instance.Input != null)
            PlayerInput.Instance.Input.Disable();
    }

    private static void RestoreGameplayInput()
    {
        if (PlayerInput.Instance != null && PlayerInput.Instance.Input != null)
        {
            PlayerInput.Instance.Input.UI.Disable();
            PlayerInput.Instance.Input.Gameplay.Enable();
        }
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        Instance = null;
        if (loadingHost != null)
            Destroy(loadingHost);
    }
}
