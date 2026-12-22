using UnityEngine;

[CreateAssetMenu(
    fileName = "ClientAppearanceSprites",
    menuName = "Game/NPC/Appearance Sprites")]
public class ClientAppearanceSprites : ScriptableObject
{
    [SerializeField] private Sprite[] heads = new Sprite[4];
    [SerializeField] private Sprite[] torsos = new Sprite[4];

    public Sprite PickHead(Sprite excluded = null)
    {
        return PickSprite(heads, excluded);
    }

    public Sprite PickTorso()
    {
        return PickSprite(torsos);
    }

    private static Sprite PickSprite(
        Sprite[] sprites, Sprite excluded = null)
    {
        if (sprites == null)
            return null;

        int count = 0;

        foreach (Sprite sprite in sprites)
        {
            if (sprite != null && sprite != excluded)
                count++;
        }

        if (count == 0)
            return null;

        int index = Random.Range(0, count);

        foreach (Sprite sprite in sprites)
        {
            if (sprite == null || sprite == excluded)
                continue;

            if (index == 0)
                return sprite;

            index--;
        }

        return null;
    }
}