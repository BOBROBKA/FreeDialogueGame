public class InterfaceStatesIds
{
    private enum ids
        {
            Inspection,
            Dialogue,
            Tablete,
            PurchaseInspection
        }
    public static string InspectionState() => ids.Inspection.ToString();
    public static string DialogueState() => ids.Dialogue.ToString();
    public static string TableteState() => ids.Tablete.ToString();
    public static string PurchaseInspectionState() => ids.PurchaseInspection.ToString();
}