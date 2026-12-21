namespace ChainTrace.Core.Chains;

/// <summary>
/// How a chain records value. Account chains (Ethereum, Tron) keep balances per address;
/// UTXO chains (Bitcoin) spend whole outputs and create change. Tracing strategy depends on it.
/// </summary>
public enum LedgerModel
{
    Account = 1,
    Utxo = 2,
}
