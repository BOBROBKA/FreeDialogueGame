using System;
using UnityEngine;

public class Bank : MonoBehaviour
{
    [Min(0)]
    [SerializeField] private int balance = 1000;

    public int Balance => balance;
    public event Action<int> BalanceChanged;

    // Проверяем всю сделку до начала: не уходим в минус и не переполняем int.
    public bool CanSettle(int purchasePrice, int marketPrice)
    {
        return purchasePrice > 0 && marketPrice > 0 &&
            balance >= purchasePrice &&
            (long)balance - purchasePrice + marketPrice <= int.MaxValue;
    }

    public bool TryDebit(int amount)
    {
        if (amount <= 0 || amount > balance)
            return false;

        balance -= amount;
        BalanceChanged?.Invoke(balance);
        return true;
    }

    public bool TryCredit(int amount)
    {
        if (amount <= 0 || (long)balance + amount > int.MaxValue)
            return false;

        balance += amount;
        BalanceChanged?.Invoke(balance);
        return true;
    }
}
