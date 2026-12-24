using System;


public enum ImplantStatus
{
    Safe,
    Stolen,
    Banned
}




[Serializable]
public class ItemData
{
    public ItemPreset Preset { get; private set; }

    public ImplantStatus Status { get; private set; }

    public string SerialNumber { get; private set; }

    public int InitialOfferedPrice { get; private set; }
    public int OfferedPrice { get; private set; }

    public ItemData(
        ItemPreset preset,
        ImplantStatus status,
        string serialNumber,
        int offeredPrice)
    {
        if (preset == null)
            throw new ArgumentNullException(nameof(preset));

        Preset = preset;
        Status = status;
        SerialNumber = serialNumber;
        InitialOfferedPrice = Math.Max(1, offeredPrice);
        OfferedPrice = InitialOfferedPrice;
    }
    // Торг меняет только цену конкретного экземпляра, не ScriptableObject.
    internal void SetAgreedPrice(int price)
    {
        if (price <= 0 || price > InitialOfferedPrice)
            throw new ArgumentOutOfRangeException(nameof(price));

        OfferedPrice = price;
    }
}
