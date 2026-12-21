namespace ChainTrace.Core.Abstractions;

public interface IPasswordHasher
{
    /// <summary>Returns a self-describing hash string that includes algorithm, parameters and salt.</summary>
    string Hash(string password);

    bool Verify(string password, string encodedHash);

    /// <summary>True when the stored hash used weaker parameters than the current ones.</summary>
    bool NeedsRehash(string encodedHash);
}
