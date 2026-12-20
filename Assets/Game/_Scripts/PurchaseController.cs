using System.Collections;
using UnityEngine;

public class PurchaseController : MonoBehaviour
{
    [Header("Scene")]
    [SerializeField] private Bank bank;
    [SerializeField] private ClientGenerator clientGenerator;
    [SerializeField] private IronShutters shutters;
    [SerializeField] private DialogueText dialogueText;

    [Header("Sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip purchaseSound;

    [Header("Timing")]
    [Min(0f)] [SerializeField] private float closeDuration = 0.6f;
    [Min(0f)] [SerializeField] private float closedPause = 2f;
    [Min(0f)] [SerializeField] private float openDuration = 0.6f;
    [Min(0f)] [SerializeField] private float dismissReplyDelay = 0.6f;

    private bool busy;

    public bool TryPurchase(ShopClient client, out string error)
    {
        if (!CanChangeClient(client, out error))
            return false;

        if (bank == null)
        {
            Debug.LogError("PurchaseController: назначь Bank в Inspector.", this);
            error = "Не удалось провести покупку.";
            return false;
        }

        int price = client.Item.OfferedPrice;
        string serial = client.Item.SerialNumber;
        bool boughtStolen = client.GetStatus() == ImplantStatus.Stolen;

        busy = true;
        if (!bank.TryCredit(price))
        {
            busy = false;
            error = "Не удалось начислить цену устройства.";
            return false;
        }

        if (audioSource != null && purchaseSound != null)
            audioSource.PlayOneShot(purchaseSound);

        StartCoroutine(FinishVisit(boughtStolen, serial, 0f));
        return true;
    }

    public bool TryDismiss(ShopClient client, out string error)
    {
        if (!CanChangeClient(client, out error))
            return false;

        busy = true;
        StartCoroutine(FinishVisit(false, null, dismissReplyDelay));
        return true;
    }

    private bool CanChangeClient(ShopClient client, out string error)
    {
        error = null;

        if (busy)
        {
            error = "Подожди, смена клиента уже идёт.";
            return false;
        }

        if (!isActiveAndEnabled || clientGenerator == null ||
            shutters == null || !shutters.IsConfigured)
        {
            Debug.LogError("PurchaseController: проверь настройки генератора и штор.", this);
            error = "Не удалось завершить разговор.";
            return false;
        }

        if (client == null || client.Item == null || client != clientGenerator.CurrentClient)
        {
            error = "Сейчас нет активного посетителя.";
            return false;
        }

        return true;
    }

    private IEnumerator FinishVisit(
        bool boughtStolen, string serial, float delayBeforeClosing)
    {
        if (delayBeforeClosing > 0f)
            yield return new WaitForSeconds(delayBeforeClosing);

        shutters.Close();
        yield return new WaitForSeconds(closeDuration);

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(true);

        if (boughtStolen)
        {
            Debug.LogWarning($"Куплено краденое устройство: {serial}.", this);
            yield break;
        }

        yield return new WaitForSeconds(closedPause);

        if (!clientGenerator.GenerateClient())
        {
            Debug.LogError("Следующий клиент не создан. Шторы оставлены закрытыми.", this);
            yield break;
        }

        shutters.Open();
        yield return new WaitForSeconds(openDuration);

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(false);

        busy = false;
    }
}