namespace ChainTrace.Core.Chains;

/// <summary>A blockchain network ChainTrace can trace. Rows are seeded by migrations, not created at runtime.</summary>
public sealed class Chain
{
    public Chain(short id, string code, string name, LedgerModel ledgerModel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Code = code;
        Name = name;
        LedgerModel = ledgerModel;
    }

    public short Id { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public LedgerModel LedgerModel { get; private set; }
}
