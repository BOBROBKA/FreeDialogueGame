using UnityEngine;

public class PlayerInput : MonoBehaviour, IService
{
    public static PlayerInput Instance { get; private set; }
    public GameInputAction Input { get; private set; }

    private static bool InputAllowed =>
        !SceneFlow.BlocksGameplay && !DefeatSequence.IsDefeated;

    public void Init()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        if (Input == null)
            Input = new GameInputAction();
        RestoreForNewScene();
    }

    public void RestoreForNewScene()
    {
        if (Input == null)
            return;
        Input.Disable();
        if (InputAllowed)
            Input.Gameplay.Enable();
    }

    private void OnEnable()
    {
        if (Instance == this)
            RestoreForNewScene();
    }

    private void OnDisable()
    {
        Input?.Disable();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        if (Input != null)
        {
            Input.Disable();
            Input.Dispose();
            Input = null;
        }
    }

    public static bool isSwitchForward() =>
        InputAllowed && Instance != null && Instance.Input != null &&
        Instance.Input.Gameplay.SwitchForward.triggered;

    public static bool isSwitchBack() =>
        InputAllowed && Instance != null && Instance.Input != null &&
        Instance.Input.Gameplay.SwitchBack.triggered;

    public static bool isPause() =>
        InputAllowed && Instance != null && Instance.Input != null &&
        Instance.Input.Gameplay.Pause.triggered;

    public static bool isLeave() =>
        InputAllowed && Instance != null && Instance.Input != null &&
        Instance.Input.UI.Leave.triggered;
}
