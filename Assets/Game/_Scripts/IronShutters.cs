using UnityEngine;

public class IronShutters : MonoBehaviour
{
    [SerializeField] private Animator animator;

    private static readonly int Closed = Animator.StringToHash("Closed");

    public bool IsConfigured => animator != null;

    public void Close()
    {
        animator.SetBool(Closed, true);
    }

    public void Open()
    {
        animator.SetBool(Closed, false);
    }
}