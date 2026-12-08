namespace PaddockMaster.Core;

public static class FinanceRules
{
    public const int RaceCost = 300_000;
    public const int StaffCost = 250_000;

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
