using UnityEngine;

// Этот компонент остаётся на обычном Canvas/объекте меню, а не на
// постоянном загрузчике. После возврата новый экземпляр работает так же.
public class MenuButtons : MonoBehaviour
{
    public void Play()
    {
        if (SceneFlow.Instance != null)
            SceneFlow.Instance.StartGame();
        else
            Debug.LogError("MenuButtons: добавь SceneFlow в сцену меню.", this);
    }

    public void Quit()
    {
        Application.Quit();
    }
}
