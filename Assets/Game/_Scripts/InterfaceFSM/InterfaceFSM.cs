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

        _fsm.AddState(inspectionState);
        _fsm.AddState(dialogueState);
        _fsm.AddState(tableteState);

        // AddState автоматически назначает первое состояние,
        // но не вызывает Enter().
        inspectionState.Enter();
    }

    private void Update()
    {
        _fsm.Update();
    }

    public void OpenDialogue()
    {
        _fsm.SetState("Dialogue");
    }

    public void CloseDialogue()
    {
        _fsm.SetState("Inspection");
    }
}

