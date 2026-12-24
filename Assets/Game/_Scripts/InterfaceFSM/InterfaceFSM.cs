using UnityEngine;

public class InterfaceFSM : MonoBehaviour
{
    [Header("Camera")]
    [SerializeField] private CameraController cameraController;
    [SerializeField] private Transform inspectionCameraPoint;
    [SerializeField] private Transform dialogueCameraPoint;

    [Header("UI")]
    [SerializeField] private GameObject inspectionUI;
    [SerializeField] private GameObject dialogueUI;
    [SerializeField] private TMPro.TMP_InputField dialogueInput;

    [Header("Interaction")]
    [SerializeField] private GameObject itemInteraction;
    [SerializeField] private Tablete tablete;

    private FSM _fsm;
    private PurchaseInspectionState purchaseInspectionState;
    private string stateBeforePurchase;
    private bool pendingCancellation;
    private bool viewFaulted;

    public bool IsPurchaseViewLocked =>
        _fsm != null && purchaseInspectionState != null &&
        _fsm.CurrentState == purchaseInspectionState;

    private void Awake()
    {
        GameContext context = new GameContext(
            cameraController,
            inspectionCameraPoint,
            dialogueCameraPoint,
            inspectionUI,
            dialogueUI,
            dialogueInput,
            itemInteraction,
            tablete
        );

        _fsm = new FSM();

        var inspectionState = new InspectionState(context, _fsm, InterfaceStatesIds.InspectionState(), 2.4f);
        var dialogueState = new DialogueState(context, _fsm, InterfaceStatesIds.DialogueState(), 2.4f);
        var tableteState = new TableteState(context, _fsm, InterfaceStatesIds.TableteState(), 2.4f);

        purchaseInspectionState = new PurchaseInspectionState(
            context, _fsm, InterfaceStatesIds.PurchaseInspectionState(), 2.4f);

        _fsm.AddState(inspectionState);
        _fsm.AddState(dialogueState);
        _fsm.AddState(tableteState);
        _fsm.AddState(purchaseInspectionState);

        // AddState автоматически назначает первое состояние,
        // но не вызывает Enter().
        if (ValidateSceneReferences())
            inspectionState.Enter();
    }

    private void Update()
    {
        if (_fsm == null || !ValidateSceneReferences())
            return;

        // OnDisable может вызываться во время выгрузки сцены. Переход
        // выполняем только на следующем живом кадре, а не в teardown.
        if (pendingCancellation)
        {
            pendingCancellation = false;
            CancelPurchaseView();
            return;
        }

        _fsm.Update();
    }

    public void OpenDialogue()
    {
        if (!IsPurchaseViewLocked && isActiveAndEnabled && _fsm != null &&
            ValidateSceneReferences())
            _fsm.SetState(InterfaceStatesIds.DialogueState());
    }

    public void CloseDialogue()
    {
        if (!IsPurchaseViewLocked && isActiveAndEnabled && _fsm != null &&
            ValidateSceneReferences())
            _fsm.SetState(InterfaceStatesIds.InspectionState());
    }


    // Отдельное состояние FSM, которое визуально использует окно осмотра.
    public bool BeginPurchaseView()
    {
        if (IsPurchaseViewLocked || !isActiveAndEnabled || _fsm == null ||
            _fsm.CurrentState == null || purchaseInspectionState == null ||
            !ValidateSceneReferences() ||
            PlayerInput.Instance == null || PlayerInput.Instance.Input == null)
            return false;

        stateBeforePurchase = _fsm.CurrentState.GetStateID();
        _fsm.SetState(InterfaceStatesIds.PurchaseInspectionState());
        return true;
    }

    private void LateUpdate()
    {
        // TMP может включить карты при потере фокуса. Состояние удерживает
        // блокировку также после остальных Update в этом кадре.
        if (IsPurchaseViewLocked && !pendingCancellation && !viewFaulted)
            purchaseInspectionState.KeepInputLocked();
    }

    // Вызывается только после завершения успешной смены посетителя.
    public void EndPurchaseView()
    {
        if (!IsPurchaseViewLocked || !isActiveAndEnabled ||
            !ValidateSceneReferences())
            return;

        pendingCancellation = false;
        stateBeforePurchase = null;
        _fsm.SetState(InterfaceStatesIds.InspectionState());
    }

    // Неуспешная сделка до смены посетителя: возвращаемся туда, откуда начали.
    public void CancelPurchaseView()
    {
        if (!IsPurchaseViewLocked || !isActiveAndEnabled ||
            !ValidateSceneReferences())
            return;

        pendingCancellation = false;
        string target = stateBeforePurchase ?? InterfaceStatesIds.InspectionState();
        stateBeforePurchase = null;
        _fsm.SetState(target);
    }

    // Без SetState/SetActive! Вызывается PurchaseController.OnDisable.
    // При простой деактивации компонента в живой сцене следующий Update
    // безопасно отменит режим. При выгрузке сцены Update уже не будет.
    public void RequestPurchaseViewCancellation()
    {
        if (!IsPurchaseViewLocked)
            return;

        pendingCancellation = true;
        purchaseInspectionState.ReleaseInput();
    }

    private bool ValidateSceneReferences()
    {
        if (viewFaulted)
            return false;

        // UnityEngine.Object использует собственное сравнение с null:
        // destroyed-объект тоже считаем отсутствующим.
        string missing = null;
        if (inspectionUI == null) missing = nameof(inspectionUI);
        else if (itemInteraction == null) missing = nameof(itemInteraction);
        else if (dialogueUI == null) missing = nameof(dialogueUI);
        else if (dialogueInput == null) missing = nameof(dialogueInput);
        else if (cameraController == null) missing = nameof(cameraController);
        else if (inspectionCameraPoint == null) missing = nameof(inspectionCameraPoint);
        else if (dialogueCameraPoint == null) missing = nameof(dialogueCameraPoint);
        else if (tablete == null) missing = nameof(tablete);

        if (missing == null)
            return true;

        viewFaulted = true;
        if (purchaseInspectionState != null && IsPurchaseViewLocked)
            purchaseInspectionState.ReleaseInput();

        Debug.LogError(
            $"InterfaceFSM: ссылка {missing} отсутствует или объект уничтожен. " +
            "Назначь постоянный объект сцены (не Visitor(Clone)). FSM остановлена.",
            this);
        return false;
    }

    private void OnDisable()
    {
        // Не оставляем общий PlayerInput отключённым при выгрузке сцены.
        if (IsPurchaseViewLocked)
            purchaseInspectionState.ReleaseInput();
    }

    private void OnEnable()
    {
        if (IsPurchaseViewLocked && !pendingCancellation && !viewFaulted)
            purchaseInspectionState.KeepInputLocked();
    }
}
