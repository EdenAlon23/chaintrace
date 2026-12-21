namespace ChainTrace.Core.ChainData;

public enum TransactionStatus
{
    Success = 1,

    /// <summary>Reverted transactions still pay gas but move no value; they must not become graph edges.</summary>
    Failed = 2,
}
