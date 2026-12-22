using UnityEngine;

[DisallowMultipleComponent]
public class ClientAppearanceGenerator : MonoBehaviour
{
    [SerializeField] private ClientAppearanceSprites sprites;
    [SerializeField] private SpriteRenderer headRenderer;
    [SerializeField] private SpriteRenderer torsoRenderer;

    private static Sprite lastHead;

    

    public void GenerateAppearance()
    {
        if (sprites == null || headRenderer == null ||
            torsoRenderer == null || headRenderer == torsoRenderer)
        {
            Debug.LogWarning(
                "ClientAppearanceGenerator: назначь набор спрайтов и два разных SpriteRenderer.",
                this
            );
            return;
        }

        Sprite head = sprites.PickHead(lastHead);
        Sprite torso = sprites.PickTorso();

        if (head == null || torso == null)
        {
            Debug.LogWarning(
                "Нужны минимум две разные головы и один торс.",
                this
            );
            return;
        }

        headRenderer.sprite = head;
        torsoRenderer.sprite = torso;

        lastHead = head;
    }
}