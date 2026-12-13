namespace PaddockMaster.Core;

public static class FinanceRules
{
    public const int RaceCost = 300_000;
    public const int StaffCost = 250_000;
    public const string PrizeCategory = "Prize money";

    /// <summary>Prize money for a car finishing in <paramref name="position"/>: 450k for a win, 50k for 20th.</summary>
    public static int PrizeMoney(int position)
    {
        if (position < 1)
        {
            return 0;
        }

        return Math.Max(50_000, 450_000 - (position - 1) * 21_000);
    }

    public static FinancialState ApplyTransaction(
        FinancialState state,
        TransactionKind kind,
        int amount,
        string category,
        string description,
        Guid transactionId)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        int balance = kind == TransactionKind.Income
            ? state.Balance + amount
            : state.Balance - amount;
        var transactions = state.Transactions
            .Concat(new[]
            {
                new FinancialTransaction(
                    transactionId,
                    kind,
                    amount,
                    category,
                    description)
            })
            .ToArray();
        return new FinancialState(balance, transactions);
    }

    public static bool IsBankrupt(FinancialState state)
    {
        return state.Balance <= 0;
    }
}
