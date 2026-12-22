using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(TMP_InputField))]
public class DialogueInputField : MonoBehaviour
{
    [SerializeField] private TMP_InputField _inputField;

    private GameInputAction input;
    private bool editing;

    private enum ExitMode { None, Send, KeepDraft }
    private ExitMode pendingExit;

    private void Awake()
    {
        if (_inputField == null)
            _inputField = GetComponent<TMP_InputField>();
    }

    private void OnEnable()
    {
        // Не откатываем текст при нажатии Escape.
        _inputField.restoreOriginalTextOnEscape = false;
        _inputField.onFocusSelectAll = false;
        _inputField.onSelect.AddListener(OnInputSelected);
        _inputField.onDeselect.AddListener(OnInputDeselected);
    }

    private void OnInputSelected(string _)
    {
        if (editing)
            return;

        input = PlayerInput.Instance?.Input;
        if (input == null)
        {
            Debug.LogError("DialogueInputField: PlayerInput не инициализирован.", this);
            return;
        }

        pendingExit = ExitMode.None;
        editing = true;

        input.UI.Confirm.performed += OnConfirm;
        input.UI.Leave.performed += OnLeave;

        input.Gameplay.Disable();
        input.UI.Enable();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnConfirm(InputAction.CallbackContext _)
    {
        if (editing && pendingExit == ExitMode.None)
            pendingExit = ExitMode.Send;
    }

    private void OnLeave(InputAction.CallbackContext _)
    {
        if (editing)
            pendingExit = ExitMode.KeepDraft;
    }

    private void LateUpdate()
    {
        if (pendingExit == ExitMode.None)
            return;

        // Даём TextMeshPro обработать ввод за этот кадр.
        bool send = pendingExit == ExitMode.Send;
        pendingExit = ExitMode.None;
        string message = send ? _inputField.text : null;

        _inputField.DeactivateInputField();

        var eventSystem = EventSystem.current;
        if (eventSystem != null &&
            eventSystem.currentSelectedGameObject == _inputField.gameObject)
        {
            eventSystem.SetSelectedGameObject(null);
        }

        EndEditing();

        if (!send)
            return;

        _inputField.SetTextWithoutNotify(string.Empty);

        if (!string.IsNullOrWhiteSpace(message))
            ServiceLocator.Instance.Get<DialogueManager>().ProcessMessage(message);
    }

    private void OnInputDeselected(string _)
    {
        EndEditing();
    }

    private void EndEditing()
    {
        if (!editing)
            return;

        editing = false;

        input.UI.Confirm.performed -= OnConfirm;
        input.UI.Leave.performed -= OnLeave;
        input.UI.Disable();
        input.Gameplay.Enable();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnDisable()
    {
        _inputField.onSelect.RemoveListener(OnInputSelected);
        _inputField.onDeselect.RemoveListener(OnInputDeselected);

        pendingExit = ExitMode.None;
        EndEditing();
    }
}