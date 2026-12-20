using TMPro;
using UnityEngine;

public class BalanceDisplay : MonoBehaviour
{
    [SerializeField] private Bank bank;
    [SerializeField] private TMP_Text balanceText;

    private void OnEnable()
    {
        if (bank == null || balanceText == null)
        {
            Debug.LogError("BalanceDisplay: назначь банк и текст.", this);
            return;
        }

        bank.BalanceChanged += ShowBalance;
        ShowBalance(bank.Balance);
    }

    private void OnDisable()
    {
        if (bank != null)
            bank.BalanceChanged -= ShowBalance;
    }

    private void ShowBalance(int value)
    {
        balanceText.text = $"Баланс: {value}";
    }
}