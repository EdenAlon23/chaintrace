using ChainTrace.Core.Identity;

namespace ChainTrace.UnitTests.Core;

public class IdentityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void User_locks_after_max_failures_and_unlocks_after_the_window()
    {
        var user = User.Create("A@B.test", "A", "$argon2id$x", UserRole.Investigator, Now);
        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedLogin(Now, maxAttempts: 5, TimeSpan.FromMinutes(15));
        }

        Assert.True(user.CanSignIn(Now));
        user.RegisterFailedLogin(Now, maxAttempts: 5, TimeSpan.FromMinutes(15));
        Assert.False(user.CanSignIn(Now.AddMinutes(14)));
        Assert.True(user.CanSignIn(Now.AddMinutes(15)));
    }

    [Fact]
    public void Email_is_normalised()
    {
        Assert.Equal("a@b.test", User.Create(" A@B.Test ", "A", "$argon2id$x", UserRole.Admin, Now).Email);
    }

    [Fact]
    public void Rotated_refresh_token_is_retired_and_points_to_its_successor()
    {
        var token = RefreshToken.Issue(Guid.NewGuid(), Guid.NewGuid(), new byte[32], Now, TimeSpan.FromDays(7));
        var successor = Guid.NewGuid();

        token.Rotate(successor, Now.AddHours(1));

        Assert.True(token.IsRetired);
        Assert.Equal(successor, token.ReplacedById);
        Assert.Equal("rotated", token.RevokedReason);
    }

    [Fact]
    public void Refresh_token_expires_at_the_end_of_its_lifetime()
    {
        var token = RefreshToken.Issue(Guid.NewGuid(), Guid.NewGuid(), new byte[32], Now, TimeSpan.FromDays(7));
        Assert.False(token.IsExpired(Now.AddDays(7).AddSeconds(-1)));
        Assert.True(token.IsExpired(Now.AddDays(7)));
    }
}
