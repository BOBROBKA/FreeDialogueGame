using UnityEngine;

public class GameEntryPoint : MonoBehaviour
{
    public void Awake()
    {
        Debug.Log($"[LLM][Entry] GameEntryPoint.Awake: scene={gameObject.scene.name}; " +
            $"active={gameObject.activeInHierarchy}; dataPath={Application.dataPath}", this);
        try
        {
            InitializeServices();
        }
        catch (System.Exception e)
        {
            Debug.LogError("[LLM][Entry] Service initialization exception: " + e, this);
            throw;
        }
    }

    private void InitializeServices()
    {
        if (CoroutineUtility.Instance == null)
            new GameObject("[COROUTINES]").AddComponent<CoroutineUtility>();

        if (PlayerInput.Instance == null)
            new GameObject("[INPUT_MANAGER]").AddComponent<PlayerInput>().Init();

        if (ServiceLocator.Instance == null)
            new GameObject("[SERVICE_LOCATOR]").AddComponent<ServiceLocator>();

        var locator = ServiceLocator.Instance;
        locator.Forget<LLMClassifier>();
        locator.Forget<DialogueManager>();
        LLMClassifier classifier = FindFirstObjectByType<LLMClassifier>();
        DialogueManager dialogue = FindFirstObjectByType<DialogueManager>();
        Debug.Log($"[LLM][Entry] Services found: LLMClassifier={classifier != null}, DialogueManager={dialogue != null}", this);
        locator.Register<LLMClassifier>(classifier);
        locator.Register<DialogueManager>(dialogue);
        Debug.Log("[LLM][Entry] Service registrations finished.", this);

        // При повторном входе старый PlayerInput уже существует:
        // он был выключен на меню; при прямом запуске Game в Editor включаем Gameplay.
        PlayerInput.Instance.RestoreForNewScene();
    }
}
