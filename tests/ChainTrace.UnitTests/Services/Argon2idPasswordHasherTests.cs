using ChainTrace.Services.Security;

namespace ChainTrace.UnitTests.Services;

public class Argon2idPasswordHasherTests
{
    private readonly Argon2idPasswordHasher _hasher = new();

    [Fact]
    public void Produces_a_phc_string_with_the_configured_parameters()
    {
        var hash = _hasher.Hash("correct horse battery staple");
        Assert.StartsWith("$argon2id$v=19$m=65536,t=3,p=1$", hash, StringComparison.Ordinal);
        Assert.DoesNotContain("correct horse", hash, StringComparison.Ordinal);
    }

    [Fact]
    public void Verifies_the_right_password_only()
    {
        var hash = _hasher.Hash("correct horse battery staple");
        Assert.True(_hasher.Verify("correct horse battery staple", hash));
        Assert.False(_hasher.Verify("correct horse battery stapler", hash));
    }

    [Fact]
    public void Same_password_gets_a_different_salt_each_time()
    {
        Assert.NotEqual(_hasher.Hash("same password here"), _hasher.Hash("same password here"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plaintext")]
    [InlineData("$argon2i$v=19$m=65536,t=3,p=1$c2FsdHNhbHQ$aGFzaGhhc2hoYXNoaGFzaA")]
    [InlineData("$argon2id$v=19$m=abc,t=3,p=1$c2FsdHNhbHQ$aGFzaGhhc2hoYXNoaGFzaA")]
    [InlineData("$argon2id$v=19$m=65536,t=3,p=1$!!!$aGFzaA")]
    public void Malformed_hashes_never_verify(string encoded) => Assert.False(_hasher.Verify("anything", encoded));

    [Fact]
    public void Flags_hashes_made_with_weaker_parameters_for_rehash()
    {
        var current = _hasher.Hash("a password value");
        var weaker = current.Replace("m=65536,t=3", "m=19456,t=2", StringComparison.Ordinal);
        Assert.False(_hasher.NeedsRehash(current));
        Assert.True(_hasher.NeedsRehash(weaker));
    }

    [Fact]
    public void Rejects_oversized_input_instead_of_burning_cpu()
    {
        Assert.Throws<ArgumentException>(() => _hasher.Hash(new string('a', 129)));
        Assert.False(_hasher.Verify(new string('a', 129), _hasher.Hash("short enough pw")));
    }
}
