using System.Collections;
using UnityEngine;

public class PurchaseController : MonoBehaviour
{
    [Header("Scene")]
    [SerializeField] private Bank bank;
    [SerializeField] private ClientGenerator clientGenerator;
    [SerializeField] private IronShutters shutters;
    [SerializeField] private DialogueText dialogueText;

    [Header("Purchase view")]
    [SerializeField] private InterfaceFSM interfaceFSM;
    [SerializeField] private BalanceDisplay balanceDisplay;
    [Min(0f)] [SerializeField] private float beforeDebitDelay = 0f;
    [Min(0f)] [SerializeField] private float betweenBalanceAnimations = 0.15f;

    [Header("Sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip purchaseSound;

    [Header("Timing")]
    [Min(0f)] [SerializeField] private float closeDuration = 0.6f;
    [Min(0f)] [SerializeField] private float closedPause = 2f;
    [Min(0f)] [SerializeField] private float openDuration = 0.6f;
    [Min(0f)] [SerializeField] private float dismissReplyDelay = 0f;

    [Header("Dismissal")]
    [Min(0)] [SerializeField] private int dismissPenalty = 50;

    private bool busy;
    private bool ownsPurchaseView;
    private int pendingPayout;

    [Header("Defeat")]
    [SerializeField] private DefeatSequence defeatSequence;

    [Header("Security")]
    [SerializeField] private Animator redFilterAnimator;
    [Min(0f)] [SerializeField] private float securityHoldDuration = 2f;
    [Min(0)] [SerializeField] private int securityReward = 200;
    [SerializeField] private string falseArrestReason =
        "Задержан за ложный вызов охраны";

    private static readonly int IsShotDownId = Animator.StringToHash("IsShotDown");

    public bool IsVisitBusy => busy || ownsPurchaseView;

    public bool TryCallSecurity(out string error)
    {
        ShopClient client = clientGenerator != null ? clientGenerator.CurrentClient : null;
        if (!CanChangeClient(client, out error))
            return false;

        if (redFilterAnimator == null || !redFilterAnimator.isActiveAndEnabled ||
            redFilterAnimator.runtimeAnimatorController == null)
        {
            error = "PurchaseController: назначь активный Animator красного фильтра.";
            return false;
        }

        if (defeatSequence == null || (securityReward > 0 && bank == null))
        {
            Debug.LogError(
                "PurchaseController: назначь Defeat Sequence и Bank для вызова охраны.",
                this
            );
            error = "Не удалось вызвать охрану.";
            return false;
        }

        ImplantStatus status = client.GetStatus();
        bool guilty = status == ImplantStatus.Stolen || status == ImplantStatus.Banned;

        busy = true;
        StartCoroutine(SecurityRoutine(guilty));
        return true;
    }

    private IEnumerator SecurityRoutine(bool guilty)
    {
        shutters.Close();
        redFilterAnimator.SetBool(IsShotDownId, true);
        yield return new WaitForSeconds(closeDuration);

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(true);

        yield return new WaitForSeconds(securityHoldDuration);

        if (!guilty)
        {
            Debug.LogWarning(
                "Ложный вызов охраны: устройство легальное, его нельзя было изымать.",
                this
            );

            // Блокировку не снимаем: ложный вызов завершает игру.
            if (defeatSequence != null)
                defeatSequence.BeginDefeat(falseArrestReason);

            yield break;
        }

        // Вознаграждение начисляется один раз за виновного посетителя.
        if (securityReward > 0)
        {
            if (bank != null && bank.TryCredit(securityReward))
            {
                yield return new WaitUntil(() =>
                    balanceDisplay == null || !balanceDisplay.IsAnimating);
            }
            else
            {
                Debug.LogError(
                    "PurchaseController: не удалось начислить награду за задержание.",
                    this
                );
            }
        }

        if (!clientGenerator.GenerateClient())
        {
            // Не открываем жалюзи и не снимаем busy: иначе можно повторно
            // вызвать охрану для того же посетителя и получить награду снова.
            Debug.LogError("Охрана вызвана, но следующий посетитель не создан.", this);
            yield break;
        }

        redFilterAnimator.SetBool(IsShotDownId, false);
        shutters.Open();
        yield return new WaitForSeconds(openDuration);

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(false);

        busy = false;
    }

    public bool TryPurchase(ShopClient client, out string error)
    {
        if (!CanChangeClient(client, out error))
            return false;

        if (bank == null || interfaceFSM == null || balanceDisplay == null ||
            !balanceDisplay.IsConfiguredFor(bank))
        {
            Debug.LogError("PurchaseController: назначь Bank, Interface FSM и Balance Display.", this);
            error = "Не удалось провести покупку.";
            return false;
        }

        // OfferedPrice уже содержит итог торга. BasePrice — рыночная цена.
        int price = client.Item.OfferedPrice;
        int marketPrice = client.Item.Preset != null ? client.Item.Preset.BasePrice : 0;
        string serial = client.Item.SerialNumber;
        ImplantStatus status = client.GetStatus();
        bool boughtStolen = status == ImplantStatus.Stolen || status == ImplantStatus.Banned;

        if (price > bank.Balance)
        {
            error = $"Недостаточно денег. Нужно {price}, в банке {bank.Balance}.";
            return false;
        }

        if (!bank.CanSettle(price, marketPrice))
        {
            error = "Некорректная цена или лимит баланса.";
            return false;
        }

        // Блокировка до списания: второй callback/клик ничего не проведёт.
        busy = true;
        if (!interfaceFSM.BeginPurchaseView())
        {
            busy = false;
            error = "Не удалось открыть окно осмотра.";
            return false;
        }

        ownsPurchaseView = true;

        // BalanceDisplay может быть дочерним объектом InspectionUI,
        // он должен включиться после перехода FSM.
        if (!balanceDisplay.isActiveAndEnabled ||
            !balanceDisplay.gameObject.activeInHierarchy)
        {
            CancelPurchaseView();
            busy = false;
            error = "Balance Display не активен в окне осмотра.";
            return false;
        }

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(true);

        StartCoroutine(PurchaseRoutine(price, marketPrice, boughtStolen, serial));
        return true;
    }

    private IEnumerator PurchaseRoutine(int price, int marketPrice, bool boughtStolen, string serial)
    {
        // Камера успевает начать движение к существующему окну осмотра.
        if (beforeDebitDelay > 0f)
            yield return new WaitForSecondsRealtime(beforeDebitDelay);

        if (!bank.CanSettle(price, marketPrice))
        {
            Debug.LogError("PurchaseController: списание отклонено.", this);
            if (dialogueText != null)
                dialogueText.SetBlockedByShutters(false);
            CancelPurchaseView();
            busy = false;
            yield break;
        }

        pendingPayout = marketPrice;
        if (!bank.TryDebit(price))
        {
            pendingPayout = 0;
            if (dialogueText != null)
                dialogueText.SetBlockedByShutters(false);
            CancelPurchaseView();
            busy = false;
            yield break;
        }

        // После успешного списания сразу скрываем посетителя.
        // Баланс анимируется параллельно с закрытием жалюзи.
        shutters.Close();
        float closedAt = Time.time + closeDuration;

        if (audioSource != null && purchaseSound != null)
            audioSource.PlayOneShot(purchaseSound);

        yield return new WaitUntil(() => balanceDisplay == null || !balanceDisplay.IsAnimating);

        if (betweenBalanceAnimations > 0f)
            yield return new WaitForSecondsRealtime(betweenBalanceAnimations);

        // Два разных изменения баланса, поэтому счётчик показывает
        // N -> N-price, затем N-price -> N-price+marketPrice.
        if (!CompletePayout())
        {
            Debug.LogError("PurchaseController: начисление не удалось. Возврат цены.", this);
            pendingPayout = 0;
            bank.TryCredit(price);
            yield return new WaitUntil(() => balanceDisplay == null || !balanceDisplay.IsAnimating);

            // Если расчёт не завершился, возвращаем текущего посетителя.
            if (Time.time < closedAt)
                yield return new WaitForSeconds(closedAt - Time.time);
            shutters.Open();
            yield return new WaitForSeconds(openDuration);

            if (dialogueText != null)
                dialogueText.SetBlockedByShutters(false);
            CancelPurchaseView();
            busy = false;
            yield break;
        }

        yield return new WaitUntil(() => balanceDisplay == null || !balanceDisplay.IsAnimating);

        // Следующего NPC нельзя создать до полного закрытия жалюзи.
        if (Time.time < closedAt)
            yield return new WaitForSeconds(closedAt - Time.time);

        // Жалюзи уже закрыты, повторно не запускаем их анимацию.
        yield return FinishVisit(boughtStolen, serial, 0f, true);
        // FinishVisit сам завершает PurchaseInspectionState при успехе.
        // У краденого товара и при ошибке генерации остаёмся в этом состоянии.
    }

    private bool CompletePayout()
    {
        if (pendingPayout <= 0)
            return true;
        int amount = pendingPayout;
        pendingPayout = 0;
        if (bank != null && bank.TryCredit(amount))
            return true;
        pendingPayout = amount;
        return false;
    }

    private void CompletePurchaseView()
    {
        if (!ownsPurchaseView || interfaceFSM == null)
            return;

        interfaceFSM.EndPurchaseView();
        // При уничтоженной ссылке FSM не пропускает новый переход.
        // Не снимай блокировку повторной сделки, пока режим не завершён.
        ownsPurchaseView = interfaceFSM.IsPurchaseViewLocked;
    }

    private void CancelPurchaseView()
    {
        if (!ownsPurchaseView)
            return;
        ownsPurchaseView = false;
        if (interfaceFSM != null)
            interfaceFSM.CancelPurchaseView();
    }

    private void OnDisable()
    {
        // Если контроллер отключили посреди сделки, не оставляем
        // оплаченный товар без причитающегося рыночного начисления.
        StopAllCoroutines();
        if (pendingPayout > 0 && !CompletePayout())
            Debug.LogError("PurchaseController: не удалось завершить начатое начисление.", this);
        // Во время Stop Play Mode/выгрузки другие GameObject уже могут быть
        // уничтожены. Нельзя вызывать CancelPurchaseView() с SetState здесь.
        if (ownsPurchaseView)
        {
            ownsPurchaseView = false;
            if (interfaceFSM != null)
                interfaceFSM.RequestPurchaseViewCancellation();
        }
    }

    public bool TryDismiss(ShopClient client, out string error)
    {
        if (!CanChangeClient(client, out error))
            return false;

        if (dismissPenalty > 0 && bank == null)
        {
            Debug.LogError("PurchaseController: назначь Bank для штрафа за отказ.", this);
            error = "Не удалось завершить разговор.";
            return false;
        }

        // Списываем один раз, не разрешая отрицательный баланс.
        busy = true;
        int penalty = bank != null
            ? Mathf.Min(Mathf.Max(0, dismissPenalty), bank.Balance)
            : 0;

        if (penalty > 0 && !bank.TryDebit(penalty))
        {
            busy = false;
            error = "Не удалось списать штраф за отказ.";
            return false;
        }

        StartCoroutine(FinishVisit(false, null, dismissReplyDelay));
        return true;
    }

    private bool CanChangeClient(ShopClient client, out string error)
    {
        error = null;

        if (IsVisitBusy)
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
        bool boughtStolen, string serial, float delayBeforeClosing,
        bool shuttersAlreadyClosed = false)
    {
        if (delayBeforeClosing > 0f)
            yield return new WaitForSeconds(delayBeforeClosing);

        if (!shuttersAlreadyClosed)
        {
            shutters.Close();
            yield return new WaitForSeconds(closeDuration);
        }

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(true);

        if (boughtStolen)
        {
            Debug.LogWarning($"Куплено нелегальное устройство: {serial}.", this);
            if (defeatSequence != null)
                defeatSequence.BeginDefeat();
            else
                Debug.LogError("PurchaseController: назначь Defeat Sequence.", this);

            yield break;
        }

        yield return new WaitForSeconds(closedPause);

        // Дожидаемся визуального списания штрафа, если счётчик активен.
        if (balanceDisplay != null && balanceDisplay.IsAnimating)
            yield return new WaitUntil(() =>
                balanceDisplay == null || !balanceDisplay.IsAnimating);

        if (!clientGenerator.GenerateClient())
        {
            Debug.LogError("Следующий клиент не создан. Шторы оставлены закрытыми.", this);
            yield break;
        }

        shutters.Open();
        yield return new WaitForSeconds(openDuration);

        if (dialogueText != null)
            dialogueText.SetBlockedByShutters(false);

        // Только успешное завершение визита переводит FSM в обычный осмотр.
        CompletePurchaseView();
        busy = false;
    }
}