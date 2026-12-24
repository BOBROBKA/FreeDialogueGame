using UnityEngine;

public class BudgetRecordSaver : MonoBehaviour
{
    public const string RecordKey =
        "FreeDialogueGame.BudgetRecord";

    [SerializeField] private Bank bank;

    private int record;

    private void OnEnable()
    {
        record = PlayerPrefs.GetInt(RecordKey, 0);

        if (bank == null)
            return;

        bank.BalanceChanged += SaveRecord;
        SaveRecord(bank.Balance);
    }

    private void OnDisable()
    {
        if (bank != null)
            bank.BalanceChanged -= SaveRecord;
    }

    private void SaveRecord(int balance)
    {
        if (balance <= record)
            return;

        record = balance;

        PlayerPrefs.SetInt(RecordKey, record);
        PlayerPrefs.Save();
    }
}