using System;
using UnityEngine;

public class Bank : MonoBehaviour
{
    [Min(0)]
    [SerializeField] private int balance = 1000;

    public int Balance => balance;
    public event Action<int> BalanceChanged;

    public bool TryCredit(int amount)
    {
        if (amount <= 0 || (long)balance + amount > int.MaxValue)
            return false;

        balance += amount;
        BalanceChanged?.Invoke(balance);
        return true;
    }
}