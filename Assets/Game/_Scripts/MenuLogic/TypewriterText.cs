using TMPro;
using UnityEngine;

public class TypewriterText : MonoBehaviour
{
    [SerializeField] private TMP_Text text;

    [TextArea(3, 10)]
    [SerializeField] private string message;

    public void Launch()
    {
        Launch(message);
    }

    public void Launch(string value)
    {
        if (text == null)
            return;

        text.text = value;
        text.maxVisibleCharacters = int.MaxValue;
    }
}