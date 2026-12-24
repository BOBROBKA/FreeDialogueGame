using UnityEngine;

public enum BargainPhase
{
    Ready,
    AwaitingAgreement,
    Active,
    Closed
}

public enum BargainOfferResult
{
    Accepted,
    Rejected,
    Failed
}

public class ShopClient : MonoBehaviour
{
    public ItemData Item { get; private set; }
    public string Story { get; private set; }

    public BargainPhase BargainState { get; private set; }
    public int BargainAttemptsLeft { get; private set; }
    public int MinimumBargainPrice { get; private set; }

    public void Initialize(
        ItemPreset preset,
        ImplantStatus status,
        string serialNumber,
        int offeredPrice,
        string story,
        int bargainAttempts = 1,
        int minimumBargainPrice = 0)
    {
        Item = new ItemData(preset, status, serialNumber, offeredPrice);
        Story = story;

        BargainAttemptsLeft = Mathf.Clamp(bargainAttempts, 1, 3);
        // Старые вызовы Initialize тоже работают: по умолчанию скидка 20%.
        if (minimumBargainPrice <= 0)
            minimumBargainPrice = (int)(((long)Item.InitialOfferedPrice * 80 + 99) / 100);

        MinimumBargainPrice = Mathf.Clamp(
            minimumBargainPrice, 1, Item.InitialOfferedPrice);
        BargainState = BargainPhase.Ready;
    }

    public bool RequestBargain()
    {
        if (BargainAttemptsLeft <= 0 ||
            (BargainState != BargainPhase.Ready &&
             BargainState != BargainPhase.AwaitingAgreement))
            return false;

        BargainState = BargainPhase.AwaitingAgreement;
        return true;
    }

    public bool ConfirmBargain()
    {
        if (BargainState != BargainPhase.AwaitingAgreement ||
            BargainAttemptsLeft <= 0)
            return false;

        BargainState = BargainPhase.Active;
        return true;
    }

    public void CancelBargainInvitation()
    {
        if (BargainState == BargainPhase.AwaitingAgreement)
            BargainState = BargainPhase.Ready;
    }

    public BargainOfferResult SubmitOffer(int price)
    {
        if (BargainState != BargainPhase.Active || BargainAttemptsLeft <= 0)
            return BargainOfferResult.Failed;

        if (price <= 0)
        {
            CloseBargain();
            return BargainOfferResult.Failed;
        }

        BargainAttemptsLeft--;

        // Последняя попытка тоже может быть успешной.
        if (price >= MinimumBargainPrice)
        {
            // Если игрок предложил больше исходной цены, скидка не превращается в наценку.
            Item.SetAgreedPrice(Mathf.Min(price, Item.InitialOfferedPrice));
            CloseBargain();
            return BargainOfferResult.Accepted;
        }

        if (BargainAttemptsLeft == 0)
        {
            CloseBargain();
            return BargainOfferResult.Failed;
        }

        return BargainOfferResult.Rejected;
    }

    public void CloseBargain()
    {
        BargainAttemptsLeft = 0;
        BargainState = BargainPhase.Closed;
    }

    public ImplantStatus GetStatus()
    {
        if (Item == null)
        {
            Debug.LogError("ShopClient has not been initialized!", this);
            return ImplantStatus.Safe;
        }

        return Item.Status;
    }
}
