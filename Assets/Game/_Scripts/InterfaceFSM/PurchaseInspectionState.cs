using UnityEngine;
using UnityEngine.EventSystems;

// Новый режим FSM: устройство видно, но игрок не может переключать экраны
// и управлять игрой, пока PurchaseController завершает сделку.
public class PurchaseInspectionState : FsmState
{
    private readonly GameContext context;
    private readonly float zoom;

    public PurchaseInspectionState(GameContext context, FSM fsm, string id, float zoom)
        : base(fsm, id)
    {
        this.context = context;
        this.zoom = zoom;
    }

    public override void Enter()
    {
        if (context.DialogueInput != null)
            context.DialogueInput.DeactivateInputField();

        if (EventSystem.current != null &&
            EventSystem.current.currentSelectedGameObject != null)
            EventSystem.current.SetSelectedGameObject(null);

        SetSceneObjectActive(context.DialogueUI, false, "DialogueUI");
        SetSceneObjectActive(context.InspectionUI, true, "InspectionUI");
        // Сохраняем видимые объекты обычного экрана осмотра.
        // Внешние вызовы OpenDialogue/CloseDialogue блокирует InterfaceFSM.
        SetSceneObjectActive(context.ItemInteraction, true, "ItemInteraction");

        if (context.CameraController != null && context.InspectionCameraPoint != null)
            context.CameraController.SetTarget(context.InspectionCameraPoint, zoom);
        else
            Debug.LogError("PurchaseInspectionState: камера или точка осмотра уничтожена.");

        KeepInputLocked();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public override void Update()
    {
        // Здесь намеренно нет обработчиков переключения, планшета, паузы,
        // подтверждения или Escape. Выход инициирует только контроллер сделки.
        KeepInputLocked();
    }

    public override void Exit()
    {
        SetSceneObjectActive(context.InspectionUI, false, "InspectionUI");
        SetSceneObjectActive(context.ItemInteraction, false, "ItemInteraction");
        ReleaseInput();
    }

    private static void SetSceneObjectActive(GameObject target, bool active, string role)
    {
        if (target == null)
        {
            Debug.LogError($"PurchaseInspectionState: {role} уничтожен или не назначен.");
            return;
        }

        if (target.activeSelf != active)
            target.SetActive(active);
    }

    public void KeepInputLocked()
    {
        if (PlayerInput.Instance == null || PlayerInput.Instance.Input == null)
            return;

        var input = PlayerInput.Instance.Input;
        if (input.Gameplay.enabled || input.UI.enabled)
            input.Disable();
    }

    public void ReleaseInput()
    {
        if (PlayerInput.Instance == null || PlayerInput.Instance.Input == null)
            return;

        PlayerInput.Instance.Input.UI.Disable();
        PlayerInput.Instance.Input.Gameplay.Enable();
    }
}
