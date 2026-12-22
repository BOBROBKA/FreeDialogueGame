using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public class SecurityCallButton : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [Header("Links")]
    [SerializeField] private PurchaseController visitController;
    [SerializeField] private SpriteRenderer buttonTop;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip pressSound;

    [Header("Hover")]
    [SerializeField] private Color hoverColor = Color.red;
    [SerializeField] private bool blinkOnHover = true;
    [Min(0.1f)]
    [SerializeField] private float blinkHz = 3f;

    private Animator animator;
    private Color idleColor;
    private bool hovered;
    private bool initialized;
    private float hoverStartTime;

    private static readonly int Press = Animator.StringToHash("press");

    private void Awake()
    {
        animator = GetComponent<Animator>();

        if (buttonTop == null || animator == null)
        {
            Debug.LogError(
                "SecurityCallButton: назначь Button Top и добавь Animator.",
                this
            );

            enabled = false;
            return;
        }

        idleColor = buttonTop.color;
        initialized = true;
    }

    private void LateUpdate()
    {
        if (!hovered || visitController == null ||
            visitController.IsVisitBusy)
        {
            buttonTop.color = idleColor;
            return;
        }

        if (!blinkOnHover)
        {
            buttonTop.color = hoverColor;
            return;
        }

        float elapsed = Time.unscaledTime - hoverStartTime;
        float phase = Mathf.Repeat(elapsed * blinkHz, 1f);

        buttonTop.color = phase < 0.5f
            ? hoverColor
            : idleColor;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!isActiveAndEnabled || hovered)
            return;

        hovered = true;
        hoverStartTime = Time.unscaledTime;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;

        if (initialized)
            buttonTop.color = idleColor;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!isActiveAndEnabled ||
            eventData.button != PointerEventData.InputButton.Left ||
            visitController == null ||
            visitController.IsVisitBusy)
            return;

        if (!visitController.TryCallSecurity(out string error))
        {
            Debug.LogWarning(error, this);
            return;
        }

        animator.SetTrigger(Press);

        if (audioSource != null && pressSound != null)
            audioSource.PlayOneShot(pressSound);
    }

    private void OnDisable()
    {
        hovered = false;

        if (initialized && buttonTop != null)
            buttonTop.color = idleColor;
    }
}